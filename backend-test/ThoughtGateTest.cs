using PartyTown.Services.ResponsePipeline;

namespace BackendTest;

public class ThoughtGateTest
{
    private static (ThoughtGate Gate, List<string> Released) Gate()
    {
        var released = new List<string>();
        return (new ThoughtGate(c => { released.Add(c); return Task.CompletedTask; }), released);
    }

    private static async Task<(List<string> Released, string? Thought)> Stream(params string[] chunks)
    {
        var (gate, released) = Gate();
        foreach (var chunk in chunks) await gate.ChunkAsync(chunk);
        await gate.EndAsync();
        return (released, gate.Thought);
    }

    [Fact]
    public async Task NoTags_StreamsUntouched_ChunkForChunk()
    {
        var chunks = new[] { "Sure, ", "I'll be ", "there at 3 < 4", " o'clock." };

        var (released, thought) = await Stream(chunks);

        Assert.Equal(chunks, released);
        Assert.Null(thought);
    }

    [Fact]
    public async Task AThoughtThenALine_OnlyTheLineIsReleased_AndTheThoughtIsKept()
    {
        var (released, thought) = await Stream("<aside>she means it, ", "doesn't she</aside>\n\n", "Then I'm in.");

        Assert.Equal("Then I'm in.", string.Concat(released));
        Assert.Equal("she means it, doesn't she", thought);
    }

    [Fact]
    public async Task ATagSplitAcrossChunks_AtEveryPosition_NeverLeaks()
    {
        const string text = "Hm. <aside>is he joking?</aside> Okay, fine.";
        for (var cut = 1; cut < text.Length; cut++)
        {
            for (var second = cut + 1; second < text.Length; second++)
            {
                var (released, thought) = await Stream(text[..cut], text[cut..second], text[second..]);

                Assert.Equal("Hm.  Okay, fine.", string.Concat(released));
                Assert.Equal("is he joking?", thought);
                Assert.DoesNotContain(released, r => r.Contains("joking") || r.Contains('<') || r.Contains('>'));
            }
        }
    }

    [Fact]
    public async Task TwoThoughts_BothKept_NeitherSaid()
    {
        var (released, thought) = await Stream("<aside>one</aside>Well", "<aside>two</aside>, sure.");

        Assert.Equal("Well, sure.", string.Concat(released));
        Assert.Equal("one\ntwo", thought);
    }

    [Fact]
    public async Task AThoughtInTheMiddle_IsTakenOut()
    {
        var (released, thought) = await Stream("I could ", "<aside>should I?</aside>", "come by.");

        Assert.Equal("I could come by.", string.Concat(released));
        Assert.Equal("should I?", thought);
    }

    [Fact]
    public async Task AnUnclosedThought_SwallowsTheRest()
    {
        var (released, thought) = await Stream("Fine. <aside>no it isn't", ", not at all");

        Assert.Equal("Fine. ", string.Concat(released));
        Assert.Equal("no it isn't, not at all", thought);
    }

    [Fact]
    public async Task UpperCaseAndAttributes_AreTags_TooAndAStrayCloseIsDropped()
    {
        var (released, thought) = await Stream("<ASIDE mood=\"wry\">ha</Aside >", "Nice one.</aside>");

        Assert.Equal("Nice one.", string.Concat(released));
        Assert.Equal("ha", thought);
    }

    [Fact]
    public async Task AThoughtUnderTheOldName_IsHeldBackToo()
    {
        var (released, thought) = await Stream("<thou", "ght>out of habit</thought>", "Sure.");

        Assert.Equal("Sure.", string.Concat(released));
        Assert.Equal("out of habit", thought);
    }

