namespace PartyTown.World.Self;

[GenerateSerializer, Alias("PartyTown.World.Self.Unsaid")]
public sealed record class Unsaid
{
    [Id(0)] public Guid Id { get; init; } = Guid.NewGuid();
    [Id(1)] public Guid TowardId { get; init; }
    [Id(2)] public string Text { get; init; } = string.Empty;
    [Id(3)] public long Since { get; init; }
    [Id(4)] public long TouchedAt { get; init; }
    [Id(5)] public long PressedAt { get; init; }
    [Id(6)] public bool Kept { get; init; }
    [Id(7)] public int Covered { get; init; }
}

[GenerateSerializer, Alias("PartyTown.World.Self.CarriedState")]
public sealed class CarriedState
{
    [Id(0)] public List<Unsaid> Unsaid { get; set; } = new();
    [Id(1)] public double Give { get; set; } = CarriedRules.StartGive;
    [Id(2)] public long KnotPressedAt { get; set; }
    [Id(3)] public long ShownAt { get; set; }
    [Id(4)] public bool ShownOpen { get; set; }
    [Id(5)] public int Shown { get; set; }
    [Id(6)] public int Covered { get; set; }
    [Id(7)] public double Spent { get; set; }
    [Id(8)] public long SpentAt { get; set; }
    [Id(9)] public double GiveHome { get; set; } = CarriedRules.StartGive;
    [Id(10)] public long GiveAt { get; set; }
    [Id(11)] public long WantPressedAt { get; set; }
}

[GenerateSerializer, Alias("PartyTown.World.Self.CarriedKind")]
public enum CarriedKind
{
    Knot = 0,
    Unsaid = 1,
    Want = 2,
}

[GenerateSerializer, Alias("PartyTown.World.Self.CarriedSnapshot")]
public sealed record class CarriedSnapshot
{
    [Id(0)] public List<Unsaid> Unsaid { get; init; } = new();
    [Id(1)] public double Give { get; init; } = CarriedRules.StartGive;
    [Id(2)] public long KnotPressedAt { get; init; }
    [Id(3)] public int Shown { get; init; }
    [Id(4)] public int Covered { get; init; }
    [Id(5)] public double Spent { get; init; }
    [Id(6)] public long WantPressedAt { get; init; }

    public static readonly CarriedSnapshot None = new();
}

public static class CarriedRules
{
    public const double StartGive = 0.2;
    public const double GiveUp = 0.15;
    public const double GiveDown = 0.5;
    public static readonly TimeSpan GiveHalfLife = TimeSpan.FromDays(4);
    public const double GiveLean = 0.5;
    public const int MaxTotal = 3;
    public const int UnsaidMax = 220;
    public const double SameAt = 0.5;
    public static readonly TimeSpan KnotExpected = TimeSpan.FromMinutes(45);
    public static readonly TimeSpan UnsaidExpected = TimeSpan.FromMinutes(20);
    public static readonly TimeSpan WantExpected = TimeSpan.FromMinutes(45);
    public static readonly TimeSpan FadesAfter = TimeSpan.FromDays(7);
    public static readonly TimeSpan StandsFor = TimeSpan.FromDays(1);
    public static readonly TimeSpan ShownFor = TimeSpan.FromMinutes(45);
    public const double ExpectedFloor = 0.15;

    public const double ShownCosts = 1;
    public const double CoveredCosts = 0.5;
    public const double SpentDamp = 0.45;
    public static readonly TimeSpan SpentHalfLife = TimeSpan.FromHours(3);

    public static double Spent(double spent, long spentAt, DateTimeOffset now) => Math.Max(0, spent) * Left(spentAt, now, SpentHalfLife);

    public static string Worn(double spent) => spent switch
    {
        < 0.25 => "nothing opened lately",
        < 1 => "opened a little today",
        _ => "worn out from opening up",
    } + $" (spent {spent.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)})";

    public static double Willing(double spent) => Math.Pow(SpentDamp, Math.Max(0, spent));

    private static double Left(long at, DateTimeOffset now, TimeSpan halfLife)
        => Math.Pow(0.5, Math.Max(0, now.ToUnixTimeMilliseconds() - at) / halfLife.TotalMilliseconds);

