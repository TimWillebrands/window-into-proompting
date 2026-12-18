using System.Globalization;
using System.Text;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.SystemOne;
using PartyTown.World.Apps;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace PartyTown.World;

public sealed class PersonaLifeGrain(
    IEnumerable<IWorldApp> apps,
    IWorldLlm llm,
    WorldMemory memory,
    ISystemOneJudge judge,
    ILogger<PersonaLifeGrain> logger,
    FollowThrough? followThrough = null,
    Work.Responsibilities? responsibilities = null,
    Desires.DesireReview? desireReview = null,
    Reflex.ReflexGate? reflex = null,
    ThreadReview? threadReview = null,
    Minds? minds = null)
    : Grain, IPersonaLifeGrain
{
    private const int MaxOptions = 10;
    private const int MaxOptionsPerApp = 3;
    private static readonly TimeSpan TurnBudget = TimeSpan.FromSeconds(150);
    private const double ChoiceTemperature = 0.8;
    public const string LookAction = "look";
    private long? _lackAt;
    private long? _lackAskedAt;
    private readonly Dictionary<string, Desires.Lack.Baseline> _lackUsual = new();
    private readonly Dictionary<Guid, (string Signature, long ArrivedAt)> _felt = new();
    private Places.PlaceFit? _fit;
    private int _company = SelfMath.Alone;
    private CastMember? _self;

    public async Task<WorldActivity> LiveAsync(string? nudge)
    {
        var (partyId, personaId) = WorldKeys.ParseLife(this.GetPrimaryKeyString());
        if (followThrough is not null) await followThrough.ConsiderPendingAsync(partyId, personaId);
        using var turnCts = new CancellationTokenSource(TurnBudget);
        _company = SelfMath.Alone;
        var (activity, looked) = await LiveCoreAsync(nudge, turnCts.Token);
        if (looked)
        {
            await GrainFactory.GetGrain<IWorldClockGrain>(partyId).RecordAsync(activity);
            (activity, _) = await LiveCoreAsync($"You just {activity.Summary}. Now that it's in front of you, what do you do?", turnCts.Token, lookedAlready: true);
        }
        if (activity.Action is "rest" or Mulling.Action or "diary" or "nap")
        {
            _ = ReviewAtRestAsync(partyId, personaId, wrote: activity.Action == "diary");
            try { await GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, personaId)).RechargeAsync(SelfMath.RestRecharge(_company)); }
            catch (Exception ex) { logger.LogDebug(ex, "Recharge failed for {Persona}", personaId); }
        }
        if (minds is not null && _self is { } me) _ = minds.TidyAsync(partyId, me, LifeMind.AtRest(activity.Action));
        return activity;
    }

    private async Task TakeInAsync(Guid partyId, Guid personaId, string name, Places.Place here, string look, long arrivedAt, bool changed, double better)
    {
        _felt[here.Id] = (look, arrivedAt);
        _fit = new Places.PlaceFit(here.Id, better);
        try
        {
            var days = await GrainFactory.GetGrain<Places.IPlacesGrain>(partyId).GetFamiliarityAsync(personaId, here.Id);
            var shift = Places.ArenaFit.Felt(better, Places.ArenaFit.Novelty(days, changed));
            logger.LogInformation("Arena {Persona} at {Place}: p={Better:F2} known {Days} d{Changed} → {Shift:F2}", name, here.Name, better, days, changed ? ", changed" : "", shift);
            await GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, personaId)).FeelAtAsync(here.Id, here.Name, shift, better);
        }
        catch (Exception ex) { logger.LogDebug(ex, "Taking in {Place} failed for {Persona}", here.Name, name); }
    }

    private async Task<(WorldActivity Activity, bool Looked)> LiveCoreAsync(string? nudge, CancellationToken ct, bool lookedAlready = false)
    {
        var (partyId, personaId) = WorldKeys.ParseLife(this.GetPrimaryKeyString());
        var party = GrainFactory.GetGrain<IPartyGrain>(partyId);
        var cast = await party.GetCastAsync();
        var self = cast.FirstOrDefault(c => c.Id == personaId && c.DefaultDriver == DriverKind.LLM);
        if (self is null)
            return (Activity(personaId, "?", "life", "error", "is not an LLM-driven participant here"), false);
        _self = self;

        var clock = GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var wants = await WantsAsync(partyId, personaId);
        var skills = await SkillsAsync(partyId, personaId);
        var threads = await party.GetChatGroups();
        var now = DateTimeOffset.UtcNow;
        var snapshot = await SnapshotAsync(partyId);
        var me = snapshot?.Bodies.FirstOrDefault(b => b.ParticipantId == personaId);
        var lingering = (await clock.GetActivitiesAsync(4, Narrator.PersonaId))
            .Where(a => a.Action == "happening" && now - DateTimeOffset.FromUnixTimeMilliseconds(a.Ts) < HappeningRules.Lingers)
            .ToList();
        var happenings = lingering
            .Select(a => HappeningRules.Relate(a, me, snapshot?.Places ?? new List<Places.Place>(), personaId))
            .ToList();
        var own = await clock.GetActivitiesAsync(SecondThoughts.Memory, personaId);
        var reserves = await ReservesAsync(partyId, personaId, self.Name, me, snapshot);
        var onShift = await OnShiftAsync(partyId, personaId);
        var distress = reserves is { } lived ? Bio.Distress(lived) : null;
        var mine = await SelfStateAsync(partyId, personaId);
        var mind = await MindAsync(partyId, personaId, reserves, lingering.Zip(happenings), mine, own, now);
        var unsaid = await UnsaidAsync(partyId, personaId, cast, now);
        var deeds = TakingStock.Since(own, mine?.StockAt ?? 0, now);
        var ripe = TakingStock.Ripeness(mine, deeds, now);
        var ctx = new LifeContext(
            partyId, self, cast,
            threads,
            own.Take(12).Where(a => a.Action is not ("fizzle" or "error" or Desires.Lack.Action or OwnHappenings.Action)).Take(8).ToList(),
            now,
            await GrainFactory.GetGrain<IPersonaAttentionGrain>(WorldKeys.Life(partyId, personaId)).GetLooksAsync(),
            Desires.DesireRules.People(wants, cast.Where(c => c.Id != personaId && c.Id != Narrator.PersonaId).Select(c => (c.Id, c.Name)), now.ToUnixTimeMilliseconds(),
                other => threads.FirstOrDefault(t => t.Kind == ChatGroupKinds.Direct && t.MemberIds?.Contains(other) == true && t.MemberIds.Contains(personaId))?.Id,
                other => snapshot?.Bodies.FirstOrDefault(b => b.ParticipantId == other)?.PlaceId),
            happenings,
            _fit,
            reserves,
            onShift);

        var perceptions = (await Task.WhenAll(apps.Select(a => PerceiveSafeAsync(a, ctx, ct))))
            .Where(p => p is not null).Select(p => p!).ToList();

        var recentApps = ctx.RecentOwn.Where(a => a.Action != LookAction).Take(3).Select(a => a.App).ToList();
        var lastWalk = ctx.RecentOwn.FirstOrDefault(a => a.App == "places" && a.Action == "walk");
        var sinceWalk = lastWalk is null ? (TimeSpan?)null : ctx.Now - DateTimeOffset.FromUnixTimeMilliseconds(lastWalk.Ts);
        double Left(Affordance a) => SecondThoughts.Left(a, distress, own, ctx.Now);
        int Pull(Affordance a) => a.Priority - recentApps.Count(app => app == a.AppId) - Settling.Penalty(a, sinceWalk, ctx.Owes(a.TargetId))
            - Work.Shifts.Damping(a, onShift) - SecondThoughts.Seats(Left(a)) + (ctx.WantAbout(a.TargetId) is null ? 0 : 1);

        var options = LifeMenu.Seat(
            perceptions.Select(p => p.Affordances.Where(a => !(lookedAlready && a.Look))),
            a => Pull(a) + Random.Shared.NextDouble(), distress, MaxOptions, MaxOptionsPerApp, Bio.Needs(reserves), reserves?.Strain ?? 0);
        var mayStock = TakingStock.May(lookedAlready, nudge, distress, ripe, options);
        if (distress is not null)
            logger.LogInformation("Relief {Persona}: {Options}", self.Name,
                options.Where(o => o.Meets == distress).Select(o => o.Label).DefaultIfEmpty("nothing on the menu").Aggregate((a, b) => $"{a} | {b}"));

        var anchorText = string.Join(" ", perceptions.Select(p => p.Block));
        var (memories, stances) = await memory.RecallAsync(partyId, personaId, cast.Select(c => c.Id).ToList(), anchorText, ct);
        var presence = await PresenceAsync(partyId, personaId);
        var rest = onShift ? Hooks.RestOnShift : Hooks.Rest(reserves is { Hunger: >= Hunger.Hungry } ? null : await BeatAsync(partyId, personaId));
        if (responsibilities is not null)
            presence += await responsibilities.RoleAsync(partyId, personaId) + await responsibilities.RenderAsync(partyId, personaId, ctx.Now);
        presence += await GrainFactory.GetGrain<Places.IPlacesGrain>(partyId).GetKeyLinesAsync(personaId);
        if (onShift) presence += "\n" + Hooks.ShiftWins + (reserves is { Hunger: >= Hunger.Hungry } ? " " + Hooks.BreakToEat : string.Empty);
        presence += Desires.DesireRules.Render(wants);
        if (reflex is not null) presence += await reflex.MindAsync(partyId, personaId);
        var ties = await GrainFactory.GetGrain<IPersonaTiesGrain>(WorldKeys.Life(partyId, personaId))
            .RenderAsync(cast.Where(c => c.Id != personaId && c.DefaultDriver != DriverKind.System).Select(c => c.Id).ToList(), here: false);

        var sb = new StringBuilder();
        if (string.IsNullOrWhiteSpace(presence))
            sb.AppendLine($"It is {ctx.Now.ToLocalTime().ToString("dddd HH:mm", CultureInfo.InvariantCulture)}.");
        else
            sb.AppendLine(presence.Trim());
        if (!string.IsNullOrWhiteSpace(nudge)) sb.AppendLine($"Something nudges you: {nudge}");
        if (happenings.Count > 0)
        {
            sb.AppendLine("\n# Lately in the world");
            sb.AppendLine(string.Join("\n", happenings.Select(h => HappeningRules.Line(h, ctx.Now))));
        }
        sb.AppendLine();
        sb.AppendLine("# On your mind");
        sb.AppendLine(memories.Count == 0 && unsaid is null ? "(nothing in particular)" : string.Join("\n", memories.Take(3).Select(m => $"- {m.Snippet}")));
        if (unsaid is not null) sb.AppendLine($"- {unsaid}");
        var tailAt = sb.Length;
        if (mind is not null && MindView.Tail(mind, ctx.Now) is { } tail) sb.AppendLine($"\n{tail}");
        var tailLength = sb.Length - tailAt;
        var notesAt = sb.Length;
        if (TakingStock.Notes(mine, own, ctx.Now) is { } notes) sb.AppendLine($"\n{notes}");
        var notesLength = sb.Length - notesAt;
        if (!string.IsNullOrWhiteSpace(ties)) sb.AppendLine($"\n{ties.Trim()}");
        if (stances.Count > 0)
        {
            sb.AppendLine("\n# Where you stand");
            sb.AppendLine(string.Join("\n", stances.Select(s => $"- {s}")));
        }
        var recentAt = sb.Length;
        sb.AppendLine("\n# What you did recently");
        sb.AppendLine(ctx.RecentOwn.Count == 0
            ? "(nothing yet today)"
            : string.Join("\n", ctx.RecentOwn.Take(5).Select(a => $"- {WorldStream.Ago(a.Ts, ctx.Now)}: {a.Action} {a.Summary}")));
        var recentLength = sb.Length - recentAt;
        sb.AppendLine("\n# The world right now");
        foreach (var p in perceptions)
            sb.AppendLine($"## {p.Title}\n{p.Block}\n");
        var world = sb.ToString();
        var lookingBack = world.Remove(notesAt, notesLength);
        var voicedWorld = mind is null ? world : world.Remove(recentAt, recentLength).Remove(tailAt, tailLength);
        sb.AppendLine("# Options");
        string Read(Affordance a) => Skills.SkillRules.Toward(Desires.DesireRules.Toward(a.Label, ctx.WantAbout(a.TargetId)), Skills.SkillRules.Match(skills, a.Label));
        for (var i = 0; i < options.Count; i++)
            sb.AppendLine($"{i + 1}. {Read(options[i])}");
        sb.AppendLine($"0. {rest}");

        var state = $"{WorldLlm.Identity(self)}{(BentRules.State(self.Name, Bents.Of(self)) is { } standpoint ? $"\n\n{standpoint}" : string.Empty)}\n\n{sb}";
        var optionMap = Enumerable.Range(0, options.Count + 1).ToDictionary(
            i => i.ToString(CultureInfo.InvariantCulture),
            i => (string?)(i == 0 ? rest : Read(options[i - 1])));
        var questions = new Dictionary<string, SystemOneQuestion>
        {
            ["next"] = new ChoiceQuestion($"Which option would {self.Name}, being who they are, most plausibly choose next?", optionMap),
        };
        if (!lookedAlready) questions[Desires.Lack.Key] = Desires.Lack.Question(self.Name);
        if (mayStock) questions[Grip.Key] = Grip.Question(self.Name);
        var mayMull = mind is not null && Mulling.May(lookedAlready, nudge, me?.Asleep == true);
        if (mayMull) questions[Mulling.Key] = Mulling.Question(self.Name);
        var here = me is { IsWalking: false, Asleep: false } ? snapshot?.Places.FirstOrDefault(p => p.Id == me.PlaceId && p.Kind != Places.PlaceKinds.Locale) : null;
        var look = here is null ? null : Places.ArenaFit.Signature(here, now.ToUnixTimeMilliseconds());
        var lastTook = here is null ? default : _felt.GetValueOrDefault(here.Id);
        var takeIn = !lookedAlready && here is not null && (lastTook.Signature != look || lastTook.ArrivedAt != me!.ArrivedAt);
        if (takeIn) questions[Places.ArenaFit.Key] = Places.ArenaFit.Question(self.Name);
        var answers = await judge.For(self.Id).AskAsync(state, questions, ct);
        if (takeIn && answers.Choices.TryGetValue(Places.ArenaFit.Key, out var sits))
            await TakeInAsync(partyId, personaId, self.Name, here!, look!, me!.ArrivedAt, changed: lastTook.Signature is not null && lastTook.Signature != look, Appraisal.Better(sits));
        if (!lookedAlready && answers.Nouls.TryGetValue(Desires.Lack.Key, out var lack))
        {
            var judgedBy = answers.Model ?? string.Empty;
            var usual = _lackUsual.GetValueOrDefault(judgedBy);
            var felt = Desires.Lack.Felt(lack, usual, _lackAt, now, _lackAskedAt);
            if (lack - usual.Mean >= Desires.Lack.Jump(usual) / 2) logger.LogInformation("Lack {Persona} p={P:F2} usual={U:F2}±{S:F2} ({Judge})", self.Name, lack, usual.Mean, usual.Spread, judgedBy);
            _lackUsual[judgedBy] = usual.After(lack);
            if (felt) LackNow(partyId, personaId, self, sb.ToString(), now);
        }
        if (mayStock && answers.Nouls.TryGetValue(Grip.Key, out var stuck))
        {
            var grip = Grip.FromLoss(stuck);
            var chance = TakingStock.Chance(grip, ripe);
            var drawn = Random.Shared.NextDouble() < chance;
            if (chance >= TakingStock.Logged)
                logger.LogInformation("Stock {Persona} grip={Grip:F2} ripe={Ripe:F2} chance={Chance:F2}{Drawn}", self.Name, grip, ripe, chance, drawn ? " → taking stock" : string.Empty);
            if (drawn && await TakeStockAsync(partyId, self, mine, TakingStock.Material(lookingBack, deeds, options.Select(Read), rest, now), mind is not null, ct) is { } stocked)
                return (stocked, false);
        }
        answers.Damp("next", key => int.TryParse(key, out var i) && i >= 1 && i <= options.Count ? Left(options[i - 1]) : 1);
        var choice = int.TryParse(answers.SampleChoice("next", BentRules.ChoiceTemperature(ChoiceTemperature, Bents.Axes(self))), out var c) ? c : 0;
        if (choice < 1 || choice > options.Count)
        {
            if (mayMull && mind is not null && await MullAsync(partyId, self, mind, answers, mine,
                    here is null ? null : Places.PlacesGrain.AtName(here, personaId), now, ct, unsaid) is { } mulled)
                return (mulled, false);
            return (Activity(personaId, self.Name, "life", "rest", "is taking it easy"), false);
        }

        var decided = options[choice - 1];
        var hidden = mind is not null && await HiddenAsync(partyId, personaId, decided, threads);
        if (decided.Look)
            return await ActOnAsync(personaId, self, ctx, decided, decided.Label, null, mind is not null, hidden, ct);

        var where = perceptions.FirstOrDefault(p => p.AppId == decided.AppId)?.Title ?? decided.AppId;
        var knack = Skills.SkillRules.Render(Skills.SkillRules.Match(skills, decided.Label));
        var voicing = LifeChoice.Voicing(WorldLlm.Identity(self), where, self.Name);
        var asked = $"{voicedWorld}\n{knack}# What you've decided\n{decided.Label} ({where})";
        var voiced = mind is null
            ? await llm.For(personaId).CompleteJsonAsync(JobComplexity.General, voicing, asked, ct, 0.8, [LifeChoice.Aside, "intent"], ["decline"], LifeChoice.Refuse)
            : await llm.For(personaId).CompleteJsonAsync(JobComplexity.General, voicing, MindView.Life(mind, now), asked, ct, 0.8, [LifeChoice.Aside, "intent"], ["decline"], LifeChoice.Refuse);
        var thought = voiced?[LifeChoice.Aside]?.ToString();
        var intent = voiced?["intent"]?.ToString() ?? string.Empty;
        if (LifeChoice.Declined(voiced))
        {
            var day = now.ToLocalTime().Date;
            var ateToday = own.Any(a => a.Action == "eat" && DateTimeOffset.FromUnixTimeMilliseconds(a.Ts).LocalDateTime.Date == day);
            WorldActivity declined;
            var shown = hidden ? null : thought;
            if (decided.Meets == Bio.Food && !ateToday)
            {
                logger.LogInformation("Food declined {Persona}: {Label} | {Reason}", self.Name, decided.Label, shown);
                declined = Activity(personaId, self.Name, "life", "rest", $"thought better of it ({decided.Label})", shown);
            }
            else
            {
                logger.LogInformation("Life {Persona} ✗ {Label} | {Thought}", self.Name, decided.Label, shown);
                declined = Activity(personaId, self.Name, "life", "rest", $"thought better of it ({decided.Label})", shown, affordance: decided.Key);
            }
            if (mind is not null)
                await NoteAsync(partyId, personaId, Thought(thought, intent, true, decided, threads, declined.Ts - 1), MindEntries.Deed(declined));
            return (declined, false);
        }

        if (mind is not null) await NoteAsync(partyId, personaId, Thought(thought, intent, false, decided, threads, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        return await ActOnAsync(personaId, self, ctx, decided, intent, thought, mind is not null, hidden, ct);
    }

    private async Task<(WorldActivity Activity, bool Looked)> ActOnAsync(
        Guid personaId, CastMember self, LifeContext ctx, Affordance picked, string intent, string? thought, bool minded, bool hidden, CancellationToken ct)
    {
        var (activity, looked) = await ActAsync(personaId, self, ctx, picked, intent, thought, ct);
        if (hidden && activity.Action is "fizzle" or "error") activity = activity with { Thought = null };
        if (minded) await NoteAsync(ctx.PartyId, personaId, MindEntries.Deed(activity));
        return (activity, looked);
    }

    private async Task<(WorldActivity Activity, bool Looked)> ActAsync(
        Guid personaId, CastMember self, LifeContext ctx, Affordance picked, string intent, string? thought, CancellationToken ct)
    {
        var app = apps.First(a => a.Id == picked.AppId);
        logger.LogInformation("Life {Persona} → {Label} | {Intent}", self.Name, picked.Label, intent);
        try
        {
            var outcome = await app.ActAsync(ctx, picked, string.IsNullOrWhiteSpace(intent) ? picked.Label : intent, thought, ct);
            if (outcome is not null) await TellAsync(ctx.PartyId, personaId, picked.Label);
            return outcome is null
                ? (Activity(personaId, self.Name, app.Id, "fizzle", $"meant to: {picked.Label}", thought), false)
                : (Activity(personaId, self.Name, app.Id, outcome.Action, outcome.Summary, thought, outcome.TargetId, outcome.WithPersonaId, picked.Key, outcome.Among), outcome.Looked);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Life {Persona} failed acting on {Label}", self.Name, picked.Label);
            return (Activity(personaId, self.Name, app.Id, "error", $"tried to {picked.Label}: {WorldStream.Clip(ex.Message, 120)}", thought), false);
        }
    }

    private static MindEntry Thought(string? thought, string intent, bool declined, Affordance decided, IReadOnlyList<ChatGroupInfo> threads, long at)
        => MindEntries.Thought(thought ?? string.Empty, string.IsNullOrWhiteSpace(intent) ? null : intent, declined, at,
            decided.TargetId is { } target && threads.Any(t => t.Id == target) ? target : null);

    private async Task NoteAsync(Guid partyId, Guid personaId, params MindEntry[] entries)
    {
        if (minds is null) return;
        try { await minds.NoteAsync(partyId, personaId, entries); }
        catch (Exception ex) { logger.LogWarning(ex, "Mind note failed for {Persona}", personaId); }
    }

    private async Task<MindSnapshot?> MindAsync(Guid partyId, Guid personaId, Reserves? reserves, IEnumerable<(WorldActivity Raw, Happening Seen)> happenings,
        SelfState? mine, IReadOnlyList<WorldActivity> own, DateTimeOffset now)
    {
        if (minds is null) return null;
        try
        {
            if (!await minds.OnAsync(partyId)) return null;
            var reached = new List<MindEntry>();
            if (reserves is { } body) reached.Add(LifeMind.Body(Bio.Lines(body, now), now.ToUnixTimeMilliseconds()));
            reached.AddRange(LifeMind.World(happenings));
            if (LifeMind.Lived(mine, now) is { } lived) reached.Add(lived);
            await minds.NoteAsync(partyId, personaId, reached.ToArray());
            if (await minds.ReadAsync(partyId, personaId) is not { } mind) return null;
            if (mind.Seeded) return mind;
            var seed = LifeMind.Seed(own);
            if (!await minds.SeedAsync(partyId, personaId, seed)) return mind;
            logger.LogInformation("Mind of {Persona} seeded with {Count} entries", personaId, seed.Count);
            return LifeMind.With(mind, seed) with { Seeded = true };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Mind unavailable for {Persona} this turn", personaId);
            return null;
        }
    }

    private async Task<bool> HiddenAsync(Guid partyId, Guid personaId, Affordance option, IReadOnlyList<ChatGroupInfo> threads)
    {
        try
        {
            if (option.TargetId is { } room && threads.Any(t => t.Id == room)) return await GrainFactory.PrivateRoomAsync(partyId, room);
            if (option.AppId != LifeMind.Messenger) return false;
            var people = option.With is { Count: > 0 } with ? with.ToList() : option.TargetId is { } person ? new List<Guid> { person } : new List<Guid>();
            if (people.Count == 0) return false;
            if (people.Count == 1 && threads.FirstOrDefault(t => t.Kind == ChatGroupKinds.Direct && t.MemberIds?.Contains(personaId) == true && t.MemberIds.Contains(people[0])) is { } dm)
                return await GrainFactory.PrivateRoomAsync(partyId, dm.Id);
            var humans = await GrainFactory.HumansAsync(partyId);
            return people.Any(humans.Contains);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Privacy of {Label} unknown; keeping its thought out of the feed", option.Label);
            return true;
        }
    }

    private async Task<string?> UnsaidAsync(Guid partyId, Guid personaId, IReadOnlyList<CastMember> cast, DateTimeOffset now)
    {
        try
        {
            var carried = await GrainFactory.GetGrain<IPersonaCarriedGrain>(WorldKeys.Life(partyId, personaId)).GetAsync();
            var known = carried.Unsaid.Where(u => cast.Any(c => c.Id == u.TowardId));
            return CarriedRules.OnTheirMind(known, now) is { } unsaid
                ? LettingOn.OnTheirMind(unsaid, cast.First(c => c.Id == unsaid.TowardId).Name, now)
                : null;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "What {PersonaId} carries is unread for this tick", personaId);
            return null;
        }
    }

    private async Task<WorldActivity?> MullAsync(Guid partyId, CastMember self, MindSnapshot mind, SystemOneAnswers answers,
        SelfState? mine, string? where, DateTimeOffset now, CancellationToken ct, string? unsaid = null)
    {
        if (minds is null) return null;
        var bent = Bents.Axes(self);
        var weighing = answers.Nouls.TryGetValue(Mulling.Key, out var w) ? w : Mulling.NoView;
        var ripe = Mulling.Ripeness(mind, now);
        var fresh = Mulling.Fresh(mind);
        var chance = Mulling.Chance(ripe, weighing, fresh, bent);
        var drawn = Random.Shared.NextDouble() < chance;
        if (chance >= Mulling.Logged)
            logger.LogInformation("Mull {Persona} weighing={Weighing:F2} ripe={Ripe:F2}{Stale} chance={Chance:F2}{Drawn}", self.Name, weighing, ripe,
                fresh ? string.Empty : " nothing new", chance, drawn ? " → mulling" : string.Empty);
        if (!drawn) return null;
        try
        {
            var offers = Mulling.Offers(mine, mind, now, unsaid);
            var offered = offers.Select(o => o.Key).ToList();
            string? text = null;
            try
            {
                using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
                budget.CancelAfter(Mulling.Budget);
                text = Mulling.Read(await llm.For(self.Id).CompleteAsync(JobComplexity.CharacterThoughts,
                    Mulling.Brief(WorldLlm.Identity(self)), MindView.Mull(mind, now), Mulling.Ask(now, where, offers), budget.Token,
                    BentRules.MullTemperature(Mulling.Temperature, bent)));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Mulling failed for {Persona}", self.Name);
                if (ct.IsCancellationRequested) return null;
            }
            var at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (text is null || Mulling.Same(text, Mulling.Earlier(mind), BentRules.SameAt(Mulling.SameAt, bent)))
            {
                logger.LogInformation("Mull {Persona}: {Outcome}", self.Name, text is null ? "came to nothing" : $"went over the same again ({text})");
                await minds.MulledAsync(partyId, self.Id, at, true, offered);
                return null;
            }
            await NoteAsync(partyId, self.Id, MindEntries.Mull(text, at));
            await minds.MulledAsync(partyId, self.Id, at, !fresh, offered);
            logger.LogInformation("Mull {Persona}: {Text}", self.Name, text);
            return Activity(self.Id, self.Name, "life", Mulling.Action, Mulling.Summary, text);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Mull lost for {Persona}", self.Name);
            return null;
        }
    }

    private async Task<WorldActivity?> TakeStockAsync(Guid partyId, CastMember self, SelfState? mine, string material, bool minded, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TakingStock.Budget);
            var text = await llm.For(self.Id).CompleteAsync(JobComplexity.CharacterThoughts, TakingStock.Brief(WorldLlm.Identity(self)), material, cts.Token, TakingStock.Temperature);
            if (text is null) return null;
            var read = TakingStock.Read(text);
            var now = DateTimeOffset.UtcNow;
            var earlier = TakingStock.Earlier(mine, now);
            var (judged, like) = read.Upshot is { } said && earlier.Count > 0 ? await SameAsync(self, earlier, said, now) : (null, null);
            var stock = TakingStock.Against(read, mine, now, judged, like);
            await GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, self.Id)).TakeStockAsync(stock.Notes, stock.Upshot, stock.Again);
            var activity = Activity(self.Id, self.Name, "life", TakingStock.Action, TakingStock.Summary, stock.Upshot);
            if (minded && stock.Upshot is { } noted) await NoteAsync(partyId, self.Id, MindEntries.Stock(noted, activity.Ts));
            if (stock.Upshot is { } upshot)
                _ = memory.CaptureAsync(new Services.Memory.Moment(partyId, Services.Memory.MomentSources.Stock, activity.Id,
                    new List<Services.Memory.MomentLine> { new(self.Id, TakingStock.Remembered(upshot), activity.Ts) }, 0,
                    new List<ParticipantView> { new(self.Id, self.Name, self.DefaultDriver) }), CancellationToken.None);
            logger.LogInformation("Stock {Persona}: {Upshot}{Same}", self.Name,
                stock.Again is { } again ? $"came back to the same ({read.Upshot}), still standing: {again}" : stock.Nothing ? "came to nothing" : stock.Upshot ?? "(no So: line)",
                judged is { } p ? $" same={p:F2} against {earlier.Count}" : earlier.Count > 0 && read.Upshot is not null ? $" no view on sameness, word overlap against {earlier.Count}" : string.Empty);
            return activity;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Taking stock failed for {Persona}", self.Name);
            return null;
        }
    }

    private async Task<(double? Same, int? Like)> SameAsync(CastMember self, IReadOnlyList<KeptUpshot> earlier, string upshot, DateTimeOffset now)
    {
        try
        {
            using var cts = new CancellationTokenSource(TakingStock.SameBudget);
            var answers = await judge.For(self.Id).AskAsync(TakingStock.SameState(self.Name, earlier, upshot, now),
                new Dictionary<string, SystemOneQuestion>
                {
                    [TakingStock.SameKey] = TakingStock.SameQuestion(self.Name),
                    [TakingStock.LikeKey] = TakingStock.LikeQuestion(self.Name, earlier),
                }, cts.Token);
            return (answers.Nouls.TryGetValue(TakingStock.SameKey, out var p) ? p : null,
                TakingStock.Like(answers.Choices.GetValueOrDefault(TakingStock.LikeKey), earlier.Count));
        }
        catch (Exception ex)
        {
            logger.LogInformation("Stock {Persona}: no view on sameness ({Error})", self.Name, ex.Message);
            return (null, null);
        }
    }

    private async Task<SelfState?> SelfStateAsync(Guid partyId, Guid personaId)
    {
        try { return await GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, personaId)).GetStateAsync(); }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Self state failed for {Persona}", personaId);
            return null;
        }
    }

    private void LackNow(Guid partyId, Guid personaId, CastMember self, string world, DateTimeOffset now)
    {
        _lackAskedAt = now.ToUnixTimeMilliseconds();
        _ = FeelLackAsync(partyId, personaId, self, world);
    }

    private async Task FeelLackAsync(Guid partyId, Guid personaId, CastMember self, string world)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var json = await llm.For(personaId).CompleteJsonAsync(JobComplexity.General, Desires.Lack.Ask(WorldLlm.Identity(self)), world, cts.Token, 0.7, ["want"]);
            if (Desires.Lack.Read(json?["want"]?.ToString()) is not { } want) return;
            _lackAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            logger.LogInformation("Lack {Persona}: {Want}", self.Name, want);
            await GrainFactory.GetGrain<IWorldClockGrain>(partyId).RecordAsync(Activity(personaId, self.Name, "life", Desires.Lack.Action, want));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Lack failed for {Persona}", self.Name);
        }
    }

    private async Task<List<Desires.Desire>> WantsAsync(Guid partyId, Guid personaId)
    {
        try { return (await GrainFactory.GetGrain<Desires.IDesiresGrain>(WorldKeys.Life(partyId, personaId)).GetAsync()).All.ToList(); }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Desires failed for {Persona}", personaId);
            return new List<Desires.Desire>();
        }
    }

    private async Task<List<Skills.SkillView>> SkillsAsync(Guid partyId, Guid personaId)
    {
        try { return await GrainFactory.GetGrain<Skills.ISkillsGrain>(WorldKeys.Life(partyId, personaId)).GetAsync(); }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Skills failed for {Persona}", personaId);
            return new List<Skills.SkillView>();
        }
    }

    private async Task<Reserves?> ReservesAsync(Guid partyId, Guid personaId, string name, Places.Body? me, Places.PlacesSnapshot? snapshot)
    {
        if (me is null or { Asleep: true }) return null;
        try
        {
            _company = SelfMath.Company(me, snapshot?.Bodies ?? new List<Places.Body>());
            var reserves = await GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, personaId)).LiveBodyAsync(away: me.AwayAs is not null, company: _company);
            if (Bio.Distress(reserves) is { } distress)
                logger.LogInformation("Distress {Persona}: {What} (fed {Fed:F2}, rested {Rested:F2})", name, distress, reserves.Fed, reserves.Rested);
            var bearing = Places.Bearing.Of(reserves);
            try
            {
                if (Places.Bearing.Due(me, bearing, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
                    await GrainFactory.GetGrain<Places.IPlacesGrain>(partyId).SetBearingAsync(personaId, bearing);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Bearing failed for {Persona}", personaId);
            }
            return reserves;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Reserves failed for {Persona}", personaId);
            return null;
        }
    }

    private async Task<Places.PlacesSnapshot?> SnapshotAsync(Guid partyId)
    {
        try { return await GrainFactory.GetGrain<Places.IPlacesGrain>(partyId).GetSnapshotAsync(); }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Places snapshot failed for Life in {Party}", partyId);
            return null;
        }
    }

    private async Task ReviewAtRestAsync(Guid partyId, Guid personaId, bool wrote)
    {
        if (threadReview is null && (!wrote || desireReview is null)) return;
        var cast = await GrainFactory.GetGrain<IPartyGrain>(partyId).GetCastAsync();
        if (cast.FirstOrDefault(c => c.Id == personaId) is not { } self) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ids = cast.Select(c => c.Id).ToList();
        if (threadReview is not null) await threadReview.ReviewAsync(partyId, self, ids, cts.Token);
        if (wrote && desireReview is not null) await desireReview.ReviewAsync(partyId, self, ids, cts.Token);
    }

    private async Task<bool> OnShiftAsync(Guid partyId, Guid personaId)
    {
        try { return (await GrainFactory.GetGrain<Work.IOccupationGrain>(WorldKeys.Life(partyId, personaId)).GetAsync()).OnShift; }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Shift lookup failed for {Persona}", personaId);
            return false;
        }
    }

    private async Task<string?> BeatAsync(Guid partyId, Guid personaId)
    {
        try { return SelfRender.Beat(await GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, personaId)).GetStateAsync(), DateTimeOffset.Now); }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Day beat failed for {Persona}", personaId);
            return null;
        }
    }

    private async Task TellAsync(Guid partyId, Guid personaId, string label)
    {
        try { await GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, personaId)).TellAsync(label); }
        catch (Exception ex) { logger.LogDebug(ex, "Telling an opener failed for {Persona}", personaId); }
    }

    private async Task<string?> PresenceAsync(Guid partyId, Guid personaId)
    {
        try { return await GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, personaId)).GetPresenceAsync(withDay: true); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Presence failed for {Persona}", personaId);
            return null;
        }
    }

    private async Task<AppPerception?> PerceiveSafeAsync(IWorldApp app, LifeContext ctx, CancellationToken ct)
    {
        try { return await app.PerceiveAsync(ctx, ct); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "App {App} perception failed for {Persona}", app.Id, ctx.Self.Name);
            return null;
        }
    }

    private static WorldActivity Activity(Guid personaId, string name, string app, string action, string summary,
        string? thought = null, Guid? target = null, Guid? with = null, string? affordance = null, IReadOnlyList<Guid>? among = null)
        => new()
        {
            PersonaId = personaId, PersonaName = name, App = app, Action = action,
            Summary = summary, Thought = thought, TargetId = target, WithPersonaId = with, Affordance = affordance,
            Among = among?.ToList(),
        };
}

