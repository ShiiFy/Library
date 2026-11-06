using Library.Catalog.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;
namespace Library.Catalog.Api.HealthChecks
{
    public class DatabaseHealthCheck(CatalogDbContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) => await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("База данных недоступна.");
    }
}


