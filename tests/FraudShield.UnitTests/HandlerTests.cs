using FraudShield.Application;
using FraudShield.Application.Abstractions;
using FraudShield.Application.Assessment;
using FraudShield.Application.Rules;
using FraudShield.Application.Transactions;
using FraudShield.Domain;
using FraudShield.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace FraudShield.UnitTests;

public sealed class HandlerTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ServiceProvider _sp;
    private readonly RecordingAnalyst _analyst = new();
    private readonly FakeTimeProvider _clock = new(TestData.Now);

    public HandlerTests()
    {
        _connection.Open();
        var services = new ServiceCollection()
            .AddLogging()
            .AddFraudShieldApplication()
            .AddDbContext<FraudShieldDbContext>(o => o.UseSqlite(_connection))
            .AddScoped<IFraudShieldDb>(sp => sp.GetRequiredService<FraudShieldDbContext>())
            .AddSingleton<IFraudAnalyst>(_analyst)
            .AddSingleton<TimeProvider>(_clock);
        _sp = services.BuildServiceProvider();
        using var scope = _sp.CreateScope();
        scope.ServiceProvider.GetRequiredService<FraudShieldDbContext>().Database.EnsureCreated();
    }

    private static SubmitTransactionRequest Request(decimal amount = 100, string country = "BR", string device = "dev-1", string mcc = "5411") =>
        new("c-1", amount, "BRL", Channel.Pix, "m-1", mcc, country, device, null);

    private async Task<Transaction> SubmitAndAssess(SubmitTransactionRequest request)
    {
        using var scope = _sp.CreateScope();
        var (_, id) = await scope.ServiceProvider.GetRequiredService<SubmitTransactionHandler>().HandleAsync(request, Guid.NewGuid().ToString(), TestContext.Current.CancellationToken);
        await scope.ServiceProvider.GetRequiredService<AssessTransactionHandler>().HandleAsync(new TransactionReceived(id), TestContext.Current.CancellationToken);
        return await scope.ServiceProvider.GetRequiredService<FraudShieldDbContext>().Transactions.AsNoTracking().FirstAsync(t => t.Id == id, TestContext.Current.CancellationToken);
    }

    private async Task SeedHistory(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _clock.Advance(TimeSpan.FromHours(6));
            await SubmitAndAssess(Request(amount: 90 + i % 3 * 10));
        }
        _clock.Advance(TimeSpan.FromHours(6));
    }

    [Fact]
    public async Task Typical_transaction_is_approved_by_rules_without_calling_the_ai()
    {
        await SeedHistory(5);

        var tx = await SubmitAndAssess(Request(amount: 110));

        tx.Status.Should().Be(TransactionStatus.Approved);
        tx.Assessment!.DecidedBy.Should().Be("rules");
        _analyst.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Gray_zone_goes_to_the_ai_and_high_ai_risk_is_held_for_a_human()
    {
        await SeedHistory(5);
        _analyst.Next = new AiAnalysis(85, "Padrão de account takeover.", ["valor", "dispositivo"], "decline");

        var tx = await SubmitAndAssess(Request(amount: 900, device: "dev-new"));

        tx.Assessment!.RuleScore.Should().BeInRange(30, 79);
        tx.Status.Should().Be(TransactionStatus.UnderReview);
        tx.Assessment.AiSummary.Should().Contain("account takeover");
        _analyst.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Overwhelming_signals_are_declined_by_rules()
    {
        await SeedHistory(5);

        var tx = await SubmitAndAssess(Request(amount: 9_000, country: "NG", device: "dev-x", mcc: "6051"));

        tx.Status.Should().Be(TransactionStatus.Declined);
        tx.Assessment!.Hits.Select(h => h.Rule).Should().Contain(["AmountAnomalyRule", "NewCountryRule", "NewDeviceRule", "HighRiskMerchantRule"]);
    }

    [Fact]
    public async Task Same_idempotency_key_returns_the_original_transaction()
    {
        using var scope = _sp.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<SubmitTransactionHandler>();

        var first = await handler.HandleAsync(Request(), "key-1", TestContext.Current.CancellationToken);
        var retry = await handler.HandleAsync(Request(), "key-1", TestContext.Current.CancellationToken);
        var conflict = await handler.HandleAsync(Request(amount: 999), "key-1", TestContext.Current.CancellationToken);

        first.Outcome.Should().Be(SubmitOutcome.Created);
        retry.Should().Be((SubmitOutcome.Replayed, first.TransactionId));
        conflict.Outcome.Should().Be(SubmitOutcome.KeyConflict);
        scope.ServiceProvider.GetRequiredService<FraudShieldDbContext>().Outbox.Count().Should().Be(1);
    }

    [Fact]
    public async Task Redelivered_message_does_not_reassess_the_transaction()
    {
        var tx = await SubmitAndAssess(Request());
        using var scope = _sp.CreateScope();

        await scope.ServiceProvider.GetRequiredService<AssessTransactionHandler>().HandleAsync(new TransactionReceived(tx.Id), TestContext.Current.CancellationToken);

        (await scope.ServiceProvider.GetRequiredService<FraudShieldDbContext>().Transactions.CountAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    public void Dispose()
    {
        _sp.Dispose();
        _connection.Dispose();
    }

    private sealed class RecordingAnalyst : IFraudAnalyst
    {
        public int Calls { get; private set; }
        public AiAnalysis Next { get; set; } = new(10, "ok", [], "approve");
        public string Name => "ai:test";

        public Task<AiAnalysis> AnalyzeAsync(Transaction tx, CustomerProfile profile, int ruleScore, IReadOnlyList<RuleHit> hits, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(Next);
        }
    }
}
