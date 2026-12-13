using autotrek.Data;
using Microsoft.EntityFrameworkCore;

namespace autotrek.Services;

public class HourlyTelemetryService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    public HourlyTelemetryService(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var vehicles = await db.Vehicles.ToListAsync(stoppingToken);
            foreach (var v in vehicles)
            {
                v.MileageKm += 25;
                v.FuelLevelPercent = (short)Math.Max(0, v.FuelLevelPercent - 3);
                v.LastTelemetryAt = DateTime.UtcNow;
                v.UpdatedAt = DateTime.UtcNow;
            }

            await db.SaveChangesAsync(stoppingToken);
        }
    }
}