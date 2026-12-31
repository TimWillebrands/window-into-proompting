namespace PartyTown.World.Work.Cdu;

public static class TicketKinds
{
    public const string Bug = "bug";
    public const string Feature = "feature";
    public const string Chore = "chore";

    public static string Of(string? said) => said?.Trim().ToLowerInvariant() switch
    {
        Bug or "fix" or "defect" => Bug,
        Chore or "cleanup" or "docs" => Chore,
        _ => Feature,
    };
}

public static class TicketStatus
{
    public const string Inbox = "inbox";
    public const string Ready = "ready";
    public const string Doing = "doing";
    public const string Review = "review";
    public const string Waiting = "waiting";
    public const string Merged = "merged";
    public const string Live = "live";
    public const string Dropped = "dropped";

    public static readonly string[] InOrder = { Inbox, Ready, Doing, Review, Waiting, Merged, Live, Dropped };

    public static bool Open(string status) => status is not (Merged or Live or Dropped);
}

public static class TicketNeeds
{
    public const string Nothing = "nothing";
    public const string Colleague = "colleague";
    public const string TheOne = "the One";
    public const string Another = "another ticket";
}

public static class TicketSource
{
    public const string Person = "person";
    public const string GitHub = "github";
}

public static class EntryKinds
{
    public const string Comment = "comment";
    public const string Moved = "moved";
    public const string HandedIn = "handed-in";
    public const string Review = "review";
    public const string Word = "word";
    public const string Stint = "stint";
    public const string Pr = "pr";
}

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.TicketEntry")]
public sealed record TicketEntry(
    [property: Id(0)] long At,
    [property: Id(1)] Guid? ById,
    [property: Id(2)] string By,
    [property: Id(3)] string Kind,
    [property: Id(4)] string Text);

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.Ticket")]
public sealed class Ticket
{
    [Id(0)] public int Number { get; set; }
    [Id(1)] public string Kind { get; set; } = TicketKinds.Feature;
    [Id(2)] public string Title { get; set; } = string.Empty;
    [Id(3)] public string Body { get; set; } = string.Empty;
    [Id(4)] public string? DoneWhen { get; set; }
    [Id(5)] public string Status { get; set; } = TicketStatus.Inbox;
    [Id(6)] public Guid? AssigneeId { get; set; }
    [Id(7)] public string? Assignee { get; set; }
    [Id(8)] public Guid? ReviewerId { get; set; }
    [Id(9)] public string? Reviewer { get; set; }
    [Id(10)] public Guid? ReporterId { get; set; }
    [Id(11)] public string Reporter { get; set; } = string.Empty;
    [Id(12)] public string Source { get; set; } = TicketSource.Person;
    [Id(13)] public int? Issue { get; set; }
    [Id(14)] public string? Branch { get; set; }
    [Id(15)] public int? Pr { get; set; }
    [Id(16)] public string? PrUrl { get; set; }
    [Id(17)] public string? Checks { get; set; }
    [Id(18)] public bool Conflicts { get; set; }
    [Id(19)] public List<TicketEntry> Entries { get; set; } = new();
    [Id(20)] public long At { get; set; }
    [Id(21)] public long UpdatedAt { get; set; }
    [Id(22)] public double Usd { get; set; }
    [Id(23)] public int Stints { get; set; }
    [Id(24)] public bool AsksTheOne { get; set; }
    [Id(25)] public long? LandedAt { get; set; }
    [Id(26)] public List<Guid> Builders { get; set; } = new();
    [Id(27)] public int? WaitsFor { get; set; }

    public string Name => $"#{Number}, \"{Title}\"";
}

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.TicketDraft")]
public sealed record TicketDraft(
    [property: Id(0)] string Title,
    [property: Id(1)] string Body,
    [property: Id(2)] string? DoneWhen,
    [property: Id(3)] string Kind,
    [property: Id(4)] Guid? ReporterId,
    [property: Id(5)] string Reporter,
    [property: Id(6)] bool Ready = false);

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.TicketSort")]
public sealed record TicketSort(
    [property: Id(0)] bool Keep,
    [property: Id(1)] string? Title,
    [property: Id(2)] string? Body,
    [property: Id(3)] string? DoneWhen,
    [property: Id(4)] string? Kind,
    [property: Id(5)] string Reason);

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.TicketAnswer")]
public sealed record TicketAnswer(
    [property: Id(0)] Ticket? Ticket,
    [property: Id(1)] string? Refusal)
{
    public static TicketAnswer Yes(Ticket ticket) => new(ticket, null);

    public static TicketAnswer No(string why) => new(null, why);
}

