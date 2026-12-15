using System.Collections.Concurrent;
using Inventory.Core.Abstractions;
using Inventory.Core.Domain;
using Inventory.Grpc.Configuration;
using Microsoft.Extensions.Options;

namespace Inventory.Grpc.Infrastructure;

public sealed class InMemoryStockStore : IStockStore
{
    private readonly ConcurrentDictionary<string, StockState> _stock = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ReservationRecord> _reservations = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _idempotencyIndex = new(StringComparer.Ordinal);

    public InMemoryStockStore(IOptions<InventoryOptions> options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var now = timeProvider.GetUtcNow();
        foreach (var (sku, quantity) in options.Value.SeedStock)
        {
            var normalizedSku = sku.Trim().ToUpperInvariant();
            _stock[normalizedSku] = new StockState(normalizedSku, quantity, 0, now);
        }
    }

    public StockItem? GetStock(string sku)
    {
        if (!_stock.TryGetValue(sku, out var state))
        {
            return null;
        }

        lock (state.SyncRoot)
        {
            return state.ToSnapshot();
        }
    }

    public DomainResult<ReservationOutcome> Reserve(
        string sku,
        int quantity,
        string orderId,
        string idempotencyKey,
        DateTimeOffset now,
        TimeSpan ttl)
    {
        if (!_stock.TryGetValue(sku, out var state))
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.SkuNotFound,
                $"SKU '{sku}' was not found.");
        }

        ReservationRecord? racedExisting = null;

        lock (state.SyncRoot)
        {
            if (_idempotencyIndex.TryGetValue(idempotencyKey, out var existingId) &&
                _reservations.TryGetValue(existingId, out var existing))
            {
                if (existing.Sku != sku)
                {
                    racedExisting = existing;
                }
                else
                {
                    return ReplayOrConflict(existing, sku, quantity, orderId, state.ToSnapshot());
                }
            }
            else
            {
                if (state.AvailableQuantity < quantity)
                {
                    return DomainResult<ReservationOutcome>.Failure(
                        DomainErrorCode.InsufficientStock,
                        $"SKU '{sku}' has {state.AvailableQuantity} available, requested {quantity}.");
                }

                var reservation = new ReservationRecord(
                    Guid.NewGuid().ToString("N"),
                    sku,
                    quantity,
                    orderId,
                    idempotencyKey,
                    ReservationState.Pending,
                    now,
                    now.Add(ttl));

                _reservations[reservation.ReservationId] = reservation;

                // Claim the idempotency slot before mutating stock to avoid nested cross-SKU locks or orphaned deductions.
                if (_idempotencyIndex.TryAdd(idempotencyKey, reservation.ReservationId))
                {
                    state.AvailableQuantity -= quantity;
                    state.ReservedQuantity += quantity;
                    state.UpdatedAt = now;

                    return DomainResult<ReservationOutcome>.Success(
                        new ReservationOutcome(reservation, state.ToSnapshot()));
                }

                _reservations.TryRemove(reservation.ReservationId, out _);
                if (_idempotencyIndex.TryGetValue(idempotencyKey, out var winnerId))
                {
                    _reservations.TryGetValue(winnerId, out racedExisting);
                }
            }
        }

        return racedExisting is not null
            ? ReplayOrConflict(racedExisting, sku, quantity, orderId)
            : DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.IdempotencyConflict,
                $"Idempotency key '{idempotencyKey}' collided with a concurrent request.");
    }

    public DomainResult<ReservationOutcome> TransitionReservation(
        string reservationId,
        ReservationState targetState,
        DateTimeOffset now)
    {
        if (targetState is not (ReservationState.Confirmed or ReservationState.Released))
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.InvalidStateTransition,
                $"Unsupported target reservation state '{targetState}'.");
        }

        if (!_reservations.TryGetValue(reservationId, out var initial))
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.ReservationNotFound,
                $"Reservation '{reservationId}' was not found.");
        }

        if (!_stock.TryGetValue(initial.Sku, out var state))
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.SkuNotFound,
                $"SKU '{initial.Sku}' was not found.");
        }

        lock (state.SyncRoot)
        {
            if (!_reservations.TryGetValue(reservationId, out var current))
            {
                return DomainResult<ReservationOutcome>.Failure(
                    DomainErrorCode.ReservationNotFound,
                    $"Reservation '{reservationId}' was not found.");
            }

            if (current.State == targetState)
            {
                return DomainResult<ReservationOutcome>.Success(new ReservationOutcome(current, state.ToSnapshot()));
            }

            if (current.State != ReservationState.Pending)
            {
                return DomainResult<ReservationOutcome>.Failure(
                    DomainErrorCode.InvalidStateTransition,
                    $"Cannot transition reservation '{reservationId}' from {current.State} to {targetState}.");
            }

            if (now >= current.ExpiresAt)
            {
                var expired = current with { State = ReservationState.Expired };
                _reservations[reservationId] = expired;
                state.AvailableQuantity += current.Quantity;
                state.ReservedQuantity = Math.Max(0, state.ReservedQuantity - current.Quantity);
                state.UpdatedAt = now;

                return DomainResult<ReservationOutcome>.Failure(
                    DomainErrorCode.InvalidStateTransition,
                    $"Reservation '{reservationId}' expired at {current.ExpiresAt:O}.");
            }

            if (targetState == ReservationState.Confirmed)
            {
                state.ReservedQuantity = Math.Max(0, state.ReservedQuantity - current.Quantity);
                state.UpdatedAt = now;
            }
            else
            {
                state.AvailableQuantity += current.Quantity;
                state.ReservedQuantity = Math.Max(0, state.ReservedQuantity - current.Quantity);
                state.UpdatedAt = now;
            }

            var updated = current with { State = targetState };
            _reservations[reservationId] = updated;

            return DomainResult<ReservationOutcome>.Success(new ReservationOutcome(updated, state.ToSnapshot()));
        }
    }

    private DomainResult<ReservationOutcome> ReplayOrConflict(
        ReservationRecord existing,
        string sku,
        int quantity,
        string orderId,
        StockItem? lockedSnapshot = null)
    {
        if (existing.Sku != sku || existing.Quantity != quantity || existing.OrderId != orderId)
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.IdempotencyConflict,
                $"Idempotency key '{existing.IdempotencyKey}' is already bound to a different reservation payload.");
        }

        var snapshot = lockedSnapshot
            ?? GetStock(existing.Sku)
            ?? new StockItem(existing.Sku, 0, 0, existing.CreatedAt);

        return DomainResult<ReservationOutcome>.Success(new ReservationOutcome(existing, snapshot));
    }

    private sealed class StockState(string sku, int availableQuantity, int reservedQuantity, DateTimeOffset updatedAt)
    {
        public Lock SyncRoot { get; } = new();
        public string Sku { get; } = sku;
        public int AvailableQuantity { get; set; } = availableQuantity;
        public int ReservedQuantity { get; set; } = reservedQuantity;
        public DateTimeOffset UpdatedAt { get; set; } = updatedAt;

        public StockItem ToSnapshot() => new(Sku, AvailableQuantity, ReservedQuantity, UpdatedAt);
    }
}
