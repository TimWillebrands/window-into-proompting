namespace PartyTown.World.Places;

[GenerateSerializer, Alias("PartyTown.World.Places.Furni")]
public sealed class Furni
{
    [Id(0)] public string Id { get; set; } = string.Empty;
    [Id(1)] public string Kind { get; set; } = string.Empty;
    [Id(2)] public string Name { get; set; } = string.Empty;
    [Id(3)] public string SpotId { get; set; } = string.Empty;
    [Id(4)] public long TendedAt { get; set; }
    [Id(5)] public bool Broken { get; set; }
    [Id(6)] public int Dirty { get; set; }
    [Id(7)] public long? OnUntil { get; set; }
    [Id(8)] public string? Playing { get; set; }
    [Id(9)] public string? PlayedBy { get; set; }
    [Id(10)] public string? Style { get; set; }
    [Id(11)] public string? Model { get; set; }
    [Id(12)] public int? TileX { get; set; }
    [Id(13)] public int? TileZ { get; set; }
    [Id(14)] public int Rot { get; set; }
    [Id(15)] public Guid? OwnerId { get; set; }
    [Id(16)] public string? Prefab { get; set; }
    [Id(17)] public string? Do { get; set; }
    [Id(18)] public string? Gives { get; set; }
    [Id(19)] public bool Leaves { get; set; }
    [Id(20)] public List<Take> Takes { get; set; } = new();
    [Id(21)] public double? Feeds { get; set; }
    [Id(22)] public bool GasCut { get; set; }
    [Id(23)] public int? Costs { get; set; }
    [Id(24)] public string? Sells { get; set; }
}

[GenerateSerializer, Alias("PartyTown.World.Places.Take")]
public sealed class Take
{
    [Id(0)] public Guid By { get; set; }
    [Id(1)] public string ByName { get; set; } = string.Empty;
    [Id(2)] public string Text { get; set; } = string.Empty;
    [Id(3)] public long At { get; set; }
}

public static class FurniKinds
{
    public const string Plant = "plant";
    public const string Cups = "cups";
    public const string Coffee = "coffee";
    public const string Jukebox = "jukebox";
    public const string Lamp = "lamp";
    public const string Laptop = "laptop";
    public const string Bed = "bed";
    public const string Decor = "decor";
    public const string Easel = "easel";
    public const string Feature = "feature";
}

public static class Features
{
    public const int KeptTakes = 8;
    public static readonly TimeSpan Again = TimeSpan.FromHours(20);
    public static readonly TimeSpan MarksLast = TimeSpan.FromDays(7);

    public static int Cost(Furni f) => f.Do is not null && f.Costs is > 0 and var credits ? credits : 0;

    public static string? Price(Furni f) => Cost(f) is > 0 and var credits ? Sustenance.Credits(credits) : null;

    public static string Offered(Furni f) => Price(f) is { } price ? $"{f.Do} ({price})" : f.Do!;

    public static bool Fresh(Furni f, Guid who, long now)
        => f.Do is not null && !f.Takes.Any(t => t.By == who && now - t.At < Again.TotalMilliseconds);

    public static IEnumerable<Take> Marks(Furni f, Guid viewer, long now)
        => f.Leaves ? f.Takes.Where(t => t.By != viewer && now - t.At < MarksLast.TotalMilliseconds).Reverse() : Enumerable.Empty<Take>();

    public static string Third(string what)
    {
        var text = what.Trim().TrimEnd('.');
        var cut = text.IndexOf(' ');
        var verb = (cut < 0 ? text : text[..cut]).ToLowerInvariant();
        var rest = cut < 0 ? string.Empty : text[cut..];
        var third = verb switch
        {
            "have" => "has",
            _ when verb.EndsWith('s') || verb.EndsWith("sh") || verb.EndsWith("ch") || verb.EndsWith('x') || verb.EndsWith('o') => verb + "es",
            _ when verb.Length > 2 && verb.EndsWith('y') && !"aeiou".Contains(verb[^2]) => verb[..^1] + "ies",
            _ => verb + "s",
        };
        return third + rest;
    }

    public static string Lower(string what) => what.Length == 0 ? what : char.ToLowerInvariant(what[0]) + what[1..].TrimEnd('.');

    public static void Apply(Place place, IReadOnlyList<Feature> features, long now)
    {
        var before = place.Furni.Where(f => f.Kind == FurniKinds.Feature).ToDictionary(f => f.Id);
        place.Furni.RemoveAll(f => f.Kind == FurniKinds.Feature);
        foreach (var f in features)
            place.Furni.Add(new Furni
            {
                Id = f.Id, Kind = FurniKinds.Feature, Name = f.Name, TendedAt = now, Do = f.Do, Gives = f.Gives, Leaves = f.Leaves, Feeds = f.Feeds,
                SpotId = place.Spots.Any(s => s.Id == f.SpotId) ? f.SpotId : place.Spots[0].Id,
                Takes = before.TryGetValue(f.Id, out var old) && old.Do == f.Do ? old.Takes : new List<Take>(),
            });
    }
}

