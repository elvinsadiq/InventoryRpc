using Checkout.Api.Clients;
using Checkout.Api.Models;

namespace Checkout.Api.Endpoints;

public static class CheckoutEndpoints
{
    public static IEndpointRouteBuilder MapCheckoutEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api");

        api.MapGet("/stock/{sku}", async (
            string sku,
            IInventoryGateway gateway,
            CancellationToken cancellationToken) =>
        {
            var stock = await gateway.GetStockAsync(sku, cancellationToken);
            return Results.Ok(stock);
        });

        api.MapPost("/reservations", async (
            CreateReservationHttpRequest request,
            IInventoryGateway gateway,
            CancellationToken cancellationToken) =>
        {
            var created = await gateway.ReserveAsync(request, cancellationToken);
            return Results.Created($"/api/reservations/{created.ReservationId}", created);
        });

        api.MapPost("/reservations/{reservationId}/confirm", async (
            string reservationId,
            IInventoryGateway gateway,
            CancellationToken cancellationToken) =>
        {
            var confirmed = await gateway.ConfirmAsync(reservationId, cancellationToken);
            return Results.Ok(confirmed);
        });

        api.MapDelete("/reservations/{reservationId}", async (
            string reservationId,
            string? reason,
            IInventoryGateway gateway,
            CancellationToken cancellationToken) =>
        {
            var released = await gateway.ReleaseAsync(reservationId, reason, cancellationToken);
            return Results.Ok(released);
        });

        return endpoints;
    }
}
