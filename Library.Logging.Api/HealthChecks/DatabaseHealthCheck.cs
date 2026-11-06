using Library.Logging.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;
namespace Library.Logging.Api.HealthChecks
{
    public class DatabaseHealthCheck(LoggingDbContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) => await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("База данных недоступна.");
    }
}



