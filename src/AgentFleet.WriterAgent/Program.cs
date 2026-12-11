using System.Text;
using AgentFleet.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

builder.Services.AddSingleton<IReasoner>(_ => new StubReasoner("writer"));

var app = builder.Build();
app.MapDefaultEndpoints();

// Writer agent: compose all findings into a single markdown brief.
app.MapPost("/write", async (WriteRequest req, IReasoner reasoner, CancellationToken ct) =>
{
    const string system = "Write the ticket holder an offer: refund or exchange, based on the findings.";
    await reasoner.CompleteAsync(system, req.Topic, req.Tag, "draft", ct);

    var sb = new StringBuilder();
    sb.AppendLine($"# Brief: {req.Topic}").AppendLine();
    foreach (var f in req.Findings)
    {
        sb.AppendLine($"## {f.Subtopic}");
        sb.AppendLine(f.Content);
        sb.AppendLine($"_researched by {f.AgentInstance}_").AppendLine();
    }
    return Results.Ok(new WrittenBrief(sb.ToString()));
});

// Final polish after the customer has seen (and maybe approved) the draft.
app.MapPost("/finalize", async (FinalizeRequest req, IReasoner reasoner, CancellationToken ct) =>
{
    await reasoner.CompleteAsync("The customer accepted. Write the confirmation.", req.Topic, req.Tag, "finalize", ct);
    return Results.Ok(new WrittenBrief(req.Draft + "\n_final_\n"));
});

app.Run();
