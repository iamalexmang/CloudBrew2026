using AgentFleet.Orchestrator;
using AgentFleet.Shared;
using Dapr.Workflow;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

builder.Services.AddDaprClient();
builder.Services.AddDaprWorkflow(options =>
{
    options.RegisterWorkflow<ResearchBriefWorkflow>();
    options.RegisterActivity<PlanActivity>();
    options.RegisterActivity<ResearchActivity>();
    options.RegisterActivity<WriteActivity>();
    options.RegisterActivity<NotifyActivity>();
    options.RegisterActivity<FinalizeActivity>();
});

var app = builder.Build();
app.MapDefaultEndpoints();

// The "before": same fleet, no runtime underneath it. See NaiveFleet.cs.
app.MapPost("/naive/briefs", async (ResearchRequest request) => Results.Ok(await NaiveFleet.Run(request)));

// Kick off a durable research brief. The instance id comes from the caller's request id, so
// asking twice for the same request starts one workflow, not two.
app.MapPost("/briefs", async (ResearchRequest request, DaprWorkflowClient wf) =>
{
    var instanceId = $"brief-{request.RequestId ?? Guid.NewGuid().ToString("N")}";
    try
    {
        await wf.ScheduleNewWorkflowAsync(nameof(ResearchBriefWorkflow), instanceId, request);
    }
    catch when (request.RequestId is not null)
    {
        // Already started by an earlier attempt? Then this call has nothing left to do.
        var existing = await wf.GetWorkflowStateAsync(instanceId, getInputsAndOutputs: false);
        if (existing is null || !existing.Exists) throw;
    }
    return Results.Accepted($"/briefs/{instanceId}", new { instanceId });
});

// The human in the loop: deliver the approval the workflow is waiting for.
app.MapPost("/briefs/{id}/approve", async (string id, DaprWorkflowClient wf) =>
{
    await wf.RaiseEventAsync(id, "approval", true);
    return Results.Accepted();
});

// Poll workflow state. While running, shows status; when complete, returns the brief.
app.MapGet("/briefs/{id}", async (string id, DaprWorkflowClient wf) =>
{
    var state = await wf.GetWorkflowStateAsync(id, getInputsAndOutputs: true);
    if (state is null || !state.Exists)
        return Results.NotFound(new { id, message = "no such workflow instance" });

    object? output = state.IsWorkflowCompleted ? state.ReadOutputAs<Brief>() : null;
    return Results.Ok(new
    {
        id,
        status = state.RuntimeStatus.ToString(),
        createdAt = state.CreatedAt,
        lastUpdatedAt = state.LastUpdatedAt,
        brief = output,
    });
});

app.Run();
