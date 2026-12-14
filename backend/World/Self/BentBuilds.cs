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

public sealed record CastBentMember(
    Guid PersonaId, string Name, Bent Bent, Bent Tack, bool Authored, double Regard, double Feeling, double Focus);

public sealed record CastBentRole(Bent Bent, string Role, int Count, bool Overrepresented);

public readonly record struct AxisCoverage(int Negative, int Neutral, int Positive)
{
    public AxisCoverage Include(double value) => value switch
    {
        < 0 => this with { Negative = Negative + 1 },
        > 0 => this with { Positive = Positive + 1 },
        _ => this with { Neutral = Neutral + 1 },
    };
}

public sealed record CastBentSummary(
    IReadOnlyList<CastBentMember> Members,
    IReadOnlyList<CastBentRole> Roles,
    AxisCoverage Regard,
    AxisCoverage Feeling,
    AxisCoverage Focus,
    IReadOnlyList<string> Dynamics);

public static class BentBuilds
{
    public const string Solo = "Single leaning";
    private const string Harmonious = "Harmonious";
    private const string Complementary = "Complementary";
    private const string Sharp = "Sharp";
    private const string Steady = "Steady";
    private const string Deliberate = "Deliberate";
    private const string Practised = "Practised";
    private const string Volatile = "Volatile";
    private const string Strained = "Strained";
    private const string AgainstTheGrain = "Against the grain";

    public static string Grade(Bent bent, Bent tack) => (bent, tack) switch
    {
        (_, Bent.Unset) => Solo,
        (Bent.Schizo, Bent.Empath) or (Bent.Empath, Bent.Schizo) => Harmonious,
        (Bent.Autist, Bent.Psycho) or (Bent.Psycho, Bent.Autist) or (Bent.Autist, Bent.Schizo) or (Bent.Schizo, Bent.Autist) => Complementary,
        (Bent.Psycho, Bent.Schizo) => Sharp,
        (Bent.Normie, Bent.Empath) or (Bent.Empath, Bent.Normie) or (Bent.Empath, Bent.Narcissist) or (Bent.Narcissist, Bent.Empath) => Steady,
        (Bent.Autist, Bent.Empath) => Deliberate,
        (Bent.Normie, Bent.Autist) or (Bent.Normie, Bent.Schizo) or (Bent.Autist, Bent.Normie) or (Bent.Narcissist, Bent.Normie)
            or (Bent.Schizo, Bent.Normie) => Practised,
        (Bent.Psycho, Bent.Narcissist) or (Bent.Narcissist, Bent.Psycho) => Volatile,
        (Bent.Normie, Bent.Psycho) or (Bent.Normie, Bent.Narcissist) or (Bent.Autist, Bent.Narcissist) or (Bent.Empath, Bent.Autist)
            or (Bent.Schizo, Bent.Narcissist) => Strained,
        _ => AgainstTheGrain,
    };

    public static double Weight(string grade) => grade switch
    {
        Harmonious => 5,
        Complementary => 4,
        Sharp => 3.5,
        Steady => 3,
        Deliberate => 2.5,
        Practised => 2,
        Volatile => 1.5,
        Strained => 1,
        AgainstTheGrain => 0.5,
        _ => 0,
    };

    public static string Role(Bent bent) => bent switch
    {
        Bent.Empath => "Notices who's gone quiet and checks in after the others leave.",
        Bent.Psycho => "Makes the awkward call when nobody wants to say no.",
        Bent.Schizo => "Spots a connection that gives the group a new way to tackle an old problem.",
        Bent.Narcissist => "Gets people talking about what the group has done and wants credit for it.",
        Bent.Autist => "Keeps track of the details, from shift swaps to who still needs a key.",
        _ => "Keeps the usual gatherings going and makes it easy for people to turn up.",
    };

