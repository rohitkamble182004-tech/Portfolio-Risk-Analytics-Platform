using PortfolioRisk.Application.RiskOrchestration;

namespace PortfolioRisk.Application.AsyncProcessing;

public static class SimulationRequestValidator
{
    public static void Validate(SimulationRequest request, int maxSimulations)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tickers = request.Tickers ?? throw new RiskValidationException("tickers must contain between 1 and 50 items.");
        var weights = request.Weights ?? throw new RiskValidationException("weights must contain between 1 and 50 items.");
        if (tickers.Count < 1 || tickers.Count > 50) throw new RiskValidationException("tickers must contain between 1 and 50 items.");
        if (weights.Count < 1 || weights.Count > 50) throw new RiskValidationException("weights must contain between 1 and 50 items.");
        if (tickers.Count != weights.Count) throw new RiskValidationException("tickers and weights must have the same length");
        if (tickers.Any(string.IsNullOrWhiteSpace)) throw new RiskValidationException("tickers cannot contain empty values.");
        var normalized = tickers.Select(t => t.Trim().ToUpperInvariant()).ToList();
        if (normalized.Distinct(StringComparer.Ordinal).Count() != normalized.Count) throw new RiskValidationException("tickers must contain unique tickers.");
        if (request.PortfolioValue <= 0m) throw new RiskValidationException("portfolio_value must be finite and greater than zero.");
        if (request.ConfidenceLevel < 0.90m || request.ConfidenceLevel >= 1m) throw new RiskValidationException("confidence_level must satisfy 0.90 <= confidence_level < 1.0.");
        if (request.TimeHorizon < 1 || request.TimeHorizon > 1260) throw new RiskValidationException("time_horizon must satisfy 1 <= time_horizon <= 1260.");
        if (request.LookbackDays < 30 || request.LookbackDays > 1260) throw new RiskValidationException("lookback_days must satisfy 30 <= lookback_days <= 1260.");
        if (request.NumSimulations < 100) throw new RiskValidationException("num_simulations must be at least 100.", ["num_simulations must be at least 100."]);
        if (request.NumSimulations > maxSimulations) throw new RiskValidationException($"num_simulations exceeds maximum of {maxSimulations}", [$"num_simulations exceeds maximum of {maxSimulations}"]);
        if (request.RandomSeed is < 0) throw new RiskValidationException("random_seed must be non-negative.", ["random_seed must be non-negative."]);
    }
}