public static class StintKinds
{
    public const string Build = "build";
    public const string Review = "review";
    public const string Sort = "sort";
    public const string Look = "look";
}

public static class StintOutcomes
{
    public const string HandedIn = "handed-in";
    public const string Reviewed = "reviewed";
    public const string Sorted = "sorted";
    public const string Told = "told";
    public const string PutDown = "put-down";
    public const string Left = "left";
    public const string OutOfTime = "out-of-time";
    public const string OutOfMoney = "out-of-money";
    public const string Stopped = "stopped";
    public const string Restarted = "restarted";
    public const string Failed = "failed";
    public const string Unknown = "unknown";
}

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.Stint")]
public sealed record class Stint
{
    [Id(0)] public Guid Id { get; init; }
    [Id(1)] public Guid Who { get; init; }
    [Id(2)] public string Name { get; init; } = string.Empty;
    [Id(3)] public string Kind { get; init; } = StintKinds.Build;
    [Id(4)] public int? Ticket { get; init; }
    [Id(5)] public long StartedAt { get; init; }
    [Id(6)] public int Minutes { get; init; }
    [Id(7)] public long? EndedAt { get; init; }
    [Id(8)] public string? Outcome { get; init; }
    [Id(9)] public int Commits { get; init; }
    [Id(10)] public int Files { get; init; }
    [Id(11)] public int Insertions { get; init; }
    [Id(12)] public int Deletions { get; init; }
    [Id(13)] public double Usd { get; init; }
    [Id(14)] public string? Said { get; init; }
    [Id(15)] public string? Error { get; init; }
}

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.TrackerState")]
public sealed class TrackerState
{
    [Id(0)] public List<Ticket> Tickets { get; set; } = new();
    [Id(1)] public int Last { get; set; }
    [Id(2)] public List<Stint> Stints { get; set; } = new();
    [Id(3)] public long News { get; set; }
    [Id(4)] public Guid? ChannelId { get; set; }
    [Id(5)] public string? Trouble { get; set; }
    [Id(6)] public long? TroubleSince { get; set; }
    [Id(7)] public long SortedAt { get; set; }
    [Id(8)] public List<Guid> Briefed { get; set; } = new();
    [Id(9)] public List<Guid> Staff { get; set; } = new();
}

public static class TicketRules
{
    public const string TheOne = "the One";
    public const string Tracker = "the tracker";
    public const string Approved = "Approved.";
    private const string Took = "took it";
    public const int TitleMax = 120;
    public const int BodyMax = 6000;
    public const int DoneMax = 1000;
    public const int EntryMax = 4000;
    public const int MaxWaiting = 4;
    public const int KeptLanded = 150;
    public const int KeptEntries = 120;
    public const int MaxInbox = 40;
    public const int KeptStints = 80;
    public static readonly TimeSpan Overdue = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan LookAgain = TimeSpan.FromDays(1);

    public static Ticket? Find(TrackerState state, int number) => state.Tickets.FirstOrDefault(t => t.Number == number);

    public static Ticket? InHand(TrackerState state, Guid who) => state.Tickets.FirstOrDefault(t => t.Status == TicketStatus.Doing && t.AssigneeId == who);

    public static List<Ticket> ToReview(TrackerState state, Guid who, long now)
        => state.Tickets.Where(t => t.Status == TicketStatus.Review && !TheirOwn(state, t, who) && !ReadByAnother(state, t, who, now)).OrderBy(t => t.UpdatedAt).ToList();

    private static bool ReadByAnother(TrackerState state, Ticket ticket, Guid who, long now)
        => ticket.ReviewerId is { } reader && reader != who && AtBench(state, reader, now) is { Kind: StintKinds.Review } stint && stint.Ticket == ticket.Number;

