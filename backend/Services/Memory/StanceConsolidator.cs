using System.Globalization;
using System.Text.Json;
using PartyTown.Grains.Generation;
using PartyTown.World.Self;

namespace PartyTown.Services.Memory;

public interface IStanceConsolidator
{
    Task<IReadOnlyList<StanceProposal>> ProposeStancesAsync(
        ConsolidationSubject subject,
        IReadOnlyList<ConsolidationRosterEntry> roster,
        IReadOnlyList<UnconsolidatedRecollection> recollections,
        IReadOnlyList<StanceRecord> currentStances,
        CancellationToken cancellationToken);
}

public sealed class StanceConsolidator(IGrainFactory grains, ILogger<StanceConsolidator> logger)
    : IStanceConsolidator
{
    private const int MaxProposalsPerRun = 5;
    private const int MaxReasoningChars = 600;
    private const int MaxBioChars = 1500;

    public async Task<IReadOnlyList<StanceProposal>> ProposeStancesAsync(
        ConsolidationSubject subject,
        IReadOnlyList<ConsolidationRosterEntry> roster,
        IReadOnlyList<UnconsolidatedRecollection> recollections,
        IReadOnlyList<StanceRecord> currentStances,
        CancellationToken cancellationToken)
    {
        if (recollections.Count == 0)
        {
            return Array.Empty<StanceProposal>();
        }

        var (endpoint, complexity) = await RouteAsync(subject.PersonaId, cancellationToken);

        var nameById = roster.ToDictionary(r => r.PersonaId, r => r.Name);
        var rosterBlock = roster.Count == 0
            ? "(nobody else)"
            : string.Join("\n", roster.Select(r => $"- {r.Name}"));

        var stanceBlock = currentStances.Count == 0
            ? "(none yet)"
            : string.Join("\n", currentStances.Select(s =>
                $"- [toward {StanceTargetLabel(s, subject, nameById)}, valence {s.Valence.ToString("+0.0#;-0.0#", CultureInfo.InvariantCulture)}] {s.Reasoning}"));

        var memoryBlock = string.Join("\n", recollections.Select(r =>
            $"- (weight {r.Weight.ToString("0.0#", CultureInfo.InvariantCulture)}) {r.Snippet}"));

        var system = $$"""
You are the overnight consolidation pass for a roleplay persona's memory: you decide which beliefs crystallised out of their recent experiences, the way sleep turns a day's moments into how someone feels about people and things.

Output STRICT JSON with this shape:
{
  "stances": [
    {"target_kind": "participant" | "concept" | "self", "target": "<name>", "valence": <number -1.0..1.0>, "reasoning": "<second person, max 40 words>"},
    ...
  ]
}

Rules:
- Propose a stance ONLY where the new memories genuinely support a belief forming or shifting. Most runs should propose 0-2 stances; an empty array is a perfectly good answer.
- Let what gets to them shape which beliefs crystallise, but never quote or paraphrase that note or label the person. The evidence must come from the memories.
- Do NOT restate a current stance unless the new memories meaningfully change its valence or reasoning.
- target_kind "participant": target MUST be one of the roster names, verbatim. "concept": target is a short topic tag (one or two lowercase words). "self": a belief about themselves — target is ignored.
- valence: how they feel about the target. -1 hostile, 0 neutral, +1 warm.
- reasoning: second person, addressed to the persona, grounded in what they experienced ("Vlad exaggerates — you've watched him inflate three stories").
- At most {{MaxProposalsPerRun}} stances.

Output ONLY the JSON object. No prose, no code fences.
""";

        var user = $"""
{SubjectState(subject)}

Others they know:
{rosterBlock}

Where they currently stand:
{stanceBlock}

New memories to sleep on (oldest first, weight = how much it stuck):
{memoryBlock}
""";

        var job = new LlmGenerationJob
        {
            Messages = new List<LlmChatMessage>
            {
                new() { Role = "system", Content = system },
                new() { Role = "user", Content = user },
            },
            JobComplexity = complexity,
        };

        string raw;
        try
        {
            raw = await endpoint.CompleteOneShotAsync(job, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "StanceConsolidator: proposal call failed for persona {PersonaId}", subject.PersonaId);
            throw;
        }

        var json = LlmJson.TryRepairObject(raw ?? "");
        if (json is null)
        {
            logger.LogWarning(
                "StanceConsolidator: unparseable output for persona {PersonaId}: {Preview}",
                subject.PersonaId, LlmJson.LogPreview(raw));
            return Array.Empty<StanceProposal>();
        }

        return ParseProposals(json, subject, roster);
    }

    internal static string SubjectState(ConsolidationSubject subject)
    {
        var bio = subject.Bio is { Length: > 0 } b
            ? b.Length > MaxBioChars ? b[..MaxBioChars] : b
            : "(no bio)";
        var note = string.IsNullOrWhiteSpace(subject.Standpoint)
            ? string.Empty
            : $"\n{BentRules.State(subject.Name, subject.Standpoint)}";
        return $"Persona: {subject.Name}\nBio: {bio}{note}";
    }

    private IReadOnlyList<StanceProposal> ParseProposals(
        string json,
        ConsolidationSubject subject,
        IReadOnlyList<ConsolidationRosterEntry> roster)
    {
        var idByName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in roster)
        {
            idByName.TryAdd(entry.Name.Trim(), entry.PersonaId);
        }

        var proposals = new List<StanceProposal>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("stances", out var stances)
                || stances.ValueKind != JsonValueKind.Array)
            {
                return proposals;
            }

            foreach (var entry in stances.EnumerateArray())
            {
                if (proposals.Count >= MaxProposalsPerRun) break;
                if (entry.ValueKind != JsonValueKind.Object) continue;

                var reasoning = entry.TryGetProperty("reasoning", out var r) && r.ValueKind == JsonValueKind.String
                    ? (r.GetString() ?? "").Trim()
                    : "";
                if (reasoning.Length == 0) continue;
                if (reasoning.Length > MaxReasoningChars) reasoning = reasoning[..MaxReasoningChars];

                var valence = 0.0;
                if (entry.TryGetProperty("valence", out var v))
                {
                    valence = v.ValueKind switch
                    {
                        JsonValueKind.Number => v.GetDouble(),
                        JsonValueKind.String when double.TryParse(
                            v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
                        _ => 0.0,
                    };
                }
                valence = Math.Clamp(valence, -1.0, 1.0);

                var kind = entry.TryGetProperty("target_kind", out var k) && k.ValueKind == JsonValueKind.String
                    ? (k.GetString() ?? "").Trim().ToLowerInvariant()
                    : "";
                var target = entry.TryGetProperty("target", out var t) && t.ValueKind == JsonValueKind.String
                    ? (t.GetString() ?? "").Trim()
                    : "";

                switch (kind)
                {
                    case "self":
                        proposals.Add(new StanceProposal(
                            StanceTargetKind.Self, null, null, null, valence, reasoning));
                        break;

                    case "participant":
                        if (target.Equals(subject.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            proposals.Add(new StanceProposal(
                                StanceTargetKind.Self, null, null, null, valence, reasoning));
                        }
                        else if (idByName.TryGetValue(target, out var personaId))
                        {
                            proposals.Add(new StanceProposal(
                                StanceTargetKind.Participant, personaId, null, null, valence, reasoning));
                        }
                        else
                        {
                            logger.LogDebug(
                                "StanceConsolidator: dropped proposal toward unknown participant {Target}", target);
                        }
                        break;

                    case "concept":
                        var name = MemoryExtractor.NormaliseConceptName(target);
                        if (name.Length == 0) continue;
                        proposals.Add(new StanceProposal(
                            StanceTargetKind.Concept, null, name, target, valence, reasoning));
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex, "StanceConsolidator: proposal JSON parse failure for persona {PersonaId}: {Preview}",
                subject.PersonaId, LlmJson.LogPreview(json));
        }

        return proposals;
    }

    private static string StanceTargetLabel(
        StanceRecord s,
        ConsolidationSubject subject,
        IReadOnlyDictionary<Guid, string> nameById)
        => s.TargetKind switch
        {
            StanceTargetKind.Self => $"{subject.Name} (self)",
            StanceTargetKind.Concept => s.TargetConceptDisplay ?? s.TargetConceptName ?? "?",
            _ => s.TargetPersonaId is Guid tp && nameById.TryGetValue(tp, out var n)
                ? n
                : "someone no longer around",
        };

    private Task<(ILlmEndpointGrain Endpoint, JobComplexity Served)> RouteAsync(Guid personaId, CancellationToken cancellationToken)
        => new LlmCall(grains.GetGrain<ILlmRouterGrain>(0), logger, personaId).RouteAsync(LlmTiers.Thoughts, cancellationToken);
}
