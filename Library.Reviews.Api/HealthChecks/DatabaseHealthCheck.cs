using Library.Reviews.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;
namespace Library.Reviews.Api.HealthChecks
{
    public class DatabaseHealthCheck(ReviewsDbContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) => await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("База данных недоступна.");
    }
}


