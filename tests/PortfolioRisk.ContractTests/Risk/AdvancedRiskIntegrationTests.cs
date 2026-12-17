using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using FluentAssertions;
using Grpc.Net.Client;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.Risk;
using PortfolioRisk.RiskGrpc;
using PortfolioRisk.RiskGrpc.V1;
using Xunit;

namespace PortfolioRisk.ContractTests.Risk;

public sealed class AdvancedRiskIntegrationTests
{
    [Fact(Timeout = 120000)]
    public async Task DotNet_to_gRPC_to_Python_returns_full_metric_set_for_seeded_portfolio()
    {
        var port = GetFreePort();
        var repoRoot = FindRepoRoot();
        var pythonEngineDir = Path.Combine(repoRoot, "python-risk-engine");

        var psi = new ProcessStartInfo
        {
            FileName = "python",
            Arguments = "-m app.grpc_server",
            WorkingDirectory = pythonEngineDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        psi.Environment["RISK_ENGINE_GRPC_PORT"] = port.ToString();
        psi.Environment["PYTHONPATH"] = pythonEngineDir;

        using var process = Process.Start(psi)!;
        try
        {
            await WaitForPortAsync(port, TimeSpan.FromSeconds(30));

            using var channel = GrpcChannel.ForAddress($"http://127.0.0.1:{port}");
            var generated = new RiskEngineService.RiskEngineServiceClient(channel);
            var client = new RiskEngineGrpcClient(generated, Options.Create(new RiskEngineOptions { DefaultDeadlineSeconds = 30 }));

            var request = new AdvancedRiskRequest
            {
                RequestId = "req-m4-1",
                CorrelationId = "corr-m4-1",
                PortfolioId = "seeded-portfolio",
                Window = "10D",
                Frequency = "daily",
                Confidence = 0.95,
                Benchmark = "SPY",
                BaseCurrency = "USD",
                RiskFreeRate = 0.02,
                HorizonDays = 1,
                MissingDataPolicy = "REJECT",
                MonteCarloSeed = 42,
                MonteCarloPaths = 5000,
                DataSource = "fixture",
                Methodology = "m4-quant-v1",
            };
            request.Instruments.Add(Make("AAPL", "EQUITY", new[] { 170.0, 171.5, 169.0, 172.0, 173.5, 174.0, 173.0, 175.0, 176.5, 177.0 }));
            request.Instruments.Add(Make("MSFT", "EQUITY", new[] { 320.0, 322.0, 321.0, 323.0, 325.0, 324.0, 326.0, 328.0, 327.0, 329.0 }));
            request.Instruments.Add(Make("SPY", "ETF", new[] { 470.0, 471.0, 470.5, 472.0, 473.0, 472.5, 474.0, 475.0, 474.5, 476.0 }));

            var response = await client.CalculateAdvancedRiskAsync(request);

            response.Metrics.Count.Should().BeGreaterThan(20);
            response.Methodology.Should().Be("m4-quant-v1");
            response.Source.Should().Be("fixture");
            response.DataWindowStart.Should().NotBeNullOrEmpty();

            var names = response.Metrics.Select(m => m.Name).Distinct().OrderBy(x => x).ToArray();
            Console.WriteLine("METRIC_NAMES=" + string.Join(",", names));
            names.Should().Contain(new[] { "return_annualized", "volatility_annualized", "sharpe_ratio", "max_drawdown", "beta", "alpha", "var_historical_95", "cvar_historical_95" });
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }

    private static AdvancedInstrument Make(string symbol, string assetClass, double[] prices)
    {
        var inst = new AdvancedInstrument { Symbol = symbol, Currency = "USD", AssetClass = assetClass, Frequency = "daily", AdjustmentType = "NONE" };
        inst.Prices.AddRange(prices);
        for (var i = 0; i < prices.Length; i++) inst.Timestamps.Add($"2024-01-{i + 1:00}");
        return inst;
    }

    private static async Task WaitForPortAsync(int port, TimeSpan timeout)
    {
        var start = DateTime.UtcNow;
        while (DateTime.UtcNow - start < timeout)
        {
            try
            {
                using var tcp = new TcpClient();
                await tcp.ConnectAsync(IPAddress.Loopback, port);
                return;
            }
            catch { await Task.Delay(250); }
        }
        throw new TimeoutException($"gRPC server did not start on port {port}");
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "contracts")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root not found");
    }
}
