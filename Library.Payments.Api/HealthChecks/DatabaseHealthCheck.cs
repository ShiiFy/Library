using Library.Payments.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Library.Payments.Api.HealthChecks;

// Проверка доступности собственной БД для readiness.
public class DatabaseHealthCheck(PaymentsDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("База платежей недоступна.");
}
