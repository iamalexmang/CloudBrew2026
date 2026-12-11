using System.Collections.Concurrent;
using AgentFleet.Shared;
using Dapr.Client;
using Dapr.Workflow;

namespace AgentFleet.Orchestrator;

// Activities are the only place the workflow touches the outside world. Each one calls an
// agent through Dapr *service invocation* (HttpClient -> local sidecar -> mTLS -> remote
// sidecar -> agent). No hostnames, no ports, no credentials — just the agent's app-id.
// If the target agent is down the call throws; the workflow's retry policy then
// reschedules the activity, and durable state means nothing already done is lost.

public static class Agents
{
    private static readonly ConcurrentDictionary<string, HttpClient> Clients = new();

    public static async Task<TOut> Call<TIn, TOut>(string appId, string method, TIn input)
    {
        var http = Clients.GetOrAdd(appId, id => DaprClient.CreateInvokeHttpClient(id));
        using var response = await http.PostAsJsonAsync(method, input);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TOut>())!;
    }
}

public sealed class PlanActivity : WorkflowActivity<PlanRequest, ResearchPlan>
{
    public override Task<ResearchPlan> RunAsync(WorkflowActivityContext context, PlanRequest input)
        => Agents.Call<PlanRequest, ResearchPlan>(AppIds.Planner, "plan", input);
}

public sealed class ResearchActivity : WorkflowActivity<ResearchTask, ResearchFinding>
{
    public override Task<ResearchFinding> RunAsync(WorkflowActivityContext context, ResearchTask input)
        => Agents.Call<ResearchTask, ResearchFinding>(AppIds.Researcher, "research", input);
}

public sealed class WriteActivity : WorkflowActivity<WriteRequest, WrittenBrief>
{
    public override Task<WrittenBrief> RunAsync(WorkflowActivityContext context, WriteRequest input)
        => Agents.Call<WriteRequest, WrittenBrief>(AppIds.Writer, "write", input);
}

public sealed class FinalizeActivity : WorkflowActivity<FinalizeRequest, WrittenBrief>
{
    public override Task<WrittenBrief> RunAsync(WorkflowActivityContext context, FinalizeRequest input)
        => Agents.Call<FinalizeRequest, WrittenBrief>(AppIds.Writer, "finalize", input);
}

/// <summary>
/// The side effect. Activities are at-least-once: if we die after the mail server accepted
/// the email but before Dapr recorded the result, this runs again. The workflow instance id
/// is stable across every retry and restart, so it is the idempotency key.
/// </summary>
public sealed class NotifyActivity : WorkflowActivity<NotifyRequest, bool>
{
    private static readonly HttpClient Mail = new() { BaseAddress = new Uri(World.Url) };

    public override async Task<bool> RunAsync(WorkflowActivityContext context, NotifyRequest input)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mail") { Content = JsonContent.Create(input) };
        request.Headers.Add("Idempotency-Key", context.InstanceId);
        using var response = await Mail.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return true;
    }
}
