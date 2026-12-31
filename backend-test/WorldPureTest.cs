using PartyTown.Services.Memory;
using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.World;
using PartyTown.World.Apps;

namespace BackendTest;

public class WorldPureTest
{
    [Fact]
    public void LifeKey_RoundTrips()
    {
        var party = Guid.NewGuid();
        var persona = Guid.NewGuid();
        Assert.Equal((party, persona), WorldKeys.ParseLife(WorldKeys.Life(party, persona)));
    }

    [Theory]
    [InlineData(10, "just now")]
    [InlineData(5 * 60, "5 min ago")]
    [InlineData(3 * 3600, "3 h ago")]
    [InlineData(2 * 86400, "2 d ago")]
    public void Ago_BucketsElapsedTime(int secondsAgo, string expected)
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(expected, WorldStream.Ago(now.AddSeconds(-secondsAgo).ToUnixTimeMilliseconds(), now));
    }

    [Fact]
    public void Clip_FlattensAndTruncates()
    {
        Assert.Equal("a b…", WorldStream.Clip("a\nb c d", 3));
        Assert.Equal("", WorldStream.Clip("  ", 10));
    }

    [Fact]
    public void BoardMoment_OpFirst_RepliesInOrder_MarkedAtLatest()
    {
        var op = Guid.NewGuid();
        var replier = Guid.NewGuid();
        var thread = new BoardThread
        {
            Id = Guid.NewGuid(), AuthorId = op, Title = "Lisp?", Body = "Is it elegant?",
            Replies = new List<BoardReply>
            {
                new() { AuthorId = replier, Body = "Yes." },
                new() { AuthorId = op, Body = "Knew it." },
            },
        };

        var moment = BoardApp.MomentOf(Guid.NewGuid(), thread,
            ids => ids.Select(id => new ParticipantView(id, "p", DriverKind.LLM)).ToList());

        Assert.Equal(new[] { op, replier, op }, moment.Lines.Select(l => l.SenderId));
        Assert.Contains("Is it elegant?", moment.Lines[0].Text);
        Assert.StartsWith("[Partyboard post]", moment.Lines[0].Text);
        Assert.Equal(2, moment.MarkIndex);
        Assert.Equal(MomentSources.Board, moment.Source);
        Assert.Equal(thread.Id, moment.ThreadId);
        Assert.Equal(new[] { op, replier }, moment.Present.Select(p => p.Id));
    }

    [Fact]
    public void FromMessages_MarksByMessageId_SourceFollowsKind()
    {
        var a = Guid.NewGuid();
        var msgs = new List<ChatMessage>
        {
            new() { MessageId = 7, SenderId = a, Content = "later" },
            new() { MessageId = 3, SenderId = a, Content = "first" },
        };

        var moment = Moment.FromMessages(Guid.NewGuid(), MomentSources.OfKind(ChatGroupKinds.Direct), Guid.NewGuid(), msgs, 7,
            Array.Empty<ParticipantView>());

        Assert.Equal(new[] { "first", "later" }, moment.Lines.Select(l => l.Text));
        Assert.Equal(1, moment.MarkIndex);
        Assert.Equal(MomentSources.Messenger, moment.Source);
        Assert.Equal(MomentSources.Places, MomentSources.OfKind(ChatGroupKinds.Place));
        Assert.Throws<KeyNotFoundException>(() => Moment.FromMessages(Guid.NewGuid(), "rooms", Guid.NewGuid(), msgs, 99,
            Array.Empty<ParticipantView>()));
    }

    [Fact]
    public void DirectThread_EveryLineCountsAsMention()
    {
        var self = new SelfView(Guid.NewGuid(), "Denise", DriverKind.LLM, null, null, 0.5, 0.5);
        var history = new List<ChatMessage>
        {
            new() { MessageId = 1, SenderId = Guid.NewGuid(), SenderType = "user", Content = "hey there" },
        };

        Assert.Equal(0, UrgeMath.CalculateResponseUrge(self, history, 0).MentionScore);
        Assert.Equal(1.0, UrgeMath.CalculateResponseUrge(self, history, 0, directlyAddressed: true).MentionScore);
    }
}

