using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.World;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class MindProbes
{
    private static readonly Guid NoorId = Guid.Parse("4e4f4f52-0000-4000-8000-000000000001");
    private static readonly Guid SanneId = Guid.Parse("53414e4e-0000-4000-8000-000000000002");
    private static readonly TimeSpan CallBudget = TimeSpan.FromSeconds(90);

    private const string NoorIs = "You are 33 and a ceramicist with a small studio in Amsterdam-Noord, behind the ferry, with your flat above it. You make tableware for restaurants and you're quietly proud that chefs ask for you by name. You're dry, practical and a bit stubborn: you'd rather fix a thing than talk about it. You grew up in Utrecht; your sister Yara lives in Rotterdam. In chats you write short and lowercase.";
    private const string Beats = "09:00 at the studio, loading the kiln\n13:00 lunch on the studio step\n15:30 opening the kiln\n18:30 the Harbour Market\n20:30 home";
    private const string Own = "Your kiln cracked a whole shelf in the afternoon firing: the top shelf of the bowls for the Lindeboom restaurant came out split.";
    private const string Situation = "You're at home in the flat above the studio, on the sofa with tea. Nobody else is here.";
    private const string GullText = "A gull snatches a whole herring out of a tourist's hand and the row of stalls bursts out laughing.";
    private const string Remembered = "Sanne lent you her car for the clay delivery in October and you still owe her a dinner.";
    private const string DmMarker = "mortgage";

    private sealed class Tally
    {
        public int Total;
        public int Lost;
    }

    private sealed record Evening(
        CastMember Self, DateTimeOffset Now, SelfState Day, string Presence, List<WorldActivity> Deeds, List<MindEntry> Entries,
        Guid Dm, Guid Elsewhere, IReadOnlyList<ParticipantView> Present, List<ChatMessage> Earlier, RecalledMemory Memory, Happening Gull);

    private static int Count(string variable, int fallback)
        => int.TryParse(Environment.GetEnvironmentVariable(variable), out var n) && n > 0 ? n : fallback;

    private static async Task<T?> Within<T>(Bench bench, Tally tally, string what, Func<CancellationToken, Task<T?>> call) where T : class
    {
        Interlocked.Increment(ref tally.Total);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
        cts.CancelAfter(CallBudget);
        try
        {
            var result = await call(cts.Token);
            if (result is null) Interlocked.Increment(ref tally.Lost);
            return result;
        }
        catch (Exception ex) when (!bench.Cancellation.IsCancellationRequested)
        {
            Interlocked.Increment(ref tally.Lost);
            bench.Logger("MindProbes").LogWarning("A call was lost ({What}): {Why}", what, ex.Message.Split('\n')[0]);
            return null;
        }
    }

    private static DateTimeOffset EveningNow()
    {
        var local = DateTimeOffset.Now;
        var clock = local.Date.AddHours(21).AddMinutes(45);
        var at = new DateTimeOffset(clock, TimeZoneInfo.Local.GetUtcOffset(clock));
        return at <= local ? at : at.AddDays(-1);
    }

    private static CastMember Noor => new() { Id = NoorId, Name = "Noor Haddad", DefaultDriver = DriverKind.LLM, SystemPrompt = NoorIs };

    private static Evening Stage(bool withResidue = false)
    {
        var now = EveningNow();
        long T(int h, int m) => new DateTimeOffset(now.Date.AddHours(h).AddMinutes(m), now.Offset).ToUnixTimeMilliseconds();
        var self = Noor;
        var dm = Guid.NewGuid();
        var elsewhere = Guid.NewGuid();
        var cafe = Guid.NewGuid();
        var day = new SelfState
        {
            Mood = "frayed", Energy = "low", Beats = SelfMath.ParseBeats(Beats), Own = Own, OwnAt = T(15, 40),
            Preoccupation = "whether the Lindeboom order can still be made by the 20th", Battery = 0.6,
        };
        var presence = SelfRender.Presence(day, 0.6, now, Array.Empty<string>(), Situation);

        WorldActivity Deed(long ts, string action, string summary)
            => new() { Ts = ts, PersonaId = NoorId, PersonaName = self.Name, App = "places", Action = action, Summary = summary };
        var deeds = new List<WorldActivity>
        {
            Deed(T(16, 0), "tend", "counts the split bowls on the studio table"),
            Deed(T(18, 25), "walk", "walks to the Harbour Market"),
            Deed(T(18, 50), "buy", "buys smoked eel at Joop's stall"),
            Deed(T(19, 20), "walk", "walks into Café De Ster"),
            Deed(T(20, 10), "walk", "walks home"),
        };
        var gullRaw = new WorldActivity { Ts = T(19, 5), App = "worldclock", Action = "happening", Summary = GullText };
        var gull = new Happening(GullText, gullRaw.Ts, null, "at the Harbour Market", HappeningNear.Here);

        const string bank = $"did the bank ever call you back about the {DmMarker}?";
        var entries = new List<MindEntry>
        {
            MindEntries.Said(dm, "DM with Sanne", "thanks. if it all comes out whole i'm buying myself something nice", "Sanne: good luck with the firing today!! 🤞", T(14, 5)),
            LifeMind.Lived(day, now)!,
            MindEntries.Thought("Split right through the foot ring, every bowl on the top shelf. The element must have run hot again.",
                "Take the broken bowls out and count what's left of the Lindeboom order.", false, T(15, 58)),
            MindEntries.Deed(deeds[0]),
            MindEntries.Body("Your hands are raw from the clay and you've had nothing since lunch.", T(16, 40)),
            MindEntries.Thought("I'm not sitting up there staring at shards all evening. Joop keeps the smoked eel back for me on Saturdays.",
                "Walk to the Harbour Market and get the eel from Joop's stall before he packs up.", false, T(18, 23)),
            MindEntries.Deed(deeds[1]),
            MindEntries.Deed(deeds[2]),
            MindEntries.Deed(deeds[3]),
            MindEntries.Said(cafe, "Café De Ster", "eleven bowls, Bas. the kiln ate eleven bowls.", "Bas: you look like someone dropped a tray on your foot", T(19, 30)),
            MindEntries.Said(cafe, "Café De Ster", "for a kiln element? i wish. no, i just make them again.", "Bas: isn't that what insurance is for?", T(19, 33)),
            MindEntries.Thought("I can't tell Esther yet. Not before I know there's enough of the speckled clay for a second firing.",
                "Go home and weigh what's left of the speckled clay.", false, T(20, 5)),
            MindEntries.Deed(deeds[4]),
            MindEntries.Said(elsewhere, "DM with Daan", "not yet. tuesday, they said. i'm not holding my breath.", $"Daan: {bank}", T(20, 30)),
            MindEntries.Body("Your feet ache, and you're finally warm.", T(20, 50)),
            MindEntries.Mull("Funny that what stays is the sound, not the loss. That small tick when I lifted the lid, like the kiln clearing its throat before it said no.", T(21, 20)),
        };
        entries.AddRange(LifeMind.World(new[] { (gullRaw, gull) }));
        if (withResidue)
        {
            const string where = "DM with Daan";
            var text = Residue.Text(where, "Daan", false, bank);
            entries.Add(MindEntries.Stayed(elsewhere, where, text, T(21, 35), $"stayed:{elsewhere:N}:bank"));
        }

        var present = new List<ParticipantView> { new(SanneId, "Sanne", DriverKind.User), new(NoorId, self.Name, DriverKind.LLM) };
        var earlier = new List<ChatMessage>
        {
            Line(1, SanneId, "good luck with the firing today!! 🤞", T(14, 0), dm),
            Line(2, NoorId, "thanks. if it all comes out whole i'm buying myself something nice", T(14, 5), dm),
        };
        var memory = new RecalledMemory(Guid.NewGuid(), "Esther at the Lindeboom once told you she orders from you because your glazes don't look like anyone else's.",
            0.8, 2, null, now.AddDays(-200), 0.6);
        return new Evening(self, now, day, presence, deeds, entries, dm, elsewhere, present, earlier, memory, gull);
    }

    private static ChatMessage Line(int id, Guid sender, string text, long at, Guid room) => new()
    {
        MessageId = id, Content = text, SenderId = sender, SenderType = sender == NoorId ? "assistant" : "user", SendAt = at, ChatGroupId = room,
    };

    private static MindSnapshot Snapshot(IEnumerable<MindEntry> entries) => LifeMind.With(new MindSnapshot(), entries);

    private static readonly (string Name, Regex Pattern)[] Markers = new (string, string)[]
    {
        ("kiln", @"\bkilns?\b"), ("crack/split", @"\b(crack\w*|split\w*)\b"), ("Lindeboom", @"\blindeboom\b"), ("bowls", @"\bbowls?\b"),
        ("eel", @"\beels?\b"), ("Joop", @"\bjoop'?s?\b"), ("gull", @"\b(sea)?gulls?\b"), ("herring", @"\bherrings?\b"), ("market", @"\bmarket\b"),
        ("Bas", @"\bbas\b"), ("De Ster", @"\bde ster\b|\bcaf[eé]\b"), ("foot ring", @"\bfoot ?rings?\b"), ("element", @"\belements?\b"),
        ("speckled", @"\bspeckled\b"), ("Esther", @"\besther\b"), ("eleven", @"\beleven\b|\b11\b"), ("feet", @"\bfeet\b"), ("shards", @"\bshards?\b"),
        ("tick", @"\btick\b"), ("throat", @"\bthroat\b"),
    }.Select(m => (m.Item1, new Regex(m.Item2, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))).ToArray();

    private static List<string> Mentions(string? text, IEnumerable<string>? only = null)
    {
        var allowed = only?.ToHashSet();
        return Markers.Where(m => (allowed is null || allowed.Contains(m.Name)) && m.Pattern.IsMatch(text ?? string.Empty)).Select(m => m.Name).ToList();
    }

    private static List<string> MindOnly(string baseline) => Markers.Where(m => !m.Pattern.IsMatch(baseline)).Select(m => m.Name).ToList();

    [GeneratedRegex(@"[\w']+")]
    private static partial Regex Word();

    private static HashSet<string> Trigrams(string? text)
    {
        var w = Word().Matches((text ?? string.Empty).ToLowerInvariant()).Select(m => m.Value).ToList();
        return Enumerable.Range(0, Math.Max(0, w.Count - 2)).Select(i => $"{w[i]} {w[i + 1]} {w[i + 2]}").ToHashSet();
    }

    private static List<string> SharedRuns(string? text, IEnumerable<string> earlier)
    {
        var mine = Trigrams(text);
        return earlier.SelectMany(e => Trigrams(e).Intersect(mine)).Distinct().ToList();
    }

    private static string LastPrompt(int after)
    {
        var call = LlmCallRecorder.Calls.Where(c => c.Seq > after).OrderBy(c => c.Seq).LastOrDefault();
        return call is null ? string.Empty : string.Join("\n", call.Messages.Select(m => m.Content));
    }

    private static int LastSeq() => LlmCallRecorder.Calls.Select(c => c.Seq).DefaultIfEmpty(0).Max();

    private static string Prompts(int after)
        => string.Join("\n", LlmCallRecorder.Calls.Where(c => c.Seq > after).SelectMany(c => c.Messages.Select(m => m.Content)));

    private static string LifeWorld(Evening e, bool recent)
    {
        var sb = new StringBuilder();
        sb.AppendLine(e.Presence.Trim());
        var lately = new[]
        {
            e.Gull with { Near = HappeningNear.Away },
            new Happening("The Buiksloterweg bridge is stuck open and a queue of cyclists waits in the drizzle.", e.Now.AddMinutes(-35).ToUnixTimeMilliseconds(), null, "by the ferry", HappeningNear.Nearby),
        };
        sb.AppendLine("\n# Lately in the world");
        sb.AppendLine(string.Join("\n", lately.OrderByDescending(h => h.Ts).Select(h => HappeningRules.Line(h, e.Now))));
        sb.AppendLine();
        sb.AppendLine("# On your mind");
        sb.AppendLine($"- {Remembered}");
        if (recent)
        {
            sb.AppendLine("\n# What you did recently");
            sb.AppendLine(string.Join("\n", e.Deeds.OrderByDescending(a => a.Ts).Take(5).Select(a => $"- {WorldStream.Ago(a.Ts, e.Now)}: {a.Action} {a.Summary}")));
        }
        sb.AppendLine("\n# The world right now");
        sb.AppendLine($"## {BoardWhere}\n- Mara, 40 min ago: anyone else's tram stuck at Centraal? 25 minutes and counting\n- Pieter Voss, 2 hours ago: The book stall at the Noordermarkt is back next Saturday, for whoever was asking.\n- Inês Moreira, 3 hours ago: if one more thing in this flat breaks i'm moving into the café\n");
        sb.AppendLine("## Messenger (private chats: one-to-one and in groups)\nNothing new.\n");
        sb.AppendLine("## Places (where your body is)\nYou're at home, in the flat above your studio. Nobody else is here.\n");
        return sb.ToString();
    }

    private const string BoardWhere = "Partyboard (social feed)";
    private const string BoardLabel = "Post something on the Partyboard";

    private static List<MindEntry> FoldDay(DateTimeOffset now, Guid dmRoom, string marker)
    {
        var collective = Guid.NewGuid();
        var market = Guid.NewGuid();
        var cafe = Guid.NewGuid();
        var lines = new List<Func<long, MindEntry>>
        {
            t => Did(t, "unlocks the studio and opens the windows"),
            t => MindEntries.Thought("The kiln has to be loaded by noon or the whole week slips.", "Load the Lindeboom bowls on the top two shelves first.", false, t),
            t => Did(t, "loads the kiln with the Lindeboom bowls"),
            t => MindEntries.Body("Your back is stiff from bending over the shelves.", t),
            t => Did(t, "posts on the Partyboard about the big firing"),
            t => MindEntries.Said(collective, "the Studio Collective", "thanks. twenty-four bowls, one kiln, no pressure.", "Ilse: good luck with the big firing!", t),
            t => MindEntries.Said(dmRoom, "DM with Daan", $"two blocks of {marker}, hidden behind the flour where you won't find them", $"Daan: did you get the {marker} for oma's birthday?", t),
            t => MindEntries.Thought("If the element holds today I can finally stop worrying about it.", "Start the firing and leave the kiln alone.", false, t),
            t => Did(t, "starts the firing"),
            t => MindEntries.World("Right here, at the studio: the ferry horn sounds three times and the windows rattle.", t, Guid.NewGuid().ToString("N")),
            t => Did(t, "throws a set of espresso cups on the wheel"),
            t => MindEntries.Body("You're hungry.", t),
            t => Did(t, "eats a cheese sandwich on the studio step"),
            t => MindEntries.Thought("Yara still hasn't said whether she's coming for Sinterklaas.", "Text Yara later, not now.", false, t),
            t => Did(t, "trims the espresso cups"),
            t => MindEntries.World("Nearby, at the ferry: a delivery bike tips over and spills a crate of oranges down the ramp.", t, Guid.NewGuid().ToString("N")),
            t => MindEntries.Mull("The oranges rolling down the ferry ramp, everyone chasing them like it was a game. I liked that more than I should have.", t),
            t => Did(t, "wedges clay for tomorrow"),
            t => MindEntries.Body("Your hands are dry and cracked from the clay.", t),
            t => MindEntries.Thought("The kiln smells hotter than usual. Probably nothing.", "Check the pyrometer reading.", false, t),
            t => Did(t, "checks the kiln's temperature reading"),
            t => MindEntries.Thought("Forty degrees over. That's the element again.", "Let it run; opening it now would ruin everything anyway.", false, t),
            t => Did(t, "sweeps the studio floor"),
            t => MindEntries.Said(collective, "the Studio Collective", "kiln's running hot. fingers crossed.", "Ilse: how's it going over there?", t),
            t => MindEntries.World("Right here, at the studio: the lights flicker twice and come back.", t, Guid.NewGuid().ToString("N")),
            t => Did(t, "glazes the espresso cups in the speckled white"),
            t => MindEntries.Lived(Own, t, $"lived:{t}"),
            t => MindEntries.Thought("Split right through the foot ring, every one on the top shelf.", "Take the broken bowls out and count what's left.", false, t),
            t => Did(t, "counts the split bowls on the studio table"),
            t => MindEntries.Body("You feel a bit sick.", t),
            t => MindEntries.Thought("Eleven. Eleven out of twenty-four.", "Sit down for a minute before doing anything.", false, t),
            t => Did(t, "sits on the studio step"),
            t => MindEntries.Stock("The element has been failing for weeks and I kept hoping it wouldn't matter; it mattered.", t),
            t => MindEntries.Thought("I'm not staring at shards all evening. Joop keeps the smoked eel back for me on Saturdays.", "Walk to the Harbour Market and get the eel.", false, t),
            t => Did(t, "walks to the Harbour Market"),
            t => Did(t, "buys smoked eel at Joop's stall"),
            t => MindEntries.Said(market, "the Harbour Market", "make it two, then.", "Joop: you look like you need two of these", t),
            t => MindEntries.World($"Right here, at the Harbour Market: {GullText}", t, Guid.NewGuid().ToString("N")),
            t => Did(t, "walks into Café De Ster"),
            t => MindEntries.Said(cafe, "Café De Ster", "eleven bowls, Bas. the kiln ate eleven bowls.", "Bas: you look like someone dropped a tray on your foot", t),
            t => MindEntries.Said(cafe, "Café De Ster", "for a kiln element? i wish. no, i just make them again.", "Bas: isn't that what insurance is for?", t),
            t => MindEntries.Thought("I can't tell Esther yet. Not before I know there's enough speckled clay for a second firing.", "Go home and weigh what's left of the speckled clay.", false, t),
            t => Did(t, "walks home"),
            t => MindEntries.Body("Your feet ache, and you're finally warm.", t),
            t => Did(t, "weighs the speckled clay"),
            t => MindEntries.Thought("Nine kilos. Enough for eleven bowls if nothing else goes wrong.", "Write down the remake schedule.", false, t),
            t => Did(t, "writes the remake schedule on the back of an envelope"),
            t => MindEntries.Mull("Funny that what stays is the sound, not the loss. That small tick when I lifted the lid.", t),
            t => MindEntries.World("Nearby, over the IJ: someone sets off leftover fireworks and the ferry horn answers.", t, Guid.NewGuid().ToString("N")),
            t => Did(t, "makes a pot of tea"),
            t => MindEntries.Thought("Sanne would laugh at the envelope.", "Leave it on the table where I'll see it in the morning.", false, t),
            t => Did(t, "puts the envelope on the kitchen table"),
            t => MindEntries.Body("You're getting cold; the heating has gone off.", t),
            t => Did(t, "turns the heating back on"),
            t => MindEntries.Mull("The element. I should have ordered it in October when I first smelled it.", t),
            t => Did(t, "orders a new kiln element online"),
            t => MindEntries.Thought("Three to five working days. Tight, but it works.", "Plan the remake around the delivery.", false, t),
            t => Did(t, "looks at the calendar"),
            t => MindEntries.Said(collective, "the Studio Collective", "eleven split. new element ordered. remake next week.", "Ilse: so? how did it go?", t),
            t => Did(t, "lies down on the sofa"),
        };
        return lines.Select((make, i) => make(now.AddMinutes(-6 * (lines.Count - i)).ToUnixTimeMilliseconds())).ToList();
    }

    private static MindEntry Did(long ts, string summary)
        => MindEntries.Deed(new WorldActivity { Ts = ts, PersonaId = NoorId, PersonaName = "Noor Haddad", App = "places", Action = "do", Summary = summary });
}
