using Checkout.Api.Configuration;
using Checkout.Api.Models;
using Inventory.Contracts.V1;
using Microsoft.Extensions.Options;

namespace Checkout.Api.Clients;

public sealed class GrpcInventoryGateway : IInventoryGateway
{
    private readonly InventoryService.InventoryServiceClient _client;
    private readonly InventoryClientOptions _options;
    private readonly TimeProvider _timeProvider;

    public GrpcInventoryGateway(
        InventoryService.InventoryServiceClient client,
        IOptions<InventoryClientOptions> options,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _client = client;
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public async Task<StockDto> GetStockAsync(string sku, CancellationToken cancellationToken)
    {
        var response = await _client.GetStockAsync(
            new GetStockRequest { Sku = sku ?? string.Empty },
            deadline: ComputeDeadline(),
            cancellationToken: cancellationToken);

        return ToDto(response);
    }

    public async Task<ReservationDto> ReserveAsync(
        CreateReservationHttpRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var grpcRequest = new ReserveStockRequest
        {
            Sku = request.Sku ?? string.Empty,
            Quantity = request.Quantity,
            OrderId = request.OrderId ?? string.Empty,
            IdempotencyKey = request.IdempotencyKey ?? string.Empty,
            TtlSeconds = request.TtlSeconds ?? 0
        };

        var response = await _client.ReserveStockAsync(
            grpcRequest,
            deadline: ComputeDeadline(),
            cancellationToken: cancellationToken);

        return ToDto(response);
    }

    public async Task<ReservationDto> ConfirmAsync(string reservationId, CancellationToken cancellationToken)
    {
        var response = await _client.ConfirmReservationAsync(
            new ConfirmReservationRequest { ReservationId = reservationId ?? string.Empty },
            deadline: ComputeDeadline(),
            cancellationToken: cancellationToken);

        return ToDto(response);
    }

    public async Task<ReservationDto> ReleaseAsync(
        string reservationId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var response = await _client.ReleaseReservationAsync(
            new ReleaseReservationRequest
            {
                ReservationId = reservationId ?? string.Empty,
                Reason = reason ?? string.Empty
            },
            deadline: ComputeDeadline(),
            cancellationToken: cancellationToken);

        return ToDto(response);
    }

    private DateTime ComputeDeadline() =>
        _timeProvider.GetUtcNow().UtcDateTime.AddMilliseconds(_options.RequestDeadlineMs);

    private static StockDto ToDto(StockSnapshot? snapshot) =>
        snapshot is null
            ? new StockDto(string.Empty, 0, 0, DateTimeOffset.MinValue)
            : new StockDto(
                snapshot.Sku,
                snapshot.AvailableQuantity,
                snapshot.ReservedQuantity,
                snapshot.UpdatedAt?.ToDateTimeOffset() ?? DateTimeOffset.MinValue);

    private static ReservationDto ToDto(ReservationResponse response) =>
        new(
            response.ReservationId,
            response.Sku,
            response.Quantity,
            response.OrderId,
            ToStatusString(response.Status),
            response.ExpiresAt?.ToDateTimeOffset() ?? DateTimeOffset.MinValue,
            ToDto(response.Stock));

    private static string ToStatusString(ReservationStatus status) =>
        status switch
        {
            ReservationStatus.Pending => "pending",
            ReservationStatus.Confirmed => "confirmed",
            ReservationStatus.Released => "released",
            ReservationStatus.Expired => "expired",
            _ => "unspecified"
        };
}
