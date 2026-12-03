using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Apps;
using PartyTown.World.Desires;
using PartyTown.World.Reflex;
using PartyTown.World.Self;
using PartyTown.World.Work;

namespace PartyTown.Bench.Probes;

public static partial class PromiseProbes
{
    private sealed record Made(
        string Key, SelfView Self, Guid Other, DateTimeOffset At, string When, string Doing, string Upshot, IReadOnlyList<Line> Thread);

    private static Line A(string t) => new(AnneId, t);

    private static Made[] Mades() => new[]
    {
        new Made("mara to denise, at nine", Mara, DeniseId, At(22, 8, 40), PromiseRules.Soon,
            "at the herring cart, with Joost on the phone about a welding job in Haarlem that pays late", MaraUpshot,
            new[]
            {
                N("oké, mooi. dan zie ik je straks. ik sta nu in de rij bij de post op singel dus ik ben er even niet, maar ik check of ik de tijd kan vastzetten 😼"),
                M("Ik zie je bericht, Denise. Ik sta hier net bij de haringkar en Joost belt me over een lasklus in Haarlem die pas laat betaalt, dus ik moet eerst even de cijfers bekijken. Ik kom erop terug 😹"),
                N("je hoeft niet op de cijfers te wachten. ik betaal de benzine, en je mag van mij ook nog een bitterbal 😼"),
                M("Bitterbal erbij en ik betaal de koffie na, Denise 😹 Ik ben er om 9 niet, maar ik zoek het uit en ik laat je het weten"),
            }),
        new Made("mara to denise, her father", Mara, DeniseId, At(19, 22, 10), PromiseRules.Tomorrow,
            "home after cycling back through the rain, wiped out", MaraUpshot,
            new[]
            {
                N("Nee mara, kom niet, ik lig niet in het ziekenhuis, mijn vader wel. Ik zit in de auto naar Den Bosch met de kachel op full 😮‍💨"),
                M("Oh nee, Denise. Je vader, shit. Ik ben net de studio aan het afsluiten en ga zo met de fiets naar huis in de regen, maar ik kom hier nog even op terug, echt."),
                N("dank je mara. echt. fiets voorzichtig in die regen, die tramrails zijn glad (˘︹˘)"),
                M("Ik ben thuis en ik ben kapot. Bel je morgen, beloofd 🙏"),
            }),
        new Made("yusuf to anne, the number", Yusuf, AnneId, At(23, 13, 5), PromiseRules.Soon,
            "on the phone with your daughter, then looking up the number on the site", YusufUpshot,
            new[]
            {
                A("Ik lunch nu met een collega op de grachtentrap, dus bel me gerust even later!"),
                Y("ok, leuk dat je lunch hebt. ik zit nu even met mijn dochter aan de telefoon, ik bel je straks terug"),
                A("Eet je broodje ook even op, Yusuf, en bel me dan gerust als je dat getal hebt!"),
                Y("sorry, dochter aan de lijn gehad. ik kijk nu naar die site en bel je zo"),
            }),
    };

    private static Desire ReplyPromise(Made m)
        => PromiseRules.Make(m.Other, false, m.Thread[^1].Text, m.Thread.Last(l => l.From == m.Other).Text, m.When, m.At, answer: true);

    private static DateTimeOffset KeptAt(Made m, string arm)
        => arm == "before"
            ? m.At + MessengerManners.FollowUpAfter
            : DateTimeOffset.FromUnixTimeMilliseconds(PromiseRules.GetBackAt(m.When, m.At, 0.5)!.Value).ToOffset(m.At.Offset);

    private static string KeptInstruction(Made m, string arm, Desire promise)
    {
        var first = ReflexWeighing.First(NameOf(m.Other));
        return arm == "before"
            ? $"Follow up with {first} (no answer to your message from 3 hours ago) (you said you would: {WorldStream.Clip(promise.Text, 80)})"
            : ReflexVoice.GetBack(first, Intentions.Said(new Intention { Gist = WorldStream.Clip(m.Thread.Last(l => l.From == m.Other).Text, 160) }), m.Doing);
    }

    private static readonly string[] KeptArms = { "before", "after" };

