using ARTISTO.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ARTISTO.Services;

public sealed class DatabaseHealthCheck : IHealthCheck
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);

    private readonly ArtistoDbContext _dbContext;
    private readonly ILogger<DatabaseHealthCheck> _logger;

    public DatabaseHealthCheck(ArtistoDbContext dbContext, ILogger<DatabaseHealthCheck> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(ProbeTimeout);

        try
        {
            await _dbContext.Database.ExecuteSqlRawAsync("SELECT 1", timeoutCts.Token);
            return HealthCheckResult.Healthy("Database is reachable.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException exception)
        {
            _logger.LogWarning(exception, "Database health check timed out after {TimeoutSeconds}s.", ProbeTimeout.TotalSeconds);
            return HealthCheckResult.Unhealthy("Database health check timed out.", exception);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Database health check failed.");
            return HealthCheckResult.Unhealthy("Database is unreachable.", exception);
        }
    }
}