    public static bool TheirOwn(TrackerState state, Ticket ticket, Guid who)
        => ticket.AssigneeId == who || (ticket.Builders.Contains(who) && state.Staff.Any(s => s != ticket.AssigneeId && !ticket.Builders.Contains(s)));

    public static Ticket? HeldUpBy(TrackerState state, Ticket ticket)
        => ticket.WaitsFor is { } n && Find(state, n) is { } first && TicketStatus.Open(first.Status) ? first : null;

    public static List<Ticket> HeldUp(TrackerState state) => In(state, TicketStatus.Ready).Where(t => HeldUpBy(state, t) is not null).ToList();

    public static List<Ticket> Takeable(TrackerState state)
        => state.Tickets.Where(t => t.Status == TicketStatus.Ready && HeldUpBy(state, t) is null).OrderByDescending(t => t.Source == TicketSource.GitHub).ThenBy(t => t.ReporterId is { } by && state.Staff.Contains(by))
            .ThenByDescending(t => t.Kind == TicketKinds.Bug).ThenBy(t => t.At).ToList();

    public static List<Ticket> In(TrackerState state, string status) => state.Tickets.Where(t => t.Status == status).OrderBy(t => t.UpdatedAt).ToList();

    public static bool LookedAt(TrackerState state, Ticket ticket) => ticket.Entries.LastOrDefault() is { ById: { } by } && state.Staff.Contains(by);

    public static List<Ticket> ToSort(TrackerState state, long now)
        => In(state, TicketStatus.Inbox).Where(t => now - state.SortedAt > (long)LookAgain.TotalMilliseconds || (t.UpdatedAt > state.SortedAt && !LookedAt(state, t))).ToList();

    public static bool Full(TrackerState state) => state.Tickets.Count(t => t is { Status: TicketStatus.Waiting, AsksTheOne: false }) >= MaxWaiting;

    public static bool Running(Stint stint, long now) => stint.EndedAt is null && now < stint.StartedAt + (stint.Minutes * 60_000L) + (long)Overdue.TotalMilliseconds;

    public static Stint? AtBench(TrackerState state, Guid who, long now) => state.Stints.LastOrDefault(s => s.Who == who && Running(s, now));

    public static List<Stint> Sitting(TrackerState state, long now) => state.Stints.Where(s => Running(s, now)).ToList();

    public static Ticket? Like(TrackerState state, string title)
    {
        var words = Words(title);
        return words.Count == 0 ? null : state.Tickets.Where(t => TicketStatus.Open(t.Status)).FirstOrDefault(t => Shared(words, Words(t.Title)) >= 0.6);
    }

    public static TicketAnswer File(TrackerState state, TicketDraft draft, long now)
    {
        var title = WorldStream.Clip(draft.Title.Trim(), TitleMax);
        if (title.Length < 4) return TicketAnswer.No("A ticket needs a title that says what's wrong or wanted.");
        if (draft is { Ready: false } && In(state, TicketStatus.Inbox).Count >= MaxInbox) return TicketAnswer.No("The inbox is full. Someone has to go through it before anything new fits.");
        if (Like(state, title) is { } there) return TicketAnswer.No($"There's a ticket like it already: {there.Name} ({there.Status}). Comment on that one if you have something to add.");
        var ticket = Add(state, draft with { Title = title }, now);
        return TicketAnswer.Yes(ticket);
    }

    private static Ticket Add(TrackerState state, TicketDraft draft, long now)
    {
        var ticket = new Ticket
        {
            Number = ++state.Last, Kind = TicketKinds.Of(draft.Kind), Title = draft.Title, Body = Cut(draft.Body, BodyMax) ?? string.Empty,
            DoneWhen = Cut(draft.DoneWhen, DoneMax), ReporterId = draft.ReporterId, Reporter = draft.Reporter,
            Status = draft.Ready ? TicketStatus.Ready : TicketStatus.Inbox, At = now, UpdatedAt = now,
        };
        state.Tickets.Add(ticket);
        return ticket;
    }

