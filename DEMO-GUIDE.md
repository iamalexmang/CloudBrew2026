# Demo guide — CloudBrew 2026

**The scenario.** A concert has been cancelled. Every ticket holder needs an offer: a refund, or seats on
another date. A fleet of four AI agents handles each customer: the planner decides what to check, four
researchers check in parallel (order and payment history, other dates on the tour, the refund policy,
fraud), the writer drafts the offer, it is emailed to the customer, the customer accepts, and the writer
confirms. The whole talk is about what happens to those customers when an agent dies part-way.

How to set up, run and present the six live moments. Everything runs on the laptop; no network
is needed once the build is done. Spoken lines are in quotes. *[Bracketed italics]* are things you do.

**Where each moment sits in the talk**

Slide numbers are those of the 20-slide deck that opens with the retry screen, the file named
"… (with retry cold open).pptx". In the file without the cold open, every number from 3 upwards is one
lower. The slide titles are the same in both.

| Moment | When | Comes after | Then go to |
|---|---|---|---|
| 1. The naive fleet dies | ~6:30 | slide 8, "Couldn't all of this be plain code?" | slide 9, "A deterministic spine with recorded limbs" |
| 2. The same kill on Dapr | ~13:00 | slide 12, "Same fleet. Same kill." | straight on |
| 3. Open the hood | ~16:30 | Moment 2 | straight on |
| 4. Kill the orchestrator while it waits for the customer | ~21:30 | Moment 3 | slide 13, "A crash became a delay, not an incident" |
| 5. The trace | ~28:00 | slide 14, "A name instead of a secret" | straight on |
| 6a. Start the scoreboard | ~30:30 | Moment 5 | slides 15–17 (Azure, alternatives, what Dapr does not do) |
| 6b. Read the scoreboard | ~36:00 | slide 18, "30 ticket holders each…" | slide 19, the close |

---

## Part 1 — Once, before the session

1. **Check the tools.**
   ```bash
   dotnet --version        # 10.x or newer
   dapr --version          # CLI 1.19.x, runtime 1.19.x
   docker ps --format '{{.Names}}' | grep dapr_   # scheduler, placement, redis, zipkin
   ```
   If a `dapr_` container is missing: `dapr uninstall --all && dapr init`.
2. **Build.** From this folder: `dotnet build`. It must end with `Build succeeded.`
3. **Run the whole sequence once**, exactly as in Parts 2 and 3, with a timer.
4. **Record the fallback video** of that run (screen recording, dashboard full screen). Save it
   somewhere you can open in two clicks, not only on OneDrive.

## Part 2 — Thirty minutes before the session

1. **Laptop.** Power adapter in. Do Not Disturb on. Close Slack, mail, and anything that can pop up.
   Stop the screen sleeping: run `caffeinate -d` in a spare terminal tab and leave it.
2. **Start the fleet** in a terminal, from this folder:
   ```bash
   REASONER_DELAY_MS=4000 dapr run -f dapr.yaml
   ```
   Leave this terminal alone afterwards; it scrolls logs. Wait about 15 seconds.
3. **Open a second terminal** in this folder, font size large, cleared. This is the one the audience sees.
   Type but do not run: `./scripts/reschedule.sh orchestrator 20`
4. **Browser, full screen, two tabs:**
   - Tab 1: `http://localhost:5199` — the dashboard. All four pills at the top must be green.
     Zoom the page (Cmd +) until the numbers fill the screen but the "Under the hood" panel is still visible.
   - Tab 2: `http://localhost:9411` — Zipkin.
5. **Editor**, large font, three files open in this order, all in `src/AgentFleet.Orchestrator/`:
   `NaiveFleet.cs`, `ResearchBriefWorkflow.cs`, `Activities.cs`.
