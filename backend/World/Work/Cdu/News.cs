using System.Globalization;

namespace PartyTown.World.Work.Cdu;

public static class NewsKinds
{
    public const string Began = "began";
    public const string Call = "call";
    public const string HandedIn = "handed-in";
    public const string Reviewed = "reviewed";
    public const string Ended = "ended";
    public const string Pr = "pr";
    public const string Word = "word";
    public const string Merged = "merged";
    public const string Closed = "closed";
    public const string Live = "live";
    public const string Issue = "issue";
    public const string IssueClosed = "issue-closed";
    public const string Trouble = "trouble";
    public const string Back = "back";
    public const string Freed = "freed";
}

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.PullRequest")]
public sealed record PullRequest(
    [property: Id(0)] int Number,
    [property: Id(1)] string Url,
    [property: Id(2)] string Checks,
    [property: Id(3)] bool Conflicts);

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.News")]
public sealed record News(
    [property: Id(0)] long N,
    [property: Id(1)] long At,
    [property: Id(2)] string Kind)
{
    [Id(3)] public int? Ticket { get; init; }
    [Id(4)] public Stint? Stint { get; init; }
    [Id(5)] public PullRequest? Pr { get; init; }
    [Id(6)] public bool Approves { get; init; }
    [Id(7)] public bool OnlyComment { get; init; }
    [Id(8)] public string? Title { get; init; }
    [Id(9)] public string? Body { get; init; }
    [Id(10)] public string? Url { get; init; }
    [Id(11)] public int? Number { get; init; }
    [Id(12)] public string? Branch { get; init; }
    [Id(13)] public Guid? StintId { get; init; }

    public static News? Of(CduEntry e)
    {
        var news = new News(e.N, e.At, e.Kind) { Ticket = e.Int("ticket") };
        switch (e.Kind)
        {
            case NewsKinds.Began or NewsKinds.Ended:
                return e.Read<CduStint>("stint") is { } stint && Sat(stint) is { } began ? news with { Stint = began, Ticket = stint.Ticket, Branch = stint.Branch } : null;
            case NewsKinds.HandedIn or NewsKinds.Pr:
                return e.Read<CduPr>("pr") is { } pr ? news with { Pr = new PullRequest(pr.Number, pr.Url, pr.Checks, pr.Conflicts), Title = e.Str("title"), Body = e.Str("body") } : null;
            case NewsKinds.Reviewed:
                return news with { Approves = e.Str("verdict") == "approve", Body = e.Str("body"), StintId = Guid.TryParse(e.Str("stint"), out var sat) ? sat : null };
            case NewsKinds.Word:
                return news with { Approves = e.Str("verdict") == "approve", OnlyComment = e.Str("verdict") == "comment", Body = e.Str("body"), Number = e.Int("pr") };
            case NewsKinds.Merged or NewsKinds.Closed or NewsKinds.Live:
                return news with { Number = e.Int("pr") };
            case NewsKinds.Issue or NewsKinds.IssueClosed:
                return news with { Number = e.Int("number"), Title = e.Str("title"), Body = e.Str("body"), Url = e.Str("url") };
            case NewsKinds.Trouble or NewsKinds.Back:
                return news with { Body = e.Str("text") ?? e.Text, Number = e.Int("status") };
            default:
                return null;
        }
    }

    public static Stint? Sat(CduStint s) => Guid.TryParse(s.Id, out var id) && Guid.TryParse(s.Engineer.Id, out var who)
        ? new Stint
        {
            Id = id, Who = who, Name = s.Engineer.Name, Kind = s.Kind, Ticket = s.Ticket, StartedAt = s.StartedAt, EndedAt = s.EndedAt, Outcome = s.Outcome,
            Commits = s.Commits?.Count ?? 0, Files = s.Stat?.Files ?? 0, Insertions = s.Stat?.Insertions ?? 0, Deletions = s.Stat?.Deletions ?? 0,
            Usd = s.Usd, Said = TicketRules.Cut(s.Said, TicketRules.EntryMax), Error = TicketRules.Cut(s.Error, 600),
        }
        : null;
}

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.Told")]
public sealed record Told(
    [property: Id(0)] string Kind,
    [property: Id(1)] int? Ticket)
{
    [Id(2)] public string? Channel { get; init; }
    [Id(3)] public Guid? Who { get; init; }
    [Id(4)] public string? Deed { get; init; }
    [Id(5)] public List<Guid> Lifted { get; init; } = new();
    [Id(6)] public List<Guid> Sunk { get; init; } = new();
    [Id(7)] public Guid? ToId { get; init; }
    [Id(8)] public string? ToThem { get; init; }
}

