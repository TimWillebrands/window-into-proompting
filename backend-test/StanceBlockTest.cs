using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.Services.ResponsePipeline;
using PartyTown.World.Self;

namespace BackendTest;

public sealed class StanceBlockTest
{
    [Fact]
    public void Consolidation_TheStandpointSurvivesBioClipping_WithoutLabellingTheSubject()
    {
        var note = BentRules.Standpoint("Noor", Bent.Empath, Bent.Psycho);
        var subject = new ConsolidationSubject(Guid.NewGuid(), "Noor Bakker", new string('a', 2000) + "trailing bio", note);
        var state = StanceConsolidator.SubjectState(subject);
        Assert.StartsWith("Persona: Noor Bakker\nBio: a", state);
        Assert.DoesNotContain("trailing bio", state);
        Assert.EndsWith($"\nWhat gets to Noor: {note}", state);
        Assert.DoesNotContain("Empath", state);
        Assert.DoesNotContain("Psycho", state);
        Assert.Equal("Persona: Noor Bakker\nBio: (no bio)", StanceConsolidator.SubjectState(subject with { Bio = null, Standpoint = null }));
    }

    [Fact]
    public void Render_Empty_OmitsBlock()
    {
        Assert.Equal(string.Empty, StanceBlock.Render(null));
        Assert.Equal(string.Empty, StanceBlock.Render(Array.Empty<string>()));
    }

    [Fact]
    public void Render_Lines_ProduceHeadedBulletBlock()
    {
        var block = StanceBlock.Render(new[]
        {
            "Vlad exaggerates — you've watched him inflate three stories",
            "Lisp is elegant once it clicks",
        });

        Assert.Contains("# Where you stand", block);
        Assert.Contains("- Vlad exaggerates — you've watched him inflate three stories", block);
        Assert.Contains("- Lisp is elegant once it clicks", block);
    }

    [Fact]
    public void Render_TrimsEachLine()
    {
        var block = StanceBlock.Render(new[] { "  you trust Hana completely  " });
        Assert.Contains("- you trust Hana completely\n", block);
        Assert.DoesNotContain("-   you trust", block);
    }

    [Fact]
    public void FormatLine_Monotone_RendersReasoningVerbatim()
    {
        var line = new StanceLine("Denise exaggerates", -0.8);
        Assert.Equal("Denise exaggerates", StanceBlock.FormatLine(line));
    }

    [Fact]
    public void FormatLine_Ambivalent_FoldsContrastIntoOneLine()
    {
        var line = new StanceLine("Denise exaggerates", -0.8, Contrast: "you admired her storytelling");

        var text = StanceBlock.FormatLine(line);

        Assert.StartsWith("Denise exaggerates", text);
        Assert.Contains("you admired her storytelling", text);
        Assert.Contains("—", text);
        Assert.Single(text.Split('\n'));
    }
}