    public static TicketAnswer Comment(TrackerState state, int number, Guid? byId, string by, string text, bool staff, long now)
    {
        if (Find(state, number) is not { } ticket) return Missing(number);
        if (Cut(text, EntryMax) is not { } said) return TicketAnswer.No("There's nothing in that comment.");
        Note(ticket, now, byId, by, EntryKinds.Comment, said);
        if (ticket.AsksTheOne && !staff)
        {
            var back = ticket.AssigneeId is { } asked && state.Staff.Contains(asked) && InHand(state, asked) is null;
            Stand(ticket, back ? TicketStatus.Doing : TicketStatus.Ready);
        }
        return TicketAnswer.Yes(ticket);
    }

    public static TicketAnswer Move(TrackerState state, int number, string status, Guid? assigneeId, string? assignee, string by, long now)
    {
        if (Find(state, number) is not { } ticket) return Missing(number);
        if (status is not (TicketStatus.Inbox or TicketStatus.Ready or TicketStatus.Doing or TicketStatus.Dropped))
            return TicketAnswer.No("That follows from the pull request; it can't be set by hand.");
        if (status == TicketStatus.Doing && assigneeId is null) return TicketAnswer.No("Say who takes it.");
        if (status == TicketStatus.Doing && InHand(state, assigneeId!.Value) is { } busy && busy.Number != number) return TicketAnswer.No($"{assignee} has {busy.Name} in hand already.");
        var was = ticket.Status;
        Stand(ticket, status);
        if (status == TicketStatus.Doing) (ticket.AssigneeId, ticket.Assignee) = (assigneeId, assignee);
        Note(ticket, now, null, by, EntryKinds.Moved, status == TicketStatus.Doing ? $"{was} → {status}, for {assignee}" : $"{was} → {status}");
        return TicketAnswer.Yes(ticket);
    }

    public static TicketAnswer Sort(TrackerState state, int number, TicketSort sort, Guid who, string name, long now)
    {
        if (Find(state, number) is not { } ticket) return Missing(number);
        if (ticket.Status is not (TicketStatus.Inbox or TicketStatus.Ready)) return TicketAnswer.No($"{ticket.Name} stands at {ticket.Status}; only what's in the inbox or ready can be sorted.");
        var was = ticket.Status;
        if (sort.Keep)
        {
            if (Cut(sort.Title, TitleMax) is { } title) ticket.Title = title;
            if (Cut(sort.Body, BodyMax) is { } body) ticket.Body = body;
            if (Cut(sort.DoneWhen, DoneMax) is { } done) ticket.DoneWhen = done;
            if (Cut(sort.Kind, 20) is { } kind) ticket.Kind = TicketKinds.Of(kind);
        }
        Stand(ticket, sort.Keep ? TicketStatus.Ready : TicketStatus.Dropped);
        Note(ticket, now, who, name, EntryKinds.Moved, $"{was} → {ticket.Status}: {Cut(sort.Reason, 600) ?? "no reason given"}");
        return TicketAnswer.Yes(ticket);
    }

    public static TicketAnswer Sit(TrackerState state, Stint stint, long now)
    {
        if (AtBench(state, stint.Who, now) is not null) return TicketAnswer.No($"{stint.Name} is at the bench already.");
        var answer = stint switch
        {
            { Kind: StintKinds.Build, Ticket: { } n } => Take(state, n, stint.Who, stint.Name, now),
            { Kind: StintKinds.Review, Ticket: { } n } => TakeReview(state, n, stint.Who, stint.Name, now),
            _ => new TicketAnswer(null, null),
        };
        if (answer.Refusal is null) Began(state, stint);
        return answer;
    }

    public static void Refused(TrackerState state, Guid stintId)
    {
        if (state.Stints.FirstOrDefault(s => s.Id == stintId) is not { } stint) return;
        state.Stints.Remove(stint);
        if (stint.Ticket is not { } n || Find(state, n) is not { } ticket) return;
        if (stint.Kind == StintKinds.Review && ticket.ReviewerId == stint.Who) (ticket.ReviewerId, ticket.Reviewer) = (null, null);
        if (stint.Kind != StintKinds.Build || ticket.Entries.LastOrDefault() is not { Text: Took } took) return;
        ticket.Entries.Remove(took);
        Stand(ticket, TicketStatus.Ready);
    }

