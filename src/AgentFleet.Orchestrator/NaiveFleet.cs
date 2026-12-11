using AgentFleet.Shared;

namespace AgentFleet.Orchestrator;

/// <summary>
/// THE "BEFORE". The same fleet, wired the way most fleets are wired today.
/// Same agents, same steps, same email — three familiar sins.
/// </summary>
public static class NaiveFleet
{
    // Sin 1: hardcoded endpoints.
    private const string Planner = "http://localhost:5101";
    private const string Researcher = "http://localhost:5102";
    private const string Writer = "http://localhost:5103";

    // Sin 2: one shared API key for every agent, living in source.
    private static readonly HttpClient Http = new()
    {
        DefaultRequestHeaders = { { "X-Api-Key", "sk-fleet-shared-key-do-not-commit" } },
    };

    // Sin 3: the whole run lives in this method's local variables. If this process — or any
    // agent it is waiting on — dies, everything already paid for is gone.
    public static async Task<Brief> Run(ResearchRequest input)
    {
        var requestId = input.RequestId ?? Guid.NewGuid().ToString("N");
        var tag = $"naive:{requestId}";

        var plan = await Post<ResearchPlan>($"{Planner}/plan", new PlanRequest(input.Topic, tag));

        var findings = await Task.WhenAll(plan.Subtopics.Select(st =>
            Post<ResearchFinding>($"{Researcher}/research", new ResearchTask(input.Topic, st, tag))));

        var draft = await Post<WrittenBrief>($"{Writer}/write", new WriteRequest(input.Topic, findings, tag));

        await Http.PostAsJsonAsync($"{World.Url}/mail", new NotifyRequest(requestId, "naive", input.Topic));

        var final = await Post<WrittenBrief>($"{Writer}/finalize", new FinalizeRequest(input.Topic, draft.Markdown, tag));

        return new Brief(input.Topic, final.Markdown, plan.Subtopics);
    }

    private static async Task<T> Post<T>(string url, object body)
    {
        using var response = await Http.PostAsJsonAsync(url, body);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
}