    public static string Note(Bent bent, Bent tack) => (bent, tack) switch
    {
        (_, Bent.Unset) => Role(bent),
        (Bent.Normie, Bent.Empath) => "Still drops by for coffee as usual, but now knows when to stay and listen.",
        (Bent.Normie, Bent.Psycho) => "Can turn down a neighbour's request, then dreads the next meeting on the stairs.",
        (Bent.Normie, Bent.Schizo) => "Sometimes asks why the street does things this way. Feels relieved when someone else takes up the idea.",
        (Bent.Normie, Bent.Narcissist) => "Has learnt to stand up and take credit, even though being singled out still feels awkward.",
        (Bent.Normie, Bent.Autist) => "Likes a familiar routine and has learnt to draw up a rota that keeps it going.",
        (Bent.Empath, Bent.Normie) => "Feels a friend's grief keenly and has learnt the comfort of an ordinary errand together.",
        (Bent.Empath, Bent.Psycho) => "Can hold the line on a hard decision. The hurt on a colleague's face still follows them home.",
        (Bent.Empath, Bent.Schizo) => "Feels the strain around the table and steps back to see what keeps setting it off.",
        (Bent.Empath, Bent.Narcissist) => "Feels the whole room tense up and can take the floor until the pressure lifts.",
        (Bent.Empath, Bent.Autist) => "Keeps a list of people to check on. Each missed visit can start to feel like a debt.",
        (Bent.Psycho, Bent.Normie) => "Makes time for coffee before getting down to business, even on days when the talk feels pointless.",
        (Bent.Psycho, Bent.Empath) => "Has learnt to ask who will be hurt before making a cut. It takes work to wait for the answer.",
        (Bent.Psycho, Bent.Schizo) => "When a deal stalls, can step back and spot a bargain nobody else considered.",
        (Bent.Psycho, Bent.Narcissist) => "Can rally the street behind a plan, but may lose that support when the promises come due.",
        (Bent.Psycho, Bent.Autist) => "Knows what they want from a contract and has learnt to check every clause before signing.",
        (Bent.Schizo, Bent.Normie) => "Can explain a surprising idea over coffee in terms the neighbours already use.",
        (Bent.Schizo, Bent.Empath) => "Sees an unexpected use for the empty shop and asks the neighbours what they actually need.",
        (Bent.Schizo, Bent.Psycho) => "Can push one idea through a meeting, though leaving the other possibilities behind takes effort.",
        (Bent.Schizo, Bent.Narcissist) => "Has learnt to pitch an unusual plan in public. Keeping up interest in it can wear them out.",
        (Bent.Schizo, Bent.Autist) => "Spots a pattern in the late trams and keeps a careful log to see if it holds.",
        (Bent.Narcissist, Bent.Normie) => "Likes being recognised and has learnt how far a simple hello goes on the street.",
        (Bent.Narcissist, Bent.Empath) => "Enjoys being the host and makes a point of drawing quieter guests into the conversation.",
        (Bent.Narcissist, Bent.Psycho) => "Can win a dispute by walking away, but it still stings when the room backs someone else.",
        (Bent.Narcissist, Bent.Schizo) => "Can step back to rethink an unpopular proposal, though the cool reception still hurts.",
        (Bent.Narcissist, Bent.Autist) => "Keeps careful records of everyone's contribution and notices every time their own goes unmentioned.",
        (Bent.Autist, Bent.Normie) => "Has a familiar greeting for each regular. An unexpected joke can still throw them.",
        (Bent.Autist, Bent.Empath) => "Remembers the exact day of a neighbour's appointment and has learnt to ask how it went.",
        (Bent.Autist, Bent.Psycho) => "Knows the lease by heart and can insist on a repair even when the landlord pushes back.",
        (Bent.Autist, Bent.Schizo) => "Knows the timetable in detail and can imagine a different route when the bridge closes.",
        (Bent.Autist, Bent.Narcissist) => "Has learnt to present the team's figures, but the attention makes it harder to keep their place.",
        _ => Role(bent),
    };

    public static CastBentSummary Summarize(IEnumerable<(Guid Id, string Name, BentRead? Read)> cast)
    {
        var members = new List<CastBentMember>();
        var counts = new Dictionary<Bent, int>();
        AxisCoverage regard = default, feeling = default, focus = default;
        var known = 0;
        foreach (var (id, name, read) in cast)
        {
            var bent = read?.Bent ?? Bent.Unset;
            var tack = read?.Tack ?? Bent.Unset;
            var axes = BentRules.Axes(bent, tack);
            members.Add(new(id, name, bent, tack, read?.Authored ?? false, axes.Regard, axes.Feeling, axes.Focus));
            if (bent == Bent.Unset) continue;
            known++;
            counts[bent] = counts.GetValueOrDefault(bent) + 1;
            regard = regard.Include(axes.Regard);
            feeling = feeling.Include(axes.Feeling);
            focus = focus.Include(axes.Focus);
        }

        var roles = new List<CastBentRole>(BentRules.All.Length);
        foreach (var kind in Catalogue.Bents)
        {
            var count = counts.GetValueOrDefault(kind.Bent);
            var overrepresented = count > 1 && count * BentRules.All.Length > known;
            roles.Add(new(kind.Bent, kind.Role, count, overrepresented));
        }

        var dynamics = new List<string>();
        if (counts.GetValueOrDefault(Bent.Narcissist) > 1)
            dynamics.Add("Several people want to be the face of the group. Sharing credit may be harder than sharing the work.");
        if (counts.ContainsKey(Bent.Psycho) && counts.ContainsKey(Bent.Empath))
            dynamics.Add("One can make a hard decision quickly. Another may spend the evening looking after the people it hurt.");
        if (counts.ContainsKey(Bent.Schizo) && counts.ContainsKey(Bent.Autist))
            dynamics.Add(counts.ContainsKey(Bent.Normie)
                ? "One sees a new possibility, another works out the details and a third gets the regulars to turn up."
                : "Someone has an unusual idea and someone else can work out the details. Who will get the regulars on board?");
        return new(members, roles, regard, feeling, focus, dynamics);
    }

    public static BentBuild Of(Bent bent, Bent tack)
    {
        var axes = BentRules.Axes(bent, tack);
        var grade = Grade(bent, tack);
        return new BentBuild(bent, tack, grade, Note(bent, tack), tack == Bent.Unset ? null : BentRules.Learned(tack),
            axes.Regard, axes.Feeling, axes.Focus, BentRules.Stamina(axes), Weight(grade));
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