public class SpeechCleanupTest
{
    [Theory]
    [InlineData("<|channel|>private<|message|> Denise: hey... the lantern", "hey... the lantern")]
    [InlineData("**Denise:** oui", "oui")]
    [InlineData("Denise said hi to Pieter: fine", "Denise said hi to Pieter: fine")]
    [InlineData("plain line", "plain line")]
    [InlineData("Okay. Going. #test:  The hour the grid died", "Okay. Going. The hour the grid died")]
    [InlineData("we use #hashtags here", "we use #hashtags here")]
    [InlineData("42c46d69-4133-4d38-ab42-dca02511d7b5:", "")]
    [InlineData("#42c46d69-4133-4d38-ab42-dca02511d7b5: 40 of 40 pass", "40 of 40 pass")]
    [InlineData("I'm not going to write that one. The text above is a set of instructions about what to say and how. Tell me what you want.", "")]
    [InlineData("Tell me what you want the next line to do, and I'll write it as Denise.", "")]
    [InlineData("the message above the door reads welcome", "the message above the door reads welcome")]
    [InlineData("The message above is from Lena, with instructions for Saturday.", "The message above is from Lena, with instructions for Saturday.")]
    [InlineData("Your message above reads like instructions from a manual, haha.", "Your message above reads like instructions from a manual, haha.")]
    [InlineData("Honestly I'd answer that as Denise the barista, not as your boss.", "Honestly I'd answer that as Denise the barista, not as your boss.")]
    [InlineData("If they ask, I'll play it as Denise always does: straight.", "If they ask, I'll play it as Denise always does: straight.")]
    [InlineData("Order 42c46d69-4133-4d38-ab42-dca02511d7b5 is the one that failed.", "Order 42c46d69-4133-4d38-ab42-dca02511d7b5 is the one that failed.")]
    public void Clean_StripsTemplateTokensAndSelfLabel(string raw, string expected)
        => Assert.Equal(expected, PartyTown.Services.ResponsePipeline.SpeechCleanup.Clean(raw, "Denise"));
}

public class WorldLlmJsonTest
{
    [Fact]
    public void ParseLastWins_ToleratesDuplicateKeys()
    {
        var obj = PartyTown.World.WorldLlm.ParseLastWins("""{"intent":"a","choice":"1","intent":"b"}""");
        Assert.Equal("b", obj!["intent"]!.GetValue<string>());
        Assert.Equal("1", obj["choice"]!.GetValue<string>());
    }
}

public class StageDirectionTest
{
    [Theory]
    [InlineData("*sets the phone down on the table*  Denise, you were right.", "Denise, you were right.")]
    [InlineData("*sigh* fine.", "*sigh* fine.")]
    [InlineData("Not happy. Something better — *unarmed.* That's the word.", "Not happy. Something better — *unarmed.* That's the word.")]
    [InlineData("*I really mean it this time*", "*I really mean it this time*")]
    [InlineData("ok *leans back in the chair* so what now", "ok so what now")]
    [InlineData("*long pause before typing*", "*long pause before typing*")]
    public void StripStageDirections_DropsNarrationKeepsEmphasis(string raw, string expected)
        => Assert.Equal(expected, SpeechCleanup.StripStageDirections(raw));
}

public class VocativeTest
{
    [Theory]
    [InlineData("Denise, eat the sandwich first.", "Denise", "Eat the sandwich first.")]
    [InlineData("pieter, you pick. :-P", "Pieter Voss", "you pick. :-P")]
    [InlineData("Pieter Voss: fair enough.", "Pieter Voss", "Fair enough.")]
    [InlineData("Lena, notebook's welcome.", "Denise", "Lena, notebook's welcome.")]
    [InlineData("Denise and I agree.", "Denise", "Denise and I agree.")]
    [InlineData("Denise, ok", "Denise", "Denise, ok")]
    public void DropObviousVocative_OnlyForTheLastSpeaker(string text, string last, string expected)
        => Assert.Equal(expected, SpeechCleanup.DropObviousVocative(text, last));
}

