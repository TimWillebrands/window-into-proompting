using PartyTown.Services.ResponsePipeline;

namespace BackendTest;

public class AngleTest
{
    [Fact]
    public void Open_AnUntruthOnlyWhenTheyCoverIt_AndTheWorstOnlyWhenSomethingPresses()
    {
        Assert.Contains(Angle.Untruth, Angles.Open(pressed: true, shows: false));
        Assert.DoesNotContain(Angle.Untruth, Angles.Open(pressed: true, shows: true));
        Assert.Contains(Angle.Wrong, Angles.Open(pressed: true, shows: true));
        Assert.DoesNotContain(Angle.Wrong, Angles.Open(pressed: false, shows: false));
        Assert.DoesNotContain(Angle.Untruth, Angles.Open(pressed: false, shows: false));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Pick_EveryAngleComesUpAboutAsOften(bool pressed, bool shows)
    {
        var random = new Random(8);
        var drawn = Enumerable.Range(0, 3000).Select(_ => Angles.Pick(pressed, shows, random.NextDouble())).GroupBy(a => a).ToDictionary(g => g.Key, g => g.Count());
        var open = Angles.Open(pressed, shows);

        Assert.Equal(open.Order(), drawn.Keys.Order());
        Assert.All(drawn.Values, n => Assert.InRange(n, 3000 / open.Count * 0.8, 3000 / open.Count * 1.2));
        Assert.Contains(Angles.Pick(pressed, shows, 1), open);
    }

    [Fact]
    public void MayThinkFirst_NamesThemAndNeverSaysYou()
    {
        foreach (var angle in Enum.GetValues<Angle>())
        {
            var cue = MindSpeech.MayThinkFirst("Lena Brandt", inPerson: true, angle);
            Assert.Contains("Lena's inner voice", cue);
            Assert.DoesNotContain("Brandt", cue);
            Assert.DoesNotMatch(@"\b[Yy]ou(r|rs)?\b", cue);
        }
    }
}
