#!/usr/bin/env bash
# Prints the safety-gate metrics of an AI pipeline run and PASS/FAIL:  scripts/pipeline-gate.sh <run-start-ISO-timestamp>
# Gate: edges > 0, job-page rejection rate < 10 %, no dead letter created since the run started, cost since start < 2 USD.
# The database credentials are read inside the postgres container.
set -euo pipefail
cd "$(dirname "$0")/.."
since="${1:?usage: pipeline-gate.sh <run-start ISO timestamp>}"
out=$(docker compose exec -T postgres sh -c "psql -v ON_ERROR_STOP=1 -At -F' ' -v since='$since' -U \"\$POSTGRES_USER\" \"\$POSTGRES_DB\"" < scripts/pipeline-gate.sql)
echo "$out"
get() { echo "$out" | awk -v k="$1" '$1 == k { print $2 }'; }
fail=0
[ "$(get kg_edge)" -gt 0 ] || { echo "GATE FAIL: no edges"; fail=1; }
awk -v r="$(get job_page_rejection_rate_pct)" 'BEGIN { exit !(r < 10) }' || { echo "GATE FAIL: job-page rejection rate >= 10 %"; fail=1; }
[ "$(get new_dead_letters_since_start)" -eq 0 ] || { echo "GATE FAIL: dead letters created since the run started"; fail=1; }
awk -v c="$(get cost_usd_since_start)" 'BEGIN { exit !(c < 2) }' || { echo "GATE FAIL: cost >= 2 USD"; fail=1; }
[ "$fail" -eq 0 ] && echo "GATE PASS"
exit "$fail"