[Alias("PartyTown.World.IPersonaLifeGrain")]
public interface IPersonaLifeGrain : IGrainWithStringKey
{
    [Alias("LiveAsync")]
    Task<WorldActivity> LiveAsync(string? nudge);
}

public static class LifeChoice
{
    public const string Aside = MindView.Aside;

    public const string DeclineCue = $"If, being who you are right now, you wouldn't actually do this after all, set decline to true and say why in the {Aside}.";

    public static string Shape(string name)
    {
        var first = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
        return $$"""{"{{Aside}}": "<one sentence of {{first}}'s inner voice, first person, the way a novel would give it: what is on {{first}}'s mind>", "intent": "<what exactly you want to say or do, concrete, 1-2 sentences: the substance, not how to word it (no length, language or words to avoid)>", "decline": <true if you wouldn't actually do this after all, else false>}""";
    }

    public static string Voicing(string identity, string where, string name)
        => $"{identity}\n\nYou've decided what to do next. Say what's on your mind and what exactly you'll do: only this one thing, in {where}, nothing from elsewhere.\n{DeclineCue}\nOutput ONLY JSON: {Shape(name)}";

    public static bool Declined(System.Text.Json.Nodes.JsonObject? voiced)
        => string.Equals(voiced?["decline"]?.ToString(), "true", StringComparison.OrdinalIgnoreCase);

