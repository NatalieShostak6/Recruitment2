using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace TalentProfiles.Application.Common.Behaviors;

/// <summary>
/// Behavior №4 (найближчий до обробника) — вимірює час саме обробника, тобто роботи з MongoDB,
/// без валідації й логування. Якщо обробник працює аномально довго, пише попередження.
/// </summary>
public sealed class PerformanceBehavior<TRequest, TResponse>(ILogger<PerformanceBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public const long SlowRequestThresholdMs = 500;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var response = await next(cancellationToken);
        stopwatch.Stop();

        if (stopwatch.ElapsedMilliseconds > SlowRequestThresholdMs)
        {
            logger.LogWarning("Slow request {RequestName}: handler took {ElapsedMs} ms (threshold {ThresholdMs} ms)",
                typeof(TRequest).Name, stopwatch.ElapsedMilliseconds, SlowRequestThresholdMs);
        }

        return response;
    }
}
