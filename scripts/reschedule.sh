#!/usr/bin/env bash
# Simulates a Kubernetes pod reschedule for the LOCAL demo: kill -9 one app, then bring it
# back on the same port against its surviving sidecar. On AKS this is `kubectl delete pod`.
# usage: reschedule.sh <orchestrator|planner|researcher|writer> [seconds-down]
set -euo pipefail
cd "$(dirname "$0")/.."
case "${1:-researcher}" in
  orchestrator) proj=Orchestrator;    n=0 ;;
  planner)      proj=PlannerAgent;    n=1 ;;
  researcher)   proj=ResearcherAgent; n=2 ;;
  writer)       proj=WriterAgent;     n=3 ;;
  *) echo "unknown app: $1"; exit 1 ;;
esac

pids=$(pgrep -f "AgentFleet.${proj}" || true)
if [[ -z "${pids}" ]]; then echo "${1} not running"; exit 1; fi
echo "🗡️  killing ${1} (pid ${pids//$'\n'/ }) mid-workflow…"
kill -9 ${pids}
sleep "${2:-2}"

echo "♻️  rescheduling ${1} on :$((5100 + n))…"
DAPR_HTTP_PORT=$((3500 + n)) DAPR_GRPC_PORT=$((50001 + n)) \
REASONER_DELAY_MS="${REASONER_DELAY_MS:-8000}" \
  nohup dotnet run --project "src/AgentFleet.${proj}" --no-build --no-launch-profile \
  --urls "http://localhost:$((5100 + n))" > "/tmp/${1}-restart.log" 2>&1 &
echo "✅ back up."
