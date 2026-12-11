using System.Net.Http.Json;

namespace AgentFleet.Shared;

/// <summary>
/// The single seam between agent logic and the model. Agents depend only on this.
/// Backed by <see cref="StubReasoner"/> (offline, deterministic); a Foundry-backed
/// implementation with Managed Identity registers here and nothing else changes.
/// </summary>
public interface IReasoner
{
    Task<string> CompleteAsync(string systemPrompt, string userPrompt, string tag = "", string step = "", CancellationToken ct = default);
}

/// <summary>
/// Deterministic, dependency-free reasoner. Every call is reported to the dashboard meter
/// *before* the "thinking" delay — like a real model, you pay even if you die mid-call.
/// REASONER_DELAY_MS stretches each step so there is a window to kill things on stage.
/// </summary>
public sealed class StubReasoner(string agent) : IReasoner
{
    private static readonly HttpClient Meter = new() { BaseAddress = new Uri(World.Url), Timeout = TimeSpan.FromSeconds(2) };
    private readonly TimeSpan _thinkTime = TimeSpan.FromMilliseconds(
        int.TryParse(Environment.GetEnvironmentVariable("REASONER_DELAY_MS"), out var ms) ? ms : 700);

    public async Task<string> CompleteAsync(string systemPrompt, string userPrompt, string tag = "", string step = "", CancellationToken ct = default)
    {
        try { await Meter.PostAsJsonAsync("/meter", new { tag, agent, step }, ct); } catch { /* meter is optional */ }
        await Task.Delay(_thinkTime, ct);
        return $"[stub-reasoning] {userPrompt}";
    }
}