    [Probe("Keeping a promise made in a reply (follow-through, before/after): three real production DM lines where a Persona told someone they'd get back to them with an answer or a call, outside Reflex's quick line (a deed, like asking a neighbour about the pie, holds no Intention and is left out). Before, the promise is only a Desire: the next chance to keep it is Life following up three hours on, with the promise in What you owe and the follow-up label as the intent. After, it also holds a Reflex Intention and Reflex brings them back at its due time with the get-back instruction, the question they were asked as the gist. The production FollowThrough judge reads each line for p(kept) of that promise and p(promise). BENCH_PROMISE_SAMPLES (default 6), BENCH_KEPT_ARMS and BENCH_PROMISE_SCENES narrow it. Needs OPENROUTER_API_KEY.")]
    public static async Task Promise_Kept(Bench bench)
    {
        var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("OPENROUTER_API_KEY not set: nothing to judge.");
            return;
        }
        using var http = new HttpClient { Timeout = CallBudget };
        var judge = new HttpSystemOneJudge(http, "openrouter-jev", HttpSystemOneJudge.OpenRouterUrl, key, HttpSystemOneJudge.OpenRouterModel, NullLogger<HttpSystemOneJudge>.Instance);
        var samples = int.TryParse(Environment.GetEnvironmentVariable("BENCH_PROMISE_SAMPLES"), out var n) ? n : 6;
        var arms = (Environment.GetEnvironmentVariable("BENCH_KEPT_ARMS") ?? string.Join(",", KeptArms)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var only = Environment.GetEnvironmentVariable("BENCH_PROMISE_SCENES");
        var log = bench.Logger("PromiseProbes");
        var gate = new object();
        var totals = new Dictionary<string, (int N, int Promised, int Kept)>();

        await Task.WhenAll(Mades().Where(m => string.IsNullOrEmpty(only) || m.Key.Contains(only, StringComparison.OrdinalIgnoreCase))
            .SelectMany(m => arms.Select(a => (m, a))).Select(async pair =>
        {
            var (m, arm) = pair;
            var promise = ReplyPromise(m);
            var now = KeptAt(m, arm);
            var day = new SelfState
            {
                Mood = "steady", Energy = "medium",
                Beats = new List<DayBeat> { new() { Minute = now.Hour * 60 + now.Minute - 25, Text = m.Doing, Availability = 0.5 } },
                Upshot = m.Upshot, StockNotesAt = now.AddHours(-3).ToUnixTimeMilliseconds(),
            };
            var presence = SelfRender.Presence(day, 0.7, now, Array.Empty<string>()) + ResponsibilityRules.Render(null, PromiseRules.Owed(new[] { promise }, NameOf, now));
            var instruction = KeptInstruction(m, arm, promise);
            var history = m.Thread.Select((l, i) => new ChatMessage
            {
                MessageId = i + 1, Content = l.Text, SenderId = l.From, ChatGroupId = RoomId, SenderType = l.From == m.Self.Id ? "assistant" : "user",
            }).ToList();
            var open = new List<Desire> { promise };
            var present = new List<ParticipantView> { new(m.Self.Id, m.Self.Name, DriverKind.LLM), new(m.Other, NameOf(m.Other), DriverKind.LLM) };
            var verdicts = (await Task.WhenAll(Enumerable.Range(0, samples).Select(async _ =>
            {
                await Lanes.WaitAsync(bench.Cancellation);
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
                    cts.CancelAfter(CallBudget);
                    var said = await new SpeakingSession(bench.Router, present).GenerateResponseOnlyAsync(
                        m.Self, history, (_, _, _) => Task.CompletedTask, cts.Token, turnInstruction: instruction, presence: presence);
                    if (string.IsNullOrWhiteSpace(said.Message)) return null;
                    var transcript = string.Join("\n", m.Thread.TakeLast(3).Select(l => $"{NameOf(l.From)}: {WorldStream.Clip(l.Text, 240)}")
                        .Append($"{m.Self.Name}: {WorldStream.Clip(said.Message, 240)}"));
                    using var jcts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
                    jcts.CancelAfter(CallBudget);
                    var answers = await judge.AskAsync(transcript, PromiseRules.Questions(m.Self.Name, NameOf(m.Other), open, now), jcts.Token);
                    return new Verdict(said.Message, answers.Noul("promise", 0), answers.Noul("kept0", 0), answers.Noul("off0", 0));
                }
                catch (Exception ex) when (!bench.Cancellation.IsCancellationRequested)
                {
                    log.LogWarning("A call was lost ({Scene} {Arm}): {Why}", m.Key, arm, ex.Message.Split('\n')[0]);
                    return null;
                }
                finally { Lanes.Release(); }
            }))).OfType<Verdict>().ToList();

            var promised = verdicts.Count(v => v.Promise >= PromiseRules.Made && v.Kept < PromiseRules.Settled);
            var kept = verdicts.Count(v => v.Kept >= PromiseRules.Settled);
            lock (gate)
            {
                var t = totals.GetValueOrDefault(arm);
                totals[arm] = (t.N + verdicts.Count, t.Promised + promised, t.Kept + kept);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{m.Key,-30} {arm,-7} n={verdicts.Count} kept {kept}/{verdicts.Count} put off again {promised}/{verdicts.Count}"));
                foreach (var v in verdicts) Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    [{v.Promise:F2} kept {v.Kept:F2}] {v.Line}"));
                bench.Observe($"{m.Key} · {arm}", new
                {
                    n = verdicts.Count, kept, putOff = promised, instruction, at = now,
                    replies = verdicts.Select(v => new { v.Line, promise = Math.Round(v.Promise, 2), kept = Math.Round(v.Kept, 2), off = Math.Round(v.Off, 2) }),
                });
            }
        }));

        foreach (var (k, t) in totals.OrderBy(kv => kv.Key))
            Console.WriteLine($"TOTAL kept {k,-7} kept {t.Kept}/{t.N}  put off again {t.Promised}/{t.N}");
        bench.Observe("totals", totals.ToDictionary(kv => kv.Key, kv => new { kv.Value.N, putOff = kv.Value.Promised, kv.Value.Kept }));
    }
}