public static class Decor
{
    public const int PerDay = 2;
    public const int MaxInHome = 8;

    private static readonly (string Style, string[] Words)[] Styles =
    {
        ("poster", new[] { "poster", "print" }),
        ("painting", new[] { "painting", "canvas", "artwork", "art" }),
        ("photo", new[] { "photo", "picture", "polaroid", "frame" }),
        ("plant", new[] { "plant", "monstera", "cactus", "fern", "flowers", "succulent" }),
        ("rug", new[] { "rug", "carpet", "mat" }),
        ("lamp", new[] { "lamp", "lights", "candle", "fairy" }),
        ("books", new[] { "book", "books", "shelf", "bookshelf", "records", "vinyl" }),
        ("guitar", new[] { "guitar", "piano", "keyboard", "instrument", "ukulele" }),
    };

    public static string StyleOf(string description)
    {
        var lower = description.ToLowerInvariant();
        return Styles.FirstOrDefault(s => s.Words.Any(w => lower.Contains(w))).Style ?? "thing";
    }

    public static string Label(string description)
    {
        var t = System.Text.RegularExpressions.Regex.Replace(description.Trim(),
            @"^(i('ll| will| want to| think i'll)?\s+)?(finally\s+)?(put up|hang( up)?|put|place|set up|add|bring out|buy|get)\s+",
            string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        t = t.TrimEnd('.', '!', ' ');
        return WorldStream.Clip(t.Length > 0 ? t : description, 60);
    }

    public static int PlacedToday(IEnumerable<Furni> furni, long now, long localMidnight)
        => furni.Count(f => f.Kind == FurniKinds.Decor && f.TendedAt >= localMidnight && f.TendedAt <= now);
}

public sealed record FurniAction(string Label, int Priority, bool Care);

public static class FurniRules
{
    public static readonly TimeSpan PlantDriesIn = TimeSpan.FromDays(4);
    public static readonly TimeSpan SongLasts = TimeSpan.FromMinutes(20);
    public const int CupsPileUpAt = 3;

    public static double Condition(Furni f, long now) => f.Kind switch
    {
        FurniKinds.Plant => Math.Clamp(1 - (now - f.TendedAt) / PlantDriesIn.TotalMilliseconds, 0, 1),
        FurniKinds.Cups => Math.Clamp(1 - f.Dirty / 5.0, 0, 1),
        FurniKinds.Coffee or FurniKinds.Lamp => f.Broken ? 0 : 1,
        _ => 1,
    };

    public static bool IsOn(Furni f, long now) => f.OnUntil > now;

    public static string? Notable(Furni f, long now)
    {
        var c = Condition(f, now);
        return f.Kind switch
        {
            FurniKinds.Plant when c < 0.25 => $"{f.Name} is wilting",
            FurniKinds.Plant when c < 0.5 => $"{f.Name} looks a bit dry",
            FurniKinds.Cups when f.Dirty >= CupsPileUpAt => $"dirty {(f.Name.Contains("dishes") ? "dishes are" : "cups are")} piling up",
            FurniKinds.Coffee when f.GasCut => $"{f.Name}'s gas supply is cut",
            FurniKinds.Coffee when f.Broken => $"{f.Name} is broken",
            FurniKinds.Lamp when f.Broken => $"{f.Name} keeps flickering",
            FurniKinds.Jukebox when IsOn(f, now) => $"{f.Name} is playing {f.Playing}" + (f.PlayedBy is { } by ? $" ({by} put it on)" : string.Empty),
            _ => null,
        };
    }

    public static FurniAction? CareFor(Furni f, long now)
    {
        var c = Condition(f, now);
        return f.Kind switch
        {
            FurniKinds.Plant when c < 0.5 => new FurniAction($"Water {f.Name}", c < 0.25 ? 1 : 0, true),
            FurniKinds.Cups when f.Dirty >= CupsPileUpAt => new FurniAction($"Wash up {f.Name}", f.Dirty >= 5 ? 2 : 1, true),
            FurniKinds.Coffee or FurniKinds.Lamp when f.Broken => new FurniAction($"Try to fix {f.Name}", 1, true),
            _ => null,
        };
    }

    public static FurniAction? UseOf(Furni f, long now) => f.Kind switch
    {
        FurniKinds.Coffee when !f.Broken && !f.GasCut => new FurniAction($"Make yourself a coffee at {f.Name}", 0, false),
        FurniKinds.Jukebox when !IsOn(f, now) => new FurniAction($"Put a song on {f.Name}", 0, false),
        _ when f.Do is not null => new FurniAction(Features.Offered(f), 0, false),
        _ => null,
    };

    public static string Tend(Furni f, long now)
    {
        switch (f.Kind)
        {
            case FurniKinds.Plant: f.TendedAt = now; return $"waters {f.Name}";
            case FurniKinds.Cups: f.Dirty = 0; f.TendedAt = now; return $"washes up {f.Name}";
            default: f.Broken = false; f.TendedAt = now; return $"fixes {f.Name}";
        }
    }

