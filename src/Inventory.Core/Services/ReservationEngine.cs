using Inventory.Core.Abstractions;
using Inventory.Core.Domain;

namespace Inventory.Core.Services;

public sealed class ReservationEngine
{
    private readonly IStockStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ReservationPolicy _policy;

    public ReservationEngine(IStockStore store, TimeProvider timeProvider, ReservationPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(policy);

        _store = store;
        _timeProvider = timeProvider;
        _policy = policy;
    }

    public DomainResult<StockItem> GetStock(string sku)
    {
        var normalizedSku = NormalizeSku(sku);
        if (normalizedSku.Length == 0)
        {
            return DomainResult<StockItem>.Failure(DomainErrorCode.ValidationFailed, "SKU is required.");
        }

        var stock = _store.GetStock(normalizedSku);
        if (stock is null)
        {
            return DomainResult<StockItem>.Failure(DomainErrorCode.SkuNotFound, $"SKU '{normalizedSku}' was not found.");
        }

        return DomainResult<StockItem>.Success(stock);
    }

    public DomainResult<ReservationOutcome> Reserve(
        string sku,
        int quantity,
        string orderId,
        string idempotencyKey,
        int requestedTtlSeconds)
    {
        var normalizedSku = NormalizeSku(sku);
        if (normalizedSku.Length == 0)
        {
            return DomainResult<ReservationOutcome>.Failure(DomainErrorCode.ValidationFailed, "SKU is required.");
        }

        var normalizedOrderId = orderId?.Trim() ?? string.Empty;
        if (normalizedOrderId.Length == 0)
        {
            return DomainResult<ReservationOutcome>.Failure(DomainErrorCode.ValidationFailed, "Order ID is required.");
        }

        var normalizedIdempotencyKey = idempotencyKey?.Trim() ?? string.Empty;
        if (normalizedIdempotencyKey.Length == 0)
        {
            return DomainResult<ReservationOutcome>.Failure(DomainErrorCode.ValidationFailed, "Idempotency key is required.");
        }

        if (quantity <= 0 || quantity > _policy.MaxQuantityPerReservation)
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.ValidationFailed,
                $"Quantity must be between 1 and {_policy.MaxQuantityPerReservation}.");
        }

        var ttl = requestedTtlSeconds <= 0
            ? _policy.DefaultTtl
            : TimeSpan.FromSeconds(requestedTtlSeconds);

        if (ttl < _policy.MinTtl || ttl > _policy.MaxTtl)
        {
            return DomainResult<ReservationOutcome>.Failure(
                DomainErrorCode.ValidationFailed,
                $"TTL must be between {(int)_policy.MinTtl.TotalSeconds} and {(int)_policy.MaxTtl.TotalSeconds} seconds.");
        }

        return _store.Reserve(
            normalizedSku,
            quantity,
            normalizedOrderId,
            normalizedIdempotencyKey,
            _timeProvider.GetUtcNow(),
            ttl);
    }

    public DomainResult<ReservationOutcome> Confirm(string reservationId)
    {
        var normalizedId = reservationId?.Trim() ?? string.Empty;
        if (normalizedId.Length == 0)
        {
            return DomainResult<ReservationOutcome>.Failure(DomainErrorCode.ValidationFailed, "Reservation ID is required.");
        }

        return _store.TransitionReservation(normalizedId, ReservationState.Confirmed, _timeProvider.GetUtcNow());
    }

    public DomainResult<ReservationOutcome> Release(string reservationId)
    {
        var normalizedId = reservationId?.Trim() ?? string.Empty;
        if (normalizedId.Length == 0)
        {
            return DomainResult<ReservationOutcome>.Failure(DomainErrorCode.ValidationFailed, "Reservation ID is required.");
        }

        return _store.TransitionReservation(normalizedId, ReservationState.Released, _timeProvider.GetUtcNow());
    }

    private static string NormalizeSku(string? sku) =>
        string.IsNullOrWhiteSpace(sku) ? string.Empty : sku.Trim().ToUpperInvariant();
}
