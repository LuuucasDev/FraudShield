using Anthropic;
using Anthropic.Core;
using FraudShield.Application.Abstractions;
using FraudShield.Application.Assessment;
using FraudShield.Infrastructure.Ai;
using FraudShield.Infrastructure.Messaging;
using FraudShield.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FraudShield.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFraudShieldInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var postgres = config.GetConnectionString("Postgres");
        services.AddDbContext<FraudShieldDbContext>(o =>
        {
            if (string.IsNullOrWhiteSpace(postgres)) o.UseSqlite(config.GetConnectionString("Sqlite") ?? "Data Source=fraudshield.db");
            else o.UseNpgsql(postgres);
        });
        services.AddScoped<IFraudShieldDb>(sp => sp.GetRequiredService<FraudShieldDbContext>());
        services.AddHealthChecks().AddDbContextCheck<FraudShieldDbContext>("database");

        if (config.GetValue<string>("Messaging:Provider") == "RabbitMq")
        {
            services.Configure<RabbitMqOptions>(config.GetSection(RabbitMqOptions.Section));
            services.AddSingleton<RabbitMqConnection>();
            services.AddSingleton<IMessageBus, RabbitMqMessageBus>();
            services.AddHostedService<RabbitMqConsumer>();
        }
        else
        {
            services.AddSingleton<InMemoryMessageBus>();
            services.AddSingleton<IMessageBus>(sp => sp.GetRequiredService<InMemoryMessageBus>());
            services.AddHostedService<InMemoryConsumer>();
        }
        services.AddSingleton<OutboxPublisher>();
        services.AddHostedService(sp => sp.GetRequiredService<OutboxPublisher>());

        var apiKey = config["Anthropic:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            services.AddSingleton<IFraudAnalyst, HeuristicFraudAnalyst>();
        }
        else
        {
            var model = config["Anthropic:Model"] ?? "claude-haiku-5-5";
            services.AddChatClient(_ => new AnthropicClient(new ClientOptions { ApiKey = apiKey, MaxRetries = 1 }).AsIChatClient(model, 1024))
                .UseLogging()
                .UseOpenTelemetry(sourceName: "FraudShield.AI", configure: c => c.EnableSensitiveData = false);
            services.AddSingleton<IFraudAnalyst, ClaudeFraudAnalyst>();
        }
        return services;
    }
}