6. **Warm up.** Click **Run naive**, wait for 1/1. Click **Run Dapr**, wait for 1/1. Click **Reset**.
   (The first run after a start is slower; you don't want that on stage.)
7. **Window order** for Cmd-Tab: PowerPoint, browser, editor, terminal. PowerPoint is on screen, on the
   title slide, when you walk on. The dashboard first appears at Moment 1.

### The dashboard in one look

- **Pills, top right** — the four processes. Green is up, **amber is thinking right now**, red is down.
  **Clicking a pill kills that process**; it comes back by itself after two seconds.
- **The amber "now:" line** in each panel — what the latest run on that fleet is doing this second.
  This is your cue for when to kill.
- **Buttons** — handle one customer on either fleet, handle one and wait for the customer to accept,
  accept, run 30 ticket holders through both fleets, toggle Chaos, Reset the numbers.
- **Kill writer at the last step** (right-hand end of the Run row) — click it once a run has started. It
  turns red, kills the writer by itself the moment the confirm step begins, and turns off again. It
  lives in the page: if you reload the tab while it is red, click it again.
- **Two panels, naive and Dapr** — customers served, customers left with nothing, model calls per customer
  (7 is ideal), wrong emails (duplicates, or an email about an offer that never came).
- **Under the hood** — one row per pass through the latest Dapr workflow. Grey ↩ = replayed from
  history. Green ▶ = executed on that pass. The header shows that run's status and model calls.
- **Events** — what was started and what was killed, newest first.

### Timing of one run (step delay 4 seconds)

| Seconds | Step | Model calls so far |
|---|---|---|
| 0–4 | plan the checks | 1 |
| 4–8 | 4 checks, in parallel | 5 |
| 8–12 | draft the offer | 6 |
| 12 | email the offer to the customer | 6 |
| 12–16 | confirm | **7** |

**The kill belongs in the last step, after the email has gone out.** That is the only moment that
produces a second email on the naive fleet. The **Kill writer at the last step** button hits it for you.

To do it by hand, wait for the amber line to read "writer is confirming — the offer email has already
gone out" (the model-call number shows 7 at the same moment), then click the **writer** pill. You have
four seconds.

**The writer goes amber twice: once to draft, once to confirm.** A kill during the draft is too early.
No email has been sent yet, so the naive fleet ends on 13 model calls and one email, with nothing to
show for the duplicate.

**A kill only matters while that agent is working.** Kill the writer during the first 8 seconds and it
is back before anyone needs it; kill it after the run has finished and nothing happens at all.

---

## Part 3 — On stage

### Moment 1 — the naive fleet dies (~3.5 min)

*[From slide 8, "Couldn't all of this be plain code?". The audience already knows the scenario and the seven model calls. Switch to the dashboard.]*

| | Do | You should see | Say |
|---|---|---|---|
| 1 | Nothing yet | All pills green, all numbers zero | "Here is that fleet, running. Four agents, built the way most first versions are built. Let's handle one customer." |
| 2 | Click **Run naive**, then straight away **Kill writer at the last step** | The button turns red. Naive "model calls" climbs: 1, then 5, then 6 | "Planner. Four researchers in parallel. The writer drafts the offer, and it's emailed. Every one of those is a call to a model, and I'm counting them. We expect seven." |
| 3 | Nothing. The kill fires by itself when the amber line says **writer is confirming** | The count reaches 7. Writer goes red for two seconds, then green; the button turns off; the line changes to "nothing is running — waiting to retry" | "And one of them just died. In Kubernetes that's a Tuesday. A node was drained, a pod ran out of memory." |
| 4 | Wait about 20 seconds; don't touch anything | Calls keep climbing to **14**. Customers served 1/1. Wrong emails **1** | "The caller did the sensible thing and tried again. From the beginning." |
| 5 | Point at the two red numbers | 14 and 1 | "Fourteen model calls for a job that needs seven. And this customer now has two offer emails in their inbox. One process was gone for two seconds." |
| 6 | Switch to the editor, `NaiveFleet.cs` | Lines 11, 16, 22 | "Here is the whole fleet. Hardcoded addresses. One API key for everybody, in source. And the entire run lives in these local variables — if this process or anything it's waiting on dies, it's gone. We spent ten years learning not to build microservices like this." |
| 7 | Switch to PowerPoint, slide 9, "A deterministic spine with recorded limbs" | | Continue with the slide notes. |

- **If nothing was killed** and it finished at 7 calls (delivered 1/1, nothing red): you armed the button after the confirm step had started. Say "it was too quick for me", click **Reset**, and do it again.
- **If you killed by hand and too early** (while the writer was drafting): you get 13 calls and one email, no duplicate. Click **Reset** and use the button.
- **Stub model.** If asked: the agents call a stub so this runs without wifi; the calls are counted for real, and tokens would be an estimate.

### Moment 2 — the same kill on Dapr (~3.5 min)

*[From slide 12, "Same fleet. Same kill.". Switch to the dashboard. Do NOT press Reset — you want the naive numbers still on screen.]*

| | Do | You should see | Say |
|---|---|---|---|
| 1 | Click **Run Dapr**, then straight away **Kill writer at the last step** | The button turns red. The "Under the hood" header counts model calls; rows appear | "Same four agents, same steps, same email. This time the orchestrator is a Dapr workflow, and the agents are called by name through Dapr." |
| 2 | Nothing. The kill fires by itself at the confirm step | Writer red, then green; the button turns off | "Same kill, same moment." |
| 3 | Wait about 10 seconds | Dapr panel: customers served 1/1, **8** model calls, wrong emails **0** | "Eight. Not fourteen. We paid again for the one call that was in flight when the writer died. Nothing else. And one email." |
| 4 | Point left, then right | 14 and 1 against 8 and 0 | "Same fleet, same failure. That's the difference a runtime makes." |

### Moment 3 — open the hood (~5 min)

*[Stay on the dashboard. This is the "how it works" moment; go slowly.]*

| | Do | You should see | Say |
|---|---|---|---|
| 1 | Point at the first rows of "Under the hood" | `▶ plan`, then `↩ plan ▶ 4 checks`, … | "Each row is one pass through the workflow code. First pass: it ran the plan. Second pass: the code started from the top again, but look — plan is grey. It didn't call the planner. It got the answer from history." |
| 2 | Point at the rows that repeat | A row like "3 passes" with everything grey | "This is the moment the writer was dead. The workflow kept waking up, trying, and going back to sleep. Nothing was lost because nothing was in memory." |
| 3 | Point at the last row | everything grey, `▶ confirm` green | "And when the writer came back: every earlier step replayed, only the confirmation executed. Grey is free. Green is what you pay for." |
| 4 | Editor: `ResearchBriefWorkflow.cs`, line 28 | The `RunAsync` method | "This is the workflow. It's a method. Await the plan, await the research, await the draft. No state machine, no checkpoints, no retry loops. The runtime records each await." |
| 5 | Scroll to line 52, then open `Activities.cs`, line 63 | `NotifyActivity`, the `Idempotency-Key` header | "One honest detail. Steps are at-least-once. If we die after the mail server said yes but before the result is recorded, this runs again. So the email carries a key that survives every restart: the workflow's own id." |
| 6 | Back in `ResearchBriefWorkflow.cs`, point at a `Hood.Mark` line | | "These lines are only there to feed the dashboard. You would not do I/O from workflow code in production." |

### Moment 4 — kill the orchestrator while it waits for the customer (~4 min)

| | Do | You should see | Say |
|---|---|---|---|
| 1 | Dashboard: click **Run Dapr + wait for the customer** | Rows build up to `▶ email offer` | "Real fleets wait for people. This one emails the offer and then waits for the customer to accept it." |
| 2 | Wait ~13 seconds | Hood header turns amber: **WAITING FOR THE CUSTOMER** | "They might answer in a minute. They might answer in three weeks. So let's take away the thing that's waiting." |
| 3 | Switch to the terminal, press Enter on `./scripts/reschedule.sh orchestrator 20` | "killing orchestrator" in the terminal | "That was the orchestrator. Not an agent. The brain." |
| 4 | Switch back to the dashboard | Orchestrator pill is red for about 25 seconds | "Nothing is holding this workflow in memory. Nothing ever was. It is a row in a database." *[Let the red pill sit. Talk through it.]* |
| 5 | When the pill turns green, click **Customer accepts** | Events: "customer accepted …"; header goes to **delivered**, 7 model calls | "The customer says yes." |
| 6 | Point at the last hood row | every step grey including `customer accepts`, only `▶ confirm` green | "It picked up exactly where it was. Seven model calls. It never re-did a thing." |

- **If Customer accepts does nothing:** the orchestrator wasn't back yet. Wait for the green pill and click again.
- Then go to PowerPoint, slide 13, "A crash became a delay, not an incident", then slide 14.

### Moment 5 — the trace (~2 min)

*[From slide 14, "A name instead of a secret". Switch to the browser, Zipkin tab.]*

| | Do | You should see | Say |
|---|---|---|---|
| 1 | Add the filter `serviceName` = `orchestrator`, add `spanName` = `create_orchestration||researchbriefworkflow`, click **Run Query** | A short list of traces | "Every one of those runs left a trace. Nobody wrote tracing code." |
| 2 | Open the one from Moment 2 (about 48 spans, four services) | A waterfall: workflow, activities, calls into each agent | "One trace. The workflow, every step, every call into every agent." |
| 3 | Scroll to the red spans and the `timer` spans | Red = failed attempts; `timer` = waiting to retry | "And here is the kill. These are the attempts that failed while the writer was dead, and these are the waits between retries. This is your audit trail of what the fleet did, and when it was hurt." |

- The span-name filter matters: without it the list is full of one-span traces from the dashboard polling.
- **Rehearse the Zipkin clicks before the session.** I verified the trace through Zipkin's API, not by clicking through its UI.

### Moment 6a — start the scoreboard (~1 min)

*[Straight on from the trace. Switch to the dashboard tab.]*

| | Do | You should see | Say |
|---|---|---|---|
| 1 | Click **Reset** | All numbers zero | "One run proves nothing. So let's be unfair to both of them." |
| 2 | Click **30 ticket holders** | Both panels show 0/30 and start counting | "Thirty ticket holders, on each fleet." |
| 3 | Click **Chaos** | Button turns red: **Chaos ON**; pills start flashing red | "And this kills a random agent every few seconds. We'll let it run." |
| 4 | Switch to PowerPoint, slide 15, "What changes is YAML, not code" | | Continue with the slide notes. |

### Moment 6b — read the scoreboard (~3 min)

*[From slide 18, the scoreboard divider. Switch to the dashboard.]*

| | Do | You should see | Say |
|---|---|---|---|
| 1 | Click **Chaos** to turn it off | Button back to grey; pills settle to green | |
| 2 | Read the naive panel aloud, left to right | See "What to expect" below | "Naive: … of thirty customers served. … left with nothing. … model calls per customer. And … wrong emails — people offered something that never came." |
| 3 | Read the Dapr panel aloud | 30/30, 0 lost, 0 wrong emails | "Dapr: thirty of thirty. Nobody left out. No wrong emails." |
| 4 | Point at Dapr's calls per customer | A number above 7, in amber | "And look at this. Not seven. That's not a bug, and I'm not going to hide it. It paid again for whatever was in flight each time something died. It never paid again for anything that was finished." |
| 5 | Switch to PowerPoint, slide 19, "You already know how to build this." | | Close. |

- **If runs are still going** when you come back: read what is there and say "still working through it — and notice which side is still losing people."
- **Chaos kills agents only**, never the orchestrator. That is deliberate: an orchestrator kill makes the
  Dapr fleet re-pay every call in flight at once, and in rehearsal a run that happened to hit the
  orchestrator six times pushed Dapr to 28 calls per customer. If someone asks, say so; Moment 4 is where
  the orchestrator dies.
- **What to expect** is filled in below from rehearsal runs. Your numbers will differ every time; chaos is random. Read the screen, not this page.

Three rehearsal runs at these exact settings (4-second steps, chaos killing a random agent about
every 8 seconds, roughly two minutes each):

| Run | Naive delivered | Naive lost | Naive calls per customer | Naive wrong emails | Dapr delivered | Dapr calls per customer | Dapr wrong emails |
|---|---|---|---|---|---|---|---|
| 1 | 11 / 30 | 19 | 28.7 | 11 | 30 / 30 | 7.6 | 0 |
| 2 | 13 / 30 | 17 | 24.0 | 5 | 30 / 30 | 9.7 | 0 |
| 3 | 26 / 30 | 4 | 10.2 | 0 | 30 / 30 | 9.0 | 0 |

Dapr was 30 of 30 with no wrong emails every time. The naive result swings a lot from run to run.

---

## Part 4 — If something goes wrong

| What you see | What to do |
|---|---|
| A pill stays red for more than ten seconds | In the visible terminal: `./scripts/reschedule.sh <orchestrator|planner|researcher|writer>` |
| The dashboard page is blank or frozen | Reload the tab. If still dead, restart everything (below) |
| Numbers look wrong from an earlier run | **Reset**. It clears numbers only; it does not touch processes |
| A Dapr run sits at "running" forever | Check all four pills are green, then wait 10 seconds: retries back off up to 5 seconds |
| Anything you can't explain in 15 seconds | Stop. "Let me show you the recording of this." Play the fallback and narrate the same lines |

**Restart everything** (about 25 seconds):
```bash
dapr stop -f dapr.yaml ; pkill -f "AgentFleet\."
REASONER_DELAY_MS=4000 dapr run -f dapr.yaml
```
Workflows that were in flight resume by themselves after a restart. The dashboard's numbers do not
survive it — they live in memory, on purpose.

**Two things to know about killing from the terminal**
- `./scripts/reschedule.sh writer` restarts an agent with an 8-second step delay unless you prefix it
  with `REASONER_DELAY_MS=4000`. Clicking a pill always uses the delay the fleet was started with.
  For the orchestrator it makes no difference.
- The second argument is how long the process stays down: `./scripts/reschedule.sh orchestrator 20`.

## Part 5 — Afterwards

```bash
dapr stop -f dapr.yaml ; pkill -f "AgentFleet\."
```
