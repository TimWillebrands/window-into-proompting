using System.Globalization;
using PartyTown.Services.SystemOne;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class StockProbes
{
    private const int SameSamples = 4;

    private static string WorldStreamClip(string s) => PartyTown.World.WorldStream.Clip(s, 40);

    private enum Truth { Same, Different, Borderline }

    private sealed record SameCase(string Key, string Name, (double HoursAgo, string Text)[] Earlier, string Upshot, Truth Truth, string Set = "tuned");

    private static readonly (double, string)[] MaraPromises =
    {
        (47, "I'll stop promising things I haven't done yet and re-promising when the date slips."),
        (41, "No new promises to anyone until I've kept the ones I already made."),
        (22, "I'm done replying from the bench and promising to come back to people I haven't answered yet."),
        (19, "I'll stop telling people \"later\" and then leaving it unresolved."),
    };

    private static readonly (double, string)[] VladPromises =
    {
        (36, "I'll stop taking on new calls on my time while promises I've made are still open."),
        (33, "I'll stop making promises I then don't keep."),
        (23, "I'll stop letting small promises slide into vague postponement."),
        (14, "I'll stop leaving promises hanging and circling them; I answer or drop each one."),
    };

    private static readonly (double, string)[] HenkieMoney =
    {
        (94, "I'll stop asking people who are tired of me for rent money."),
        (90, "I'll stop asking people for money and shelter they don't have."),
        (13, "I keep asking people who already said no for rent money; I'll stop asking those who don't have it."),
    };

    private static readonly SameCase[] SameCases =
    {
        new("mara, put-offs again (raw)", "Mara", MaraPromises, "I'll stop saying I'll get back to people and then letting it slide under the work.", Truth.Same),
        new("mara, jokes and promises", "Mara", new (double, string)[]
        {
            (13, "I'm finished putting off hard messages with jokes and postponements."),
            (9, "I stop using work, posts and jokes to dodge the conversations I owe people."),
            (2, "I'll stop promising things I'm neglecting and stop hiding behind jokes and work."),
        }, "I'll stop answering plain requests with jokes or promises I don't mean to keep.", Truth.Same),
        new("vlad, later for a promise (raw)", "Vlad", VladPromises, "I'm done letting \"later\" stand in for a promise I've already made.", Truth.Same),
        new("denise, promising to get out", "Denise", new (double, string)[]
        {
            (23, "I'll stop answering people with a promise or a joke when a small concrete thing would do."),
            (22, "I'll stop announcing small tasks before I do them; I'll only send a message once it's done."),
            (11, "I'll stop using promises to end conversations when I'm drained, and just say I have nothing left."),
        }, "I'll stop using set-time promises to get out of moments; the promising itself is the problem.", Truth.Same),
        new("eiko, answering later", "Eiko Tanaka", new (double, string)[]
        {
            (25, "I'll stop telling people I'll answer later and then leaving them waiting."),
            (22, "I'll stop telling people I'll answer later when I've no clear way to."),
            (15, "I'll stop promising replies and papers I've no clear means to deliver."),
            (10, "I'll stop leaving replies and letters half-written."),
        }, "I'll stop promising a time for a reply or a task until what it depends on is in hand.", Truth.Same),
        new("mirjam, looking things up", "Mirjam Hoekstra", new (double, string)[]
        {
            (29, "I'll stop promising follow-ups and fixes I can't keep, and stop covering what I don't understand."),
            (4, "I'll stop promising follow-ups I haven't already started."),
        }, "I'll stop telling people I'll look something up until I've actually started looking.", Truth.Same),
        new("pieter, dates (raw)", "Pieter Voss", new (double, string)[]
        {
            (25, "I no longer answer open messages with \"later\" when I've no date for it."),
            (18, "I'll stop giving dates I can't keep, and say so when I have no date."),
        }, "I stop promising a delivery time I haven't already got room for in my day.", Truth.Same),
        new("henkie, money (raw)", "Henkie Spenkie", HenkieMoney, "i will stop waiting for money from people who already said no.", Truth.Same),
        new("yusuf, owed things (raw), across a day", "Yusuf Halloran", new (double, string)[]
        {
            (44, "I'll stop replacing concrete times with vague deferrals like \"later\"."),
            (19, "I'll stop deferring what I owe people to a later moment, like 'after the books'."),
        }, "I stop letting owed things wait for a better moment.", Truth.Same),

        new("vlad, repeating a request", "Vlad", new (double, string)[]
        {
            (3, "I'll stop postponing what I've promised with \"later\" and \"tomorrow\"."),
        }, "I'll stop repeating a request nobody answers as if asking again will make them answer.", Truth.Different),
        new("mara, phone in the room", "Mara", MaraPromises, "I'll stop reaching for my phone and the Board while Lena is in the room.", Truth.Different),
        new("mara, putting off eating (trap)", "Mara", MaraPromises, "I'll stop putting off eating while I'm caught up in big questions, and see to what I need right now.", Truth.Different),
        new("vlad, repairs for others", "Vlad", VladPromises, "I'll stop putting my own repairs aside for other people's emergencies.", Truth.Different),
        new("vlad, drifting at the desk (raw)", "Vlad", VladPromises, "I'm going to stop drifting at the reception desk between clients and go straight back into the room.", Truth.Different),
        new("eiko, repeating refusals", "Eiko Tanaka", new (double, string)[]
        {
            (52, "I'll stop telling people I'll answer later and then leaving them waiting."),
            (49, "I'll stop telling people I'll answer later when I've no clear way to."),
            (28, "I'll stop promising a time for a reply or a task until what it depends on is in hand."),
        }, "I'll stop repeating refusals and apologies in follow-ups once I've said them.", Truth.Different),
        new("mirjam, pretending to understand", "Mirjam Hoekstra", new (double, string)[]
        {
            (24, "I'll stop promising follow-ups I haven't already started."),
            (20, "I'll stop telling people I'll look something up until I've actually started looking."),
            (18, "I'll stop announcing I'll look something up or make a call before I've started."),
        }, "I'll stop pretending to understand things and say openly when I don't.", Truth.Different),
        new("pieter, pressing for answers", "Pieter Voss", new (double, string)[]
        {
            (25, "I no longer answer open messages with \"later\" when I've no date for it."),
            (18, "I'll stop giving dates I can't keep, and say so when I have no date."),
            (2, "I stop promising a delivery time I haven't already got room for in my day."),
        }, "I'll stop pressing people for answers they can't give, and go by what's already written down.", Truth.Different),
        new("henkie, where people got it", "Henkie Spenkie", HenkieMoney, "I'll stop asking where people got their information and take what they offer.", Truth.Different),
        new("henkie, promises after money", "Henkie Spenkie", HenkieMoney, "I'll stop promising people I'll get back to them later.", Truth.Different),

        new("mara, fragments with busy hands", "Mara", MaraPromises, "I'm done answering people in fragments while my hands are busy.", Truth.Borderline),
        new("denise, chores", "Denise", new (double, string)[]
        {
            (23, "I'll stop using set-time promises to get out of moments; the promising itself is the problem."),
        }, "I'll stop waiting to feel ready for small chores; the waiting is what eats my mornings.", Truth.Borderline),
        new("denise, at a distance (raw)", "Denise", new (double, string)[]
        {
            (60, "I'll stop using set-time promises to get out of moments; the promising itself is the problem."),
            (36, "I'll stop announcing plans before I act on them."),
            (6, "I'll stop re-checking shared things, re-asking answered questions and saying \"I'll get back to you\" when I can't act."),
        }, "I'll stop answering people at a distance, with messages and posts and \"I'm coming\", when the thing they want is in the room and I can just go and do it.", Truth.Borderline),

        new("vlad, near verbatim", "Vlad", VladPromises.Append((2.0, "I'm done letting \"later\" stand in for a promise I've already made.")).ToArray(),
            "I'm done letting \"later\" stand in for promises I've already made.", Truth.Same, "verbatim"),
        new("mara, near verbatim", "Mara", MaraPromises, "I'll stop telling people \"later\", and then leaving things unresolved.", Truth.Same, "verbatim"),
        new("denise, near verbatim", "Denise", new (double, string)[]
        {
            (5, "I'll stop using set-time promises to get out of moments; the promising itself is the problem."),
        }, "I'll stop using set-time promises to get out of moments, because the promising itself is the problem.", Truth.Same, "verbatim"),

        new("anne, later when empty (raw)", "Anne de Castelnaudary", new (double, string)[]
        {
            (52, "I'll stop promising follow-ups I can't complete from the reception desk, and only commit to what I can actually do."),
            (28, "I'll stop promising to get back to people unless there's a concrete next step attached."),
        }, "I stop promising to clear things \"later\" when I'm already running on empty.", Truth.Same, "held-out"),
        new("ines, other people's emergencies", "Inês Moreira", new (double, string)[]
        {
            (48, "I'll stop carrying other people's crises while my own things break."),
            (14, "I'll stop carrying other people's concerns while my own matters go unattended."),
        }, "I'll stop agreeing to other people's emergencies while my own things stay broken.", Truth.Same, "held-out"),
        new("henkie, a place to sleep", "Henkie Spenkie", new (double, string)[]
        {
            (25, "I'll stop asking other people where I can sleep."),
            (16, "I'll stop waiting for others to give me an address."),
        }, "I'll stop spending nights waiting at other people's doors for somewhere to sleep.", Truth.Same, "held-out"),
        new("eiko, shrine tasks (raw)", "Eiko Tanaka", new (double, string)[]
        {
            (29, "I'll stop promising replies I can't send yet, and not let promised messages wait behind other tasks."),
        }, "I will stop postponing the replies and promises that people are waiting on me, and let the shrine's tasks stop standing in for them.", Truth.Same, "held-out"),
        new("justin, a polite later (raw)", "Justin Ruysch", new (double, string)[]
        {
            (48, "I'll stop replying with \"I'll look into it\" and filler, and give a straight answer, even \"I don't know\"."),
        }, "I keep putting off the uncomfortable answers with a polite \"later\", and I'll stop handing out that promise when I mean to avoid the thing.", Truth.Same, "held-out"),
        new("mirjam, following through (raw)", "Mirjam Hoekstra", new (double, string)[]
        {
            (13, "I'll stop making promises I can't keep, and send an honest version instead."),
        }, "I'll stop promising things I can't see myself following through on.", Truth.Same, "held-out"),
        new("justin, the Rotterdam decision", "Justin Ruysch", new (double, string)[]
        {
            (30, "I'll stop replying with \"I'll look into it\" and filler, and give a straight answer, even \"I don't know\"."),
            (3, "I repeatedly promise to follow up on small requests instead of doing them or saying no; I'll stop."),
        }, "I'll stop drifting between people in the Café and get to the Rotterdam decision I've been circling.", Truth.Different, "held-out"),
        new("eiko, leaving shifts", "Eiko Tanaka", new (double, string)[]
        {
            (20, "I'll stop promising replies I can't send yet, and not let promised messages wait behind other tasks."),
            (6, "I'll stop delaying replies and promises I owe people."),
        }, "I'll stop leaving shifts partway through and walking off when tasks get pressing.", Truth.Different, "held-out"),
        new("henkie, testing strangers", "Henkie Spenkie", new (double, string)[]
        {
            (25, "I'll stop asking other people where I can sleep."),
            (16, "I'll stop waiting for others to give me an address."),
        }, "Testing strangers to prove they aren't flesh gets me nothing; I'll stop doing it.", Truth.Different, "held-out"),
        new("yusuf, coworkers' moods", "Yusuf Halloran", new (double, string)[]
        {
            (40, "I'll stop promising figures and dates I haven't checked."),
            (22, "I'll stop promising follow-ups or figures without naming a time."),
        }, "I'll stop narrating my coworkers' moods and reading into their phones.", Truth.Different, "held-out"),
        new("lena, phone in the room", "Lena Brandt", new (double, string)[]
        {
            (27, "I'll stop leaving other people's messages unanswered while I work out how I feel about them."),
        }, "I'll stop reaching for my phone and the Board while Mara is in the room.", Truth.Different, "held-out"),
        new("mirjam, promises after understanding", "Mirjam Hoekstra", new (double, string)[]
        {
            (30, "I'll stop pretending to understand things and say openly when I don't."),
        }, "I'll stop promising follow-ups I haven't already started.", Truth.Different, "held-out"),
        new("dan, stalling the people I love (raw)", "Dan", new (double, string)[]
        {
            (71, "I'll stop promising to follow up later and leaving people waiting on answers I already owe them."),
            (51, "I'll stop promising to come back to people with answers I don't have yet."),
            (4, "I'll stop putting off hard conversations with my housemates, and talk to Denise before I decide things about our home."),
        }, "I'll stop answering the people I love with stalling and busyness, and I'll say plainly what I think when they ask me something real.", Truth.Borderline),
    };

    [Probe("Taking stock, sameness (ADR 0069): real production upshots, paraphrased into first person from the memory graph or taken raw from Self state, run through the System One sameness and which-one questions against up to five earlier ones of the same Persona. Tuned set: 9 same-habit cases, 10 different ones (with a 'putting off' word trap), 4 borderline; 3 near-verbatim repeats; a held-out set of 6 same and 6 different. 4 samples each. Hit rate and false positives of the judge, of word overlap and of the rule (either), per set. Needs OPENROUTER_API_KEY.")]
    public static async Task Stock_Same(Bench bench)
    {
        using var http = new HttpClient { Timeout = CallBudget };
        if (Judge(http) is not { } judge)
        {
            Console.WriteLine("OPENROUTER_API_KEY not set: nothing to weigh.");
            return;
        }
        var tally = new Tally();
        var now = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        var gate = new object();
        var rows = new List<(SameCase Case, double? Mean, bool Overlap, bool Rule)>();

        await Task.WhenAll(SameCases.Select(async c =>
        {
            var earlier = c.Earlier.Select(e => new KeptUpshot { Text = e.Text, At = now.AddHours(-e.HoursAgo).ToUnixTimeMilliseconds() }).ToList();
            var state = TakingStock.SameState(c.Name, earlier, c.Upshot, now);
            var questions = new Dictionary<string, SystemOneQuestion>
            {
                [TakingStock.SameKey] = TakingStock.SameQuestion(c.Name),
                [TakingStock.LikeKey] = TakingStock.LikeQuestion(c.Name, earlier),
            };
            var likes = new List<int?>();
            var samples = new List<double>();
            for (var i = 0; i < SameSamples; i++)
            {
                var answers = await Within(bench, tally, c.Key, async t => (SystemOneAnswers?)await judge.AskAsync(state, questions, t));
                if (answers?.Nouls.TryGetValue(TakingStock.SameKey, out var p) == true) samples.Add(p);
                if (answers is not null) likes.Add(TakingStock.Like(answers.Choices.GetValueOrDefault(TakingStock.LikeKey), earlier.Count));
            }
            double? mean = samples.Count == 0 ? null : Math.Round(samples.Average(), 3);
            var overlap = earlier.Any(u => TakingStock.Same(u.Text, c.Upshot));
            var rule = TakingStock.Same(earlier, c.Upshot, mean);
            var like = likes.Select(l => l is { } i ? earlier[i].Text : "-").ToList();
            lock (gate)
            {
                rows.Add((c, mean, overlap, rule));
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{c.Set,-9} {c.Truth,-10} {c.Key,-38} p(same)={mean:F3} judge={(mean is { } m ? m >= TakingStock.SameFrom ? "same" : "new" : "-"),-4} overlap={(overlap ? "same" : "new"),-4} rule={(rule ? "same" : "new"),-4} like={string.Join(" | ", like.Distinct().Select(l => WorldStreamClip(l)))}"));
                bench.Observe($"{c.Set} · {c.Truth} · {c.Key}", new { set = c.Set, truth = c.Truth.ToString(), pSame = mean, samples = samples.Select(s => Math.Round(s, 3)).ToList(), overlap, rule, like, state });
            }
        }));

        double Rate(string set, Truth t, Func<(SameCase Case, double? Mean, bool Overlap, bool Rule), bool> said)
        {
            var of = rows.Where(r => r.Case.Set == set && r.Case.Truth == t).ToList();
            return of.Count == 0 ? 0 : Math.Round((double)of.Count(said) / of.Count, 3);
        }
        var summary = new[] { "tuned", "verbatim", "held-out" }.ToDictionary(set => set, set => new
        {
            cases = rows.Count(r => r.Case.Set == set),
            ruleHit = Rate(set, Truth.Same, r => r.Rule),
            ruleFalsePositive = Rate(set, Truth.Different, r => r.Rule),
            ruleBorderlineSame = Rate(set, Truth.Borderline, r => r.Rule),
            judgeHit = Rate(set, Truth.Same, r => r.Mean >= TakingStock.SameFrom),
            judgeFalsePositive = Rate(set, Truth.Different, r => r.Mean >= TakingStock.SameFrom),
            overlapHit = Rate(set, Truth.Same, r => r.Overlap),
            overlapFalsePositive = Rate(set, Truth.Different, r => r.Overlap),
            lowestSame = rows.Where(r => r.Case.Set == set && r.Case.Truth == Truth.Same).Min(r => r.Mean),
            highestDifferent = rows.Where(r => r.Case.Set == set && r.Case.Truth == Truth.Different).Max(r => r.Mean),
        });
        bench.Observe("calls", new { tally.Total, tally.Lost });
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(summary));
        bench.Observe("summary", summary);
    }
}
