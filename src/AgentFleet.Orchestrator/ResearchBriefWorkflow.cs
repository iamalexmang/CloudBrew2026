using AgentFleet.Shared;
using Dapr.Workflow;

namespace AgentFleet.Orchestrator;

/// <summary>
/// The scenario: a concert is cancelled and every ticket holder needs an offer (refund or
/// exchange). Plan the checks -> run them in parallel -> draft the offer -> email it ->
/// wait for the customer to accept -> confirm.
///
/// The deterministic spine. Dapr persists every completed step to the state store. If the
/// host or an agent dies, this method simply runs again from the top — but every step that
/// already finished returns instantly from history instead of calling the agent again.
/// The code runs again; the world doesn't.
/// </summary>
public sealed class ResearchBriefWorkflow : Workflow<ResearchRequest, Brief>
{
    // Patient retry: an agent that was killed has time to be rescheduled.
    private static readonly WorkflowTaskOptions Resilient = new()
    {
        RetryPolicy = new WorkflowRetryPolicy(
            maxNumberOfAttempts: 100,
            firstRetryInterval: TimeSpan.FromSeconds(1),
            backoffCoefficient: 1.5,
            maxRetryInterval: TimeSpan.FromSeconds(5)),
    };

    public override async Task<Brief> RunAsync(WorkflowContext context, ResearchRequest input)
    {
        var requestId = input.RequestId ?? context.InstanceId;
        var tag = $"dapr:{requestId}";
        Hood.Mark(context, "start");

        // 1. Plan: one agent decomposes the topic.
        var plan = await context.CallActivityAsync<ResearchPlan>(
            nameof(PlanActivity), new PlanRequest(input.Topic, tag), Resilient);
        Hood.Mark(context, "plan");

        // 2. Fan out: a researcher per subtopic, in parallel.
        var findings = await Task.WhenAll(plan.Subtopics.Select(st =>
            context.CallActivityAsync<ResearchFinding>(
                nameof(ResearchActivity), new ResearchTask(input.Topic, st, tag), Resilient)));
        Hood.Mark(context, findings.Length + " checks");

        // 3. Fan in: the writer drafts the brief.
        var draft = await context.CallActivityAsync<WrittenBrief>(
            nameof(WriteActivity), new WriteRequest(input.Topic, findings, tag), Resilient);
        Hood.Mark(context, "draft offer");

        // 4. Side effect: email the draft to the customer. Must happen once.
        await context.CallActivityAsync<bool>(
            nameof(NotifyActivity), new NotifyRequest(requestId, "dapr", input.Topic), Resilient);
        Hood.Mark(context, "email offer");

        // 5. Optionally wait for a human — minutes or days, holding no thread and no memory.
        if (input.RequireApproval)
        {
            await context.WaitForExternalEventAsync<bool>("approval");
            Hood.Mark(context, "customer accepts");
        }

        // 6. Final polish.
        var final = await context.CallActivityAsync<WrittenBrief>(
            nameof(FinalizeActivity), new FinalizeRequest(input.Topic, draft.Markdown, tag), Resilient);
        Hood.Mark(context, "confirm");

        return new Brief(input.Topic, final.Markdown, plan.Subtopics);
    }
}

/// <summary>
/// DEMO INSTRUMENTATION ONLY — tells the dashboard, on every pass through the workflow,
/// whether a step was replayed from history or just executed. Never do I/O from workflow
/// code in production; it is fire-and-forget here precisely so it cannot affect the result.
/// </summary>
public static class Hood
{
    private static readonly HttpClient Http = new() { BaseAddress = new Uri(World.Url), Timeout = TimeSpan.FromSeconds(2) };

    public static void Mark(WorkflowContext context, string step)
    {
        var mark = new { instance = context.InstanceId, step, replayed = context.IsReplaying, ticks = DateTime.UtcNow.Ticks };
        _ = Http.PostAsJsonAsync("/hood", mark).ContinueWith(t => _ = t.Exception);
    }
}
