using Library.Inventory.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;
namespace Library.Inventory.Api.HealthChecks
{
    public class DatabaseHealthCheck(InventoryDbContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) => await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("База данных недоступна.");
    }
}


