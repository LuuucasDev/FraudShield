#!/usr/bin/env bash
# Generates a realistic stream: a customer builds a normal history, then an account-takeover attempt happens.
set -euo pipefail
API=${API:-http://localhost:8080}

post() {
  curl -s -X POST "$API/api/v1/transactions" -H "Content-Type: application/json" -H "Idempotency-Key: $(uuidgen)" -d "$1" \
    | jq -r '"\(.id)  \(.amount)  \(.status)"'
}

echo "== Normal history for customer c-42 =="
for amount in 85 120 64 99 143 77; do
  post "{\"customerId\":\"c-42\",\"amount\":$amount,\"currency\":\"BRL\",\"channel\":\"Card\",\"merchantId\":\"mkt-1\",\"merchantCategory\":\"5411\",\"country\":\"BR\",\"deviceId\":\"iphone-c42\"}"
done

echo "== Suspicious: new device, unusual amount =="
post '{"customerId":"c-42","amount":1890,"currency":"BRL","channel":"Pix","merchantId":"loja-x","merchantCategory":"5732","country":"BR","deviceId":"android-unknown"}'

echo "== Account takeover: new country, crypto, huge amount =="
post '{"customerId":"c-42","amount":9500,"currency":"BRL","channel":"Card","merchantId":"crypto-ex","merchantCategory":"6051","country":"NG","deviceId":"android-unknown"}'

sleep 2
echo "== Review queue =="
curl -s "$API/api/v1/reviews" | jq '.[] | {id, amount, aiRiskScore: .assessment.aiRiskScore, aiSummary: .assessment.aiSummary}'
echo "== Stats =="
curl -s "$API/api/v1/transactions/stats" | jq