public static class NewsRules
{
    private const int Quoted = 300;

    public static List<Told> Apply(TrackerState state, IEnumerable<News> news, long now)
    {
        var told = new List<Told>();
        foreach (var n in news.Where(n => n.N > state.News).OrderBy(n => n.N))
        {
            state.News = n.N;
            var held = TicketRules.HeldUp(state);
            if (One(state, n, now) is { } line) told.Add(line);
            TicketRules.Staffed(state, now);
            var free = held.Where(t => TicketRules.Takeable(state).Contains(t)).ToList();
            if (free.Count > 0) told.Add(new Told(NewsKinds.Freed, free[0].Number) { Channel = $"What {string.Join(" and ", free.Select(t => t.Name))} waited for is out of the way. Ready to take." });
        }
        return told;
    }

    private static Told? One(TrackerState state, News n, long now)
    {
        switch (n.Kind)
        {
            case NewsKinds.Began when n.Stint is { } began:
                TicketRules.Began(state, began);
                if (Of(state, began.Ticket) is { } branched && n.Branch is { } branch && began.Kind == StintKinds.Build) branched.Branch = branch;
                return null;
            case NewsKinds.Ended when n.Stint is { } ended:
                return Ended(state, ended, n.At);
            case NewsKinds.Trouble:
                if (state.Trouble is not null) return null;
                (state.Trouble, state.TroubleSince) = (n.Body, n.At);
                return new Told(n.Kind, null) { Channel = $"The benches are down: {n.Body}. Nobody here can fix that; it's with {TicketRules.TheOne}." };
            case NewsKinds.Back:
                if (state.Trouble is null) return null;
                (state.Trouble, state.TroubleSince) = (null, null);
                return new Told(n.Kind, null) { Channel = "The benches work again." };
            case NewsKinds.Issue when n is { Number: { } issue, Title: { } title }:
                return Asked(state, issue, title, n.Body ?? string.Empty, now);
            case NewsKinds.IssueClosed when state.Tickets.FirstOrDefault(t => t.Issue == n.Number && t.Status is TicketStatus.Inbox or TicketStatus.Ready) is { } gone:
                TicketRules.Stand(gone, TicketStatus.Dropped);
                TicketRules.Note(gone, now, null, TicketRules.TheOne, EntryKinds.Moved, "closed the issue it came from");
                return null;
        }
        return Of(state, n.Ticket) is { } ticket ? OnTicket(state, ticket, n, now) : null;
    }