    public static void Staffed(TrackerState state, long now)
    {
        foreach (var ticket in state.Tickets)
        {
            if (ticket.Status == TicketStatus.Doing && ticket.AssigneeId is { } who && !state.Staff.Contains(who))
            {
                Note(ticket, now, null, Tracker, EntryKinds.Moved, $"{ticket.Assignee} no longer works here; it's free to take");
                Stand(ticket, TicketStatus.Ready);
            }
            if (ticket.Status != TicketStatus.Review) continue;
            if (ticket.ReviewerId is { } reviewer && !state.Staff.Contains(reviewer)) (ticket.ReviewerId, ticket.Reviewer) = (null, null);
            if (state.Staff.Any(id => id != ticket.AssigneeId)) continue;
            Note(ticket, now, null, Tracker, EntryKinds.Moved, "nobody here can review it; straight to the One");
            Stand(ticket, TicketStatus.Waiting);
        }
    }

    public static List<Ticket> Carried(TrackerState state, IReadOnlySet<Guid> people)
    {
        var carried = state.Tickets.Where(t => t.Pr is null && t.Status is TicketStatus.Inbox or TicketStatus.Ready or TicketStatus.Doing).ToList();
        foreach (var ticket in carried)
        {
            if (ticket.Status == TicketStatus.Doing) Stand(ticket, TicketStatus.Ready);
            if (ticket.ReporterId is { } by && !people.Contains(by)) ticket.ReporterId = null;
            (ticket.Branch, ticket.Stints, ticket.Usd, ticket.WaitsFor) = (null, 0, 0, null);
            ticket.Entries.RemoveAll(e => e.Kind is EntryKinds.Stint);
        }
        return carried;
    }

    public static void Adopt(TrackerState state, IEnumerable<Ticket> tickets)
    {
        foreach (var ticket in tickets)
        {
            if (state.Tickets.Any(t => ticket.Issue is { } issue ? t.Issue == issue : t.At == ticket.At && t.Title == ticket.Title)) continue;
            ticket.Number = ++state.Last;
            state.Tickets.Add(ticket);
        }
    }

    public static TicketAnswer Take(TrackerState state, int number, Guid who, string name, long now)
    {
        if (Find(state, number) is not { } ticket) return Missing(number);
        if (ticket.Status == TicketStatus.Doing && ticket.AssigneeId == who) return TicketAnswer.Yes(ticket);
        if (ticket.Status != TicketStatus.Ready) return TicketAnswer.No($"{ticket.Name} stands at {ticket.Status}{(ticket.Assignee is { } has ? $", with {has}" : string.Empty)}.");
        if (HeldUpBy(state, ticket) is { } first) return TicketAnswer.No($"{ticket.Name} waits for {first.Name}, which hasn't landed yet.");
        if (InHand(state, who) is { } busy) return TicketAnswer.No($"{busy.Name} is still in hand.");
        Stand(ticket, TicketStatus.Doing);
        (ticket.AssigneeId, ticket.Assignee) = (who, name);
        Note(ticket, now, who, name, EntryKinds.Moved, Took);
        return TicketAnswer.Yes(ticket);
    }

    public static TicketAnswer TakeReview(TrackerState state, int number, Guid who, string name, long now)
    {
        if (Find(state, number) is not { } ticket) return Missing(number);
        if (ticket.Status != TicketStatus.Review) return TicketAnswer.No($"{ticket.Name} isn't up for review; it stands at {ticket.Status}.");
        if (TheirOwn(state, ticket, who)) return TicketAnswer.No("That's their own work.");
        if (ReadByAnother(state, ticket, who, now)) return TicketAnswer.No($"{ticket.Reviewer} is reviewing it already.");
        (ticket.ReviewerId, ticket.Reviewer, ticket.UpdatedAt) = (who, name, now);
        return TicketAnswer.Yes(ticket);
    }

