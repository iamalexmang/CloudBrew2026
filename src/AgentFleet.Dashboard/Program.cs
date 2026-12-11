using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;
using AgentFleet.Shared;

// The stage dashboard, and "the outside world" for the demo: it counts model calls, plays
// the mail server, drives runs against both fleets, and kills things on request.
// It is deliberately NOT part of the fleet: nothing here is durable, and chaos never kills it.
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

const string Orchestrator = "http://localhost:5100";
const int CallsPerBrief = 7; // plan 1 + research 4 + draft 1 + finalize 1
var fleet = new (string Name, int Port)[] { ("orchestrator", 5100), ("planner", 5101), ("researcher", 5102), ("writer", 5103) };
var script = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "../../scripts/reschedule.sh"));

var gate = new object();
var runs = new List<Run>();
var calls = new Dictionary<string, int>();   // "mode:requestId" -> model calls
var mails = new Dictionary<string, int>();   // "mode:requestId" -> emails delivered
var seenKeys = new HashSet<string>();
var lastHit = new Dictionary<string, (string Agent, string Step, DateTime At)>(); // "mode:requestId" -> latest model call
var busyUntil = new Dictionary<string, DateTime>();                              // agent -> thinking until
var stepTime = TimeSpan.FromMilliseconds(int.TryParse(Environment.GetEnvironmentVariable("REASONER_DELAY_MS"), out var delayMs) ? delayMs : 700);
var hood = new List<HoodMark>();
var events = new List<string>();
var up = fleet.ToDictionary(a => a.Name, _ => false);
var deduped = 0;
var counter = 0;
CancellationTokenSource? chaos = null;
// No trace headers from the dashboard: its unsampled request context would otherwise tell
// the fleet not to record the workflow's trace.
var http = new HttpClient(new SocketsHttpHandler { ActivityHeadersPropagator = null }) { Timeout = TimeSpan.FromSeconds(120) };
var limits = new Dictionary<string, SemaphoreSlim> { ["naive"] = new(8), ["dapr"] = new(8) };

void Log(string text) { lock (gate) { events.Insert(0, $"{DateTime.Now:HH:mm:ss}  {text}"); if (events.Count > 14) events.RemoveAt(14); } }

void Kill(string name, int secondsDown = 2)
{
    Log($"killed {name}");
    Process.Start("bash", [script, name, secondsDown.ToString()]);
}

// Is each fleet process listening? Drives the pills at the top of the dashboard.
_ = Task.Run(async () =>
{
    while (true)
    {
        foreach (var (name, port) in fleet)
        {
            var ok = false;
            try { using var c = new TcpClient(); await c.ConnectAsync("localhost", port).WaitAsync(TimeSpan.FromMilliseconds(300)); ok = true; } catch { }
            lock (gate) up[name] = ok;
        }
        await Task.Delay(400);
    }
});

// --- the outside world -------------------------------------------------------------------
app.MapPost("/meter", (MeterHit hit) =>
{
    lock (gate)
    {
        calls[hit.Tag] = calls.GetValueOrDefault(hit.Tag) + 1;
        lastHit[hit.Tag] = (hit.Agent, hit.Step, DateTime.UtcNow);
        busyUntil[hit.Agent] = DateTime.UtcNow + stepTime;
    }
});

app.MapPost("/mail", (NotifyRequest mail, HttpRequest request) =>
{
    var key = request.Headers["Idempotency-Key"].ToString();
    lock (gate)
    {
        if (key.Length > 0 && !seenKeys.Add(key)) { deduped++; return; } // same key: not delivered twice
        var id = $"{mail.Mode}:{mail.RequestId}";
        mails[id] = mails.GetValueOrDefault(id) + 1;
    }
});

app.MapPost("/hood", (HoodMark mark) => { lock (gate) hood.Add(mark); });