    public const int MaxIntent = 600;

    public static string? Refuse(System.Text.Json.Nodes.JsonObject voiced)
        => voiced["intent"]?.ToString() is { Length: > MaxIntent } intent ? $"intent ran on ({intent.Length} chars)" : null;
}

public static class LifeMenu
{
    public static List<Affordance> Seat(IEnumerable<IEnumerable<Affordance>> apps, Func<Affordance, double> pull, string? distress, int seats, int perApp,
        IReadOnlyCollection<string>? needs = null, double strain = 0)
    {
        bool Relieves(Affordance a) => distress is not null && a.Meets == distress;
        List<(Affordance A, double P)> Rank(IEnumerable<(Affordance A, double P)> scored)
        {
            var byPull = scored.OrderByDescending(x => Relieves(x.A)).ThenByDescending(x => x.P).ToList();
            var kept = (needs ?? Array.Empty<string>()).Select(need => byPull.FindIndex(x => x.A.Meets == need)).Where(i => i >= 0).ToHashSet();
            return byPull.Select((x, i) => (x, Kept: kept.Contains(i))).OrderByDescending(x => x.Kept).Select(x => x.x).ToList();
        }
        var ranked = Rank(apps.SelectMany(app => Rank(app.Select(a => (a, pull(a)))).Take(perApp))).Select(x => x.A).ToList();
        return ranked.Take(Bio.Seats(seats, ranked.Any(Relieves), strain)).ToList();
    }
}

