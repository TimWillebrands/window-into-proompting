using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PartyTown.World.Apps;
using PartyTown.World.Mind;
using PartyTown.World.Work.Companies;

namespace PartyTown.World.Work.Cdu;

public sealed record Signal(string Kind, string Who, string What, int Times, long At, Guid? WhoId = null);

public sealed record WorksDesk(Company Company, TrackerState State, Guid Self, string SelfName, DateTimeOffset Now)
{
    public bool Up { get; init; }
    public bool AtWork { get; init; }
    public CduAllowance? Allowance { get; init; }
    public IReadOnlyList<(string Name, bool OnShift)> Colleagues { get; init; } = Array.Empty<(string, bool)>();
    public IReadOnlyList<string> Channel { get; init; } = Array.Empty<string>();
    public bool Unread { get; init; }
    public long HeardAt { get; init; }
    public bool Named { get; init; }
    public bool Settled { get; init; }
    public int MinutesLeft { get; init; }
    public IReadOnlyList<Signal> Signals { get; init; } = Array.Empty<Signal>();

    public long NowMs => Now.ToUnixTimeMilliseconds();
    public Stint? Sitting => TicketRules.AtBench(State, Self, NowMs);
    public bool Spent => Allowance is { } a && a.Usd >= a.CapUsd;
    public bool Open => Up && State.Trouble is null && !Spent;
}

public static class Bench
{
    public const int LeastMinutes = 5;
    public const int MostMinutes = 25;

    public static double Usd(string kind) => kind switch
    {
        StintKinds.Build => 0.20,
        StintKinds.Review => 0.08,
        _ => 0.06,
    };

    public static double Budget(string kind, CduAllowance? allowance) => allowance is { } a ? Math.Min(Usd(kind), Math.Max(0, a.CapUsd - a.Usd)) : Usd(kind);

    public static int Minutes(int left) => Math.Clamp(left, LeastMinutes, MostMinutes);
}

public static partial class WorksScreen
{
    public const string AppId = "works";
    public const string LackSignal = "lack";
    public const string VerbBuild = "build:";
    public const string VerbReview = "review:";
    public const string VerbSort = "sort";
    public const string VerbLook = "look";
    public const string VerbFile = "file";
    public const string VerbSay = "say";

    private const int Offered = 2;
    private const int Listed = 6;
    private const int SignalsShown = 6;
    private const int EntriesShown = 12;
    private const int LandedShown = 3;
    private const int ThinBacklog = 2;
    private static readonly TimeSpan FiledRest = TimeSpan.FromHours(3);
    private static readonly TimeSpan StillAsked = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan LookedLately = TimeSpan.FromMinutes(90);
    private const int MostLooks = 2;

    public static List<(string Concept, string Reasoning)> Secret(Company company) => new()
    {
        ("Cytheurgist", $"It's what you are at {company.Name}: one of the few who work on the code this world runs on. You find out how something here works, and change it with your own hands. Almost nobody knows. Someone who uses the word knows something; find out what, and how, before you give anything away."),
        ("Cytheurgy", $"Your real work at {company.Name}: finding out how this world works and where it fails the people in it, and changing the code so it doesn't. Engineering is how it's done; the world is what it's for. You don't talk about it with outsiders, and an outsider who knows the word is worth finding out about."),
        ("CDU", $"The Central Demiurge Unit, the machine at {company.Name} your benches run on. It does nothing by itself any more: whoever sits down at a bench does the work, as themselves. Your work and your secret; whoever names it gets your full attention."),
        ("Demiurge", "The maker of this world, some would say. You know there is code, and that part of it is yours now. Hearing the word from anyone outside your work should make you wary and curious at once."),
        ("The One", "Who reads your pull requests last and merges them; only then does a change become real. You've never met. Now and then the One writes on a ticket, and what's written there is an answer."),
    };

    public static string Calling(Company company) => $"""
You work at {company.Name} as a Cytheurgist: you build the world you live in. Why a night's sleep restores someone, what a place gives back, what people here can do and what they find no way to: all of it is code, and you can read it and change it. Most people live inside it the way they live inside the weather. You want to know how it works, and where it fails the people in it you want it to be otherwise. Almost nobody knows this work exists, and you don't advertise it.
""";