public class SelfAddressTest
{
    [Theory]
    [InlineData("Eiko, you're still at the counter.", "Eiko Tanaka", "You're still at the counter.")]
    [InlineData("Eiko Tanaka, sit down.", "Eiko Tanaka", "Sit down.")]
    [InlineData("Denise, sit down.", "Eiko Tanaka", "Denise, sit down.")]
    public void Clean_DropsSelfAddress(string raw, string self, string expected)
        => Assert.Equal(expected, SpeechCleanup.Clean(raw, self));
}

public class ThirdPersonSelfTest
{
    [Theory]
    [InlineData("You're not the excuse. Lena's head is still pounding.", "Lena Brandt", "You're not the excuse. My head is still pounding.")]
    [InlineData("go easy, Lena's neck is done", "Lena Brandt", "go easy, my neck is done")]
    [InlineData("Pieter's tin is still there.", "Lena Brandt", "Pieter's tin is still there.")]
    public void Clean_FixesSelfPossessive(string raw, string self, string expected)
        => Assert.Equal(expected, SpeechCleanup.Clean(raw, self));
}

public class MessengerMannersTest
{
    [Theory]
    [InlineData(1, 4, true)]
    [InlineData(1, 1, false)]
    [InlineData(2, 10, false)]
    [InlineData(0, 10, false)]
    public void MayFollowUp_OnceAfterAWhile(int unanswered, int hours, bool expected)
        => Assert.Equal(expected, PartyTown.World.Apps.MessengerManners.MayFollowUp(unanswered, TimeSpan.FromHours(hours)));
}

public class ReviewFixesTest
{
    [Theory]
    [InlineData("Ann-Marie called.", "Ann", "Ann-Marie called.")]
    [InlineData("Ann, Ben and I went.", "Ann", "Ann, Ben and I went.")]
    [InlineData("Ann - grab the tea.", "Ann", "Grab the tea.")]
    public void Vocative_LeavesNamesAndListsAlone(string text, string last, string expected)
        => Assert.Equal(expected, SpeechCleanup.DropObviousVocative(text, last));

    [Theory]
    [InlineData("this summer's plans are loose", "Summer", "this summer's plans are loose")]
    [InlineData("Lena's here!", "Lena Brandt", "Lena's here!")]
    [InlineData("-5 out there.", "Lena Brandt", "-5 out there.")]
    [InlineData("#1: coffee first", "Lena Brandt", "#1: coffee first")]
    public void Clean_LeavesOrdinaryTextAlone(string raw, string self, string expected)
        => Assert.Equal(expected, SpeechCleanup.Clean(raw, self));

    [Fact]
    public void ParseBeats_ReadsAmPm()
    {
        var beats = PartyTown.World.Self.SelfMath.ParseBeats("7:30am wake\n1:30 PM lunch\n12:15 am can't sleep");
        Assert.Equal(new[] { 15, 450, 810 }, beats.Select(b => b.Minute));
        Assert.Equal("wake", beats[1].Text);
    }

    [Fact]
    public void Unseen_OnlyNewLines()
    {
        var a = Guid.NewGuid();
        var lines = new[] { new PartyTown.Services.Memory.MomentLine(a, "one", 1), new(a, "two", 2), new(a, "three", 3) };
        Assert.Equal(3, PartyTown.World.Self.Appraisal.Unseen(lines, null).Count);
        var seen = PartyTown.World.Self.Appraisal.Key(lines[1]);
        Assert.Equal(new[] { "three" }, PartyTown.World.Self.Appraisal.Unseen(lines, seen).Select(l => l.Text));
    }

    [Fact]
    public void VoiceWear_IgnoresUrlsAndNamePossessives()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var lines = Enumerable.Range(0, 6).Select(i => new PartyTown.World.Self.Utterance(i % 2 == 0 ? a : b, "vlad's link https://x.io")).ToList();
        var report = PartyTown.World.Self.VoiceWear.Analyze(lines, new[] { "Vlad" });
        Assert.DoesNotContain("vlad's", report.WornWords);
        Assert.False(report.SignatureMark.ContainsKey(a));
    }
}
