using System.Text.Json;
using PartyTown.Grains.Generation;
using PartyTown.World;
using PartyTown.World.Mind;

namespace BackendTest;

public class MindViewTest
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 21, 0, 0, TimeSpan.Zero);
    private static readonly Guid Room = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static long Ago(double minutes) => Now.AddMinutes(-minutes).ToUnixTimeMilliseconds();

    private static string At(long ts) => MindRules.At(ts, Now);

    private static MindSnapshot Mind(params MindEntry[] entries) => new() { Entries = entries.ToList() };

    private static MindEntry Deed(string text, long ts, string? privy = null, string action = "walk")
        => MindEntries.Deed(new WorldActivity { Action = action, Summary = text, Ts = ts }, privy);

    [Fact]
    public void Speech_EverythingIsOnTheWorldSideWithItsTime_ThoughtsToo_AndTextIsEscaped()
    {
        var deed = Deed("walks over to <Mirjam> & co", Ago(10));
        var thought = MindEntries.Thought("she looks tired", "ask how she is", null, false, Ago(9));
        var mull = MindEntries.Mull("the rent again", Ago(8));

        var turns = MindView.Speech(Mind(deed, thought, mull), Room, null, null, Now);

        Assert.Equal(new[]
        {
            new MindTurn(deed.Ts, false, $"<did at=\"{At(deed.Ts)}\">walks over to &lt;Mirjam&gt; &amp; co</did>"),
            new MindTurn(thought.Ts, false, $"<aside at=\"{At(thought.Ts)}\">she looks tired. ask how she is</aside>"),
            new MindTurn(mull.Ts, false, $"<aside at=\"{At(mull.Ts)}\">the rent again</aside>"),
        }, turns);
        Assert.Equal(new[] { false, true, true }, turns.Select(MindView.IsThought));
    }

    [Fact]
    public void Views_WorldSideTags()
    {
        var mind = Mind(
            MindEntries.World("it rains", Ago(40), "w1"),
            MindEntries.Lived("your boiler broke", Ago(30), "l1"),
            MindEntries.Body("You're hungry.", Ago(20)),
            MindEntries.Recalled(Room, "Mirjam owes you a book", null, Ago(10)));

        var text = MindView.Life(mind, null, Now).Single().Content;

        Assert.Equal(string.Join("\n",
            $"<happened at=\"{At(Ago(40))}\">it rains</happened>",
            $"<happened at=\"{At(Ago(30))}\">your boiler broke</happened>",
            $"<body at=\"{At(Ago(20))}\">You're hungry.</body>",
            $"<came-to-mind at=\"{At(Ago(10))}\">Mirjam owes you a book</came-to-mind>"), text);
    }

    [Fact]
    public void Views_GistIsTheFirstWorldTurn()
    {
        var mind = Mind(MindEntries.Thought("hm", null, null, false, Ago(5))) with { Gist = "A long day & a short night." };

        var life = MindView.Life(mind, null, Now);
        var speech = MindView.Speech(mind, Room, null, null, Now);

        Assert.Equal(new LlmChatMessage { Role = "user", Content = "<earlier>A long day &amp; a short night.</earlier>" }, life[0]);
        Assert.Equal("assistant", life[1].Role);
        Assert.Equal(new MindTurn(0, false, "<earlier>A long day &amp; a short night.</earlier>"), speech[0]);
    }

    [Fact]
    public void Views_PrivyEntryShowsOnlyToItsAudience_AndNeverInTheMull()
    {
        var mind = Mind(
            MindEntries.Thought("Tims secret", "keep it", "dm", false, Ago(10)),
            Deed("sends Tim a message", Ago(9), "dm", "dm"),
            MindEntries.Thought("nice weather", null, null, false, Ago(5)));

        Assert.Contains(MindView.Speech(mind, Room, "dm", null, Now), t => t.Text.Contains("Tims secret"));
        Assert.DoesNotContain(MindView.Speech(mind, Room, null, null, Now), t => t.Text.Contains("Tims secret"));
        Assert.DoesNotContain(MindView.Speech(mind, Room, "other", null, Now), t => t.Text.Contains("Tims secret"));
        Assert.Contains(MindView.Life(mind, "dm", Now), m => m.Content.Contains("Tims secret"));
        Assert.DoesNotContain(MindView.Life(mind, null, Now), m => m.Content.Contains("Tims secret") || m.Content.Contains("sends Tim"));
        var mull = MindView.Mull(mind, Now);
        Assert.DoesNotContain(mull, m => m.Content.Contains("Tims secret") || m.Content.Contains("sends Tim"));
        Assert.Contains(mull, m => m.Content == "nice weather");
    }

    [Fact]
    public void Views_TwelveHourHorizon_AndTheirCaps()
    {
        var mind = Mind(Enumerable.Range(0, 60).Select(i => MindEntries.Mull($"m{i}", Ago(60 - i))).Append(MindEntries.Mull("stale", Ago(13 * 60))).ToArray());

        Assert.Equal(MindRules.SpeechShown, MindView.Speech(mind, Room, null, null, Now).Count);
        Assert.Equal(MindRules.MullShown, MindView.Mull(mind, Now).Count(m => m.Role == "assistant"));
        Assert.Equal(MindRules.LifeShown, MindView.Life(mind, null, Now).Single().Content.Split('\n').Length);
        Assert.Equal("m59", MindView.Mull(mind, Now).Last().Content);
        Assert.DoesNotContain(MindView.Mull(Mind(MindEntries.Mull("stale", Ago(13 * 60)), MindEntries.Mull("fresh", Ago(1))), Now), m => m.Content.Contains("stale"));
    }

    [Fact]
    public void Life_DeclinedThoughtIsLeftOut_ItsDeedStays()
    {
        var declined = MindEntries.Thought("no, not now", "post about it", null, true, Ago(10));
        var better = Deed("thought better of it (post about it)", Ago(10), action: "decline");

        var messages = MindView.Life(Mind(declined, better), null, Now);

        Assert.Equal(new LlmChatMessage { Role = "user", Content = $"<did at=\"{At(better.Ts)}\">thought better of it (post about it)</did>" }, messages.Single());
    }

    [Fact]
    public void Life_OwnTurnsAreTheVoicingJson_AndOtherThoughtsAreReported()
    {
        var thought = MindEntries.Thought("Is \"Mirjam\" ok?", null, null, false, Ago(10));
        var aside = MindEntries.Aside(Room, "the Café", "careful now", null, Ago(5));

        var messages = MindView.Life(Mind(thought, aside), null, Now);

        Assert.Equal("assistant", messages[0].Role);
        using var json = JsonDocument.Parse(messages[0].Content);
        Assert.Equal("Is \"Mirjam\" ok?", json.RootElement.GetProperty("aside").GetString());
        Assert.Equal(string.Empty, json.RootElement.GetProperty("intent").GetString());
        Assert.False(json.RootElement.GetProperty("decline").GetBoolean());
        Assert.Equal(new LlmChatMessage { Role = "user", Content = $"<aside at=\"{At(aside.Ts)}\">careful now</aside>" }, messages[1]);
    }

    [Fact]
    public void TheVoicingIsAskedForAnAside_AsTheCharactersInnerVoiceByName_AndNoFieldIsNamedForThinking()
    {
        var voicing = PartyTown.World.LifeChoice.Voicing("You are Anne de Castelnaudary.", "the Board", "Anne de Castelnaudary");

        Assert.Contains("Output ONLY JSON: {\"aside\": \"<one sentence of Anne's inner voice, first person, the way a novel would give it: what is on Anne's mind>\", \"intent\": ", voicing);
        Assert.Contains("say why in the aside.", voicing);
        Assert.DoesNotContain("\"thought\"", voicing);
        Assert.DoesNotContain("reasoning", voicing);
        var own = MindView.Life(Mind(MindEntries.Thought("a", "x", null, false, Ago(10))), null, Now)[0].Content;
        Assert.StartsWith($"{{\"{PartyTown.World.LifeChoice.Aside}\": ", own);
    }

    [Fact]
    public void Life_WorldTurnsMerge_OwnTurnsStayApartWithTheTimeBetween()
    {
        var mind = Mind(
            Deed("walks", Ago(30)),
            Deed("sits", Ago(29)),
            MindEntries.Thought("a", "x", null, false, Ago(28)),
            MindEntries.Thought("b", "y", null, false, Ago(27)),
            Deed("leaves", Ago(26)));

        var messages = MindView.Life(mind, null, Now);

        Assert.Equal(new[] { "user", "assistant", "user", "assistant", "user" }, messages.Select(m => m.Role));
        Assert.Equal(2, messages[0].Content.Split('\n').Length);
        Assert.Equal("{\"aside\": \"a\", \"intent\": \"x\", \"decline\": false}", messages[1].Content);
        Assert.Equal($"<later at=\"{At(Ago(27))}\"/>", messages[2].Content);
        Assert.Equal("{\"aside\": \"b\", \"intent\": \"y\", \"decline\": false}", messages[3].Content);
    }

    [Fact]
    public void Mull_OwnSideIsPlainText()
    {
        var mind = Mind(
            MindEntries.Thought("she's late", "text her", null, false, Ago(30)),
            MindEntries.Stock("stop waiting on people", Ago(20)),
            Deed("rests", Ago(10)));

        var messages = MindView.Mull(mind, Now);

        Assert.Equal(new LlmChatMessage { Role = "assistant", Content = "she's late. text her" }, messages[0]);
        Assert.Equal(new LlmChatMessage { Role = "user", Content = $"<later at=\"{At(Ago(20))}\"/>" }, messages[1]);
        Assert.Equal(new LlmChatMessage { Role = "assistant", Content = "stop waiting on people" }, messages[2]);
        Assert.Equal("user", messages[3].Role);
    }

    [Fact]
    public void Elsewhere_GroupsByRoom_KeepsTheLastThreeExchanges_AndSplitsOnTwentyMinutes()
    {
        var mirjam = Enumerable.Range(0, 4)
            .Select(i => MindEntries.Said(Other, "DM with Mirjam", $"line {i}", $"Mirjam: q{i}", null, Ago(50 - i * 2))).ToList();
        var later = MindEntries.Said(Other, "DM with Mirjam", "much later", null, null, Ago(10));
        var cafe = MindEntries.Said(Guid.NewGuid(), "the Café", "hi all", "Bo: hey", null, Ago(45));
        var mind = Mind(mirjam.Append(later).Append(cafe).ToArray());

        var text = MindView.Life(mind, null, Now).Single().Content;

        Assert.Equal(string.Join("\n",
            $"<elsewhere at=\"{At(cafe.Ts)}\" where=\"the Café\">", "Bo: hey", "you: hi all", "</elsewhere>",
            $"<elsewhere at=\"{At(mirjam[1].Ts)}\" where=\"DM with Mirjam\">",
            "Mirjam: q1", "you: line 1", "Mirjam: q2", "you: line 2", "Mirjam: q3", "you: line 3", "</elsewhere>",
            $"<elsewhere at=\"{At(later.Ts)}\" where=\"DM with Mirjam\">", "you: much later", "</elsewhere>"), text);
    }

    [Fact]
    public void Speech_SaidHereInsideTheHeldHistoryIsLeftOut_OlderIsEarlierHere()
    {
        var old = MindEntries.Said(Room, "the Café", "morning!", "Bo: hey", null, Ago(120));
        var held = MindEntries.Said(Room, "the Café", "still here", null, null, Ago(10));
        var away = MindEntries.Said(Other, "DM with Mirjam", "on my way", null, null, Ago(5));

        var turns = MindView.Speech(Mind(old, held, away), Room, null, Ago(30), Now);

        Assert.Equal(new[]
        {
            $"<elsewhere at=\"{At(old.Ts)}\" where=\"earlier here\">\nBo: hey\nyou: morning!\n</elsewhere>",
            $"<elsewhere at=\"{At(away.Ts)}\" where=\"DM with Mirjam\">\nyou: on my way\n</elsewhere>",
        }, turns.Select(t => t.Text));
        Assert.All(turns, t => Assert.False(t.Own));
        Assert.Contains(MindView.Speech(Mind(old, held), Room, null, null, Now), t => t.Text.Contains("still here"));
    }

    private static (long? At, LlmChatMessage Message) Line(long? at, bool own, string content, string? name = null)
        => (at, new LlmChatMessage { Role = own ? "assistant" : "user", Content = content, Name = name });

    [Fact]
    public void Weave_OrdersByTime_OlderMindTurnsFirst_AndLeavesMessagesAlone()
    {
        var history = new[] { Line(Ago(20), false, "<message>a</message>", "Bo"), Line(Ago(10), false, "<message>b</message>", "Bo") };
        var turns = new[] { new MindTurn(Ago(30), false, "<did>x</did>"), new MindTurn(Ago(15), false, "<did>y</did>"), new MindTurn(Ago(5), false, "<aside>z</aside>") };

        var woven = MindView.Weave(turns, history);

        Assert.Equal(new[]
        {
            new LlmChatMessage { Role = "user", Content = "<did>x</did>" },
            history[0].Message,
            new LlmChatMessage { Role = "user", Content = "<did>y</did>" },
            history[1].Message,
            new LlmChatMessage { Role = "user", Content = "<aside>z</aside>" },
        }, woven);
    }

    [Fact]
    public void Weave_MessageWithoutTime_TakesTheOneBeforeIt()
    {
        var history = new[] { Line(Ago(20), false, "a"), Line(null, false, "b"), Line(Ago(5), false, "c") };

        var woven = MindView.Weave(new[] { new MindTurn(Ago(10), false, "mid") }, history);

        Assert.Equal(new[] { "a", "b", "mid", "c" }, woven.Select(m => m.Content));
    }

    [Fact]
    public void Weave_NoTimesAtAll_MindGoesFirst()
    {
        var history = new[] { Line(null, false, "a"), Line(null, true, "b") };

        var woven = MindView.Weave(new[] { new MindTurn(Ago(10), false, "mind") }, history);

        Assert.Equal(new[] { "mind", "a", "b" }, woven.Select(m => m.Content));
    }

    [Fact]
    public void Weave_AThoughtBeforeTheirOwnLine_StaysOnTheWorldSide_AndTheLineIsLeftAlone()
    {
        var history = new[] { Line(Ago(20), false, "how are you?", "Bo"), Line(Ago(10), true, "fine, you?", "Ann") };
        var turns = new[] { new MindTurn(Ago(12), false, "<aside>not fine</aside>"), new MindTurn(Ago(11), false, "<aside>don't say it</aside>") };

        var woven = MindView.Weave(turns, history);

        Assert.Equal(new[]
        {
            history[0].Message,
            new LlmChatMessage { Role = "user", Content = "<aside>not fine</aside>\n<aside>don't say it</aside>" },
            history[1].Message,
        }, woven);
    }

    [Fact]
    public void Tail_OnlyAMullUnderThreeHours()
    {
        Assert.Null(MindView.Tail(Mind(MindEntries.Mull("old", Ago(181)), MindEntries.Stock("a stock", Ago(5))), Now));
        Assert.Equal("What you were turning over when you last had a moment (20 min ago): the rent",
            MindView.Tail(Mind(MindEntries.Mull("earlier", Ago(60)), MindEntries.Mull("the rent", Ago(20))), Now));
        Assert.Equal(MindRules.TailMax + 1, MindView.Tail(Mind(MindEntries.Mull(new string('m', 900), Ago(1))), Now)!.Split(": ", 2)[1].Length);
    }

    [Fact]
    public void LastIntent_IsTheNewestThoughtsSince()
    {
        var mind = Mind(
            MindEntries.Thought("a", "first", null, false, Ago(30)),
            MindEntries.Thought("b", "second", null, false, Ago(10)),
            MindEntries.Mull("c", Ago(5)));

        Assert.Equal("second", MindView.LastIntent(mind, Ago(60)));
        Assert.Equal("second", MindView.LastIntent(mind, Ago(10)));
        Assert.Null(MindView.LastIntent(mind, Ago(9)));
    }

    [Fact]
    public void Reported_OneLinePerEntry_OldestFirst()
    {
        var entries = new[]
        {
            MindEntries.Thought("she's late", "text her", null, false, Ago(10)),
            Deed("walks over to Mirjam Hoekstra", Ago(20)),
        };

        Assert.Equal($"- {At(Ago(20))}, did: walks over to Mirjam Hoekstra\n- {At(Ago(10))}, thought: she's late (meaning to: text her)",
            MindView.Reported(entries, Now));
    }


    [Fact]
    public void Speech_LeavesOutAThoughtTheyThoughtBetterOf()
    {
        var declined = MindEntries.Thought("no, not now", "post about it", null, true, Ago(10));
        var kept = MindEntries.Thought("coffee first", "walk to the café", null, false, Ago(5));

        var turns = MindView.Speech(Mind(declined, kept), Room, null, null, Now);

        Assert.Equal($"<aside at=\"{At(kept.Ts)}\">coffee first. walk to the café</aside>", Assert.Single(turns).Text);
    }

    [Fact]
    public void Speech_AnOwnLineNotedJustBeforeTheRoomStampedIt_IsNotShownTwice()
    {
        var stamped = Ago(5);
        var line = MindEntries.Said(Room, "DM with Sam", "see you Sunday", "Sam: Sunday?", null, stamped - 40);
        var older = MindEntries.Said(Room, "DM with Sam", "hello again", null, null, Ago(60));

        var turns = MindView.Speech(Mind(older, line), Room, null, stamped, Now);

        var shown = Assert.Single(turns);
        Assert.Contains("hello again", shown.Text);
        Assert.DoesNotContain("see you Sunday", shown.Text);
    }

    [Fact]
    public void Views_LeaveApostrophesAndQuotesAlone_AndStillEscapeTags()
    {
        var mind = Mind(MindEntries.Mull("I'm \"fine\" <really> & done", Ago(5)));

        Assert.Equal($"<aside at=\"{At(Ago(5))}\">I'm \"fine\" &lt;really&gt; &amp; done</aside>", MindView.Speech(mind, Room, null, null, Now).Single().Text);
    }
}