    private static Told? OnTicket(TrackerState state, Ticket t, News n, long now)
    {
        switch (n.Kind)
        {
            case NewsKinds.HandedIn when n.Pr is { } pr:
                (t.Pr, t.PrUrl, t.Checks, t.Conflicts) = (pr.Number, pr.Url, pr.Checks, pr.Conflicts);
                var alone = state.Staff.All(id => id == t.AssigneeId);
                TicketRules.Stand(t, alone ? TicketStatus.Waiting : TicketStatus.Review);
                TicketRules.Note(t, n.At, t.AssigneeId, t.Assignee ?? "someone", EntryKinds.HandedIn, $"{n.Title}\n\n{n.Body}".Trim());
                return new Told(n.Kind, t.Number) { Channel = $"{t.Assignee} handed in {t.Name}: PR #{pr.Number}. {(alone ? "It's with the One now." : "It needs a colleague's eyes before the One sees it.")}" };
            case NewsKinds.Reviewed:
                var sat = state.Stints.LastOrDefault(s => s.Id == n.StintId);
                var reviewer = sat?.Name ?? t.Reviewer ?? "A colleague";
                TicketRules.Note(t, n.At, sat?.Who ?? t.ReviewerId, reviewer, EntryKinds.Review, $"{(n.Approves ? TicketRules.Approved : "Wants changes.")} {n.Body}".Trim());
                if (t.Status == TicketStatus.Review) TicketRules.Stand(t, n.Approves && Broken(t) is null ? TicketStatus.Waiting : TicketStatus.Doing);
                return new Told(n.Kind, t.Number)
                {
                    Channel = n.Approves ? $"{reviewer} approved {t.Name}. {Next(t)}" : $"{reviewer} wants changes on {t.Name}: {WorldStream.Clip(n.Body, Quoted)}",
                    ToId = t.AssigneeId,
                    ToThem = n.Approves ? $"{reviewer} approved your work on {t.Name}. {Next(t)}" : $"{reviewer} went through your work on {t.Name} and wants changes.",
                };
            case NewsKinds.Word:
                TicketRules.Note(t, n.At, null, TicketRules.TheOne, EntryKinds.Word, n.Body ?? (n.Approves ? TicketRules.Approved : "Wants changes."));
                if (!n.Approves && t.Status is TicketStatus.Waiting or TicketStatus.Review) TicketRules.Stand(t, TicketStatus.Doing);
                return new Told(n.Kind, t.Number) { Channel = $"The One, on {t.Name}: \"{WorldStream.Clip(n.Body ?? "approved", Quoted)}\"" };
            case NewsKinds.Pr when n.Pr is { } seen:
                var failsNow = seen.Checks == "failing" && t.Checks != "failing";
                var clashesNow = seen.Conflicts && !t.Conflicts;
                if (seen.Checks != t.Checks && seen.Checks is "failing" or "passing") TicketRules.Note(t, n.At, null, "GitHub", EntryKinds.Pr, seen.Checks == "failing" ? "The checks fail." : "The checks pass.");
                if (clashesNow) TicketRules.Note(t, n.At, null, "GitHub", EntryKinds.Pr, "It no longer merges cleanly.");
                (t.Checks, t.Conflicts) = (seen.Checks, seen.Conflicts);
                if (!failsNow && !clashesNow || t.Status is not (TicketStatus.Review or TicketStatus.Waiting)) return null;
                TicketRules.Stand(t, TicketStatus.Doing);
                return new Told(n.Kind, t.Number) { Channel = failsNow ? $"The checks on {t.Name} fail. Back to {t.Assignee}." : $"{t.Name} no longer fits what's on master. Back to {t.Assignee}." };
            case NewsKinds.Merged:
                (t.Status, t.LandedAt) = (TicketStatus.Merged, n.At);
                TicketRules.Note(t, n.At, null, TicketRules.TheOne, EntryKinds.Pr, $"Merged PR #{n.Number}.");
                return new Told(n.Kind, t.Number) { Channel = $"The One merged {t.Name}. It's in the world with the next release.", Lifted = Makers(t) };
            case NewsKinds.Closed:
                TicketRules.Note(t, n.At, null, TicketRules.TheOne, EntryKinds.Pr, $"Closed PR #{n.Number} without merging.");
                var makers = Makers(t);
                TicketRules.Stand(t, TicketStatus.Dropped);
                return new Told(n.Kind, t.Number) { Channel = $"The One closed {t.Name} without merging it.", Sunk = makers };
            case NewsKinds.Live:
                (t.Status, t.LandedAt) = (TicketStatus.Live, n.At);
                TicketRules.Note(t, n.At, null, "GitHub", EntryKinds.Pr, "It's live.");
                return new Told(n.Kind, t.Number)
                {
                    Channel = $"{t.Name} is live{(t.Source == TicketSource.Person && !(t.ReporterId is { } by && state.Staff.Contains(by)) ? $". {t.Reporter} asked for it" : string.Empty)}.",
                    Lifted = Makers(t), ToId = t.ReporterId,
                    ToThem = $"What you brought up has changed here: \"{t.Title}\". It works differently from now on.",
                };
            default:
                return null;
        }
    }

