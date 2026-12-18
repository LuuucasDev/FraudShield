using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FraudShield.IntegrationTests;

public sealed class ApiTests : IClassFixture<ApiTests.Factory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly HttpClient _client;

    public ApiTests(Factory factory) => _client = factory.CreateClient();

    public sealed class Factory : WebApplicationFactory<Program>
    {
        private readonly string _db = Path.Combine(Path.GetTempPath(), $"fraudshield-{Guid.NewGuid():N}.db");

        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseSetting("ConnectionStrings:Sqlite", $"Data Source={_db}");
    }

    private async Task<JsonElement> SubmitAndWait(object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/transactions") { Content = JsonContent.Create(body, options: Json) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var location = response.Headers.Location!.ToString();

        // Assessment is asynchronous (outbox -> bus -> worker): poll until it leaves Pending.
        for (var i = 0; i < 50; i++)
        {
            var tx = await _client.GetFromJsonAsync<JsonElement>(location, TestContext.Current.CancellationToken);
            if (tx.GetProperty("status").GetString() != "Pending") return tx;
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        throw new TimeoutException("Transaction was not assessed in time.");
    }

    private static object Body(string customer, decimal amount, string mcc = "5411", string device = "d1") =>
        new { customerId = customer, amount, currency = "BRL", channel = "Pix", merchantId = "m1", merchantCategory = mcc, country = "BR", deviceId = device };

    [Fact]
    public async Task Transaction_flows_through_outbox_and_worker_to_a_decision()
    {
        var tx = await SubmitAndWait(Body("api-1", 50));

        tx.GetProperty("status").GetString().Should().Be("Approved");
        tx.GetProperty("assessment").GetProperty("decidedBy").GetString().Should().Be("rules");
    }

    [Fact]
    public async Task Gray_zone_case_is_escalated_and_resolved_by_an_analyst()
    {
        var tx = await SubmitAndWait(Body("api-2", 5_000, mcc: "7995"));
        tx.GetProperty("status").GetString().Should().Be("UnderReview");
        tx.GetProperty("assessment").GetProperty("decidedBy").GetString().Should().Be("ai:heuristic");

        var queue = await _client.GetFromJsonAsync<JsonElement>("/api/v1/reviews", TestContext.Current.CancellationToken);
        queue.EnumerateArray().Should().Contain(e => e.GetProperty("id").GetString() == tx.GetProperty("id").GetString());

        var decision = await _client.PostAsJsonAsync($"/api/v1/reviews/{tx.GetProperty("id").GetString()}/decision",
            new { approve = true, analyst = "ana.silva", note = "Cliente confirmou a compra por telefone." }, TestContext.Current.CancellationToken);
        var resolved = await decision.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        resolved.GetProperty("status").GetString().Should().Be("Approved");
        resolved.GetProperty("assessment").GetProperty("decidedBy").GetString().Should().Be("ana.silva");
    }

    [Fact]
    public async Task Missing_idempotency_key_and_invalid_payload_are_rejected()
    {
        (await _client.PostAsJsonAsync("/api/v1/transactions", Body("x", 10), Json, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/transactions") { Content = JsonContent.Create(Body("x", -5), options: Json) };
        request.Headers.Add("Idempotency-Key", "k");
        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("amount");
    }

    [Fact]
    public async Task Stats_and_health_respond()
    {
        await SubmitAndWait(Body("api-3", 20));
        var stats = await _client.GetFromJsonAsync<JsonElement>("/api/v1/transactions/stats", TestContext.Current.CancellationToken);
        stats.GetProperty("total").GetInt32().Should().BeGreaterThan(0);
        (await _client.GetAsync("/health", TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
