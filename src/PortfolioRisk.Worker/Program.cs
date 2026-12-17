using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Abstractions.Risk;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.AsyncProcessing;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.Security;
using PortfolioRisk.RiskGrpc.V1;
using PortfolioRisk.Worker.AsyncProcessing;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddPortfolioRiskPersistence(builder.Configuration);
builder.Services.AddSingleton<ICurrentUser>(_ => new FixedCurrentUser(Guid.Empty, Guid.Empty)); // inert DI fallback; actual trusted contexts are per consumed job
builder.Services.AddSingleton<ITenantContext>(_ => new FixedTenantContext(Guid.Empty)); // no client tenant; trusted DB created per job
builder.Services.AddScoped<IPermissionService, EfCorePermissionService>();

builder.Services.Configure<RiskEngineOptions>(builder.Configuration.GetSection(RiskEngineOptions.SectionName));
builder.Services.AddSingleton(_ =>
{
    var options = builder.Configuration.GetSection(RiskEngineOptions.SectionName).Get<RiskEngineOptions>() ?? new RiskEngineOptions();
    options.Validate();
    return options;
});
builder.Services.AddGrpcClient<RiskEngineService.RiskEngineServiceClient>(options =>
{
    options.Address = new Uri(builder.Configuration[$"{RiskEngineOptions.SectionName}:GrpcAddress"] ?? "http://127.0.0.1:50051");
});
builder.Services.AddSingleton<PortfolioRisk.RiskGrpc.RiskEngineGrpcClient>();

builder.Services.AddSingleton<RabbitMqMessageBus>();
builder.Services.AddSingleton<IMessageBus>(sp => sp.GetRequiredService<RabbitMqMessageBus>());
builder.Services.AddSingleton<IMessageConsumer>(sp => sp.GetRequiredService<RabbitMqMessageBus>());
builder.Services.AddHostedService<OutboxPublisher>();
builder.Services.AddHostedService<MonteCarloSimulationConsumer>();
builder.Services.AddHostedService<SimulationCompletedEventConsumer>();
builder.Services.AddHostedService<RiskLimitEvaluationConsumer>();

builder.Services.Configure<Microsoft.Extensions.Hosting.HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(30));

var app = builder.Build();
app.Run();

public partial class Program;
