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

    public StockItem? GetStock(string sku) =>
        _stock.TryGetValue(sku, out var state) ? state.ToSnapshot() : null;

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

        if (_idempotencyIndex.TryGetValue(idempotencyKey, out var existingId) &&
            _reservations.TryGetValue(existingId, out var existing))
        {
            var existingStock = _stock.TryGetValue(existing.Sku, out var currentState)
                ? currentState.ToSnapshot()
                : state.ToSnapshot();
            return DomainResult<ReservationOutcome>.Success(new ReservationOutcome(existing, existingStock));
        }

        if (state.AvailableQuantity < quantity)
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.InsufficientStock,
                $"SKU '{sku}' has {state.AvailableQuantity} available, requested {quantity}.");
        }

        state.AvailableQuantity -= quantity;
        state.ReservedQuantity += quantity;
        state.UpdatedAt = now;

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
        _idempotencyIndex[idempotencyKey] = reservation.ReservationId;

        return DomainResult<ReservationOutcome>.Success(new ReservationOutcome(reservation, state.ToSnapshot()));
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

        if (!_reservations.TryGetValue(reservationId, out var current))
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.ReservationNotFound,
                $"Reservation '{reservationId}' was not found.");
        }

        if (!_stock.TryGetValue(current.Sku, out var state))
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.SkuNotFound,
                $"SKU '{current.Sku}' was not found.");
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

    private sealed class StockState(string sku, int availableQuantity, int reservedQuantity, DateTimeOffset updatedAt)
    {
        public string Sku { get; } = sku;
        public int AvailableQuantity { get; set; } = availableQuantity;
        public int ReservedQuantity { get; set; } = reservedQuantity;
        public DateTimeOffset UpdatedAt { get; set; } = updatedAt;

        public StockItem ToSnapshot() => new(Sku, AvailableQuantity, ReservedQuantity, UpdatedAt);
    }
}
