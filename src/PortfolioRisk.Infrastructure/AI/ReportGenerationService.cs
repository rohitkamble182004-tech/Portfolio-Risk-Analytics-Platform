using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.AI;

namespace PortfolioRisk.Infrastructure.AI;

public sealed record ReportRequest(Guid PortfolioId, string DataScope = "real", string Format = "md");
public sealed record ReportResult(string ContentType, string FileName, byte[] Bytes, string AgentName, IReadOnlyList<AgentToolResult> ToolResults);

public interface IReportGenerationService
{
    Task<ReportResult> GenerateAsync(string userId, string organizationId, ReportRequest request, CancellationToken cancellationToken = default);
}

public sealed class ReportGenerationService : IReportGenerationService
{
    private readonly IPortfolioSummaryTool _summary;
    private readonly IRiskMetricsTool _risk;
    private readonly AiOptions _options;

    public ReportGenerationService(IPortfolioSummaryTool summary, IRiskMetricsTool risk, IOptions<AiOptions> options)
    {
        _summary = summary;
        _risk = risk;
        _options = options.Value;
    }

    public async Task<ReportResult> GenerateAsync(string userId, string organizationId, ReportRequest request, CancellationToken cancellationToken = default)
    {
        if (request.PortfolioId == Guid.Empty) throw new ArgumentException("PortfolioId is required.");
        var scope = (request.DataScope ?? "real").Trim().ToLowerInvariant();
        var isSynthetic = scope is "synthetic" or "dev" or "demo";
        if ((_options.Gemini.FreeTier || _options.Groq.FreeTier) && !isSynthetic)
            throw new InvalidOperationException("AI free-tier guard: real user portfolio data is blocked when Ai:*:FreeTier=true. Use dataScope='synthetic' or 'dev' (non-production/demo data) or disable FreeTier for an approved paid/no-training deployment.");

        var (summaryJson, _) = await _summary.ExecuteAsync(userId, organizationId, request.PortfolioId, cancellationToken);
        var (riskJson, _) = await _risk.ExecuteAsync(userId, organizationId, request.PortfolioId, cancellationToken);
        var tools = new List<AgentToolResult> { new(_summary.Name, summaryJson), new(_risk.Name, riskJson) };

        var summaryDoc = JsonDocument.Parse(summaryJson).RootElement;
        var riskDoc = JsonDocument.Parse(riskJson).RootElement;
        var md = RenderMarkdown(summaryDoc, riskDoc);
        var format = (request.Format ?? "md").Trim().ToLowerInvariant();
        if (format == "pdf")
        {
            var pdf = SimplePdf(md);
            return new ReportResult("application/pdf", $"portfolio-risk-report-{request.PortfolioId:N}.pdf", pdf, "report_generator", tools);
        }

        return new ReportResult("text/markdown; charset=utf-8", $"portfolio-risk-report-{request.PortfolioId:N}.md", Encoding.UTF8.GetBytes(md), "report_generator", tools);
    }

