using Library.Donations.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;
namespace Library.Donations.Api.HealthChecks
{
    public class DatabaseHealthCheck(DonationsDbContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) => await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("База данных недоступна.");
    }
}



