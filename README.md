# Agent Fleet — Dapr Workflow, with the "before" next to it

Demo for the CloudBrew 2026 session **"From Solo Agent to Agent Fleet: Production-Grade
Multi-Agent Systems on Azure with Dapr."** The same four-agent fleet wired two ways, a dashboard
that counts what each one costs when things die, and a chaos switch.

## The fleet

```
A concert is cancelled; every ticket holder needs an offer (refund or exchange):

plan the checks → 4 checks in parallel → draft the offer → email it → [customer accepts] → confirm
```

| | Naive fleet (`NaiveFleet.cs`) | Dapr fleet (`ResearchBriefWorkflow.cs`) |
|---|---|---|
| Finding an agent | hardcoded URL | Dapr service invocation by app-id |
| Trusting an agent | one shared API key in source | sidecar identity (mTLS on Kubernetes) |
| State of a run | local variables in one process | workflow history in the state store |
| An agent dies | whole run fails; caller starts over | the in-flight step is retried |
| The orchestrator dies | every run in flight is gone | workflows resume from history |
| The email | sent again on every restart | once; instance id is the idempotency key |

`AgentFleet.Dashboard` is the stage UI and the outside world: it counts model calls, plays the
mail server, drives runs against both fleets, and kills processes. It is not part of the fleet.

## Run

Prereqs: .NET 10 SDK, Docker, Dapr CLI and runtime 1.19 (`dapr init`).

```bash
dotnet build
REASONER_DELAY_MS=4000 dapr run -f dapr.yaml
open http://localhost:5199        # dashboard
open http://localhost:9411        # Zipkin traces
```

Kill something from the dashboard (click a pill) or from a terminal:

```bash
./scripts/reschedule.sh writer            # kill -9, back after 2s
./scripts/reschedule.sh orchestrator 20   # stay down for 20s
```

`DEMO-GUIDE.md` has the on-stage sequence.

## How to read the numbers

- **Model calls** are counted for real: every agent reports each call to the dashboard before it
  starts "thinking". The agents use a stub reasoner (`IReasoner` is the seam for a real model), so
  tokens are an estimate.
- **Ideal is 7 calls per customer.** Dapr lands above 7 under chaos because activities are
  at-least-once: a call that was in flight when something died is paid for again. A call that
  finished never is.
- **Wrong emails** are duplicates plus emails about an offer that never came.

## Not in the local demo

- **mTLS and access policies.** Self-hosted mode runs without Sentry, so calls between sidecars are
  not mutually authenticated here. On AKS, mTLS is on by default; `accessControl` restricts service
  invocation and `WorkflowAccessPolicy` (Dapr 1.18+) restricts workflow calls.
- **Azure backing services.** State is in local Redis and traces go to Zipkin. On AKS, swap the
  state store component (use PostgreSQL for workflow state; Dapr's docs advise against Cosmos DB for
  workflows) and point tracing at an OpenTelemetry Collector that exports to Application Insights.
- **`Hood` in `ResearchBriefWorkflow.cs` is demo instrumentation.** Do not do I/O from workflow
  code in production.

## Layout

- `src/AgentFleet.Orchestrator` — workflow, activities, the naive chain, REST endpoints
- `src/AgentFleet.{Planner,Researcher,Writer}Agent` — the agents
- `src/AgentFleet.Dashboard` — stage dashboard, meter, mail server, chaos
- `src/AgentFleet.Shared` — contracts and the `IReasoner` seam
- `dapr/components` — state store component (local Redis)
- `scripts/reschedule.sh` — kill and restart one app