// --- driving runs ------------------------------------------------------------------------
async Task RunNaive(Run run)
{
    await limits["naive"].WaitAsync();
    try
    {
        await Task.Delay(Random.Shared.Next(2000)); // stagger starts
        // The caller does what callers do: on failure, try the whole thing again.
        for (run.Attempts = 1; run.Attempts <= 3; run.Attempts++)
        {
            try
            {
                using var r = await http.PostAsJsonAsync($"{Orchestrator}/naive/briefs", new ResearchRequest($"Cancelled concert, ticket order {run.Id}", run.Id));
                if (r.IsSuccessStatusCode) { run.Status = "delivered"; return; }
            }
            catch { }
            await Task.Delay(3000);
        }
        run.Attempts = 3;
        run.Status = "lost";
    }
    finally { limits["naive"].Release(); }
}

async Task RunDapr(Run run)
{
    await limits["dapr"].WaitAsync();
    try
    {
        await Task.Delay(Random.Shared.Next(2000)); // stagger starts
        var request = new ResearchRequest($"Cancelled concert, ticket order {run.Id}", run.Id, run.Approval);
        for (run.Attempts = 1; ; run.Attempts++) // starting is idempotent, so asking again is safe
        {
            try { using var r = await http.PostAsJsonAsync($"{Orchestrator}/briefs", request); if (r.IsSuccessStatusCode) break; } catch { }
            await Task.Delay(1000);
        }
        while (true)
        {
            await Task.Delay(700);
            try
            {
                using var doc = JsonDocument.Parse(await http.GetStringAsync($"{Orchestrator}/briefs/brief-{run.Id}"));
                var status = doc.RootElement.GetProperty("status").GetString();
                if (status == "Completed") { run.Status = "delivered"; return; }
                if (status is "Failed" or "Terminated") { run.Status = "lost"; return; }
            }
            catch { } // orchestrator is down; the workflow is not
        }
    }
    finally { limits["dapr"].Release(); }
}

app.MapPost("/run", (RunCmd cmd) =>
{
    var modes = cmd.Mode == "both" ? new[] { "naive", "dapr" } : [cmd.Mode];
    lock (gate)
        for (var i = 0; i < cmd.N; i++)
        {
            var id = $"{DateTime.Now:HHmmss}-{++counter}";
            foreach (var mode in modes)
            {
                var run = new Run(mode, id, cmd.Approval && mode == "dapr");
                runs.Add(run);
                _ = mode == "naive" ? RunNaive(run) : RunDapr(run);
            }
        }
    Log($"started {cmd.N} × {cmd.Mode}{(cmd.Approval ? " (waits for the customer)" : "")}");
});

app.MapPost("/approve", async () =>
{
    Run? run;
    lock (gate) run = runs.LastOrDefault(r => r is { Approval: true, Approved: false });
    if (run is null) return Results.NotFound();
    using var r = await http.PostAsync($"{Orchestrator}/briefs/brief-{run.Id}/approve", null);
    if (!r.IsSuccessStatusCode) return Results.StatusCode(502);
    run.Approved = true;
    Log($"customer accepted {run.Id}");
    return Results.Ok();
});

// --- breaking things ---------------------------------------------------------------------
app.MapPost("/kill/{name}", (string name) => Kill(name));

app.MapPost("/chaos/{state}", (string state, int? every) =>
{
    chaos?.Cancel();
    chaos = null;
    if (state != "on") { Log("chaos off"); return; }
    var cts = chaos = new CancellationTokenSource();
    Log("chaos ON");
    _ = Task.Run(async () =>
    {
        while (!cts.IsCancellationRequested)
        {
            // Agents only. Killing the orchestrator is its own moment in the demo; under chaos it makes
            // the Dapr fleet re-pay every in-flight call at once, which turns the result into a dice roll.
            Kill(fleet[Random.Shared.Next(1, fleet.Length)].Name);
            // Jittered, so kills do not line up with step boundaries.
            await Task.Delay(TimeSpan.FromSeconds((every ?? 8) * (0.5 + Random.Shared.NextDouble())));
        }
    });
});

