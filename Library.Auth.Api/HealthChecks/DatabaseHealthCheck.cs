using Library.Auth.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;
namespace Library.Auth.Api.HealthChecks
{
    public class DatabaseHealthCheck(AuthDbContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) => await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("База данных недоступна.");
    }
}




