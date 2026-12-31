using System.Globalization;
using System.Text;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Application.PortfolioManagement;

public sealed class PortfolioApplicationService(
    IPortfolioRepository repository,
    IPortfolioPriceProvider priceProvider,
    IPermissionService permissionService,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    ICacheService? cacheService = null)
{
    private readonly ICacheService _cacheService = cacheService ?? new NoopCacheService();
    public async Task<List<PortfolioSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        var (organizationId, _) = await RequirePermissionAsync(PermissionConstants.PortfolioRead, cancellationToken);
        var portfolios = await repository.ListAsync(organizationId, cancellationToken);
        var tickers = portfolios.SelectMany(p => p.Holdings).Select(h => h.Ticker).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var prices = await priceProvider.GetLatestPricesAsync(tickers, cancellationToken).ConfigureAwait(false);
        return portfolios
            .OrderByDescending(p => p.CreatedAtUtc)
            .Select(p =>
            {
                var liveValue = p.Holdings.Sum(h =>
                {
                    var key = (h.Ticker ?? string.Empty).Trim().ToUpperInvariant();
                    return prices.TryGetValue(key, out var price) && price > 0m ? h.Quantity * price : 0m;
                });
                var hasPriced = p.Holdings.Any(h => prices.TryGetValue((h.Ticker ?? string.Empty).Trim().ToUpperInvariant(), out var px) && px > 0m);
                var value = hasPriced ? liveValue : (p.Holdings.Count == 0 ? p.Value : 0m);
                return new PortfolioSummary(
                    p.Id,
                    p.Name,
                    value,
                    p.Holdings.Count,
                    p.CreatedAtUtc.ToUniversalTime(),
                    p.Description,
                    p.Currency,
                    p.Benchmark);
            })
            .ToList();
    }

    public async Task<PortfolioOut> GetAsync(Guid portfolioId, CancellationToken cancellationToken = default)
    {
        var (organizationId, _) = await RequirePermissionAsync(PermissionConstants.PortfolioRead, cancellationToken);
        var portfolio = await repository.FindAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new PortfolioNotFoundException();
        return await ToOutAsync(portfolio, cancellationToken);
    }

    public async Task<PortfolioCreateResponse> CreateAsync(
        PortfolioCreateCommand command,
        PortfolioRequestContext requestContext,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.PortfolioWrite, cancellationToken);
        var name = Required(command.Name, nameof(command.Name), Portfolio.NameMaxLength);
        var description = CleanOptional(command.Description);
        var currency = Required(command.Currency ?? "USD", nameof(command.Currency), Portfolio.CurrencyMaxLength);
        var benchmark = CleanOptional(command.Benchmark, Portfolio.BenchmarkMaxLength);
        var now = DateTimeOffset.UtcNow;

        Portfolio portfolio;
        try
        {
            portfolio = Portfolio.Create(organizationId, name, description, currency, benchmark, now, value: 0m);
        }
        catch (ArgumentException exception)
        {
            throw new PortfolioValidationException(exception.Message);
        }

        repository.Add(portfolio);
        AddAudit(
            PortfolioAuditActions.PortfolioCreated,
            nameof(Portfolio),
            portfolio.Id.ToString(),
            organizationId,
            actorUserId,
            requestContext,
            safePayloadJson: "{}");
        await repository.SaveChangesAsync(cancellationToken);
        await InvalidatePortfolioCacheAsync(organizationId, portfolio.Id, cancellationToken);

        return new PortfolioCreateResponse(portfolio.Id, portfolio.Name, portfolio.Description, portfolio.Currency, portfolio.Benchmark);
    }

    public async Task<PortfolioOut> ReplaceAsync(
        Guid portfolioId,
        PortfolioReplaceCommand command,
        PortfolioRequestContext requestContext,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.PortfolioWrite, cancellationToken);
        var portfolio = await repository.FindForUpdateAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new PortfolioNotFoundException();
        var name = Required(command.Name, nameof(command.Name), Portfolio.NameMaxLength);
        if (command.Value <= 0m) throw new PortfolioValidationException("Value must be greater than zero.");
        ValidateReplacementHoldings(command.Holdings);

        var previousHoldingIds = portfolio.Holdings.Select(h => h.Id).ToArray();
        var replacementHoldings = command.Holdings.Select(h => CreateHolding(portfolio.Id, organizationId, h)).ToList();
        var replacementIds = replacementHoldings.Select(h => h.Id).ToArray();
        var now = DateTimeOffset.UtcNow;

        try
        {
            portfolio.Replace(name, command.Value, now);
            repository.ReplaceHoldings(portfolio, replacementHoldings);
        }
        catch (ArgumentException exception)
        {
            throw new PortfolioValidationException(exception.Message);
        }

        AddAudit(PortfolioAuditActions.PortfolioUpdated, nameof(Portfolio), portfolio.Id.ToString(), organizationId, actorUserId, requestContext);
        foreach (var holdingId in previousHoldingIds)
        {
            AddAudit(PortfolioAuditActions.HoldingRemoved, nameof(Holding), holdingId.ToString(), organizationId, actorUserId, requestContext);
        }
        foreach (var holdingId in replacementIds)
        {
            AddAudit(PortfolioAuditActions.HoldingAdded, nameof(Holding), holdingId.ToString(), organizationId, actorUserId, requestContext);
        }

        await repository.SaveChangesAsync(cancellationToken);
        await InvalidatePortfolioCacheAsync(organizationId, portfolio.Id, cancellationToken);
        var saved = await repository.FindAsync(portfolio.Id, organizationId, cancellationToken) ?? portfolio;
        return await ToOutAsync(saved, cancellationToken);
    }

    public async Task<PortfolioOut> PatchAsync(
        Guid portfolioId,
        PortfolioPatchCommand command,
        PortfolioRequestContext requestContext,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.PortfolioWrite, cancellationToken);
        var portfolio = await repository.FindForUpdateAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new PortfolioNotFoundException();

        if (command.Name is not null) _ = Required(command.Name, nameof(command.Name), Portfolio.NameMaxLength);
        if (command.CurrencyProvided && command.Currency is null) throw new PortfolioValidationException("Currency cannot be null.");
        if (command.CurrencyProvided && string.IsNullOrWhiteSpace(command.Currency)) throw new PortfolioValidationException("Currency cannot be empty.");
        if (command.CurrencyProvided && command.Currency!.Trim().Length > Portfolio.CurrencyMaxLength)
            throw new PortfolioValidationException($"Currency cannot exceed {Portfolio.CurrencyMaxLength} characters.");
        if (command.BenchmarkProvided && command.Benchmark?.Trim().Length > Portfolio.BenchmarkMaxLength)
            throw new PortfolioValidationException($"Benchmark cannot exceed {Portfolio.BenchmarkMaxLength} characters.");

        var now = DateTimeOffset.UtcNow;
        try
        {
            portfolio.PatchMetadata(
                command.Name,
                command.DescriptionProvided,
                command.Description,
                command.CurrencyProvided,
                command.Currency?.Trim(),
                command.BenchmarkProvided,
                command.Benchmark,
                now);
        }
        catch (ArgumentException exception)
        {
            throw new PortfolioValidationException(exception.Message);
        }

        AddAudit(PortfolioAuditActions.PortfolioUpdated, nameof(Portfolio), portfolio.Id.ToString(), organizationId, actorUserId, requestContext);
        await repository.SaveChangesAsync(cancellationToken);
        await InvalidatePortfolioCacheAsync(organizationId, portfolio.Id, cancellationToken);
        var saved = await repository.FindAsync(portfolio.Id, organizationId, cancellationToken) ?? portfolio;
        return await ToOutAsync(saved, cancellationToken);
    }

    public async Task DeleteAsync(
        Guid portfolioId,
        PortfolioRequestContext requestContext,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.PortfolioDelete, cancellationToken);
        var portfolio = await repository.FindForUpdateAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new PortfolioNotFoundException();

        repository.Remove(portfolio);
        AddAudit(PortfolioAuditActions.PortfolioDeleted, nameof(Portfolio), portfolio.Id.ToString(), organizationId, actorUserId, requestContext);
        await repository.SaveChangesAsync(cancellationToken);
        await InvalidatePortfolioCacheAsync(organizationId, portfolio.Id, cancellationToken);
    }

    public async Task<PortfolioOut> AddHoldingAsync(
        Guid portfolioId,
        HoldingAddCommand command,
        PortfolioRequestContext requestContext,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.PortfolioWrite, cancellationToken);
        var portfolio = await repository.FindForUpdateAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new PortfolioNotFoundException();
        ValidateHolding(new PortfolioHoldingInput(command.Ticker, command.Quantity, command.AvgCost, command.AssetClass ?? "equity"));

        Holding holding;
        try
        {
            holding = Holding.Create(portfolio.Id, organizationId, command.Ticker, command.Quantity, command.AvgCost, command.AssetClass ?? "equity");
        }
        catch (ArgumentException exception)
        {
            throw new PortfolioValidationException(exception.Message);
        }

        repository.AddHolding(holding);
        portfolio.Touch(DateTimeOffset.UtcNow);
        AddAudit(PortfolioAuditActions.HoldingAdded, nameof(Holding), holding.Id.ToString(), organizationId, actorUserId, requestContext);
        await repository.SaveChangesAsync(cancellationToken);
        await InvalidatePortfolioCacheAsync(organizationId, portfolio.Id, cancellationToken);
        var saved = await repository.FindAsync(portfolio.Id, organizationId, cancellationToken) ?? portfolio;
        return await ToOutAsync(saved, cancellationToken);
    }

    public async Task<PortfolioOut> PatchHoldingAsync(
        Guid portfolioId,
        Guid holdingId,
        HoldingPatchCommand command,
        PortfolioRequestContext requestContext,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.PortfolioWrite, cancellationToken);
        var portfolio = await repository.FindForUpdateAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new PortfolioNotFoundException();
        var holding = portfolio.Holdings.FirstOrDefault(h => h.Id == holdingId && h.OrganizationId == organizationId)
            ?? throw new PortfolioNotFoundException("Portfolio or holding not found.");

        var quantity = command.Quantity ?? holding.Quantity;
        var avgCost = command.AvgCost ?? holding.AvgCost;
        var assetClass = command.AssetClass ?? holding.AssetClass;
        if (quantity <= 0m) throw new PortfolioValidationException("Quantity must be greater than zero.");
        if (avgCost <= 0m) throw new PortfolioValidationException("AvgCost must be greater than zero.");
        if (assetClass.Trim().Length > Holding.AssetClassMaxLength) throw new PortfolioValidationException("AssetClass is too long.");

        try
        {
            holding.Update(quantity, avgCost, assetClass);
        }
        catch (ArgumentException exception)
        {
            throw new PortfolioValidationException(exception.Message);
        }
        portfolio.Touch(DateTimeOffset.UtcNow);
        AddAudit(PortfolioAuditActions.HoldingUpdated, nameof(Holding), holding.Id.ToString(), organizationId, actorUserId, requestContext);
        await repository.SaveChangesAsync(cancellationToken);
        await InvalidatePortfolioCacheAsync(organizationId, portfolio.Id, cancellationToken);
        var saved = await repository.FindAsync(portfolio.Id, organizationId, cancellationToken) ?? portfolio;
        return await ToOutAsync(saved, cancellationToken);
    }

    public async Task<PortfolioOut> RemoveHoldingAsync(
        Guid portfolioId,
        Guid holdingId,
        PortfolioRequestContext requestContext,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.PortfolioWrite, cancellationToken);
        var portfolio = await repository.FindForUpdateAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new PortfolioNotFoundException();
        var holding = portfolio.Holdings.FirstOrDefault(h => h.Id == holdingId && h.OrganizationId == organizationId);
        if (holding is null)
        {
            await InvalidatePortfolioCacheAsync(organizationId, portfolioId, cancellationToken); // targeted invalidation is safe; unknown-holding legacy output remains unchanged
            return await ToOutAsync(portfolio, cancellationToken); // FastAPI remove-holding tolerates unknown holding id when portfolio exists.
        }

        repository.RemoveHolding(holding);
        portfolio.Touch(DateTimeOffset.UtcNow);
        AddAudit(PortfolioAuditActions.HoldingRemoved, nameof(Holding), holding.Id.ToString(), organizationId, actorUserId, requestContext);
        await repository.SaveChangesAsync(cancellationToken);
        await InvalidatePortfolioCacheAsync(organizationId, portfolio.Id, cancellationToken);
        var saved = await repository.FindAsync(portfolio.Id, organizationId, cancellationToken) ?? portfolio;
        return await ToOutAsync(saved, cancellationToken);
    }

    public async Task RefreshAsync(
        Guid portfolioId,
        PortfolioRequestContext requestContext,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.PortfolioRead, cancellationToken);
        var portfolio = await repository.FindAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new PortfolioNotFoundException();
        AddAudit(PortfolioAuditActions.PortfolioRefreshed, nameof(Portfolio), portfolio.Id.ToString(), organizationId, actorUserId, requestContext, "{\"outcome\":\"not_implemented\"}");
        await repository.SaveChangesAsync(cancellationToken);
        throw new PortfolioNotImplementedException("Market-data refresh is not implemented in Phase 4A; no synthetic prices are used.");
    }

    public async Task<PortfolioCsvExport> ExportCsvAsync(
        Guid portfolioId,
        PortfolioRequestContext requestContext,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.PortfolioRead, cancellationToken);
        var portfolio = await repository.FindAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new PortfolioNotFoundException();
        var output = await ToOutAsync(portfolio, cancellationToken);
        var csv = BuildCsv(output);
        AddAudit(PortfolioAuditActions.PortfolioExported, nameof(Portfolio), portfolio.Id.ToString(), organizationId, actorUserId, requestContext, "{\"format\":\"csv\"}");
        await repository.SaveChangesAsync(cancellationToken);

        return new PortfolioCsvExport(
            $"portfolio-{portfolio.Id}.csv",
            "text/csv",
            $"attachment; filename=\"portfolio-{portfolio.Id}.csv\"",
            csv);
    }

    private async Task<PortfolioOut> ToOutAsync(Portfolio portfolio, CancellationToken cancellationToken)
    {
        var holdings = portfolio.Holdings.Where(h => h.OrganizationId == portfolio.OrganizationId).ToList();
        var tickers = holdings.Select(h => h.Ticker).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        IReadOnlyDictionary<string, decimal> prices;
        try
        {
            prices = await priceProvider.GetLatestPricesAsync(tickers, cancellationToken);
        }
        catch
        {
            prices = new Dictionary<string, decimal>();
        }

        var holdingsOut = new List<HoldingOut>(holdings.Count);
        foreach (var holding in holdings)
        {
            var hasPrice = TryGetPrice(prices, holding.Ticker, out var priceValue);
            var cost = holding.AvgCost * holding.Quantity;
            var marketValue = hasPrice ? priceValue * holding.Quantity : 0m;
            var gainLoss = hasPrice ? marketValue - cost : 0m;
            var gainLossPct = hasPrice && cost > 0m ? gainLoss / cost * 100m : 0m;
            holdingsOut.Add(new HoldingOut(
                holding.Id,
                holding.Ticker,
                holding.Quantity,
                holding.AvgCost,
                holding.AssetClass,
                hasPrice ? priceValue : null,
                marketValue,
                Weight: 0m,
                GainLoss: gainLoss,
                GainLossPct: gainLossPct,
                Name: holding.Ticker));
        }

        var totalMarketValue = holdingsOut.Sum(h => h.MarketValue);
        var costBasis = holdings.Sum(h => h.AvgCost * h.Quantity);
        if (totalMarketValue > 0m)
        {
            for (var i = 0; i < holdingsOut.Count; i++)
            {
                holdingsOut[i] = holdingsOut[i] with { Weight = holdingsOut[i].MarketValue / totalMarketValue };
            }
        }

        var pnl = totalMarketValue > 0m ? totalMarketValue - costBasis : 0m;
        var returnPct = costBasis > 0m ? pnl / costBasis * 100m : 0m;
        return new PortfolioOut(
            portfolio.Id,
            portfolio.Name,
            portfolio.Description,
            portfolio.Currency,
            portfolio.Benchmark,
            holdingsOut,
            portfolio.Value,
            totalMarketValue,
            pnl,
            returnPct,
            portfolio.CreatedAtUtc.ToUniversalTime(),
            portfolio.UpdatedAtUtc.ToUniversalTime());
    }

    private static bool TryGetPrice(IReadOnlyDictionary<string, decimal> prices, string ticker, out decimal value)
    {
        if (prices.TryGetValue(ticker, out value)) return true;
        var match = prices.FirstOrDefault(kvp => string.Equals(kvp.Key, ticker, StringComparison.OrdinalIgnoreCase));
        if (match.Key is null)
        {
            value = 0m;
            return false;
        }
        value = match.Value;
        return true;
    }

    private static Holding CreateHolding(Guid portfolioId, Guid organizationId, PortfolioHoldingInput input)
    {
        try
        {
            return Holding.Create(portfolioId, organizationId, input.Ticker, input.Quantity, input.AvgCost, input.AssetClass);
        }
        catch (ArgumentException exception)
        {
            throw new PortfolioValidationException(exception.Message);
        }
    }

    private static void ValidateReplacementHoldings(List<PortfolioHoldingInput>? holdings)
    {
        if (holdings is null || holdings.Count < 1 || holdings.Count > 50)
            throw new PortfolioValidationException("Holdings must contain between 1 and 50 items.");
        foreach (var holding in holdings) ValidateHolding(holding);
    }

    private static void ValidateHolding(PortfolioHoldingInput holding)
    {
        if (holding is null) throw new PortfolioValidationException("Holding is required.");
        if (string.IsNullOrWhiteSpace(holding.Ticker)) throw new PortfolioValidationException("Ticker is required.");
        if (holding.Ticker.Trim().Length > Holding.TickerMaxLength) throw new PortfolioValidationException($"Ticker cannot exceed {Holding.TickerMaxLength} characters.");
        if (holding.Quantity <= 0m) throw new PortfolioValidationException("Quantity must be greater than zero.");
        if (holding.AvgCost <= 0m) throw new PortfolioValidationException("AvgCost must be greater than zero.");
        if ((holding.AssetClass ?? "equity").Trim().Length > Holding.AssetClassMaxLength) throw new PortfolioValidationException($"AssetClass cannot exceed {Holding.AssetClassMaxLength} characters.");
    }

    private async Task<(Guid OrganizationId, Guid ActorUserId)> RequirePermissionAsync(string permission, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new PortfolioForbiddenException("Authentication is required.", "unauthenticated");
        if (currentUser.UserId is not { } actorUserId || actorUserId == Guid.Empty)
            throw new PortfolioForbiddenException("Verified user identity is required.", "missing_user");
        if (tenantContext.OrganizationId is not { } organizationId || organizationId == Guid.Empty)
            throw new PortfolioForbiddenException("Verified organization identity is required.", "missing_tenant");
        if (!await permissionService.HasPermissionAsync(actorUserId, organizationId, permission, cancellationToken))
            throw new PortfolioForbiddenException("You do not have permission for this operation.", "permission_denied");
        return (organizationId, actorUserId);
    }

    private async Task InvalidatePortfolioCacheAsync(Guid organizationId, Guid portfolioId, CancellationToken cancellationToken)
    {
        try
        {
            await _cacheService.InvalidatePortfolioAsync(organizationId, portfolioId, cancellationToken);
        }
        catch
        {
            // Cache invalidation is best-effort; committed portfolio/holding source-of-truth changes remain successful.
            // Implementations emit cache error metrics; no secret/key/payload is logged here.
        }
    }

    private void AddAudit(
        string action,
        string entityType,
        string? entityId,
        Guid organizationId,
        Guid actorUserId,
        PortfolioRequestContext requestContext,
        string safePayloadJson = "{}")
    {
        repository.AddAudit(new AuditEvent(
            action,
            entityType,
            entityId,
            organizationId,
            actorUserId,
            CorrelationId: Truncate(requestContext.CorrelationId, 128),
            TraceId: Truncate(requestContext.TraceId, 128),
            IpAddress: Truncate(requestContext.IpAddress, 64),
            UserAgent: Truncate(requestContext.UserAgent, 512),
            PayloadJson: safePayloadJson,
            OccurredAtUtc: DateTimeOffset.UtcNow));
    }

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];

    private static string Required(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new PortfolioValidationException("Value is required.", $"{name}_required");
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength) throw new PortfolioValidationException($"Value cannot exceed {maxLength} characters.", $"{name}_too_long");
        return trimmed;
    }

    private static string? CleanOptional(string? value, int? maxLength = null)
    {
        if (value is null) return null;
        if (maxLength is { } max && value.Length > max) throw new PortfolioValidationException($"Value cannot exceed {max} characters.");
        return value;
    }

    private static string BuildCsv(PortfolioOut portfolio)
    {
        var headers = new[]
        {
            "portfolioId", "portfolioName", "description", "currency", "benchmark", "value", "marketValue", "pnl", "returnPct",
            "createdAt", "updatedAt", "holdingId", "ticker", "quantity", "avgCost", "assetClass", "currentPrice",
            "holdingMarketValue", "weight", "gainLoss", "gainLossPct",
        };
        var csv = new StringBuilder();
        AppendCsvRow(csv, headers);
        if (portfolio.Holdings.Count == 0)
        {
            AppendCsvRow(csv, PortfolioCells(portfolio).Concat(Enumerable.Repeat(string.Empty, headers.Length - 11)));
        }
        foreach (var holding in portfolio.Holdings)
        {
            var cells = PortfolioCells(portfolio).Concat(
            [
                holding.Id.ToString(), holding.Ticker, Number(holding.Quantity), Number(holding.AvgCost), holding.AssetClass,
                holding.CurrentPrice is null ? string.Empty : Number(holding.CurrentPrice.Value), Number(holding.MarketValue),
                Number(holding.Weight), Number(holding.GainLoss), Number(holding.GainLossPct),
            ]);
            AppendCsvRow(csv, cells);
        }
        return csv.ToString();
    }

    private static IEnumerable<string> PortfolioCells(PortfolioOut portfolio) =>
    [
        portfolio.Id.ToString(), portfolio.Name, portfolio.Description ?? string.Empty, portfolio.Currency, portfolio.Benchmark ?? string.Empty,
        Number(portfolio.Value), Number(portfolio.MarketValue), Number(portfolio.Pnl), Number(portfolio.ReturnPct),
        portfolio.CreatedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), portfolio.UpdatedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
    ];

    private static string Number(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static void AppendCsvRow(StringBuilder builder, IEnumerable<string> cells)
    {
        var first = true;
        foreach (var cell in cells)
        {
            if (!first) builder.Append(',');
            first = false;
            builder.Append(EscapeCsv(cell));
        }
        builder.Append("\r\n");
    }

    private static string EscapeCsv(string? value)
    {
        value ??= string.Empty;
        return value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }
}
