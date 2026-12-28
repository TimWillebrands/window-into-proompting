using System.ComponentModel;
using System.Security.Claims;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using PartyTown.Grains.Generation;
using PartyTown.Services.Auth;

namespace PartyTown.Mcp;

[McpServerToolType]
public sealed class ModelTools(IGrainFactory grains)
{
    private const string Which = "Provider id from list_models.";
    private const string Tiers = "Tiers it serves, comma separated: General, CharacterVoice, CharacterThoughts, Decisions, CharacterDepth (the few lines where something they carry presses; without it CharacterVoice writes those).";

    private ILlmProviderConfigGrain Config => grains.GetGrain<ILlmProviderConfigGrain>(0);

    [McpServerTool(Name = "list_models", ReadOnly = true), Description("Admins: the language model providers of Control Panel, as the router tries them: per tier, lower priority first, then share. State says whether it's benched and why. A reserved one is out of the pool, whatever its tiers: only a Persona pinned to it uses it. Keys are never shown.")]
    public async Task<List<ModelRow>> ListModelsAsync(ClaimsPrincipal user)
    {
        RequireAdmin(user);
        var availability = (await grains.GetGrain<ILlmRouterGrain>(0).GetAvailabilityAsync()).ToDictionary(a => a.ProviderId);
        return (await Config.GetProvidersAsync())
            .OrderBy(p => p.SupportedComplexities).ThenBy(p => p.Priority).ThenByDescending(p => p.Share)
            .Select(p => ModelRow.Of(p, availability.GetValueOrDefault(p.Id)))
            .ToList();
    }

    [McpServerTool(Name = "add_model"), Description("Admins: a new provider that reaches the same service with the same key as an existing one (likeProviderId), for another model or tier. Keys stay in Control Panel.")]
    public async Task<ModelRow> AddModelAsync(
        ClaimsPrincipal user,
        [Description("The existing provider whose service, key and timeout to reuse.")] Guid likeProviderId,
        [Description("The model, e.g. 'perplexity/pplx-decider-v1.3:free'.")] string modelName,
        [Description(Tiers)] string tiers,
        [Description("Lower goes first within a tier.")] int priority,
        [Description("Its part of the calls among providers of the same priority. Leave out for the usual.")] int? share = null)
    {
        RequireAdmin(user);
        var like = await ProviderAsync(likeProviderId);
        var added = await Config.AddProviderAsync(new LlmProviderEntry
        {
            Type = like.Type,
            BaseUrl = like.BaseUrl,
            ApiKey = like.ApiKey,
            Tailnet = like.Tailnet,
            GenerationTimeout = like.GenerationTimeout,
            ModelName = Model(modelName),
            SupportedComplexities = Tier(tiers),
            Priority = priority,
            Share = share ?? Shares.Default,
        });
        return ModelRow.Of(added, null);
    }

    [McpServerTool(Name = "change_model"), Description("Admins: change a provider's model, tiers, priority, share or whether it's on; what you leave out stays. A reserved one stays reserved: to give a tier its model, add one (add_model) for that tier.")]
    public async Task<ModelRow> ChangeModelAsync(
        ClaimsPrincipal user,
        [Description(Which)] Guid providerId,
        [Description("The model.")] string? modelName = null,
        [Description(Tiers)] string? tiers = null,
        [Description("Lower goes first within a tier.")] int? priority = null,
        [Description("Its part of the calls among providers of the same priority.")] int? share = null,
        [Description("False takes it out of the rotation without forgetting it.")] bool? enabled = null)
    {
        RequireAdmin(user);
        var current = await ProviderAsync(providerId);
        var changed = await Config.UpdateProviderAsync(current with
        {
            ModelName = modelName is null ? current.ModelName : Model(modelName),
            SupportedComplexities = tiers is null ? current.SupportedComplexities : Tier(tiers),
            Priority = priority ?? current.Priority,
            Share = share ?? current.Share,
            IsEnabled = enabled ?? current.IsEnabled,
        });
        return ModelRow.Of(changed, null);
    }

    [McpServerTool(Name = "remove_model", Destructive = true), Description("Admins: forget a provider, and any Persona's route to it.")]
    public async Task<string> RemoveModelAsync(ClaimsPrincipal user, [Description(Which)] Guid providerId)
    {
        RequireAdmin(user);
        var gone = await ProviderAsync(providerId);
        await Config.RemoveProviderAsync(providerId);
        return $"Removed {gone.ModelName ?? gone.Type}.";
    }

    private async Task<LlmProviderEntry> ProviderAsync(Guid id)
        => (await Config.GetProvidersAsync()).FirstOrDefault(p => p.Id == id) ?? throw new McpException("No provider by that id.");

    private static string Model(string name)
        => name.Trim() is { Length: > 0 } m ? m : throw new McpException("A model needs a name.");

    private static JobComplexity Tier(string tiers)
        => Enum.TryParse<JobComplexity>(tiers, ignoreCase: true, out var t) && t != 0 && (t & ~AllTiers) == 0
            ? t
            : throw new McpException(Tiers);

    private const JobComplexity AllTiers = JobComplexity.General | JobComplexity.CharacterVoice | JobComplexity.CharacterThoughts | JobComplexity.Decisions | JobComplexity.CharacterDepth;

    private static void RequireAdmin(ClaimsPrincipal user)
    {
        if (!Actors.IsAdmin(user)) throw new McpException("Only admins may do that.");
    }
}

public sealed record ModelRow(Guid Id, string Type, string? Model, string Tiers, int Priority, int Share, bool Enabled, bool Reserved, string State)
{
    public static ModelRow Of(LlmProviderEntry p, ProviderAvailability? a) => new(
        p.Id, p.Type, p.ModelName, p.SupportedComplexities.ToString(), p.Priority, p.Share, p.IsEnabled, p.Reserved,
        a is null || a.State == ProviderState.Ready ? "ready" : $"{a.State.ToString().ToLowerInvariant()}{(a.Until is { } u ? $" until {u:HH:mm}" : "")}{(a.Reason is { } r ? $": {r}" : "")}");
}