    [Theory]
    [InlineData("3 <", " 4 and <b>bold</b>")]
    [InlineData("<asideful", " look> there")]
    [InlineData("<thoughtful", " look> there")]
    [InlineData("a <th", "ink> b")]
    [InlineData("an <as", "ide b")]
    public async Task ALessThanThatIsNotATag_IsReleased(string first, string second)
    {
        var (released, thought) = await Stream(first, second);

        Assert.Equal(first + second, string.Concat(released));
        Assert.Null(thought);
    }

    [Fact]
    public async Task OnlyWhatCouldStillBeATag_IsHeldBack()
    {
        var (gate, released) = Gate();

        await gate.ChunkAsync("so <thou");

        Assert.Equal(new[] { "so " }, released);
    }

    [Fact]
    public async Task TheEntitiesTheMindEscapes_AreReadBackPlain()
    {
        var (_, thought) = await Stream("<aside>I&apos;m &lt;so&gt; tired</aside>ok");

        Assert.Equal("I'm <so> tired", thought);
    }

    [Fact]
    public async Task AThoughtThenAPass_ComposesWithThePassingGate_ToAPass()
    {
        var released = new List<string>();
        var passing = new Passing.Gate(c => { released.Add(c); return Task.CompletedTask; });
        var thoughts = new ThoughtGate(passing.ChunkAsync);

        foreach (var chunk in new[] { "<aside>not my fight", "</aside>\n", "(pa", "ss)" }) await thoughts.ChunkAsync(chunk);
        await thoughts.EndAsync();
        await passing.EndAsync();

        Assert.Empty(released);
        Assert.True(Passing.IsMark(ThoughtGate.Split("<aside>not my fight</aside>\n(pass)").Line));
    }

    [Fact]
    public async Task AThoughtAndNothingElse_LeavesNoLine()
    {
        var (released, thought) = await Stream("<aside>nothing to say</aside>  ");

        Assert.Empty(string.Concat(released));
        Assert.Equal("nothing to say", thought);
        Assert.Equal(string.Empty, ThoughtGate.Split("<aside>nothing to say</aside>  ").Line);
    }

    [Fact]
    public async Task Reset_ForgetsTheAttemptBefore()
    {
        var (gate, released) = Gate();
        await gate.ChunkAsync("<aside>first try");
        gate.Reset();

        await gate.ChunkAsync("second try");
        await gate.EndAsync();

        Assert.Equal("second try", string.Concat(released));
        Assert.Null(gate.Thought);
    }

    [Theory]
    [InlineData("plain line")]
    [InlineData("<aside>a</aside>\n\nline")]
    [InlineData("x <aside>a</aside> y <aside>b</aside> z")]
    [InlineData("Fine. <aside>no it isn't")]
    [InlineData("<ASIDE mood=\"wry\">ha</Aside >Nice one.</aside>")]
    [InlineData("3 < 4 and <asideful> <th")]
    [InlineData("<aside>not my fight</aside>\n(pass)")]
    [InlineData("  <aside>a</aside>  ")]
    [InlineData("<thought>old habit</thought>line <thoughtful> <tho")]
    public async Task Split_AgreesWithTheStream(string text)
    {
        for (var size = 1; size <= text.Length; size++)
        {
            var chunks = Enumerable.Range(0, (text.Length + size - 1) / size).Select(i => text.Substring(i * size, Math.Min(size, text.Length - i * size))).ToArray();
            var (released, thought) = await Stream(chunks);

            var split = ThoughtGate.Split(text);

            Assert.Equal(split.Line, string.Concat(released));
            Assert.Equal(split.Thought, thought);
        }
    }


    [Fact]
    public async Task AThoughtInsideAThought_IsAllThought_AndNothingOfItIsSaid()
    {
        var (released, thought) = await Stream("<aside>a <thou", "ght>b</aside> c</aside>", "hello");

        Assert.Equal("hello", string.Concat(released));
        Assert.Equal("a b c", thought);
        Assert.Equal(("hello", "a b c"), ThoughtGate.Split("<aside>a <aside>b</aside> c</aside>hello"));
    }
}