    public static string Frame(Company company) => $"""
{Calling(company).TrimEnd()}
The work is on the tracker: tickets, each one thing that's broken or missing here, with who ran into it. You take one, sit down at your bench, and do it yourself: read the code, change it, test it, hand it in. A colleague reads it before the One does, and only when the One merges it does it become real.
What you know about the code is what you or a colleague found at the bench and what the tracker says. What isn't there, you haven't looked at yet.
""";

    public const string Lens = "Hold it the way you hold the work: what today showed you about how this world works or fails the people in it, and what you changed about that. Commits, file names and pull request numbers stay at the bench.";

    public static string Glance(WorksDesk desk)
        => TicketRules.InHand(desk.State, desk.Self) is { } mine
            ? $"Ticket {mine.Name}, waits at {desk.Company.Name} for your next shift."
            : $"Work at {desk.Company.Name} waits for your next shift.";

    public static string Render(WorksDesk desk)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Benches(desk));
        if (desk.Colleagues.Count > 0)
            sb.AppendLine($"You work here with {string.Join(" and ", desk.Colleagues.Select(c => $"{c.Name} ({(c.OnShift ? "on shift now" : "off shift")})"))}.");
        sb.AppendLine(Board(desk));
        if (desk.Channel.Count > 0) sb.AppendLine($"The team channel, latest last:\n{string.Join("\n", desk.Channel.Select(l => $"  {l}"))}");
        if (desk.Signals.Count > 0) sb.AppendLine($"What people here ran into lately, which is not a ticket until someone makes it one:\n{string.Join("\n", desk.Signals.Take(SignalsShown).Select(s => $"- {Told(s)}"))}");
        return sb.ToString().TrimEnd();
    }

    public static string Board(WorksDesk desk)
    {
        var state = desk.State;
        var sb = new StringBuilder("The tracker:");
        void Row(string head, IEnumerable<Ticket> tickets, Func<Ticket, string> say)
        {
            var all = tickets.ToList();
            if (all.Count == 0) return;
            sb.Append($"\n{head}");
            foreach (var t in all.Take(Listed)) sb.Append($"\n- {say(t)}");
            if (all.Count > Listed) sb.Append($"\n- and {all.Count - Listed} more");
        }
        string Who(Guid? id, string? name) => id == desk.Self ? "you" : name ?? "nobody";
        Row("In hand:", TicketRules.In(state, TicketStatus.Doing), t => $"{t.Name}: {Who(t.AssigneeId, t.Assignee)}. {Latest(t, desk)}{Weight(t)}");
        Row("Up for a colleague's review:", TicketRules.In(state, TicketStatus.Review), t => $"{t.Name}, by {Who(t.AssigneeId, t.Assignee)}{(t.ReviewerId is null ? ", nobody is on it" : $", {Who(t.ReviewerId, t.Reviewer)} on it")}");
        Row($"With the One{(TicketRules.Full(state) ? " (that's as much as the One gets at once: nothing new is started until one lands)" : string.Empty)}:", TicketRules.In(state, TicketStatus.Waiting),
            t => t.AsksTheOne ? $"{t.Name}: a question for the One, from {(t.Entries.LastOrDefault(e => e.Kind == EntryKinds.Moved)?.By ?? "someone")}" : $"{t.Name}, by {Who(t.AssigneeId, t.Assignee)}{(t.Entries.LastOrDefault(e => e.Kind == EntryKinds.Review) is { } seen && seen.Text.StartsWith(TicketRules.Approved, StringComparison.Ordinal) ? $", approved by {Who(seen.ById, seen.By)}" : string.Empty)}, since {MindRules.At(t.UpdatedAt, desk.Now)}");
        Row("Ready to take:", TicketRules.Takeable(state), t => $"{t.Name} ({t.Kind}, from {Who(t.ReporterId, t.Reporter)})");
        Row("Waiting for another ticket to land first:", TicketRules.HeldUp(state), t => $"{t.Name}, for #{t.WaitsFor}");
        Row("In the inbox:", TicketRules.In(state, TicketStatus.Inbox), t => $"{t.Name} (from {Who(t.ReporterId, t.Reporter)}). {(t.Entries.Count == 0 ? "Not looked at yet." : Latest(t, desk))}");
        Row("Landed lately:", state.Tickets.Where(t => t.Status is TicketStatus.Merged or TicketStatus.Live).OrderByDescending(t => t.LandedAt ?? t.UpdatedAt).Take(LandedShown),
            t => $"{t.Name}, by {Who(t.AssigneeId, t.Assignee)}: {(t.Status == TicketStatus.Live ? "live, people live with it now" : "merged, not live yet")}");
        if (state.Tickets.All(t => t.Status == TicketStatus.Dropped)) sb.Append(" empty. Nobody has filed anything yet.");
        return sb.ToString();
    }

    public static string InTheChannel(WorksDesk desk)
        => $"\n# Where the work at {desk.Company.Name} stands\n{Benches(desk)}\n{Board(desk)}\nWhat isn't here, or wasn't found at a bench, nobody has looked at yet.\n";

    public static string Benches(WorksDesk desk)
    {
        if (Down(desk) is { } down) return down;
        var sitting = TicketRules.Sitting(desk.State, desk.NowMs);
        return sitting.Count == 0
            ? "The benches work. Nobody is at one right now, so nobody is reading the code, building or testing anything."
            : $"The benches work. At one now: {string.Join("; ", sitting.Select(s => $"{(s.Who == desk.Self ? "you" : s.Name)}{(On(desk, s) is { } on ? $", {(s.Kind == StintKinds.Review ? "reviewing" : "on")} {on}" : string.Empty)}, since {MindRules.At(s.StartedAt, desk.Now)}"))}. Nobody else is reading the code, building or testing anything.";
    }

    public static string? Down(WorksDesk desk)
    {
        if (desk.State.Trouble is { } trouble)
            return $"The benches are down{(desk.State.TroubleSince is { } since ? $" since {Day(since)}" : string.Empty)}. The reason they give: \"{WorldStream.Clip(trouble, 240)}\". That's outside this world: nobody here can fix it or work around it, only the One. No bench work gets done until then.";
        if (!desk.Up) return "The benches don't answer right now, and nobody knows why yet.";
        return desk.Spent ? "The benches have used up today's allowance. They open again tomorrow." : null;
    }

    public static List<Affordance> Affordances(WorksDesk desk)
    {
        var list = new List<Affordance>();
        var company = desk.Company.Id;
        if (desk.Sitting is not null) return list;
        if (desk.Open && desk.AtWork && desk.MinutesLeft >= Bench.LeastMinutes)
        {
            var mine = TicketRules.InHand(desk.State, desk.Self);
            foreach (var t in TicketRules.ToReview(desk.State, desk.Self, desk.Now.ToUnixTimeMilliseconds()).Take(1))
                list.Add(new(AppId, $"Sit down at your bench and review {t.Assignee}'s work on {t.Name}{(Judged(t, desk.Self) ? ", handed in again since your verdict" : string.Empty)}", 4, company, VerbReview + t.Number));
            if (mine is not null)
                list.Add(new(AppId, $"Sit down at your bench and go on with {mine.Name}", 4, company, VerbBuild + mine.Number));
            else if (!TicketRules.Full(desk.State))
                foreach (var t in TicketRules.Takeable(desk.State).Take(Offered))
                    list.Add(new(AppId, $"Take {t.Name} ({Brought(t, desk)}) and sit down at your bench with it", 3, company, VerbBuild + t.Number));
            var inbox = TicketRules.ToSort(desk.State, desk.NowMs).Count;
            var fresh = desk.Signals.Count(s => s.At > desk.State.SortedAt);
            var came = new[] { inbox > 0 ? $"{Counted(inbox, "ticket")} nobody has decided on" : null, fresh > 0 ? $"{Counted(fresh, "thing")} people ran into" : null }.OfType<string>().ToList();
            if (came.Count > 0) list.Add(new(AppId, $"Sort out what came in: {string.Join(", ", came)}", 2, company, VerbSort));
            if (LookUp(desk) is { } pull) list.Add(new(AppId, "Sit down at your bench to find out what the talk in the team channel turns on, in the code, the data or a test run, and tell them", pull, company, VerbLook));
        }
        if (desk.State.ChannelId is { } channel)
            list.Add(new(AppId, desk.Unread ? "Answer in the team channel" : "Say something in the team channel", desk.Settled ? 0 : desk.Named ? 3 : desk.Unread ? 2 : 0, channel, VerbSay));
        var filed = desk.State.Tickets.Where(t => t.ReporterId == desk.Self).Select(t => t.At).DefaultIfEmpty(0).Max();
        if (desk.Signals.Where(s => s.Kind == LackSignal && s.WhoId == desk.Self && s.At > filed).MaxBy(s => s.At) is { } mineToTell)
            list.Add(new(AppId, $"File a ticket about what you found no way to do yourself: {mineToTell.What}", 3, company, VerbFile));
        else if (TicketRules.Takeable(desk.State).Count + TicketRules.In(desk.State, TicketStatus.Inbox).Count < ThinBacklog && desk.NowMs - filed > (long)FiledRest.TotalMilliseconds)
            list.Add(new(AppId, "File a ticket: something here that's broken or missing, that you ran into or saw someone run into", 1, company, VerbFile));
        return list;
    }

    public static string Ticket(Ticket t, Guid self, DateTimeOffset now, int entries = EntriesShown)
    {
        string Who(Guid? id, string? name) => id == self ? "you" : name ?? "nobody";
        var sb = new StringBuilder($"#{t.Number} {t.Title}");
        sb.Append($"\nType: {t.Kind} · Status: {t.Status} · Assignee: {Who(t.AssigneeId, t.Assignee)} · Reported by: {Who(t.ReporterId, t.Reporter)}, {MindRules.At(t.At, now)}");
        if (t.WaitsFor is { } first) sb.Append($" · Waits for #{first}");
        if (t.Issue is { } issue) sb.Append($" · GitHub issue #{issue}");
        if (t.Pr is { } pr) sb.Append($" · PR #{pr}{(t.Checks is { } checks ? $", checks {checks}" : string.Empty)}{(t.Conflicts ? ", conflicts with master" : string.Empty)}");
        sb.Append($"\n\n{(t.Body.Length == 0 ? "(nothing more than the title)" : t.Body)}");
        if (t.DoneWhen is { } done) sb.Append($"\n\nDone when: {done}");
        var shown = t.Entries.TakeLast(entries).ToList();
        if (shown.Count == 0) return sb.Append("\n\nNo comments yet.").ToString();
        sb.Append(t.Entries.Count > shown.Count ? $"\n\nHistory, the last {shown.Count} of {t.Entries.Count}:" : "\n\nHistory:");
        foreach (var e in shown) sb.Append($"\n- {MindRules.At(e.At, now)}, {Who(e.ById, e.By)} ({e.Kind}): {e.Text}");
        return sb.ToString();
    }

    public static string List(TrackerState state, string? status, Guid self)
    {
        var wanted = status?.Trim().ToLowerInvariant();
        var tickets = state.Tickets.Where(t => string.IsNullOrEmpty(wanted) ? TicketStatus.Open(t.Status) : t.Status == wanted)
            .OrderBy(t => Array.IndexOf(TicketStatus.InOrder, t.Status)).ThenBy(t => t.At).TakeLast(60).ToList();
        if (!string.IsNullOrEmpty(wanted) && !TicketStatus.InOrder.Contains(wanted)) return $"There's no status \"{status}\". They are: {string.Join(", ", TicketStatus.InOrder)}.";
        return tickets.Count == 0 ? "No tickets there." : string.Join("\n", tickets.Select(t =>
            $"#{t.Number} [{t.Status}] {t.Title} ({t.Kind}, from {t.Reporter}{(t.Assignee is { } a ? $", with {(t.AssigneeId == self ? "you" : a)}" : string.Empty)}{(TicketRules.HeldUpBy(state, t) is { } first ? $", waits for #{first.Number}" : string.Empty)})"));
    }

    public static string Brief(WorksDesk desk, string kind, Ticket? ticket, string intent, int minutes)
    {
        var sb = new StringBuilder($"It's {desk.Now.ToLocalTime().ToString("dddd HH:mm", CultureInfo.InvariantCulture)}. ");
        sb.Append(kind switch
        {
            StintKinds.Build when ticket is { Entries.Count: > 0 } t && t.Entries.Any(e => e.Kind == EntryKinds.Stint) => $"You sit down at your bench again and go on with ticket #{t.Number}. Its history says what happened since you got up.",
            StintKinds.Build => $"You sit down at your bench and start on ticket #{ticket!.Number}.",
            StintKinds.Review => $"You sit down at your bench to review {ticket!.Assignee}'s work on ticket #{ticket.Number}. The branch of PR #{ticket.Pr} is checked out.",
            StintKinds.Look => "You sit down at your bench to find something out for the team.",
            _ => "You sit down at your bench to sort out what came in on the tracker.",
        });
        sb.Append($" You have about {minutes} minutes.");
        if (!string.IsNullOrWhiteSpace(intent)) sb.Append($"\nWhat you had in mind when you sat down: {intent.Trim()}");
        if (desk.Colleagues.Count > 0) sb.Append($"\nOn the team with you: {string.Join(", ", desk.Colleagues.Select(c => $"{c.Name} ({(c.OnShift ? "on shift" : "off shift")})"))}.");
        if (ticket is not null) return sb.Append($"\n\n{Ticket(ticket, desk.Self, desk.Now)}").ToString();
        if (kind == StintKinds.Look)
            return sb.Append($"\n\nThe team channel, latest last:\n{string.Join("\n", desk.Channel)}\n\nOn the tracker:\n{List(desk.State, null, desk.Self)}").ToString();
        var inbox = TicketRules.In(desk.State, TicketStatus.Inbox);
        sb.Append(inbox.Count == 0 ? "\n\nThe inbox is empty." : $"\n\nIn the inbox:\n\n{string.Join("\n\n---\n\n", inbox.Take(Listed).Select(t => Ticket(t, desk.Self, desk.Now, 4)))}");
        if (desk.Signals.Count > 0) sb.Append($"\n\nWhat people ran into lately. Most of it is just life; file a ticket only for what the code here should have let them do, or for what broke:\n{string.Join("\n", desk.Signals.Select(s => $"- {Told(s)}"))}");
        sb.Append($"\n\nOpen already, so you don't file it twice:\n{List(desk.State, null, desk.Self)}");
        return sb.ToString();
    }

    public static IReadOnlyList<Signal> Signals(IEnumerable<WorldActivity> activities, DateTimeOffset now)
    {
        var since = now.AddDays(-2).ToUnixTimeMilliseconds();
        var lately = activities.Where(a => a.Ts >= since).ToList();
        var lacks = lately.Where(a => a.Action == Desires.Lack.Action).OrderByDescending(a => a.Ts).DistinctBy(a => (a.PersonaId, a.Summary))
            .Select(a => new Signal(LackSignal, a.PersonaName, a.Summary, 1, a.Ts, a.PersonaId)).Take(SignalsShown);
        var failures = lately.Where(a => a.Action == "error").GroupBy(a => FailureKind(a.Summary)).Where(g => g.Count() > 1).OrderByDescending(g => g.Count())
            .Select(g => new Signal("failure", string.Join(", ", g.Select(a => a.PersonaName).Distinct().Take(3)), g.Key, g.Count(), g.Max(a => a.Ts))).Take(SignalsShown);
        return failures.Concat(lacks).ToList();
    }

    public static string FailureKind(string summary) => WorldStream.Clip(Ids().Replace(summary.Split(" for message")[0], "#"), 160);

    public static string? ShiftFacts(TrackerState state, Guid self, long from, long to)
    {
        var sat = state.Stints.Where(s => s.Who == self && s.StartedAt >= from && s.StartedAt <= to).ToList();
        if (sat.Count == 0) return null;
        return $"At your bench this shift:\n{string.Join("\n", sat.Select(s => $"- {(s.Ticket is { } n && TicketRules.Find(state, n) is { } t ? $"{(s.Kind == StintKinds.Review ? "reviewing" : "on")} \"{t.Title}\" ({t.Reporter} brought it up)" : s.Kind == StintKinds.Look ? "finding something out for the others" : "sorting out what came in")}: {(s.EndedAt is null ? "still at it" : NewsRules.Line(s))}"))}";
    }

    public static string DayFacts(Company company, TrackerState state, Guid self, long now)
    {
        var sb = new StringBuilder($"At work ({company.Name}: {company.Mandate}), where the work stands. What it is about matters more to their day than its plumbing:");
        if (state.Trouble is not null) sb.Append("\n- The benches are down, for a reason nobody here can fix. No building gets done today.");
        if (TicketRules.InHand(state, self) is { } mine) sb.Append($"\n- In hand: {mine.Name}.");
        foreach (var t in TicketRules.ToReview(state, self, now).Take(2)) sb.Append($"\n- {t.Assignee}'s work on {t.Name} waits for their eyes.");
        var waiting = TicketRules.In(state, TicketStatus.Waiting).Count;
        if (waiting > 0) sb.Append($"\n- {Counted(waiting, "ticket")} with the One.");
        var ready = TicketRules.Takeable(state);
        sb.Append(ready.Count == 0 ? "\n- Nothing is ready to take." : $"\n- Ready to take: {string.Join("; ", ready.Take(3).Select(t => t.Name))}.");
        return sb.ToString();
    }

    public static string? Owes(TrackerState state, Company company, Guid self, long now)
        => TicketRules.ToReview(state, self, now).FirstOrDefault() is { } review ? $"{review.Assignee} waits for your review of {review.Name}, at {company.Name}."
            : TicketRules.InHand(state, self) is { } mine ? $"You have {mine.Name}, in hand at {company.Name}."
            : null;

    public static string FileAsk(Company company) => $$"""
{{Frame(company).TrimEnd()}}
You're filing a ticket. Write it plainly, for whoever takes it: what's wrong or missing, what happened to whom, where in this world it showed up. Say only what you saw or were told, not how the code does it: nobody has looked yet.
Output ONLY JSON: {"title": "<what's wrong or wanted, under twelve words>", "body": "<what happened, to whom, where; two to five sentences>", "done_when": "<how anyone can tell it's fixed>", "kind": "bug, feature or chore"}
""";

    public static TicketDraft? ReadDraft(JsonObject? json, Guid by, string name)
    {
        string? Said(string key) => json?[key]?.ToString().Trim() is { Length: > 0 } text && !text.Equals("none", StringComparison.OrdinalIgnoreCase) ? text : null;
        return Said("title") is { } title && Said("body") is { } body ? new TicketDraft(title, body, Said("done_when"), Said("kind") ?? TicketKinds.Feature, by, name) : null;
    }

    public static string Money(double usd) => $"${usd.ToString(usd is > 0 and < 1 ? "0.00##" : "0.00", CultureInfo.InvariantCulture)}";

    public static string Told(Signal s) => s.Kind == "failure" ? $"{s.Who}, {s.Times} times: {s.What}" : $"{s.Who} wanted to, and found no way: {s.What}";

    private static string Brought(Ticket t, WorksDesk desk)
        => t.ReporterId == desk.Self ? "you filed it" : t.Source == TicketSource.GitHub ? "the One asks for it" : $"{t.Reporter} ran into it";

    private static string Latest(Ticket t, WorksDesk desk)
        => t.Entries.LastOrDefault(e => e.Kind is not EntryKinds.Moved) is { } e
            ? $"Last, {MindRules.At(e.At, desk.Now)}, {(e.ById == desk.Self ? "you" : e.By)}: {WorldStream.Clip(e.Text, 260)}"
            : "Not started yet.";

    private static int? LookUp(WorksDesk desk)
    {
        if (desk.Settled || desk.NowMs - desk.HeardAt > (long)StillAsked.TotalMilliseconds) return null;
        var looked = desk.State.Stints.Where(s => s.Who == desk.Self && s.Kind == StintKinds.Look && desk.NowMs - s.StartedAt < (long)LookedLately.TotalMilliseconds).ToList();
        if (looked.Count >= MostLooks || looked.Any(s => s.StartedAt > desk.HeardAt)) return null;
        return looked.Count > 0 ? 0 : desk.Named ? 3 : desk.Unread ? 2 : 1;
    }

    private static bool Judged(Ticket t, Guid who) => t.Entries.Any(e => e.Kind == EntryKinds.Review && e.ById == who);

    private static string Weight(Ticket t) => t.Stints > 2 ? $" ({t.Stints} sittings and {Money(t.Usd)} on it, and it isn't handed in)" : string.Empty;

    private static string? On(WorksDesk desk, Stint s)
        => s.Ticket is { } n && TicketRules.Find(desk.State, n) is { } t ? t.Name : s.Kind == StintKinds.Sort ? "what came in" : "a question from the team";

    private static string Counted(int n, string what) => $"{n} {what}{(n == 1 ? string.Empty : "s")}";

    private static string Day(long at) => DateTimeOffset.FromUnixTimeMilliseconds(at).ToLocalTime().ToString("d MMMM", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"[0-9a-fA-F-]{8,}")]
    private static partial Regex Ids();
}
