using Checkout.Api.Models;

namespace Checkout.Api.Clients;

public interface IInventoryGateway
{
    Task<StockDto> GetStockAsync(string sku, CancellationToken cancellationToken);

    Task<ReservationDto> ReserveAsync(CreateReservationHttpRequest request, CancellationToken cancellationToken);

    Task<ReservationDto> ConfirmAsync(string reservationId, CancellationToken cancellationToken);

    Task<ReservationDto> ReleaseAsync(string reservationId, string? reason, CancellationToken cancellationToken);
}
