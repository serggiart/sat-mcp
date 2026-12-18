using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using SATPort.Mcp.Application.Abstractions;

namespace SATPort.Mcp.Infrastructure.Sat;

/// <summary>
/// Registro de <see cref="ISatConsultaClient"/> con políticas de resiliencia estándar de Polly
/// (reintentos exponenciales con jitter, Circuit Breaker y timeouts) mediante
/// <c>Microsoft.Extensions.Http.Resilience</c>.
/// </summary>
public static class SatServiceCollectionExtensions
{
    public static IServiceCollection AddSatConsultaSoapClient(
        this IServiceCollection services,
        SatConsultaOptions? options = null,
        Func<HttpMessageHandler>? primaryHandlerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var resolvedOptions = options ?? new SatConsultaOptions();
        services.AddSingleton(resolvedOptions);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ISatEstatusCoordinator, SatEstatusCoordinator>();

        var httpBuilder = services.AddHttpClient<ISatConsultaClient, SatConsultaSoapClient>(client =>
        {
            client.Timeout = Timeout.InfiniteTimeSpan; // Gestionado por Polly TotalRequestTimeout
        });

        if (primaryHandlerFactory is not null)
        {
            httpBuilder.ConfigurePrimaryHttpMessageHandler(primaryHandlerFactory);
        }

        httpBuilder.AddStandardResilienceHandler(resilience =>
        {
            resilience.Retry.MaxRetryAttempts = Math.Max(1, resolvedOptions.MaxRetryAttempts);
            resilience.Retry.BackoffType = DelayBackoffType.Exponential;
            resilience.Retry.UseJitter = true;
            resilience.Retry.Delay = TimeSpan.FromMilliseconds(Math.Max(50, resolvedOptions.BaseRetryDelayMs));

            resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(Math.Max(2, resolvedOptions.AttemptTimeoutSeconds));
            resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(
                Math.Max(resolvedOptions.AttemptTimeoutSeconds + 2, resolvedOptions.TotalRequestTimeoutSeconds));

            resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(
                Math.Max(resolvedOptions.AttemptTimeoutSeconds * 2, 20));
            resilience.CircuitBreaker.FailureRatio = 0.5;
            resilience.CircuitBreaker.MinimumThroughput = 5;
            resilience.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(
                Math.Max(5, resolvedOptions.CircuitBreakerBreakSeconds));
        });

        return services;
    }
}
