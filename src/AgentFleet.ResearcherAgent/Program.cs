using AgentFleet.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

builder.Services.AddSingleton<IReasoner>(_ => new StubReasoner("researcher"));

var app = builder.Build();
app.MapDefaultEndpoints();

// Each instance reports who it is, so when one is killed mid-workflow and the task is
// retried, the audience can see the finding come back from a *different* instance.
var instanceId = Environment.GetEnvironmentVariable("HOSTNAME") // pod name on AKS
                 ?? $"{Environment.MachineName}:{Environment.ProcessId}";

// Researcher agent: investigate one subtopic. This is the agent we kill on stage.
app.MapPost("/research", async (ResearchTask task, IReasoner reasoner, ILogger<Program> log, CancellationToken ct) =>
{
    log.LogInformation("Researcher {Instance} investigating: {Subtopic}", instanceId, task.Subtopic);
    const string system = "You are a case researcher. Report what you found for this one check, in 2-3 sentences.";
    var content = await reasoner.CompleteAsync(system, task.Subtopic, task.Tag, "research", ct);
    return Results.Ok(new ResearchFinding(task.Subtopic, content, instanceId));
});

app.Run();
