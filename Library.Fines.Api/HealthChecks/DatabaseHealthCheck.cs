using Library.Fines.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Library.Fines.Api.HealthChecks
{
    public class DatabaseHealthCheck : IHealthCheck
    {
        private readonly FinesDbContext _dbContext;

        public DatabaseHealthCheck(FinesDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            var canConnect = await _dbContext.Database
                .CanConnectAsync(cancellationToken);

            return canConnect
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("База данных недоступна.");
        }
    }
}
