using FraudShield.Application.Assessment;
using FraudShield.Application.Rules;
using FraudShield.Application.Transactions;
using Microsoft.Extensions.DependencyInjection;

namespace FraudShield.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddFraudShieldApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new DecisionPolicy());
        services.AddSingleton<IFraudRule, AmountAnomalyRule>();
        services.AddSingleton<IFraudRule, FirstTransactionHighAmountRule>();
        services.AddSingleton<IFraudRule, VelocityRule>();
        services.AddSingleton<IFraudRule, NewDeviceRule>();
        services.AddSingleton<IFraudRule, NewCountryRule>();
        services.AddSingleton<IFraudRule, ImpossibleTravelRule>();
        services.AddSingleton<IFraudRule, HighRiskMerchantRule>();
        services.AddScoped<ProfileBuilder>();
        services.AddScoped<AssessTransactionHandler>();
        services.AddScoped<SubmitTransactionHandler>();
        return services;
    }
}
