namespace AgentFleet.Shared;

/// <summary>Contracts exchanged between the orchestrator workflow and the agent fleet.</summary>

// --- Workflow input/output ---
public record ResearchRequest(string Topic, string? RequestId = null, bool RequireApproval = false);

public record Brief(string Topic, string Markdown, IReadOnlyList<string> Subtopics);

// Tag ("naive:req-7" / "dapr:req-7") only labels model calls on the dashboard meter.

// --- Planner agent ---
public record PlanRequest(string Topic, string Tag = "");
public record ResearchPlan(string Topic, IReadOnlyList<string> Subtopics);

// --- Researcher agent ---
public record ResearchTask(string Topic, string Subtopic, string Tag = "");
public record ResearchFinding(string Subtopic, string Content, string AgentInstance);

// --- Writer agent ---
public record WriteRequest(string Topic, IReadOnlyList<ResearchFinding> Findings, string Tag = "");
public record FinalizeRequest(string Topic, string Draft, string Tag = "");
public record WrittenBrief(string Markdown);

// --- The side effect: an email to the customer (sent to the dashboard's fake mail server) ---
public record NotifyRequest(string RequestId, string Mode, string Topic);

/// <summary>
/// Dapr app-ids. Service invocation resolves these via the sidecar — no hardcoded
/// hostnames, ports, or credentials anywhere in the codebase.
/// </summary>
public static class AppIds
{
    public const string Planner = "planner-agent";
    public const string Researcher = "researcher-agent";
    public const string Writer = "writer-agent";
    public const string Orchestrator = "orchestrator";
}

/// <summary>The outside world for the demo: model-call meter + fake mail server (the dashboard app).</summary>
public static class World
{
    public static readonly string Url = Environment.GetEnvironmentVariable("WORLD_URL") ?? "http://localhost:5199";
}
