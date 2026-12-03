using PartyTown.Services.SystemOne;

namespace PartyTown.World.Reflex;

public readonly record struct Bond(double Exchanges, double Warmth, double? HoursApart)
{
    public static readonly Bond None = new(0, 0, null);
}

public readonly record struct Landscape(double Impulsivity, double Chattiness, bool Human);

public static class ReflexMath
{
    public const double MaxLoad = 0.95;
    public const double NoticeFloor = 0.12;
    public const double LoadGain = 0.6;
    public const double NoticeNoise = 0.05;
    public const double NameBreakthrough = 0.5;
    public const double HabitHalfLifeMinutes = 5;
    public const double SurpriseHours = 6;
    public const double BreakpointLoad = 0.6;
    public const double ConflictMargin = 0.08;

    public static readonly TimeSpan OwedWithin = TimeSpan.FromMinutes(12);
    public static readonly TimeSpan ForgottenAfter = TimeSpan.FromHours(6);
    public static readonly TimeSpan BreakpointCheck = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan AsleepCheck = TimeSpan.FromMinutes(20);
    public static readonly TimeSpan GotBackHolds = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan PromiseLead = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan StillOwedBudget = TimeSpan.FromSeconds(10);
    public const int SinceLines = 12;
    public const int MaxTries = 3;
    public static readonly TimeSpan ExchangeHolds = TimeSpan.FromMinutes(3);

    public static bool FocusYields(Percept p) => p.WindingDown && !p.FromHuman;

    public static bool Late(Percept p, long now) => p.Deadline is { } deadline && now > deadline;

    public static double Load(double availability, bool onShift, bool away, bool occupied, bool talkingElsewhere, bool distressed = false)
    {
        var free = Math.Clamp(availability, 0, 1)
            * (onShift ? 0.4 : 1) * (away ? 0.7 : 1) * (occupied ? 0.65 : 1) * (talkingElsewhere ? 0.5 : 1) * (distressed ? 0.6 : 1);
        return Math.Min(MaxLoad, 1 - free);
    }

    public static bool Occupies(string? activity, bool onDevice, PerceptKind? channel)
        => !string.IsNullOrEmpty(activity) && !(onDevice && channel is null or PerceptKind.Direct or PerceptKind.Line);

    public static double Closeness(double exchanges) => 1 - Math.Exp(-Math.Max(0, exchanges) / 20);

    public static double Surprise(double? hoursApart)
        => hoursApart is not { } h ? 1 : 1 - Math.Pow(0.5, Math.Max(0, h) / SurpriseHours);

    public static double Habit(double seen) => 1 / (1 + 0.6 * Math.Max(0, seen));

    public static bool Addressed(Percept p) => p.Named || p.FromHuman || p.Kind is PerceptKind.Direct or PerceptKind.Knock;

    public static double Recover(double seen, double minutes) => seen * Math.Pow(0.5, Math.Max(0, minutes) / HabitHalfLifeMinutes);

    public static double Strength(Percept p, Bond bond, double seen)
    {
        var raw = p.Kind switch
        {
            PerceptKind.Direct => 0.7,
            PerceptKind.Line => 0.2,
            PerceptKind.Speech => 0.5,
            PerceptKind.Arrival => (p.Near ? 0.5 : 0.2) * (0.25 + 0.75 * Surprise(bond.HoursApart)),
            PerceptKind.Overheard => p.Near ? 0.45 : 0.3,
            PerceptKind.Knock => 0.8,
            _ => 0.2,
        };
        var personal = 0.2 * Closeness(bond.Exchanges) + (p.FromHuman ? 0.15 : 0) + (p.Named ? NameBreakthrough : 0);
        var habit = Addressed(p) ? Math.Max(0.6, Habit(seen)) : Habit(seen);
        return Math.Clamp((raw + personal) * habit, 0, 1);
    }

    public static double Threshold(double load) => NoticeFloor + LoadGain * Math.Clamp(load, 0, 1);

    public static bool Noticed(double strength, double load, double unit)
        => strength + (unit * 2 - 1) * NoticeNoise >= Threshold(load);

    public static double Pull(string option, Landscape l)
    {
        var bold = 0.7 + 0.6 * l.Impulsivity;
        var talky = 0.5 + l.Chattiness;
        return option switch
        {
            ReflexOptions.Now or ReflexOptions.GoOver => bold,
            ReflexOptions.Soon => 2 - bold,
            ReflexOptions.Leave => l.Human ? 0 : 1,
            ReflexOptions.Speak or ReflexOptions.Greet or ReflexOptions.CallOut => talky,
            ReflexOptions.Listen or ReflexOptions.Nod or ReflexOptions.CarryOn => 2 - talky,
            _ => 1,
        };
    }

    public static Dictionary<string, double> Shape(IReadOnlyDictionary<string, double> weighed, Landscape l)
    {
        var shaped = weighed.ToDictionary(kv => kv.Key, kv => Math.Max(kv.Value, 1e-6) * Pull(kv.Key, l));
        var sum = shaped.Values.Sum();
        return sum <= 0 ? weighed.ToDictionary(kv => kv.Key, kv => kv.Value) : shaped.ToDictionary(kv => kv.Key, kv => kv.Value / sum);
    }

    public static bool Torn(IReadOnlyDictionary<string, double> shaped)
    {
        if (shaped.Count < 2) return false;
        var top = shaped.Values.OrderByDescending(v => v).Take(2).ToList();
        return top[0] - top[1] < ConflictMargin;
    }

    public static double Lognormal(double median, double sigma, double u1, double u2)
        => median * Math.Exp(sigma * Math.Sqrt(-2 * Math.Log(Math.Max(u1, 1e-9))) * Math.Cos(2 * Math.PI * u2));