    internal static string RenderMarkdown(JsonElement summary, JsonElement risk)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Portfolio Risk Report");
        sb.AppendLine();
        sb.AppendLine($"Generated (UTC): {DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}");
        sb.AppendLine();
        sb.AppendLine("## Overview");
        sb.AppendLine($"- Portfolio: {GetString(summary, "portfolioName") ?? "n/a"}");
        sb.AppendLine($"- Base currency: {GetString(summary, "baseCurrency") ?? "n/a"}");
        sb.AppendLine($"- Portfolio ID: {GetString(summary, "portfolioId") ?? "n/a"}");
        sb.AppendLine();
        sb.AppendLine("## Top Risks / Holdings");
        if (summary.TryGetProperty("holdings", out var holdings) && holdings.ValueKind == JsonValueKind.Array && holdings.GetArrayLength() > 0)
        {
            foreach (var h in holdings.EnumerateArray())
                sb.AppendLine($"- {GetString(h, "ticker") ?? "?"}: qty={GetRaw(h, "quantity")}, avgCost={GetRaw(h, "avgCost")}, weight={GetRaw(h, "weight")}, assetClass={GetString(h, "assetClass") ?? "n/a"}");
        }
        else
        {
            sb.AppendLine("- not available (no holdings found).");
        }
        sb.AppendLine();
        sb.AppendLine("## Concentration");
        if (summary.TryGetProperty("holdings", out var holdings2) && holdings2.ValueKind == JsonValueKind.Array && holdings2.GetArrayLength() > 0)
        {
            var top = holdings2.EnumerateArray()
                .Select(h => new { Ticker = GetString(h, "ticker") ?? "?", Weight = h.TryGetProperty("weight", out var w) && w.TryGetDecimal(out var dv) ? dv : (decimal?)null })
                .OrderByDescending(x => x.Weight ?? -1)
                .First();
            sb.AppendLine($"- Top concentration: {top.Ticker} weight={top.Weight?.ToString("0.############") ?? "not available"}");
        }
        else
        {
            sb.AppendLine("- not available (no holdings).");
        }
        sb.AppendLine();
        sb.AppendLine("## VaR / CVaR (with method tags)");
        var riskStatus = GetString(risk, "status");
        if (riskStatus == "ok" && risk.TryGetProperty("latestRisk", out var lr) && lr.ValueKind == JsonValueKind.Object)
        {
            sb.AppendLine($"- Method: {GetString(lr, "method") ?? "n/a"}");
            sb.AppendLine($"- Engine: {GetString(lr, "engineVersion") ?? "n/a"}");
            sb.AppendLine($"- Lookback days: {GetRaw(lr, "lookbackDays")}");
            sb.AppendLine($"- Confidence: {GetRaw(lr, "confidenceLevel")}");
            sb.AppendLine($"- Horizon (days): {GetRaw(lr, "timeHorizon")}");
            sb.AppendLine($"- Market data source: {GetString(lr, "marketDataSource") ?? "n/a"}");
            sb.AppendLine($"- Market data as-of: {GetString(lr, "marketDataAsOfReference") ?? "n/a"}");
            sb.AppendLine($"- Data is synthetic: {GetRaw(lr, "marketDataIsSynthetic")}");
            if (lr.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object)
            {
                sb.AppendLine($"- VaR: {GetRaw(result, "var") ?? GetRaw(result, "var95") ?? "not available"}");
                sb.AppendLine($"- CVaR: {GetRaw(result, "cvar") ?? GetRaw(result, "cvar95") ?? "not available"}");
            }
            else
            {
                sb.AppendLine("- VaR: not available");
                sb.AppendLine("- CVaR: not available");
            }
        }
        else
        {
            sb.AppendLine($"- not available — {GetString(risk, "unavailableReason") ?? "No completed risk calculation found for this portfolio."}");
        }
        sb.AppendLine();
        sb.AppendLine("## Data Source Disclosure");
        sb.AppendLine("- Risk figures come from the stored Python risk-engine calculation output (no AI/.NET risk math).");
        sb.AppendLine("- Market data source is recorded per calculation; delayed/EOD data must not be treated as live.");
        sb.AppendLine("- Current history source may be yfinance beta fallback until Finnhub is verified/licensed.");
        sb.AppendLine("- News/fundamentals are unavailable unless configured/connected; no fabricated headlines/prices.");
        return sb.ToString();
    }

    private static string? GetString(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static string? GetRaw(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null && v.ValueKind != JsonValueKind.Undefined ? v.ToString() : null;

    internal static byte[] SimplePdf(string text)
    {
        // Minimal text PDF (single page, Helvetica). Server-rendered from grounded tool data only.
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var content = new StringBuilder();
        content.AppendLine("BT /F1 9 Tf 40 800 Td 12 TL");
        foreach (var line in lines.Take(60))
        {
            var safe = line.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
            if (safe.Length > 110) safe = safe[..110];
            content.Append($"({safe}) Tj T* ");
        }
        content.AppendLine("ET");
        var contentBytes = Encoding.ASCII.GetBytes(content.ToString());

        var objects = new List<string>();
        objects.Add("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n");
        objects.Add("2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n");
        objects.Add("3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 612 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >> endobj\n");
        objects.Add("4 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> endobj\n");
        objects.Add($"5 0 obj << /Length {contentBytes.Length} >> stream\n{content}\nendstream endobj\n");

        var sb = new StringBuilder();
        sb.Append("%PDF-1.4\n");
        var offsets = new List<int>();
        foreach (var obj in objects)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append(obj);
        }
        var xrefStart = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append($"xref\n0 {objects.Count + 1}\n");
        sb.Append("0000000000 65535 f \n");
        foreach (var off in offsets) sb.Append($"{off:D10} 00000 n \n");
        sb.Append($"trailer << /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefStart}\n%%EOF");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
