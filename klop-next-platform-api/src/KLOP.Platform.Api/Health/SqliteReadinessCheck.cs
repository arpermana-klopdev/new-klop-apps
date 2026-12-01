using KLOP.Platform.Application;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace KLOP.Platform.Api;

public sealed class SqliteReadinessCheck(
    IPlatformRepository repository,
    ILogger<SqliteReadinessCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await repository.CheckDatabase(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "SQLite readiness probe failed. IsImportantProcessEvent={IsImportantProcessEvent} Component={Component} ResultCode={ResultCode} FailureType={FailureType}",
                true, "SQLiteReadiness", "DEPENDENCY_UNAVAILABLE", exception.GetType().Name);
            return HealthCheckResult.Unhealthy();
        }
    }
}
