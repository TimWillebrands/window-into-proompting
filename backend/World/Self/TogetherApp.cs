using System.Text;
using PartyTown.World.Apps;
using PartyTown.World.Places;
using PartyTown.World.Relations;

namespace PartyTown.World.Self;

public sealed class TogetherApp(IGrainFactory grains) : IWorldApp
{
    public string Id => "together";

    public async Task<AppPerception?> PerceiveAsync(LifeContext ctx, CancellationToken ct)
    {
        var places = grains.GetGrain<IPlacesGrain>(ctx.PartyId);
        var snapshot = await places.GetSnapshotAsync();
        var me = snapshot.Bodies.FirstOrDefault(b => b.ParticipantId == ctx.Self.Id);
        if (me is null || me.IsWalking || me.Asleep) return null;
        var spot = snapshot.Places.FirstOrDefault(p => p.Id == me.PlaceId)?.Spots.FirstOrDefault(s => s.Id == me.SpotId);
        if (spot is null) return null;
        var company = snapshot.Bodies
            .Where(b => b.ParticipantId != ctx.Self.Id && b.PlaceId == me.PlaceId && b.SpotId == me.SpotId && !b.IsWalking && !b.Asleep)
            .ToList();
        if (company.Count == 0) return null;

        var allowed = Poses.Allowed(spot, company: true).Where(Poses.Pair.Contains).ToList();
        var book = await grains.GetGrain<IRelationsGrain>(ctx.PartyId).GetAsync();
        var sb = new StringBuilder();
        var affordances = new List<Affordance>();
        if (me.Pose is { } pose && Poses.Pair.Contains(pose) && me.PoseWith is { } with)
        {
            sb.AppendLine($"You're {Poses.Describe(pose, spot, ctx.NameOf(with))}.");
            affordances.Add(new Affordance(Id, $"Let go of {ctx.NameOf(with)}", 0, with, "end"));
        }
        var nowMs = ctx.Now.ToUnixTimeMilliseconds();
        if (me.PoseWith is null)
        {
            foreach (var other in company)
            {
                var name = ctx.NameOf(other.ParticipantId);
                var response = Touch.Response(me, other, name);
                if (response is null) continue;
                var (verb, label) = response.Value;
                var offer = new Affordance(Id, label, 1, other.ParticipantId, verb);
                if (Touch.LastDone(offer.Key, ctx.RecentOwn) is { } last && nowMs - last < Touch.Again.TotalMilliseconds) continue;
                affordances.Add(offer);
                break;
            }
            if (me.Pose is null && spot.Poses.Contains(Poses.Dance))
            {
                var show = new Affordance(Id, $"Strike a pose for the crowd {spot.At} {spot.Name}", 0, me.ParticipantId, Poses.Strike);
                if (Touch.Fits(Poses.Strike, true, Touch.LastDone(show.Key, ctx.RecentOwn), nowMs)) affordances.Add(show);
            }
        }
        foreach (var other in company.Where(b => b.Pose is null || !Poses.Pair.Contains(b.Pose) || b.PoseWith == me.ParticipantId).Take(3))
        {
            var myTies = grains.GetGrain<IPersonaTiesGrain>(WorldKeys.Life(ctx.PartyId, ctx.Self.Id));
            var theirTies = grains.GetGrain<IPersonaTiesGrain>(WorldKeys.Life(ctx.PartyId, other.ParticipantId));
            var mine = await myTies.GetTieAsync(other.ParticipantId);
            var theirs = await theirTies.GetTieAsync(ctx.Self.Id);
            var mutual = await myTies.GetClosestAsync() == other.ParticipantId && await theirTies.GetClosestAsync() == ctx.Self.Id;
            var name = ctx.NameOf(other.ParticipantId);
            var moment = Touch.Moment(nowMs, me.ArrivedAt, other.ArrivedAt, Math.Max(mine.LastAt, theirs.LastAt));
            foreach (var p in Touch.Offered(allowed, mine, theirs, mutual, book.Partners(ctx.Self.Id, other.ParticipantId)))
            {
                var offer = new Affordance(Id, Touch.Label(p, name), 0, other.ParticipantId, p);
                if (Touch.Fits(p, moment, Touch.LastDone(offer.Key, ctx.RecentOwn), nowMs)) affordances.Add(offer);
            }
        }
        if (affordances.Count == 0) return null;
        if (sb.Length == 0) sb.Append($"Here with you {spot.At} {spot.Name}: {string.Join(", ", company.Take(3).Select(b => ctx.NameOf(b.ParticipantId)))}.");
        return new AppPerception(Id, "Together (being close to someone here)", sb.ToString().TrimEnd(), affordances);
    }

