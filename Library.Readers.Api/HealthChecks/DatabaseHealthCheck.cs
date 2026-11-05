using Library.Readers.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Library.Readers.Api.HealthChecks
{
    public class DatabaseHealthCheck : IHealthCheck
    {
        private readonly ReadersDbContext _dbContext;

        public DatabaseHealthCheck(ReadersDbContext dbContext)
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
