using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Inventory.Contracts.V1;
using Inventory.Core.Domain;
using Inventory.Core.Services;

namespace Inventory.Grpc.Services;

public sealed class InventoryGrpcService : InventoryService.InventoryServiceBase
{
    private readonly ReservationEngine _engine;
    private readonly ILogger<InventoryGrpcService> _logger;

    public InventoryGrpcService(ReservationEngine engine, ILogger<InventoryGrpcService> logger)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(logger);

        _engine = engine;
        _logger = logger;
    }

    public override Task<StockSnapshot> GetStock(GetStockRequest request, ServerCallContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        var result = _engine.GetStock(request.Sku);
        if (!result.IsSuccess)
        {
            throw MapToRpcException(result.Error);
        }

        return Task.FromResult(ToProto(result.Value));
    }

    public override Task<ReservationResponse> ReserveStock(ReserveStockRequest request, ServerCallContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        var result = _engine.Reserve(
            request.Sku,
            request.Quantity,
            request.OrderId,
            request.IdempotencyKey,
            request.TtlSeconds);

        if (!result.IsSuccess)
        {
            throw MapToRpcException(result.Error);
        }

        _logger.LogInformation(
            "Reserved {Quantity} units of {Sku} for order {OrderId} (reservation {ReservationId})",
            result.Value.Reservation.Quantity,
            result.Value.Reservation.Sku,
            result.Value.Reservation.OrderId,
            result.Value.Reservation.ReservationId);

        return Task.FromResult(ToProto(result.Value));
    }

    public override Task<ReservationResponse> ConfirmReservation(
        ConfirmReservationRequest request,
        ServerCallContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        var result = _engine.Confirm(request.ReservationId);
        if (!result.IsSuccess)
        {
            throw MapToRpcException(result.Error);
        }

        _logger.LogInformation(
            "Confirmed reservation {ReservationId} for SKU {Sku}",
            result.Value.Reservation.ReservationId,
            result.Value.Reservation.Sku);

        return Task.FromResult(ToProto(result.Value));
    }

    public override Task<ReservationResponse> ReleaseReservation(
        ReleaseReservationRequest request,
        ServerCallContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        var result = _engine.Release(request.ReservationId);
        if (!result.IsSuccess)
        {
            throw MapToRpcException(result.Error);
        }

        _logger.LogInformation(
            "Released reservation {ReservationId} for SKU {Sku} (reason: {Reason})",
            result.Value.Reservation.ReservationId,
            result.Value.Reservation.Sku,
            string.IsNullOrWhiteSpace(request.Reason) ? "none" : request.Reason);

        return Task.FromResult(ToProto(result.Value));
    }

    public override Task WatchStock(
        WatchStockRequest request,
        IServerStreamWriter<StockEvent> responseStream,
        ServerCallContext context) =>
        throw new RpcException(new Status(StatusCode.Unimplemented, "Stock watch streaming is not enabled yet."));

    private static StockSnapshot ToProto(StockItem stock) =>
        new()
        {
            Sku = stock.Sku,
            AvailableQuantity = stock.AvailableQuantity,
            ReservedQuantity = stock.ReservedQuantity,
            UpdatedAt = Timestamp.FromDateTimeOffset(stock.UpdatedAt)
        };

    private static ReservationResponse ToProto(ReservationOutcome outcome) =>
        new()
        {
            ReservationId = outcome.Reservation.ReservationId,
            Sku = outcome.Reservation.Sku,
            Quantity = outcome.Reservation.Quantity,
            OrderId = outcome.Reservation.OrderId,
            Status = ToProto(outcome.Reservation.State),
            ExpiresAt = Timestamp.FromDateTimeOffset(outcome.Reservation.ExpiresAt),
            Stock = ToProto(outcome.Stock)
        };

    private static ReservationStatus ToProto(ReservationState state) =>
        state switch
        {
            ReservationState.Pending => ReservationStatus.Pending,
            ReservationState.Confirmed => ReservationStatus.Confirmed,
            ReservationState.Released => ReservationStatus.Released,
            ReservationState.Expired => ReservationStatus.Expired,
            _ => ReservationStatus.Unspecified
        };

    private static RpcException MapToRpcException(DomainError error)
    {
        var statusCode = error.Code switch
        {
            DomainErrorCode.ValidationFailed => StatusCode.InvalidArgument,
            DomainErrorCode.SkuNotFound => StatusCode.NotFound,
            DomainErrorCode.ReservationNotFound => StatusCode.NotFound,
            DomainErrorCode.InsufficientStock => StatusCode.FailedPrecondition,
            DomainErrorCode.InvalidStateTransition => StatusCode.FailedPrecondition,
            DomainErrorCode.IdempotencyConflict => StatusCode.AlreadyExists,
            _ => StatusCode.Internal
        };

        return new RpcException(new Status(statusCode, error.Message));
    }
}