public static class Settling
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    public static int Penalty(Affordance a, TimeSpan? sinceWalk, bool promised = false)
    {
        if (a.AppId != "places" || sinceWalk is not { } since || since >= Window || a.Priority >= 3 || promised) return 0;
        return a.Verb switch
        {
            "go" => 2,
            "join" => 1,
            { } v when v.StartsWith("spot:", StringComparison.Ordinal) => 1,
            _ => 0,
        };
    }
}

public static class SecondThoughts
{
    public static readonly TimeSpan For = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan Longest = TimeSpan.FromHours(4);
    public const double Floor = 0.1;
    public const int Memory = 40;

    public static bool Is(WorldActivity a) => a is { Action: "rest", Affordance: not null };

    public static double Left(Affordance a, string? distress, IEnumerable<WorldActivity> own, DateTimeOffset now)
        => distress is not null && a.Meets == distress ? 1 : Left(a.Key, own, now);

    public static double Left(string key, IEnumerable<WorldActivity> own, DateTimeOffset now)
    {
        var refused = own.Where(a => Is(a) && a.Affordance == key).Select(a => a.Ts).ToList();
        if (refused.Count == 0) return 1;
        var window = Math.Min(For.TotalMilliseconds * Math.Pow(2, refused.Count - 1), Longest.TotalMilliseconds);
        var x = Math.Clamp((now.ToUnixTimeMilliseconds() - refused.Max()) / window, 0, 1);
        return Floor + (1 - Floor) * x * x;
    }

    public static int Seats(double left) => left < 0.5 ? 2 : left < 1 ? 1 : 0;
}
