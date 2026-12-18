using System.Text.Json.Nodes;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.Memory;

namespace PartyTown.World;

public interface IWorldLlm
{
    Task<string?> CompleteAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null);

    Task<JsonObject?> CompleteJsonAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null,
        IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null);

    Task<string?> CompleteAsync(JobComplexity preferred, string system, IReadOnlyList<LlmChatMessage> turns, string user, CancellationToken ct, double? temperature = null)
        => CompleteAsync(preferred, system, user, ct, temperature);

    Task<JsonObject?> CompleteJsonAsync(JobComplexity preferred, string system, IReadOnlyList<LlmChatMessage> turns, string user, CancellationToken ct, double? temperature = null,
        IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
        => CompleteJsonAsync(preferred, system, user, ct, temperature, fields, flags, refuse);

    IWorldLlm For(Guid personaId) => this;
}

public sealed class WorldLlm(IGrainFactory grains, ILogger<WorldLlm> logger) : IWorldLlm
{
    private const int MaxProviders = 3;

    public IWorldLlm For(Guid personaId) => new Acting(this, personaId);

    public Task<string?> CompleteAsync(
        JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null)
        => CompleteTextAsync(null, preferred, Messages(system, user), ct, temperature);

    public Task<JsonObject?> CompleteJsonAsync(
        JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null,
        IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
        => CompleteJsonCoreAsync(null, preferred, Messages(system, user), ct, temperature, fields, flags, refuse);

    public Task<string?> CompleteAsync(
        JobComplexity preferred, string system, IReadOnlyList<LlmChatMessage> turns, string user, CancellationToken ct, double? temperature = null)
        => CompleteTextAsync(null, preferred, Messages(system, turns, user), ct, temperature);

    public Task<JsonObject?> CompleteJsonAsync(
        JobComplexity preferred, string system, IReadOnlyList<LlmChatMessage> turns, string user, CancellationToken ct, double? temperature = null,
        IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
        => CompleteJsonCoreAsync(null, preferred, Messages(system, turns, user), ct, temperature, fields, flags, refuse);

    public static List<LlmChatMessage> Messages(string system, string user) => Messages(system, Array.Empty<LlmChatMessage>(), user);

    public static List<LlmChatMessage> Messages(string system, IReadOnlyList<LlmChatMessage> turns, string user)
    {
        var messages = new List<LlmChatMessage> { new() { Role = "system", Content = system } };
        messages.AddRange(turns);
        if (turns.Count > 0 && turns[^1].Role == "user")
            messages[^1] = turns[^1] with { Content = string.IsNullOrEmpty(user) ? turns[^1].Content : $"{turns[^1].Content}\n\n{user}" };
        else
            messages.Add(new LlmChatMessage { Role = "user", Content = user });
        return messages;
    }

    private sealed class Acting(WorldLlm llm, Guid persona) : IWorldLlm
    {
        public IWorldLlm For(Guid personaId) => llm.For(personaId);

        public Task<string?> CompleteAsync(
            JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null)
            => llm.CompleteTextAsync(persona, preferred, Messages(system, user), ct, temperature);

        public Task<JsonObject?> CompleteJsonAsync(
            JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null,
            IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
            => llm.CompleteJsonCoreAsync(persona, preferred, Messages(system, user), ct, temperature, fields, flags, refuse);

        public Task<string?> CompleteAsync(
            JobComplexity preferred, string system, IReadOnlyList<LlmChatMessage> turns, string user, CancellationToken ct, double? temperature = null)
            => llm.CompleteTextAsync(persona, preferred, Messages(system, turns, user), ct, temperature);

        public Task<JsonObject?> CompleteJsonAsync(
            JobComplexity preferred, string system, IReadOnlyList<LlmChatMessage> turns, string user, CancellationToken ct, double? temperature = null,
            IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
            => llm.CompleteJsonCoreAsync(persona, preferred, Messages(system, turns, user), ct, temperature, fields, flags, refuse);
    }

    private async Task<T?> AskAsync<T>(
        Guid? persona, JobComplexity preferred, IReadOnlyList<LlmChatMessage> messages, CancellationToken ct, double? temperature,
        string? responseFormat, Func<string, T?> accept) where T : class
    {
        var call = new LlmCall(grains.GetGrain<ILlmRouterGrain>(0), logger, persona);
        var tiers = preferred == JobComplexity.General ? LlmTiers.General : new[] { preferred, JobComplexity.General };
        var tried = new HashSet<ILlmEndpointGrain>();
        Exception? failure = null;
        var answered = false;
        while (tried.Count < MaxProviders)
        {
            ILlmEndpointGrain endpoint;
            JobComplexity served;
            try
            {
                (endpoint, served) = await call.RouteAsync(tiers, ct, tried);
            }
            catch (InvalidOperationException) when (tried.Count > 0)
            {
                break;
            }
            tried.Add(endpoint);

            var job = new LlmGenerationJob
            {
                Messages = messages,
                JobComplexity = served,
                ModelParameters = temperature is null ? null : new LlmModelParameters { Temperature = temperature },
                ResponseFormat = responseFormat,
            };
            string raw;
            try
            {
                raw = await endpoint.CompleteOneShotAsync(job, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "World LLM provider failed; trying the next one");
                failure = ex;
                continue;
            }
            answered = true;
            if (accept(raw) is { } ok) return ok;
        }
        if (!answered && failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        return null;
    }

    private Task<string?> CompleteTextAsync(
        Guid? persona, JobComplexity preferred, IReadOnlyList<LlmChatMessage> messages, CancellationToken ct, double? temperature)
        => AskAsync(persona, preferred, messages, ct, temperature, null, raw =>
        {
            if (!Services.ResponsePipeline.SpeechCleanup.IsFailureMarker(raw)) return raw;
            logger.LogWarning("World LLM answered with a failure placeholder: {Preview}", LlmJson.LogPreview(raw));
            return null;
        });

    public static string? FailedField(JsonObject json, IReadOnlyList<string>? fields)
        => (fields ?? json.Select(kv => kv.Key).ToList())
            .FirstOrDefault(f => json[f] is JsonValue v && v.TryGetValue<string>(out var s) && Services.ResponsePipeline.SpeechCleanup.IsFailureMarker(s));

    public static string? MissingField(JsonObject json, IReadOnlyList<string>? fields, IReadOnlyList<string>? flags)
        => (fields ?? Array.Empty<string>()).Concat(flags ?? Array.Empty<string>()).FirstOrDefault(f => json[f] is null);

    private Task<JsonObject?> CompleteJsonCoreAsync(
        Guid? persona, JobComplexity preferred, IReadOnlyList<LlmChatMessage> messages, CancellationToken ct, double? temperature,
        IReadOnlyList<string>? fields, IReadOnlyList<string>? flags, Func<JsonObject, string?>? refuse)
        => AskAsync(persona, preferred, messages, ct, temperature,
            fields is null && flags is null ? null : SchemaFor(fields ?? Array.Empty<string>(), flags), raw =>
            {
                var json = LlmJson.TryRepairObject(raw ?? string.Empty);
                if (json is null)
                {
                    logger.LogWarning("World LLM returned unparseable JSON: {Preview}", LlmJson.LogPreview(raw));
                    return null;
                }
                JsonObject? parsed;
                try
                {
                    parsed = ParseLastWins(json);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "World LLM JSON parse failed: {Preview}", LlmJson.LogPreview(raw));
                    return null;
                }
                if (parsed is null) return null;
                var problem = FailedField(parsed, fields) is { } failed ? $"field {failed} holds a failure placeholder"
                    : MissingField(parsed, fields, flags) is { } missing ? $"field {missing} is missing"
                    : refuse?.Invoke(parsed);
                if (problem is null) return parsed;
                logger.LogWarning("World LLM JSON refused ({Problem}): {Preview}", problem, LlmJson.LogPreview(raw));
                return null;
            });

    public static string SchemaFor(IReadOnlyList<string> fields, IReadOnlyList<string>? flags = null)
    {
        var props = new JsonObject();
        foreach (var f in fields) props[f] = new JsonObject { ["type"] = "string" };
        foreach (var f in flags ?? Array.Empty<string>()) props[f] = new JsonObject { ["type"] = "boolean" };
        var required = fields.Concat(flags ?? Array.Empty<string>()).Select(f => (JsonNode?)JsonValue.Create(f)).ToArray();
        return new JsonObject
        {
            ["type"] = "json_schema",
            ["json_schema"] = new JsonObject
            {
                ["name"] = "world",
                ["strict"] = true,
                ["schema"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = props,
                    ["required"] = new JsonArray(required),
                    ["additionalProperties"] = false,
                },
            },
        }.ToJsonString();
    }

    public static JsonObject? ParseLastWins(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
        var obj = new JsonObject();
        foreach (var prop in doc.RootElement.EnumerateObject())
            obj[prop.Name] = JsonNode.Parse(prop.Value.GetRawText());
        return obj;
    }

    public static string Identity(CastMember self)
    {
        var parts = new List<string> { $"You are {self.Name}.", Services.ResponsePipeline.LivedSelf.SheetFraming };
        var lens = Self.Knots.Of(self)?.Lens;
        if (Self.LivedSheets.Lived(self.Id, self.SystemPrompt) is { } lived) return Self.KnotRules.WithLens(string.Join("\n", parts.Append(lived)), lens);
        if (!string.IsNullOrWhiteSpace(self.SystemPrompt)) parts.Add(self.SystemPrompt!.Trim());
        if (!string.IsNullOrWhiteSpace(self.Bio)) parts.Add($"About you: {self.Bio!.Trim()}");
        return Self.KnotRules.WithLens(string.Join("\n", parts), lens);
    }
}

public sealed class WorldMemory(
    IMemoryRepository repository,
    ConsolidationService consolidation,
    IGrainFactory grains,
    ILogger<WorldMemory> logger,
    Self.MomentAppraisal? appraisal = null)
{
    public async Task<MemoryCaptureResult?> CaptureAsync(Moment moment, CancellationToken ct)
    {
        var (partyId, threadId) = (moment.PartyId, moment.ThreadId);
        try
        {
            var result = await repository.CaptureAsync(moment, ct);
            logger.LogInformation(
                "{Source} capture in {ThreadId}@{Mark}: event={Event} recollections={Count}",
                moment.Source, threadId, moment.MarkIndex, result.EventCreated, result.RecollectionsCreated);

            var witnesses = result.RecollectionPersonaIds.Count > 0 ? result.RecollectionPersonaIds.ToHashSet() : null;
            if (appraisal is not null && result.EventCreated && witnesses is not null)
            {
                _ = Task.Run(async () =>
                {
                    try { await appraisal.AppraiseAsync(moment, witnesses); }
                    catch (Exception ex) { logger.LogDebug(ex, "Appraisal failed for {ThreadId}", threadId); }
                });
            }

            if (result.Concepts.Count > 0)
                _ = grains.GetGrain<Places.IPlacesGrain>(partyId).NoteTopicsAsync(
                    result.Concepts.ToList(), moment.Lines.Select(l => l.SenderId).Distinct().ToList());

            if (witnesses is not null)
            {
                var cast = await grains.GetGrain<IPartyGrain>(partyId).GetCastAsync();
                var subjects = new List<ConsolidationSubject>(witnesses.Count);
                foreach (var member in cast)
                    if (member.DefaultDriver == DriverKind.LLM && witnesses.Contains(member.Id))
                        subjects.Add(await ConsolidationService.SubjectAsync(grains, member));
                consolidation.TriggerGaugedRuns(partyId, subjects,
                    cast.Select(c => new ConsolidationRosterEntry(c.Id, c.Name)).ToList());
            }
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "{Source} capture failed in {ThreadId}", moment.Source, threadId);
            return null;
        }
    }

    public async Task<ConsolidationRunResult?> RestAsync(Guid partyId, CastMember self, IReadOnlyList<CastMember> cast, CancellationToken ct)
    {
        try
        {
            return await consolidation.RunAsync(partyId,
                await ConsolidationService.SubjectAsync(grains, self),
                cast.Select(c => new ConsolidationRosterEntry(c.Id, c.Name)).ToList(), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Rest consolidation failed for {Persona}", self.Name);
            return null;
        }
    }

    public async Task<(IReadOnlyList<RecalledMemory> Memories, IReadOnlyList<string> Stances)> RecallAsync(
        Guid partyId, Guid personaId, IReadOnlyList<Guid> anchors, string anchorText, CancellationToken ct, int memoryLimit = 4)
    {
        Guid? placeId = null;
        try { placeId = await grains.GetGrain<Places.IPlacesGrain>(partyId).GetPlaceOfAsync(personaId); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Place lookup failed for {PersonaId}", personaId); }

        var beat = await Self.PersonaRecall.ForBeatAsync(repository, grains,
            new BeatAnchors(personaId, partyId, anchors, anchorText, placeId), memoryLimit, stanceLimit: 6, logger, ct);
        return (beat.Memories, beat.Stances.Select(Services.ResponsePipeline.StanceBlock.FormatLine).ToList());
    }
}