    public static TimeSpan ReplyLag(PerceptKind kind, double load, double u1, double u2)
    {
        var (median, max) = kind == PerceptKind.Speech ? (0.6, 2.0) : (2.5 + 5 * load, 12.0);
        return TimeSpan.FromSeconds(Math.Clamp(Lognormal(median, 0.5, u1, u2), 0.2, max));
    }

    public static TimeSpan PutOff(double load, bool owed, double u1, double u2)
    {
        var minutes = Lognormal(2 + 18 * Math.Clamp(load, 0, 1), 0.8, u1, u2);
        var max = owed ? OwedWithin.TotalMinutes * 0.75 : 45;
        return TimeSpan.FromMinutes(Math.Clamp(minutes, 0.75, max));
    }
}

public enum IntentionStep { Wait, Surface, Postpone, Forget }

public enum Spoken { Ignored, Acked, Settles }

public static class Intentions
{
    public static IntentionStep Step(Intention i, long now, double load, bool asleep = false, bool talking = false)
    {
        var owed = i.OwedBy is { } by && now >= by;
        if (!owed && now < i.DueAt) return IntentionStep.Wait;
        if (i.OwedBy is null && now >= i.ForgetAt) return IntentionStep.Forget;
        if (asleep || (talking && i.PromiseId is not null)) return IntentionStep.Postpone;
        if (owed) return IntentionStep.Surface;
        return load > ReflexMath.BreakpointLoad ? IntentionStep.Postpone : IntentionStep.Surface;
    }

    public static bool Due(Intention i, long now) => now >= i.DueAt || (i.OwedBy is { } owed && now >= owed);

    public static void Postpone(Intention i, long now, bool asleep)
    {
        i.DueAt = now + (long)(asleep ? ReflexMath.AsleepCheck : ReflexMath.BreakpointCheck).TotalMilliseconds;
        if (i.OwedBy is { } owed && owed <= now) i.OwedBy = i.DueAt;
    }

    public static void Renew(Intention i, string gist, long now)
    {
        if (string.IsNullOrWhiteSpace(i.Gist)) i.Gist = gist;
        else if (!string.IsNullOrWhiteSpace(gist) && gist != i.Gist) i.Latest = gist;
        i.DueAt = Math.Max(now, now + (i.DueAt - now) / 2);
    }

    public static string Said(Intention i)
        => i.Latest is { } latest ? $"\"{i.Gist}\", then later \"{latest}\"" : $"\"{i.Gist}\"";

    public static long? NextLook(IEnumerable<Intention> held)
    {
        long? next = null;
        foreach (var i in held)
        {
            var at = i.OwedBy is { } owed ? Math.Min(i.DueAt, owed) : i.DueAt;
            if (next is null || at < next) next = at;
        }
        return next;
    }

    public static Spoken Spoke(List<Intention> held, Guid roomId, int? messageId, bool initiated)
    {
        if (held.FirstOrDefault(i => i.RoomId == roomId && i.Acking) is { } acked)
        {
            if (!initiated) return Spoken.Ignored;
            acked.Acking = false;
            acked.AckedId = messageId;
            return Spoken.Acked;
        }
        held.RemoveAll(i => i.RoomId == roomId && i.PromiseId is null);
        return Spoken.Settles;
    }

    public static Intention Hold(Promised p, string doing, long now) => new()
    {
        RoomId = p.RoomId, FromId = p.ToId, FromName = p.ToName, Gist = p.Asked, Doing = doing, HeldAt = now, DueAt = p.DueAt,
        OwedBy = p.ToHuman ? p.DueAt + (long)ReflexMath.OwedWithin.TotalMilliseconds : null,
        ForgetAt = p.DueAt + (long)ReflexMath.ForgottenAfter.TotalMilliseconds,
        PromiseId = p.PromiseId, SaidId = p.SaidId,
    };

    public static string Render(IReadOnlyList<Intention> held)
    {
        var mind = held.Where(i => i.PromiseId is null).Take(3).ToList();
        return mind.Count == 0
            ? string.Empty
            : "# Still on your mind\n" + string.Join("\n", mind.Select(i => $"- You meant to get back to {i.FromName} (they said: {Said(i)}).")) + "\n";
    }
}

public static class StillOwed
{
    public const string Given = "given";
    public const string Released = "released";

    public static IReadOnlyDictionary<string, SystemOneQuestion> Ask(string self, string other, string promise)
        => new Dictionary<string, SystemOneQuestion>
        {
            [Given] = new NoulQuestion($"Since {self} told {other} they'd get back to them ({WorldStream.Clip(promise, 180)}), {self} has already given {other} what they said they would."),
            [Released] = new NoulQuestion($"Since then, {other} has said they don't need it any more, or {self} has told {other} they won't do it."),
        };

    public static bool After(Model.ChatMessage m, Intention i)
        => i.SaidId is { } said ? m.MessageId > said : (m.SendAt ?? 0) >= i.HeldAt;

    public static List<Model.ChatMessage> Since(IEnumerable<Model.ChatMessage> recent, Intention i)
        => recent.Where(m => i.SaidId is { } said ? m.MessageId >= said : (m.SendAt ?? 0) >= i.HeldAt - (long)ReflexMath.PromiseLead.TotalMilliseconds).ToList();

    public static Desires.DesireStatus? Settled(SystemOneAnswers answers)
        => answers.Noul(Given, 0) >= Self.PromiseRules.Settled ? Desires.DesireStatus.Fulfilled
            : answers.Noul(Released, 0) >= Self.PromiseRules.Settled ? Desires.DesireStatus.Abandoned
            : null;
}
