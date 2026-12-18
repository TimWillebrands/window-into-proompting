using PartyTown.Model;
using PartyTown.Services.SystemOne;

namespace PartyTown.World.Self;

public sealed class Carrying(ISystemOneJudge judge, IGrainFactory grains, ILogger<Carrying> logger)
{
    public const string KeptKey = "kept";
    public const string OutKey = "out";
    public const double Kept = 0.5;
    public const double Out = 0.6;
    private static readonly TimeSpan ReadBound = TimeSpan.FromMilliseconds(400);

    public IPersonaCarriedGrain Of(Guid partyId, Guid personaId) => grains.GetGrain<IPersonaCarriedGrain>(WorldKeys.Life(partyId, personaId));

    public async Task<CarriedSnapshot> ReadAsync(Guid partyId, Guid personaId)
    {
        try
        {
            return await Of(partyId, personaId).GetAsync().WaitAsync(ReadBound);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "What {PersonaId} carries is unread; speaking without it", personaId);
            return CarriedSnapshot.None;
        }
    }

    public static Guid? Toward(Guid selfId, ChatMessage? answering, IReadOnlyList<ParticipantView> present)
    {
        var others = present.Where(p => p.Id != selfId && p.Driver != DriverKind.System).ToList();
        if (answering is not null && others.Any(p => p.Id == answering.SenderId)) return answering.SenderId;
        return others.Count == 1 ? others[0].Id : null;
    }

    public static string State(string name, string line, string? aside, string? unsaid, string? toward)
    {
        var first = KnotRules.First(name);
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(unsaid))
            lines.Add($"What {first} had not said{(toward is null ? string.Empty : $" to {KnotRules.First(toward)}")} until now: \"{unsaid.Trim()}\"");
        if (!string.IsNullOrWhiteSpace(aside))
            lines.Add($"What went through {first}, unspoken, just before the line: \"{aside.Trim()}\"");
        lines.Add($"What {first} then said{(toward is null ? string.Empty : $" to {KnotRules.First(toward)}")}: \"{WorldStream.Clip(line, 400)}\"");
        return string.Join("\n", lines);
    }

    public static NoulQuestion KeptQuestion(string name, string toward)
        => new($"In what went through {KnotRules.First(name)} there is something felt or wanted toward {KnotRules.First(toward)} that the spoken line holds back: not a passing remark or a practical note, something {KnotRules.First(name)} would still be carrying tomorrow.");

    public static NoulQuestion OutQuestion(string name)
        => new($"In the spoken line {KnotRules.First(name)} actually says it: the substance of what had not been said is now out in the open, not hinted at.");

    public void After(Guid partyId, Guid selfId, string name, Guid? towardId, string? towardName, LettingOn.Stirred? stirred, string line, string? aside)
        => _ = Task.Run(async () =>
        {
            try { await AfterAsync(partyId, selfId, name, towardId, towardName, stirred, line, aside); }
            catch (Exception ex) { logger.LogDebug(ex, "Carrying after a line failed for {Persona}", name); }
        });

    public async Task AfterAsync(Guid partyId, Guid selfId, string name, Guid? towardId, string? towardName, LettingOn.Stirred? stirred, string line, string? aside)
    {
        var carried = Of(partyId, selfId);
        if (stirred is not null) await carried.PressedAsync(stirred.What.Unsaid?.Id, stirred.Show);
        var said = stirred is { Show: true, What.Unsaid: not null } ? stirred.What.Unsaid : null;
        var questions = new Dictionary<string, SystemOneQuestion>();
        if (said is not null) questions[OutKey] = OutQuestion(name);
        var holdable = !string.IsNullOrWhiteSpace(aside) && towardId is not null && !string.IsNullOrWhiteSpace(towardName);
        if (holdable) questions[KeptKey] = KeptQuestion(name, towardName!);
        if (questions.Count == 0) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var answers = await judge.For(selfId).AskAsync(
            State(name, line, aside, said?.Text, said is null ? towardName : stirred!.What.Toward), questions, cts.Token);
        var (isOut, kept) = (answers.Noul(OutKey, 0), answers.Noul(KeptKey, 0));
        logger.LogInformation("Carrying {Persona}: out={Out:F2} kept={Kept:F2}{Stirred}", name, isOut, kept,
            stirred is null ? string.Empty : $" (pressed: {(stirred.IsKnot ? "the sore place" : "something unsaid")}, {(stirred.Show ? "shown" : "covered")})");
        if (said is not null && isOut >= Out)
        {
            await carried.DropAsync(said.Id);
            return;
        }
        if (holdable && kept >= Kept) await carried.HoldAsync(towardId!.Value, aside!, kept: false);
    }
}