    public static double Expected(long pressedAt, DateTimeOffset now, TimeSpan window)
    {
        if (pressedAt <= 0) return 1;
        var since = now.ToUnixTimeMilliseconds() - pressedAt;
        return ExpectedFloor + (1 - ExpectedFloor) * Math.Clamp(since / window.TotalMilliseconds, 0, 1);
    }

    public static double Lean(double give) => GiveLean + Math.Clamp(give, 0, 1);

    public static double Moved(double give, double better)
    {
        var went = (Math.Clamp(better, 0, 1) - 0.5) * 2;
        return Math.Clamp(give + (went > 0 ? GiveUp * went * (1 - give) : GiveDown * went * give), 0, 1);
    }

    public static double Give(double give, double home, long giveAt, DateTimeOffset now) => home + (give - home) * Left(giveAt, now, GiveHalfLife);

    private static long Last(Unsaid u) => Math.Max(u.TouchedAt, u.PressedAt);

    public static bool Faded(Unsaid unsaid, DateTimeOffset now)
        => !unsaid.Kept && now.ToUnixTimeMilliseconds() - Last(unsaid) > FadesAfter.TotalMilliseconds;

    public static List<Unsaid> Live(IEnumerable<Unsaid> unsaid, DateTimeOffset now)
    {
        var there = unsaid.Where(u => !Faded(u, now)).ToList();
        var authored = there.Where(u => u.Kept).ToList();
        var own = there.Where(u => !u.Kept && authored.All(a => a.TowardId != u.TowardId))
            .GroupBy(u => u.TowardId).Select(g => g.MaxBy(Last)!)
            .OrderByDescending(Last).Take(Math.Max(0, MaxTotal - authored.Count)).ToHashSet();
        return there.Where(u => u.Kept || own.Contains(u)).ToList();
    }

    public static bool Same(string a, string b) => TakingStock.Overlap(a, b) >= SameAt;

    public static string Clean(string? text)
        => WorldStream.Clip(string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('"'), UnsaidMax);

    public static List<Unsaid> Hold(List<Unsaid> held, Guid towardId, string text, bool kept, DateTimeOffset now, out Unsaid? result)
    {
        var at = now.ToUnixTimeMilliseconds();
        var live = Live(held, now);
        var clean = Clean(text);
        result = null;
        if (clean.Length < 8) return live;
        var same = live.FindIndex(u => u.TowardId == towardId && Same(u.Text, clean));
        if (same >= 0)
        {
            live[same] = live[same] with { TouchedAt = at, Kept = live[same].Kept || kept, Text = kept ? clean : live[same].Text };
            result = live[same];
            return live;
        }
        if (!kept && live.Any(u => u.TowardId == towardId && (u.Kept || at - Last(u) < StandsFor.TotalMilliseconds))) return live;
        var added = new Unsaid { TowardId = towardId, Text = clean, Since = at, TouchedAt = at, Kept = kept };
        result = added;
        live.RemoveAll(u => u.TowardId == towardId && !u.Kept);
        live.Add(added);
        live = Live(live, now);
        if (!live.Contains(added)) result = null;
        return live;
    }

    public static readonly TimeSpan QuietAfterPressed = TimeSpan.FromHours(3);

    public static Unsaid? OnTheirMind(IEnumerable<Unsaid> unsaid, DateTimeOffset now)
        => unsaid
            .Where(u => now.ToUnixTimeMilliseconds() - u.PressedAt > QuietAfterPressed.TotalMilliseconds)
            .OrderByDescending(u => Math.Max(u.TouchedAt, u.Since))
            .FirstOrDefault();

    public static string For(long since, DateTimeOffset now)
    {
        var held = now - DateTimeOffset.FromUnixTimeMilliseconds(since);
        return held.TotalDays >= 2 ? $"for {(int)held.TotalDays} days" : held.TotalHours >= 20 ? "since yesterday" : held.TotalHours >= 2 ? "since earlier today" : "just now";
    }
}