    private static string? Broken(Ticket t) => t.Checks == "failing" ? "its checks fail" : t.Conflicts ? "it no longer fits what's on master" : null;

    private static string Next(Ticket t)
        => t.Status == TicketStatus.Waiting ? "It's with the One now." : Broken(t) is { } why ? $"But {why}, so it's back with {t.Assignee}." : $"It stands at {t.Status}.";

    private static Told? Asked(TrackerState state, int issue, string title, string body, long now)
    {
        if (state.Tickets.FirstOrDefault(t => t.Issue == issue) is { } known)
        {
            if (known.Status is TicketStatus.Inbox or TicketStatus.Ready) (known.Title, known.Body) = (WorldStream.Clip(title, TicketRules.TitleMax), TicketRules.Cut(body, TicketRules.BodyMax) ?? string.Empty);
            else if (known.Status == TicketStatus.Dropped)
            {
                TicketRules.Stand(known, TicketStatus.Ready);
                TicketRules.Note(known, now, null, TicketRules.TheOne, EntryKinds.Moved, "asked for it again");
            }
            return null;
        }
        var ticket = new Ticket
        {
            Number = ++state.Last, Kind = title.StartsWith("fix", StringComparison.OrdinalIgnoreCase) || title.Contains("bug", StringComparison.OrdinalIgnoreCase) ? TicketKinds.Bug : TicketKinds.Feature,
            Title = WorldStream.Clip(title, TicketRules.TitleMax), Body = TicketRules.Cut(body, TicketRules.BodyMax) ?? string.Empty, Reporter = TicketRules.TheOne,
            Source = TicketSource.GitHub, Issue = issue, Status = TicketStatus.Ready, At = now, UpdatedAt = now,
        };
        state.Tickets.Add(ticket);
        return new Told(NewsKinds.Issue, ticket.Number) { Channel = $"The One asks for {ticket.Name}. It's ready to take." };
    }

    private static Told Ended(TrackerState state, Stint stint, long at)
    {
        var known = state.Stints.FindIndex(s => s.Id == stint.Id);
        var minutes = known >= 0 ? state.Stints[known].Minutes : 0;
        var kept = stint with { Minutes = minutes, EndedAt = stint.EndedAt ?? at };
        if (known >= 0) state.Stints[known] = kept;
        else TicketRules.Began(state, kept);
        var ticket = Of(state, stint.Ticket);
        if (ticket is not null)
        {
            ticket.Usd += stint.Usd;
            if (stint.Kind == StintKinds.Build) ticket.Stints++;
            if (stint is { Kind: StintKinds.Build, Commits: > 0 } && !ticket.Builders.Contains(stint.Who)) ticket.Builders.Add(stint.Who);
            if (stint.Outcome == StintOutcomes.HandedIn) ticket.Stints = 0;
            if (ticket.ReviewerId == stint.Who && ticket.Status == TicketStatus.Review) (ticket.ReviewerId, ticket.Reviewer) = (null, null);
            TicketRules.Note(ticket, at, stint.Who, stint.Name, EntryKinds.Stint, Line(kept));
        }
        if (stint is { Kind: StintKinds.Sort, Outcome: StintOutcomes.Sorted or StintOutcomes.Left }) state.SortedAt = Math.Max(state.SortedAt, stint.StartedAt);
        return new Told(NewsKinds.Ended, stint.Ticket)
        {
            Who = stint.Who, Deed = Deed(kept, ticket),
            Channel = stint.Outcome switch
            {
                StintOutcomes.Failed => $"{stint.Name}'s bench broke down{(ticket is null ? string.Empty : $" on {ticket.Name}")}: {WorldStream.Clip(stint.Error ?? "no reason given", Quoted)}",
                StintOutcomes.Restarted => $"The benches restarted while {stint.Name} was at one{(ticket is null ? string.Empty : $", on {ticket.Name}")}. They work again{(stint.Error is { } lost ? $". {WorldStream.Clip(lost, Quoted)}" : ", and nothing is lost")}.",
                _ => null,
            },
        };
    }

