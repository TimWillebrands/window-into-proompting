namespace PartyTown.Services.ResponsePipeline;

public enum Angle { Picture, Petty, Body, Unfair, Wrong, Untruth }

public static class Angles
{
    private static readonly Angle[] Any = { Angle.Picture, Angle.Petty, Angle.Body, Angle.Unfair };
    private static readonly Angle[] Shown = { Angle.Picture, Angle.Petty, Angle.Body, Angle.Unfair, Angle.Wrong };
    private static readonly Angle[] Covered = { Angle.Picture, Angle.Petty, Angle.Body, Angle.Unfair, Angle.Wrong, Angle.Untruth };

    public static IReadOnlyList<Angle> Open(bool pressed, bool shows) => !pressed ? Any : shows ? Shown : Covered;

    public static Angle Pick(bool pressed, bool shows, double roll)
    {
        var open = Open(pressed, shows);
        return open[Math.Clamp((int)(roll * open.Count), 0, open.Count - 1)];
    }

    public static string Words(Angle angle, string first) => angle switch
    {
        Angle.Picture => "a picture from before today that this brings up",
        Angle.Petty => "something petty or funny that has no place in this scene",
        Angle.Body => $"what {first}'s body is doing while they talk",
        Angle.Unfair => $"an unfair thought about someone in the scene, one {first} would be ashamed to be caught at",
        Angle.Wrong => $"how {first} already sees this going wrong",
        Angle.Untruth => $"the small untruth in what {first} is about to say",
        _ => throw new ArgumentOutOfRangeException(nameof(angle)),
    };
}