    public static string? Use(Furni f, Furni? cups, long now, string by, string? intent)
    {
        switch (f.Kind)
        {
            case FurniKinds.Coffee when !f.Broken && !f.GasCut:
                if (cups is not null) cups.Dirty++;
                return $"makes a coffee at {f.Name}";
            case FurniKinds.Jukebox:
                f.OnUntil = now + (long)SongLasts.TotalMilliseconds;
                f.Playing = SongFrom(intent);
                f.PlayedBy = by;
                return $"puts {f.Playing} on {f.Name}";
            default:
                return null;
        }
    }

    public static string BusyWith(Furni f, bool care) => (f.Kind, care) switch
    {
        (FurniKinds.Plant, _) => "watering the plant",
        (FurniKinds.Cups, _) => "doing the dishes",
        (FurniKinds.Coffee, false) => "making a coffee",
        (FurniKinds.Jukebox, _) => "by the jukebox",
        _ => $"fiddling with {f.Name}",
    };

    public static bool Breakable(Furni f) => f.Kind is FurniKinds.Coffee or FurniKinds.Lamp && !f.Broken;

    internal static string SongFrom(string? intent)
    {
        if (!string.IsNullOrWhiteSpace(intent))
        {
            var quoted = System.Text.RegularExpressions.Regex.Match(intent, "[\"“'‘]([^\"”'’]{2,60})[\"”'’]");
            if (quoted.Success) return $"\"{quoted.Groups[1].Value.Trim()}\"";
        }
        return Songs[Random.Shared.Next(Songs.Length)];
    }

    private static readonly string[] Songs =
    {
        "an old soul record", "something loud and eighties", "a slow jazz thing", "a song nobody else knows",
        "a cheesy summer hit", "a sad piano track",
    };

    public static List<Furni> SeededFeatures(Place place, long now)
    {
        Furni F(string id, string prefab, string name, string spot)
            => Library.Offers[prefab] is var o ? new Furni { Id = id, Kind = FurniKinds.Feature, Name = name, SpotId = spot, TendedAt = now, Do = o.Do, Gives = o.Gives, Leaves = o.Leaves } : null!;
        if (place.CustomScene is not null || place.Kind != PlaceKinds.Public) return new List<Furni>();
        return place.Name switch
        {
            "the Café" => new List<Furni>
            {
                F("chalkboard", "chalkboard", "the chalkboard", "counter"),
                F("listening-booth", "listening-booth", "the listening booth", "records"),
                F("stage-mic", "stage-mic", "the open mic", "open-mic"),
            },
            "the Lobby" => new List<Furni>
            {
                F("noticeboard", "noticeboard", "the noticeboard", "entrance"),
                F("moon-gate", "moon-gate", "the moon gate", "moon-gate"),
            },
            "the city centre" => new List<Furni>
            {
                F("herring", "herring-cart", "the herring cart", "cart"),
                F("ducks", "duck", "the ducks under the bridge", "bridge"),
            },
            _ => new List<Furni>(),
        };
    }

    public static List<Furni> SeedFor(Place place, long now)
    {
        Furni F(string id, string kind, string name, string spot) => new() { Id = id, Kind = kind, Name = name, SpotId = spot, TendedAt = now };
        if (place.Kind == PlaceKinds.Home)
            return new List<Furni>
            {
                F("plant", FurniKinds.Plant, "the plant on the windowsill", "sofa"),
                F("coffee", FurniKinds.Coffee, "the coffee maker", "kitchen"),
                F("cups", FurniKinds.Cups, "the dishes", "kitchen"),
                F("laptop", FurniKinds.Laptop, "the laptop", "desk"),
                F("bed", FurniKinds.Bed, "the bed", "bed"),
            };
        if (place.Archetype == Art.Studio)
            return new List<Furni>
            {
                F("easel", FurniKinds.Easel, "the easel", "easel"),
                F("cups", FurniKinds.Cups, "the paint-stained mugs", "workbench"),
                F("plant", FurniKinds.Plant, "the spider plant on the windowsill", "sofa"),
            };
        return place.Name switch
        {
            "the Café" => new List<Furni>
            {
                F("espresso", FurniKinds.Coffee, "the espresso machine", "counter"),
                F("cups", FurniKinds.Cups, "the cups", "counter"),
                F("jukebox", FurniKinds.Jukebox, "the jukebox", "jukebox"),
                F("plant", FurniKinds.Plant, "the little plant on the window table", "window-table"),
            },
            "the Lobby" => new List<Furni>
            {
                F("plant", FurniKinds.Plant, "the big plant by the window bench", "window"),
                F("lamp", FurniKinds.Lamp, "the lamp at reception", "desk"),
            },
            "the city centre" => new List<Furni>
            {
                F("lamp", FurniKinds.Lamp, "the old street lamp on the bridge", "bridge"),
                F("planters", FurniKinds.Plant, "the geraniums by the bench", "bench"),
                F("coffee", FurniKinds.Coffee, "the coffee cart", "cart"),
            },
            _ => new List<Furni>(),
        };
    }
}