public sealed class PersonaCarriedGrain(
    [PersistentState(stateName: "carried", storageName: "parties")]
    IPersistentState<CarriedState> state)
    : Grain, IPersonaCarriedGrain
{
    public Task<CarriedSnapshot> GetAsync()
    {
        var now = DateTimeOffset.UtcNow;
        return Task.FromResult(new CarriedSnapshot
        {
            Unsaid = CarriedRules.Live(state.State.Unsaid, now),
            Give = GiveNow(now),
            KnotPressedAt = state.State.KnotPressedAt,
            WantPressedAt = state.State.WantPressedAt,
            Shown = state.State.Shown,
            Covered = state.State.Covered,
            Spent = CarriedRules.Spent(state.State.Spent, state.State.SpentAt, now),
        });
    }

    private double GiveNow(DateTimeOffset now) => CarriedRules.Give(state.State.Give, state.State.GiveHome, state.State.GiveAt, now);

    public async Task<Unsaid?> HoldAsync(Guid towardId, string text, bool kept)
    {
        state.State.Unsaid = CarriedRules.Hold(state.State.Unsaid, towardId, text, kept, DateTimeOffset.UtcNow, out var held);
        await state.WriteStateAsync();
        return held;
    }

    public async Task<bool> DropAsync(Guid unsaidId)
    {
        if (state.State.Unsaid.RemoveAll(u => u.Id == unsaidId) == 0) return false;
        await state.WriteStateAsync();
        return true;
    }

    public async Task PressedAsync(CarriedKind kind, Guid? unsaidId, bool show)
    {
        var now = DateTimeOffset.UtcNow;
        var at = now.ToUnixTimeMilliseconds();
        if (kind == CarriedKind.Unsaid)
        {
            var i = state.State.Unsaid.FindIndex(u => u.Id == unsaidId);
            if (i < 0) return;
            var u = state.State.Unsaid[i];
            state.State.Unsaid[i] = u with { PressedAt = at, Covered = show ? u.Covered : u.Covered + 1 };
        }
        else if (kind == CarriedKind.Want) state.State.WantPressedAt = at;
        else
        {
            state.State.KnotPressedAt = at;
            if (show)
            {
                state.State.Shown++;
                state.State.ShownAt = at;
                state.State.ShownOpen = true;
            }
            else state.State.Covered++;
        }
        state.State.Spent = CarriedRules.Spent(state.State.Spent, state.State.SpentAt, now) + (show ? CarriedRules.ShownCosts : CarriedRules.CoveredCosts);
        state.State.SpentAt = at;
        await state.WriteStateAsync();
    }

    public async Task<double?> AppraisedAsync(double better)
    {
        if (!state.State.ShownOpen) return null;
        state.State.ShownOpen = false;
        var now = DateTimeOffset.UtcNow;
        var fresh = now.ToUnixTimeMilliseconds() - state.State.ShownAt <= CarriedRules.ShownFor.TotalMilliseconds;
        if (fresh)
        {
            state.State.Give = CarriedRules.Moved(GiveNow(now), better);
            state.State.GiveAt = now.ToUnixTimeMilliseconds();
        }
        await state.WriteStateAsync();
        return fresh ? state.State.Give : null;
    }

    public async Task SetGiveAsync(double give)
    {
        state.State.Give = state.State.GiveHome = Math.Clamp(give, 0, 1);
        state.State.GiveAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await state.WriteStateAsync();
    }

    public async Task ForgetAsync(Guid towardId)
    {
        if (state.State.Unsaid.RemoveAll(u => u.TowardId == towardId) > 0) await state.WriteStateAsync();
    }

    public async Task ClearAsync() => await state.ClearStateAsync();
}

[Alias("PartyTown.World.Self.IPersonaCarriedGrain")]
public interface IPersonaCarriedGrain : IGrainWithStringKey
{
    [Alias("GetAsync")] Task<CarriedSnapshot> GetAsync();
    [Alias("HoldAsync")] Task<Unsaid?> HoldAsync(Guid towardId, string text, bool kept);
    [Alias("DropAsync")] Task<bool> DropAsync(Guid unsaidId);
    [Alias("PressedAsync")] Task PressedAsync(CarriedKind kind, Guid? unsaidId, bool show);
    [Alias("AppraisedAsync")] Task<double?> AppraisedAsync(double better);
    [Alias("SetGiveAsync")] Task SetGiveAsync(double give);
    [Alias("ForgetAsync")] Task ForgetAsync(Guid towardId);
    [Alias("ClearAsync")] Task ClearAsync();
}
