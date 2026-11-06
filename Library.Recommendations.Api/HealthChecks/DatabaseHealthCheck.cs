using Library.Recommendations.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;
namespace Library.Recommendations.Api.HealthChecks
{
    public class DatabaseHealthCheck(RecommendationsDbContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) => await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("База данных недоступна.");
    }
}