app.MapPost("/reset", () => { lock (gate) { runs.Clear(); calls.Clear(); mails.Clear(); hood.Clear(); events.Clear(); lastHit.Clear(); deduped = 0; } });

// --- what the page polls -----------------------------------------------------------------
app.MapGet("/state", () =>
{
    lock (gate)
    {
        object Side(string mode)
        {
            var mine = runs.Where(r => r.Mode == mode).ToList();

            // What the latest run of this fleet is doing right now, in words.
            string? now = null;
            if (mine.LastOrDefault() is { Status: "running" } last)
            {
                var emailed = mails.ContainsKey($"{mode}:{last.Id}");
                now = !lastHit.TryGetValue($"{mode}:{last.Id}", out var hit) ? "starting…"
                    : DateTime.UtcNow - hit.At > stepTime + TimeSpan.FromSeconds(1)
                        ? (last is { Approval: true, Approved: false } && emailed ? "waiting for the customer to accept" : "nothing is running — waiting to retry")
                    : hit.Step switch
                    {
                        "plan" => "planner is deciding what to check",
                        "research" => "researchers: order · other dates · refund policy · fraud",
                        "draft" => "writer is drafting the offer",
                        "finalize" => "writer is confirming — the offer email has already gone out",
                        _ => hit.Agent,
                    };
            }
            var delivered = mine.Count(r => r.Status == "delivered");
            var modelCalls = calls.Where(c => c.Key.StartsWith(mode + ":")).Sum(c => c.Value);
            var sent = mails.Where(m => m.Key.StartsWith(mode + ":")).ToList();
            return new
            {
                now,
                total = mine.Count,
                delivered,
                lost = mine.Count(r => r.Status == "lost"),
                running = mine.Count(r => r.Status == "running"),
                modelCalls,
                perBrief = delivered == 0 ? (double?)null : Math.Round(modelCalls / (double)delivered, 1),
                emails = sent.Sum(m => m.Value),
                duplicates = sent.Sum(m => Math.Max(0, m.Value - 1)),
                // the customer was emailed about a brief that never arrived
                orphaned = mine.Where(r => r.Status == "lost").Sum(r => Math.Min(1, mails.GetValueOrDefault($"{mode}:{r.Id}"))),
            };
        }

        // Under the hood: every pass through the latest Dapr workflow, step by step.
        var latest = runs.LastOrDefault(r => r.Mode == "dapr");
        var passes = new List<List<object>>();
        if (latest is not null)
            foreach (var mark in hood.Where(h => h.Instance == $"brief-{latest.Id}").OrderBy(h => h.Ticks))
            {
                if (mark.Step == "start") { passes.Add([]); continue; }
                if (passes.Count == 0) passes.Add([]);
                passes[^1].Add(new { step = mark.Step, replayed = mark.Replayed });
            }

        return new
        {
            fleet = fleet.Select(a => new { name = a.Name, up = up[a.Name], working = up[a.Name] && busyUntil.GetValueOrDefault(a.Name) > DateTime.UtcNow }),
            chaos = chaos is not null,
            ideal = CallsPerBrief,
            naive = Side("naive"),
            dapr = Side("dapr"),
            deduped,
            hood = latest is null ? null : new
            {
                id = latest.Id,
                status = latest.Status,
                waiting = latest is { Approval: true, Approved: false, Status: "running" } && mails.ContainsKey($"dapr:{latest.Id}"),
                modelCalls = calls.GetValueOrDefault($"dapr:{latest.Id}"),
                passes,
            },
            events,
        };
    }
});

app.Run();

record MeterHit(string Tag, string Agent, string Step = "");
record HoodMark(string Instance, string Step, bool Replayed, long Ticks);
record RunCmd(string Mode, int N = 1, bool Approval = false);

class Run(string mode, string id, bool approval)
{
    public string Mode => mode;
    public string Id => id;
    public bool Approval => approval;
    public bool Approved { get; set; }
    public string Status { get; set; } = "running";
    public int Attempts { get; set; }
}