    public static TicketAnswer PutDown(TrackerState state, int number, Guid who, string name, string reason, string needs, int? waitsFor, long now)
    {
        if (Find(state, number) is not { } ticket) return Missing(number);
        var why = Cut(reason, EntryMax) ?? "no reason given";
        if (ticket.Status == TicketStatus.Review && ticket.ReviewerId == who)
        {
            (ticket.ReviewerId, ticket.Reviewer) = (null, null);
            Note(ticket, now, who, name, EntryKinds.Comment, $"Stopped reviewing: {why}");
            return TicketAnswer.Yes(ticket);
        }
        if (ticket.Status != TicketStatus.Doing || ticket.AssigneeId != who) return TicketAnswer.No($"{ticket.Name} isn't in {name}'s hands.");
        if (needs == TicketNeeds.Another && CantWaitFor(state, ticket, waitsFor) is { } no) return TicketAnswer.No(no);
        Stand(ticket, needs == TicketNeeds.TheOne ? TicketStatus.Waiting : TicketStatus.Ready);
        ticket.AsksTheOne = needs == TicketNeeds.TheOne;
        ticket.WaitsFor = needs == TicketNeeds.Another ? waitsFor : null;
        Note(ticket, now, who, name, EntryKinds.Moved, $"{(ticket.AsksTheOne ? "put it down with a question for the One" : ticket.WaitsFor is { } first ? $"put it down until #{first} has landed" : "put it down")}: {why}");
        return TicketAnswer.Yes(ticket);
    }

    private static string? CantWaitFor(TrackerState state, Ticket ticket, int? number)
    {
        if (number is not { } n) return "Say which ticket has to land first.";
        if (Find(state, n) is not { } first) return $"There's no ticket #{n}.";
        if (!TicketStatus.Open(first.Status)) return $"{first.Name} is {first.Status} already; there's nothing to wait for.";
        for (var on = first; on is not null; on = HeldUpBy(state, on))
            if (on.Number == ticket.Number) return $"#{n} would be waiting for #{ticket.Number} then, and neither would ever start.";
        return null;
    }

    public static void Began(TrackerState state, Stint stint)
    {
        if (state.Stints.Any(s => s.Id == stint.Id)) return;
        state.Stints.Add(stint);
        if (state.Stints.Count > KeptStints) state.Stints.RemoveRange(0, state.Stints.Count - KeptStints);
    }

    public static void Stand(Ticket ticket, string status)
    {
        if (status is not TicketStatus.Review) (ticket.ReviewerId, ticket.Reviewer) = (null, null);
        if (status is TicketStatus.Inbox or TicketStatus.Ready or TicketStatus.Dropped) (ticket.AssigneeId, ticket.Assignee) = (null, null);
        (ticket.AsksTheOne, ticket.WaitsFor) = (false, null);
        ticket.Status = status;
    }

    public static void Note(Ticket ticket, long at, Guid? byId, string by, string kind, string text)
    {
        ticket.Entries.Add(new TicketEntry(at, byId, by, kind, text));
        while (ticket.Entries.Count > KeptEntries) ticket.Entries.RemoveAt(Math.Max(0, ticket.Entries.FindIndex(e => e.Kind is EntryKinds.Comment or EntryKinds.Stint)));
        ticket.UpdatedAt = at;
    }

    public static string? Cut(string? text, int max)
    {
        var said = text?.ReplaceLineEndings("\n").Trim();
        return string.IsNullOrEmpty(said) ? null : said.Length <= max ? said : said[..max].TrimEnd() + "…";
    }

    private static TicketAnswer Missing(int number) => TicketAnswer.No($"There's no ticket #{number}.");

    public static void Trim(TrackerState state)
    {
        var landed = state.Tickets.Where(t => !TicketStatus.Open(t.Status)).OrderBy(t => t.UpdatedAt).ToList();
        foreach (var old in landed.Take(landed.Count - KeptLanded)) state.Tickets.Remove(old);
    }

    private static HashSet<string> Words(string text)
        => text.ToLowerInvariant().Split(new[] { ' ', ',', '.', ':', ';', '"', '\'', '(', ')', '/', '-' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3).ToHashSet();

    private static double Shared(HashSet<string> a, HashSet<string> b)
    {
        var both = a.Count(b.Contains);
        return both / (double)(a.Count + b.Count - both);
    }
}
