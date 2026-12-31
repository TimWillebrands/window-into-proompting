using Orleans.Concurrency;
using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.World.Self;

namespace PartyTown.Grains;

[Reentrant]
public sealed class PersonaGrain(
    [PersistentState(stateName: "persona", storageName: "personas")]
    IPersistentState<Persona> state,
    RaceTrigger raceTrigger,
    ResponsePipeline pipeline,
    ILogger<PersonaGrain> logger)
    : Grain, IPersonaGrain
{
    private readonly InFlightStore _store = new();

    public Task CancelGenerationAsync() => _store.CancelAllAsync();

    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "PersonaGrain activated - Name: '{PersonaName}' - Id: '{PersonaId}'",
            state.State.Name,
            this.GetPrimaryKey());
        return base.OnActivateAsync(cancellationToken);
    }

    public override Task OnDeactivateAsync(DeactivationReason reason, CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "PersonaGrain deactivating: {Reason} - Id: '{PersonaId}'",
            reason.ReasonCode,
            this.GetPrimaryKey());
        return base.OnDeactivateAsync(reason, cancellationToken);
    }

    public async Task SetPersona(Persona persona)
    {
        var leanings = LeaningRules.Clean(persona.Leanings);
        var (bent, tack) = leanings is null ? (persona.Bent, persona.Tack) : LeaningRules.Build(leanings);
        await UpdateStateAsync(current => current with
        {
            Id = this.GetPrimaryKey(),
            Name = persona.Name,
            SystemPrompt = persona.SystemPrompt,
            Bio = persona.Bio,
            Chattiness = Math.Clamp(persona.Chattiness, 0, 1),
            Impulsivity = Math.Clamp(persona.Impulsivity, 0, 1),
            Aura = Persona.CleanAura(persona.Aura),
            Bent = bent,
            Tack = bent == Bent.Unset || tack == bent ? Bent.Unset : tack,
            Leanings = bent == Bent.Unset ? null : leanings,
            Knot = Knot.Clean(persona.Knot),
            Lens = Knot.CleanLens(persona.Lens)
        });
    }

    public async Task SetAura(string? aura)
        => await UpdateStateAsync(current => current with
        {
            Id = this.GetPrimaryKey(),
            Aura = Persona.CleanAura(aura)
        });

    public async Task SetPersona(string name, string systemPrompt, string? bio)
        => await UpdateStateAsync(current => current with
        {
            Id = this.GetPrimaryKey(),
            Name = name,
            SystemPrompt = systemPrompt,
            Bio = bio
        });

    public async Task SetName(string name)
        => await UpdateStateAsync(current => current with
        {
            Id = this.GetPrimaryKey(),
            Name = name
        });

    public async Task SetSystemPrompt(string systemPrompt)
        => await UpdateStateAsync(current => current with
        {
            Id = this.GetPrimaryKey(),
            SystemPrompt = systemPrompt
        });

    public async Task SetBio(string? bio)
        => await UpdateStateAsync(current => current with
        {
            Id = this.GetPrimaryKey(),
            Bio = bio
        });

    public Task<Persona> GetPersona() =>
        Task.FromResult(state.State with
        {
            Id = this.GetPrimaryKey()
        });

    public async Task DeletePersona()
    {
        await state.ClearStateAsync();
        Bents.Forget(this.GetPrimaryKey());
        Knots.Forget(this.GetPrimaryKey());
    }

    public async Task NotifyMessageAsync(Guid chatGroupId, ChatMessage triggeringMessage, CancellationToken ct = default)
    {
        if (triggeringMessage.SenderId == this.GetPrimaryKey()) return;
        var chatGroup = GrainFactory.GetGrain<IChatGroupGrain>(chatGroupId);
        var persona = state.State with { Id = this.GetPrimaryKey() };
        await raceTrigger.EvaluateAsync(persona, chatGroupId, triggeringMessage, chatGroup, _store, ct);
        await pipeline.HandleAsync(persona, chatGroupId, triggeringMessage, chatGroup, _store, ct);
    }

    public async Task<string?> InitiateAsync(Guid chatGroupId, string intent, string? feeling)
    {
        var chatGroup = GrainFactory.GetGrain<IChatGroupGrain>(chatGroupId);
        var persona = state.State with { Id = this.GetPrimaryKey() };
        return await pipeline.InitiateAsync(persona, chatGroupId, chatGroup, _store, intent, feeling, CancellationToken.None);
    }

    public async Task<bool> SayAsync(Guid chatGroupId, string line)
        => await pipeline.SayAsync(state.State with { Id = this.GetPrimaryKey() }, chatGroupId, GrainFactory.GetGrain<IChatGroupGrain>(chatGroupId), line);

    private async Task UpdateStateAsync(Func<Persona, Persona> update)
    {
        var current = state.State ?? new Persona();
        state.State = update(current);
        await state.WriteStateAsync();
        if (current.Name != state.State.Name || current.SystemPrompt != state.State.SystemPrompt || current.Bio != state.State.Bio
            || current.Bent != state.State.Bent || current.Tack != state.State.Tack || current.Leanings != state.State.Leanings)
            Bents.Forget(this.GetPrimaryKey());
        if (current.Name != state.State.Name || current.SystemPrompt != state.State.SystemPrompt || current.Bio != state.State.Bio
            || current.Knot != state.State.Knot || current.Lens != state.State.Lens)
            Knots.Forget(this.GetPrimaryKey());
    }
}

[Alias("backend.IPersonaGrain")]
public interface IPersonaGrain : IGrainWithGuidKey
{
    [Alias("SetPersonaFromModel")]
    Task SetPersona(Persona persona);

    [Alias("SetPersona")]
    Task SetPersona(string name, string systemPrompt, string? bio);

    [Alias("SetAura")]
    Task SetAura(string? aura);

    [Alias("SetName")]
    Task SetName(string name);

    [Alias("SetSystemPrompt")]
    Task SetSystemPrompt(string systemPrompt);

    [Alias("SetBio")]
    Task SetBio(string? bio);

    [Alias("GetPersona")]
    Task<Persona> GetPersona();

    [Alias("DeletePersona")]
    Task DeletePersona();

    [Alias("NotifyMessageAsync")]
    Task NotifyMessageAsync(Guid chatGroupId, ChatMessage triggeringMessage, CancellationToken ct);

    [Alias("CancelGenerationAsync")]
    Task CancelGenerationAsync();


    [Alias("InitiateAsync")]
    Task<string?> InitiateAsync(Guid chatGroupId, string intent, string? feeling);

    [Alias("SayAsync")]
    Task<bool> SayAsync(Guid chatGroupId, string line);
}
