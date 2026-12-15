using Inventory.Core.Abstractions;
using Inventory.Grpc.Configuration;
using Microsoft.Extensions.Options;

namespace Inventory.Grpc.Infrastructure;

public sealed class ReservationReaperService(
    IReservationExpirer expirer,
    TimeProvider timeProvider,
    IOptions<InventoryOptions> options,
    ILogger<ReservationReaperService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(options.Value.ReaperIntervalSeconds);
        using var timer = new PeriodicTimer(interval, timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                ReapOnce();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void ReapOnce()
    {
        try
        {
            var expired = expirer.ExpireDue(timeProvider.GetUtcNow());
            if (expired > 0)
            {
                logger.LogInformation("Expired {Count} unconfirmed reservations", expired);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Reservation reaper pass failed");
        }
    }
}