    public static string Line(Stint stint)
    {
        var how = $"{Spell(stint)} at the bench, {Outcome(stint)}{Changed(stint)}, {WorksScreen.Money(stint.Usd)}.";
        return stint.Said is { Length: > 0 } said && stint.Outcome is not (StintOutcomes.HandedIn or StintOutcomes.Reviewed) ? $"{how}\nLeft off with: {said}" : how;
    }

    private static string Deed(Stint stint, Ticket? ticket)
    {
        var on = ticket is null ? string.Empty : $" {ticket.Name}";
        return stint.Outcome switch
        {
            StintOutcomes.HandedIn => $"handed in{on} after {Spell(stint)} at the bench{Changed(stint)}",
            StintOutcomes.Reviewed => $"went through {ticket?.Assignee ?? "a colleague"}'s work on{on} and {(ticket?.Entries.LastOrDefault(e => e.Kind == EntryKinds.Review && e.ById == stint.Who) switch
            {
                null => "gave a verdict",
                { Text: var said } when said.StartsWith(TicketRules.Approved, StringComparison.Ordinal) => ticket.Status == TicketStatus.Waiting ? "approved it: it's with the One now" : "approved it",
                _ => "asked for changes",
            })}",
            StintOutcomes.PutDown => $"put{on} down after {Spell(stint)} at the bench",
            StintOutcomes.Failed => $"sat down to{on}, but the bench broke down: {WorldStream.Clip(stint.Error ?? "no reason given", 120)}",
            StintOutcomes.Restarted => $"was cut off{(ticket is null ? string.Empty : $" on{on}")} when the benches restarted; they work again and it can go on{Changed(stint)}",
            StintOutcomes.Told => "looked something up at the bench and told the others what it was",
            _ when stint.Kind == StintKinds.Look => $"looked for something at the bench for {Spell(stint)}, and told nobody what came of it",
            _ when stint.Kind == StintKinds.Sort => $"spent {Spell(stint)} at the bench sorting out what came in",
            _ when stint.Kind == StintKinds.Review => $"started on a review of{on} and got up without a verdict",
            _ => $"worked on{on} for {Spell(stint)} at the bench and left it unfinished{Changed(stint)}",
        };
    }

    private static string Outcome(Stint stint) => stint.Outcome switch
    {
        StintOutcomes.HandedIn => "handed in",
        StintOutcomes.Reviewed => "gave a verdict",
        StintOutcomes.Sorted => "sorted the inbox",
        StintOutcomes.Told => "found it out and told the others",
        StintOutcomes.PutDown => "put it down",
        StintOutcomes.OutOfTime => "ran out of time",
        StintOutcomes.OutOfMoney => "ran out of allowance",
        StintOutcomes.Stopped => "was stopped",
        StintOutcomes.Restarted => "cut off by a restart of the benches",
        StintOutcomes.Failed => $"the bench broke down ({WorldStream.Clip(stint.Error ?? "no reason given", 200)})",
        _ when stint.Kind == StintKinds.Sort => "decided on nothing yet",
        _ => "got up without finishing",
    };

    private static string Spell(Stint stint) => $"{Math.Max(1, (int)Math.Round(((stint.EndedAt ?? stint.StartedAt) - stint.StartedAt) / 60_000.0)).ToString(CultureInfo.InvariantCulture)} min";

    private static string Changed(Stint stint) => stint.Commits == 0 ? string.Empty
        : $", {stint.Commits} commit{(stint.Commits == 1 ? string.Empty : "s")}, {stint.Files} file{(stint.Files == 1 ? string.Empty : "s")} (+{stint.Insertions} −{stint.Deletions})";

    private static List<Guid> Makers(Ticket t)
        => t.Builders.Concat(t.Entries.Where(e => e.Kind is EntryKinds.HandedIn or EntryKinds.Review && e.ById is not null).Select(e => e.ById!.Value)).Distinct().ToList();

    private static Ticket? Of(TrackerState state, int? number) => number is { } n ? TicketRules.Find(state, n) : null;
}
