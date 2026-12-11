using AgentFleet.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// The seam to the model. Stub today; Foundry + Managed Identity later (same interface).
builder.Services.AddSingleton<IReasoner>(_ => new StubReasoner("planner"));

var app = builder.Build();
app.MapDefaultEndpoints();

// Planner agent: decide which checks this ticket holder's case needs.
app.MapPost("/plan", async (PlanRequest req, IReasoner reasoner, CancellationToken ct) =>
{
    const string system = "A concert was cancelled. Decide what must be checked before we can make this ticket holder an offer.";
    await reasoner.CompleteAsync(system, req.Topic, req.Tag, "plan", ct);

    // Deterministic decomposition keeps the demo legible and stable on stage.
    var subtopics = new[]
    {
        "order and payment history",
        "alternative dates for the same tour",
        "refund policy for this ticket type",
        "fraud and chargeback check",
    };
    return Results.Ok(new ResearchPlan(req.Topic, subtopics));
});

app.Run();
