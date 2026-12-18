using System.Text;
using FraudShield.Application.Rules;
using FraudShield.Domain;

namespace FraudShield.Infrastructure.Ai;

internal static class AnalystPrompt
{
    public const string System = """
        Você é um analista sênior de prevenção a fraudes de uma instituição de pagamentos brasileira.
        Você recebe uma transação que o motor de regras classificou como zona cinzenta.
        - Avalie o risco considerando o comportamento histórico do cliente e os sinais disparados.
        - Sinais isolados (ex.: dispositivo novo) são comuns em clientes legítimos; combinações pesam mais.
        - Seja calibrado: use 'approve' apenas com risco realmente baixo; na dúvida, 'review'.
        - Escreva o resumo em português, para um analista humano que vai decidir.
        - Você não tem dados pessoais do cliente e não deve pedir nem supor nenhum.
        """;

    /// <summary>Only behavioural features are sent — no names, documents, IPs or device identifiers.</summary>
    public static string Build(Transaction tx, CustomerProfile p, int ruleScore, IReadOnlyList<RuleHit> hits)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## Transação");
        sb.AppendLine($"- Valor: {tx.Amount:N2} {tx.Currency} via {tx.Channel}");
        sb.AppendLine($"- Estabelecimento MCC {tx.MerchantCategory}, país {tx.Country}, horário UTC {tx.CreatedAt:HH:mm}");
        sb.AppendLine($"- Dispositivo informado: {(tx.DeviceId is null ? "não" : "sim")}");
        sb.AppendLine();
        sb.AppendLine("## Histórico do cliente (90 dias)");
        if (p.TransactionCount == 0)
        {
            sb.AppendLine("- Sem histórico.");
        }
        else
        {
            sb.AppendLine($"- {p.TransactionCount} transações, média {p.AverageAmount:N2}, desvio-padrão {p.StdDevAmount:N2}");
            sb.AppendLine($"- {p.KnownDevices.Count} dispositivo(s) conhecidos, países: {string.Join(", ", p.KnownCountries)}");
            sb.AppendLine($"- {p.TransactionsLast10Minutes} transações nos últimos 10 minutos; última em {p.LastCountry}");
        }
        sb.AppendLine();
        sb.AppendLine($"## Motor de regras: score {ruleScore}/100");
        foreach (var h in hits) sb.AppendLine($"- [{h.Points} pts] {h.Rule}: {h.Reason}");
        return sb.ToString();
    }
}
