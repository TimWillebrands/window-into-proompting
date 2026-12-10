using PartyTown.Model;

namespace PartyTown.World.Self;

public sealed record BentKind(Bent Bent, string Lean, string Role, double Regard, double Feeling, double Focus, double Often);

public sealed record BentBuild(
    Bent Bent,
    Bent Tack,
    string Grade,
    string Note,
    string? Learned,
    double Regard,
    double Feeling,
    double Focus,
    double Stamina,
    double Workable);

public sealed record BentCatalogue(IReadOnlyList<BentKind> Bents, IReadOnlyList<BentBuild> Builds, double NoTack);

public static class BentBuilds
{
    public const string Solo = "solo";
    public const string Unrated = "?";

    public static string Grade(Bent bent, Bent tack) => (bent, tack) switch
    {
        (_, Bent.Unset) => Solo,
        (Bent.Schizo, Bent.Empath) or (Bent.Empath, Bent.Schizo) => "S+",
        (Bent.Autist, Bent.Psycho) or (Bent.Psycho, Bent.Autist) or (Bent.Autist, Bent.Schizo) or (Bent.Schizo, Bent.Autist) => "S",
        (Bent.Psycho, Bent.Schizo) => "A+",
        (Bent.Normie, Bent.Empath) or (Bent.Empath, Bent.Normie) or (Bent.Empath, Bent.Narcissist) or (Bent.Narcissist, Bent.Empath) => "A",
        (Bent.Autist, Bent.Empath) => "B+",
        (Bent.Normie, Bent.Autist) or (Bent.Normie, Bent.Schizo) or (Bent.Autist, Bent.Normie) or (Bent.Narcissist, Bent.Normie)
            or (Bent.Schizo, Bent.Normie) => "B",
        (Bent.Psycho, Bent.Narcissist) or (Bent.Narcissist, Bent.Psycho) => "A-F",
        (Bent.Normie, Bent.Psycho) or (Bent.Normie, Bent.Narcissist) or (Bent.Autist, Bent.Narcissist) or (Bent.Empath, Bent.Autist)
            or (Bent.Schizo, Bent.Narcissist) => "C",
        _ => Unrated,
    };

    public static double Weight(string grade) => grade switch
    {
        "S+" => 5,
        "S" => 4,
        "A+" => 3.5,
        "A" => 3,
        "B+" => 2.5,
        "B" => 2,
        "A-F" => 1.5,
        "C" => 1,
        _ => 0.5,
    };

    public static string Role(Bent bent) => bent switch
    {
        Bent.Empath => "Holds the group together: care, cohesion, morale.",
        Bent.Psycho => "Deals with what is against the group, and does what the others won't.",
        Bent.Schizo => "Brings the vision: the big idea nobody asked for.",
        Bent.Narcissist => "Ties their name to the group and sells it to the world.",
        Bent.Autist => "Runs the details: the system, the logistics, the exact terms.",
        _ => "Keeps ordinary life going, and shows up.",
    };

    public static string Note(Bent bent, Bent tack) => (bent, tack) switch
    {
        (_, Bent.Unset) => Role(bent),
        (Bent.Schizo, Bent.Empath) or (Bent.Empath, Bent.Schizo) => "The highest ideal: sees what nobody else sees and gives everything for the people in front of them.",
        (Bent.Autist, Bent.Psycho) or (Bent.Psycho, Bent.Autist) => "The current metagame: deep in the system, and in it to win.",
        (Bent.Autist, Bent.Schizo) or (Bent.Schizo, Bent.Autist) => "The counter to the metagame: wild ideas, built exactly.",
        (Bent.Psycho, Bent.Schizo) => "Invents the belief and runs the organisation too. S+ if they start a cult.",
        (Bent.Normie, Bent.Empath) => "The backbone of society: the one who turns up with soup.",
        (Bent.Empath, Bent.Normie) => "The kindly figure every street has one of.",
        (Bent.Empath, Bent.Narcissist) or (Bent.Narcissist, Bent.Empath) => "Reads the room perfectly and makes it about them.",
        (Bent.Autist, Bent.Empath) => "Underrated: worked out how to do good from first principles, and keeps a spreadsheet.",
        (Bent.Normie, Bent.Autist) => "An ordinary life with a detail-heavy job that rubbed off.",
        (Bent.Normie, Bent.Schizo) => "Keeps things usual, with a shelf of odd books. Deep on Fridays.",
        (Bent.Autist, Bent.Normie) => "Reverse-engineered small talk, and it mostly works. A quiet, steady road.",
        (Bent.Narcissist, Bent.Normie) => "Knows what they're like and keeps it in hand. Fiercely loyal to whoever claps.",
        (Bent.Schizo, Bent.Normie) => "Learned to say the strange thing so people follow. The explainer.",
        (Bent.Psycho, Bent.Narcissist) or (Bent.Narcissist, Bent.Psycho) => "The antagonist build. High risk, high reward: brilliant until they brag about it.",
        (Bent.Normie, Bent.Psycho) => "Tries to be ruthless and gets outplayed by the ones born to it.",
        (Bent.Normie, Bent.Narcissist) => "A minor villain with nothing to show for it.",
        (Bent.Autist, Bent.Narcissist) => "Not advised: everything becomes about accommodating them.",
        (Bent.Empath, Bent.Autist) => "Sorts people into good and bad with a chart they found. The rigour isn't there.",
        (Bent.Schizo, Bent.Narcissist) => "Believes their own prophecy. Usually goes nowhere, now and then founds something.",
        (Bent.Psycho, Bent.Normie) => "Learned the niceties to blend in. Unsettling.",
        (Bent.Psycho, Bent.Empath) => "Theoretical. The two may cancel out, or add up to someone who needs to be noticed.",
        _ => "Off the chart: nobody has graded this one.",
    };

    public static BentBuild Of(Bent bent, Bent tack)
    {
        var axes = BentRules.Axes(bent, tack);
        var grade = Grade(bent, tack);
        return new BentBuild(bent, tack, grade, Note(bent, tack), tack == Bent.Unset ? null : BentRules.Learned(tack),
            axes.Regard, axes.Feeling, axes.Focus, BentRules.Stamina(axes), tack == Bent.Unset ? 0 : Weight(grade));
    }

    public static BentKind Kind(Bent bent)
    {
        var axes = BentRules.Axes(bent);
        return new BentKind(bent, BentRules.Lean(bent), Role(bent), axes.Regard, axes.Feeling, axes.Focus, BentRules.Often(bent));
    }

    public static readonly BentCatalogue Catalogue = new(
        BentRules.All.Select(Kind).ToList(),
        BentRules.All.SelectMany(b => new[] { Bent.Unset }.Concat(BentRules.All.Where(t => t != b)).Select(t => Of(b, t))).ToList(),
        BentRules.NoTack);
}
