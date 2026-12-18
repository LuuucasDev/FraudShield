<div align="center">

# 🛡️ FraudShield

**Real-time fraud detection for payments: explainable rules for the clear cases, Claude for the gray zone, humans for the final call.**

[![CI](https://github.com/LuuucasDev/FraudShield/actions/workflows/ci.yml/badge.svg)](https://github.com/LuuucasDev/FraudShield/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-10_LTS-512BD4?logo=dotnet)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![RabbitMQ](https://img.shields.io/badge/RabbitMQ-4-FF6600?logo=rabbitmq&logoColor=white)
![Claude](https://img.shields.io/badge/AI-Claude_(Anthropic)-D97757)
![License](https://img.shields.io/badge/license-MIT-blue)

</div>

---

## Why this design

Most fraud demos either call an LLM for every transaction (slow, expensive, non-deterministic) or ignore AI entirely. Real anti-fraud teams work in **tiers**, and so does FraudShield:

| Tier | Who decides | Expected share* | Latency |
|---|---|---|---|
| 🟢 Clearly safe (score < 30) | Rule engine → **approve** | ~85% | < 5 ms |
| 🔴 Clearly fraudulent (score ≥ 80) | Rule engine → **decline** | ~2% | < 5 ms |
| 🟡 Gray zone (30–79) | **Claude** analyzes context → approve or escalate | ~13% | ~1–2 s |
| 👤 Escalated | **Human analyst** with the AI's reasoning | small | minutes |

<sub>*Illustrative split — the real one depends on your traffic. Thresholds are configurable in `DecisionPolicy`.</sub>

> **Safety rule:** the AI may *approve* low-risk cases, but it can **never decline on its own** — a high AI risk score sends the transaction to a human. If the model is down or slow, cases fail safe to human review, never to auto-approval.

## 🏗️ Architecture

```mermaid
flowchart LR
    C([Payment gateway]) -->|POST /transactions<br/>Idempotency-Key| API

    subgraph API["FraudShield.Api"]
        S[SubmitTransactionHandler]
    end

    S -->|single DB transaction| DB[(PostgreSQL<br/>transactions + outbox)]
    DB --> O[Outbox relay<br/>BackgroundService]
    O -->|publisher confirms| MQ{{RabbitMQ<br/>work queue + DLQ}}
    MQ --> W[Assessment worker]

    subgraph W2["AssessTransactionHandler"]
        P[Customer profile<br/>90-day baseline] --> R[7 explainable rules<br/>score 0–100]
        R --> D{DecisionPolicy}
        D -->|gray zone| AI[Claude analyst<br/>structured output]
    end

    W --> P
    D -->|approve / decline| DB
    AI --> DB
    DB -->|UnderReview| Q[Analyst queue<br/>GET /reviews]
    Q -->|POST /reviews/id/decision| DB
```

### Reliability patterns

- **Transactional Outbox** — the transaction and its `TransactionReceived` event are saved in **one** database transaction. A background relay publishes to RabbitMQ with **publisher confirms**. No lost events even if the broker is down at write time.
- **Idempotent API** — clients send an `Idempotency-Key`. Retries return the original transaction (`200`); reusing a key with a different payload returns `409`. Concurrent duplicates are resolved by a unique index.
- **Idempotent consumer** — redelivered messages are ignored once a transaction has been assessed.
- **Dead-letter queue** — a message that fails twice moves to `fraudshield.assessments.dlq` for inspection instead of blocking the queue.
- **Time-ordered IDs** — `Guid.CreateVersion7()` keeps inserts index-friendly and outbox ordering stable.

## 🔍 Risk signals

Each rule is a small, unit-tested class returning points **and a human-readable reason** (shown to analysts and to Claude):

| Rule | Signal | Points |
|---|---|---|
| `AmountAnomalyRule` | Amount ≥ 3σ above the customer's 90-day mean, or ≥ 5× the average | 25–30 |
| `FirstTransactionHighAmountRule` | No history and amount ≥ R$ 3,000 | 20 |
| `VelocityRule` | 3+ / 5+ transactions in 10 minutes | 15 / 30 |
| `NewDeviceRule` | Device never used by this customer | 15 |
| `NewCountryRule` | First transaction in this country | 15 |
| `ImpossibleTravelRule` | Different country less than 2 h after the previous transaction | 35 |
| `HighRiskMerchantRule` | MCC for gambling, crypto/quasi-cash, money transfer… | 20 |

### What Claude receives

Only **behavioural features** — amount, channel, MCC, country, the customer's baseline and the rules that fired. **No names, documents, IPs or device identifiers** are sent. The response is **typed** (`GetResponseAsync<AiAnalysis>`):

```json
{
  "riskScore": 82,
  "summary": "Novo dispositivo e novo país minutos após uso habitual no Brasil, em exchange de cripto com valor 90x a média: padrão típico de account takeover.",
  "keySignals": ["Valor 90x a média", "Dispositivo desconhecido", "MCC 6051 (cripto)"],
  "recommendedAction": "decline"
}
```

## 🚀 Run it

```bash
git clone https://github.com/LuuucasDev/FraudShield.git && cd FraudShield
ANTHROPIC_API_KEY=sk-ant-... docker compose up --build    # PostgreSQL + RabbitMQ + API
./scripts/simulate.sh                                      # normal history, then an account takeover
```

- API reference (Scalar): **http://localhost:8080**
- RabbitMQ management: **http://localhost:15672** (guest / guest)

**No API key?** A deterministic heuristic analyst takes Claude's place, so the full flow works offline.
**No Docker?** `dotnet run --project src/FraudShield.Api` uses SQLite and an in-memory bus.

## 📡 API

| Method | Route | Description |
|---|---|---|
| `POST` | `/api/v1/transactions` | Submit for assessment → `202 Accepted` (requires `Idempotency-Key`) |
| `GET` | `/api/v1/transactions/{id}` | Status, score, signals and AI reasoning |
| `GET` | `/api/v1/transactions/stats` | Decisions by status and by decider (rules / AI / analyst), AI usage rate, avg latency |
| `GET` | `/api/v1/reviews` | Analyst queue, riskiest first |
| `POST` | `/api/v1/reviews/{id}/decision` | Analyst approves/declines with a mandatory note (audit trail) |

## 🧪 Tests

```bash
dotnet test
```

26 tests: every rule and threshold, the decision policy (including "AI never declines alone" and score clamping), idempotency and conflict handling, consumer redelivery, and end-to-end HTTP tests that go through the outbox, the bus and the worker to a final decision and an analyst resolution.

## 🛠️ Tech stack

**.NET 10 (LTS)** · ASP.NET Core Minimal APIs · EF Core 10 (PostgreSQL / SQLite) · **RabbitMQ.Client 7** (async API) · **Anthropic C# SDK** + **Microsoft.Extensions.AI** · OpenTelemetry · OpenAPI + Scalar · xUnit v3 · Docker Compose · GitHub Actions

## 🗺️ Roadmap

- [ ] Feature store (Redis) for sub-millisecond customer profiles
- [ ] Feedback loop: analyst decisions as labeled data to recalibrate rule weights
- [ ] Shadow mode to evaluate new rules/prompts against production traffic before enabling them
- [ ] `FOR UPDATE SKIP LOCKED` outbox polling to run multiple relay instances

## 📄 License

MIT — see [LICENSE](LICENSE).

---

<div align="center">
Built by <a href="https://github.com/LuuucasDev">Lucas Alves</a> · Back-end engineer (C#/.NET, Python) with production experience in PIX, card and boleto payments
</div>
