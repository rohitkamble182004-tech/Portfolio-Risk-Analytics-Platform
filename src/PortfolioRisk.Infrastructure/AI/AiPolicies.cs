using Microsoft.Extensions.Logging;
using PortfolioRisk.Application.Abstractions.AI;

namespace PortfolioRisk.Infrastructure.AI;

public interface IModelCapabilityRegistry
{
    Task<string> ResolveModelAsync(string provider, string configuredModel, CancellationToken cancellationToken = default);
}

public interface IFallbackPolicy
{
    bool CanFallback(AiTaskKind taskKind);
}

public sealed class DefaultFallbackPolicy : IFallbackPolicy
{
    // Complex tasks must never silently route to Groq.
    public bool CanFallback(AiTaskKind taskKind) => taskKind != AiTaskKind.Complex;
}

internal sealed class CircuitBreaker
{
    private readonly int _failureThreshold;
    private readonly TimeSpan _openFor;
    private int _failures;
    private DateTimeOffset _openUntil;

    public CircuitBreaker(int failureThreshold = 3, int openSeconds = 30)
    {
        _failureThreshold = failureThreshold;
        _openFor = TimeSpan.FromSeconds(openSeconds);
    }

    public bool IsOpen => DateTimeOffset.UtcNow < _openUntil;

    public void RecordSuccess() => _failures = 0;

    public void RecordFailure()
    {
        var failures = Interlocked.Increment(ref _failures);
        if (failures >= _failureThreshold)
        {
            _openUntil = DateTimeOffset.UtcNow.Add(_openFor);
            Interlocked.Exchange(ref _failures, 0);
        }
    }
}

public sealed class AiProviderRouter : IAIProviderRouter
{
    private readonly IAIProvider _gemini;
    private readonly IAIProvider _groq;
    private readonly IFallbackPolicy _fallbackPolicy;
    private readonly ILogger<AiProviderRouter> _logger;
    private readonly CircuitBreaker _geminiBreaker = new();
    private readonly CircuitBreaker _groqBreaker = new();

    public AiProviderRouter(IEnumerable<IAIProvider> providers, IFallbackPolicy fallbackPolicy, ILogger<AiProviderRouter> logger)
    {
        _gemini = providers.First(p => p.ProviderName == "gemini");
        _groq = providers.First(p => p.ProviderName == "groq");
        _fallbackPolicy = fallbackPolicy;
        _logger = logger;
    }

    public async Task<AiCompletionResult> CompleteAsync(AiCompletionRequest request, CancellationToken cancellationToken = default)
    {
        var primary = request.TaskKind == AiTaskKind.Complex ? _gemini : _groq;
        var secondary = request.TaskKind == AiTaskKind.Complex ? _groq : _gemini;
        var primaryBreaker = request.TaskKind == AiTaskKind.Complex ? _geminiBreaker : _groqBreaker;
        var secondaryBreaker = request.TaskKind == AiTaskKind.Complex ? _groqBreaker : _geminiBreaker;

        try
        {
            var result = await ExecuteWithResilienceAsync(primary, primaryBreaker, request, cancellationToken);
            return result;
        }
        catch (Exception ex) when (_fallbackPolicy.CanFallback(request.TaskKind))
        {
            _logger.LogWarning(ex, "AI primary provider {Provider} failed for {TaskKind}; falling back to {Fallback}", primary.ProviderName, request.TaskKind, secondary.ProviderName);
            var result = await ExecuteWithResilienceAsync(secondary, secondaryBreaker, request, cancellationToken);
            return result with { FallbackUsed = true, FallbackReason = ex.GetType().Name + ":" + ex.Message };
        }
        catch (Exception ex) when (!_fallbackPolicy.CanFallback(request.TaskKind))
        {
            _logger.LogWarning(ex, "AI provider {Provider} failed for complex task; no silent fallback allowed", primary.ProviderName);
            throw new InvalidOperationException($"Complex AI task failed on {primary.ProviderName} and cannot be silently routed to {secondary.ProviderName}.", ex);
        }
    }

    private async Task<AiCompletionResult> ExecuteWithResilienceAsync(IAIProvider provider, CircuitBreaker breaker, AiCompletionRequest request, CancellationToken cancellationToken)
    {
        if (breaker.IsOpen)
            throw new InvalidOperationException($"AI provider {provider.ProviderName} circuit is open.");

        const int maxAttempts = 2; // bounded retries
        Exception? last = null;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                var result = await provider.CompleteAsync(request, timeoutCts.Token);
                breaker.RecordSuccess();
                return result;
            }
            catch (Exception ex) when (attempt < maxAttempts && !cancellationToken.IsCancellationRequested)
            {
                last = ex;
                _logger.LogWarning(ex, "AI provider {Provider} attempt {Attempt} failed; retrying", provider.ProviderName, attempt);
            }
            catch (Exception ex)
            {
                last = ex;
                break;
            }
        }

        breaker.RecordFailure();
        throw last ?? new InvalidOperationException($"AI provider {provider.ProviderName} failed.");
    }
}