    public async Task<ActOutcome?> ActAsync(LifeContext ctx, Affordance affordance, string intent, string? thought, CancellationToken ct)
    {
        if (affordance.TargetId is not { } other || affordance.Verb is not { } verb) return null;
        var places = grains.GetGrain<IPlacesGrain>(ctx.PartyId);
        if (verb == "end")
        {
            await places.SetPoseAsync(ctx.Self.Id, null, null);
            return new ActOutcome("pose", $"lets go of {ctx.NameOf(other)}", null, other);
        }
        var solo = verb is Poses.Strike or Poses.Wave or Poses.Bow or Poses.Dance;
        var done = await places.SetPoseAsync(ctx.Self.Id, verb, solo ? null : other);
        return done is null ? null : new ActOutcome("pose", $"is {done}", null, other == ctx.Self.Id ? null : other);
    }
}

public static class Touch
{
    public static (string Verb, string Label)? Response(Body me, Body other, string name) => other.Pose switch
    {
        Poses.Cheer when other.PoseWith == me.ParticipantId && me.Pose != Poses.Bow
            => (Poses.Bow, $"Take a bow for {name}, who's cheering you on"),
        Poses.Strike when FreeToRespond(me) => (Poses.Cheer, $"Cheer on {name}'s pose"),
        Poses.Dance when me.Pose is null => (Poses.Dance, $"Join {name} on the dance floor"),
        Poses.Dance when FreeToRespond(me) => (Poses.Cheer, $"Cheer on {name}'s dancing"),
        Poses.Wave when FreeToRespond(me) => (Poses.Wave, $"Wave back to {name}"),
        _ => null,
    };

    private static bool FreeToRespond(Body me)
        => me.Pose is null or Poses.Lean or Poses.Think || Poses.Sitting.Contains(me.Pose);

    public static List<string> Offered(IReadOnlyCollection<string> allowed, TieRead mine, TieRead theirs, bool mutualClosest, bool partners = false)
        => allowed.Where(p => (partners ? !Strained(mine) && !Strained(theirs) : Allows(p, mine) && Allows(p, theirs))
            && !(Intimate(p) && !(mutualClosest || partners))).ToList();

    private static bool Strained(TieRead tie) => tie.Warmth <= RelationRules.Strained;

    public static bool Intimate(string pose) => pose is Poses.HoldHands or Poses.SlowDance;

    public static bool Allows(string pose, TieRead tie) => pose switch
    {
        Poses.HighFive => tie.Exchanges >= 2 && tie.Warmth > -0.2,
        Poses.Hug => tie.Exchanges >= 10 && tie.Warmth >= 0.1 || tie.Exchanges >= 40 && tie.Warmth >= 0,
        Poses.HoldHands or Poses.SlowDance => tie.Exchanges >= 10 && tie.Warmth >= 0.4,
        _ => false,
    };

    public static readonly TimeSpan Fresh = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan Again = TimeSpan.FromMinutes(60);

    public static bool Moment(long now, long myArrival, long theirArrival, long lastTalked)
        => now - Math.Max(Math.Max(myArrival, theirArrival), lastTalked) < Fresh.TotalMilliseconds;

    public static long? LastDone(string key, IEnumerable<WorldActivity> recentOwn)
        => recentOwn.Where(a => a.Affordance == key && !SecondThoughts.Is(a)).Select(a => (long?)a.Ts).Max();

    public static bool Fits(string pose, bool moment, long? lastDone, long now)
        => Poses.Lasts(pose) is null || ((pose != Poses.HighFive || moment) && !(lastDone is { } at && now - at < Again.TotalMilliseconds));

    public static string Label(string pose, string name) => pose switch
    {
        Poses.HighFive => $"High-five {name}",
        Poses.Hug => $"Hug {name}",
        Poses.HoldHands => $"Hold {name}'s hand",
        Poses.SlowDance => $"Slow-dance with {name}",
        _ => $"{pose} with {name}",
    };
}
