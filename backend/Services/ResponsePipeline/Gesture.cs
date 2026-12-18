namespace PartyTown.Services.ResponsePipeline;

public static class Gesture
{
    public const double Base = 0.2;
    public const double WithGravity = 0.45;
    public const double JustDid = 0.35;
    public const int Lookback = 2;

    public static double Odds(double? gravity, bool stirred, int recent)
    {
        if (stirred) return 1;
        var odds = Base + WithGravity * Math.Clamp(gravity ?? 0, 0, 1);
        return odds * Math.Pow(JustDid, Math.Max(0, recent));
    }

    public static bool Offered(double? gravity, bool stirred, int recent, double roll) => roll < Odds(gravity, stirred, recent);

    public static int Recent(IEnumerable<string?> ownLines)
        => ownLines.Reverse().Take(Lookback).Count(SpeechCleanup.HasGesture);
}
