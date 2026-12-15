using System.Text.Json.Nodes;

namespace PartyTown.World.Places;

public static partial class PlaceDesign
{
    private static void PlanSpots(JsonObject scene, JsonArray raw, bool outdoor, IReadOnlyDictionary<string, PrefabInfo> prefabs, List<string> errors)
    {
        if (scene["map"] is not null || scene["props"] is not null || scene["spots"] is not null || scene["entrances"] is not null)
        {
            errors.Add("choose either plan: auto with a set on each spot, or a hand-drawn map with props, entrances and scene.spots");
            return;
        }
        if (raw.Count is < 2 or > 6 || raw.Any(s => s is not JsonObject))
        {
            errors.Add("plan: auto takes 2 to 6 spots, each with a name and a set");
            return;
        }

        var columns = raw.Count is 2 or 4 ? 2 : 3;
        var rows = raw.Count <= 3 ? 1 : 2;
        var w = columns * 5 + 2;
        var h = rows * 6 + 2;
        var map = Enumerable.Range(0, h).Select(_ => new string(outdoor ? 'g' : '.', w).ToCharArray()).ToArray();
        for (var z = 0; z < h; z++)
            for (var x = 0; x < w; x++)
            {
                if (x == 0 || z == 0 || x == w - 1 || z == h - 1)
                    map[z][x] = outdoor ? z == 0 || x == 0 ? 'h' : 'f' : z == 0 && x % 5 is 2 or 3 ? 'w' : '#';
                else if (outdoor && (z % 6 == 5 || x % 5 == 0)) map[z][x] = ',';
                else if (!outdoor && (z % 6 == 5 || x == w / 2 && z == h - 2)) map[z][x] = 'm';
            }
        map[h - 1][w / 2] = outdoor ? ',' : 'D';
        if (outdoor) scene["entrances"] = new JsonObject { ["*"] = new JsonArray(w / 2, h - 1) };

        var props = new JsonArray();
        var anchors = new JsonObject();
        var music = false;
        for (var i = 0; i < raw.Count; i++)
        {
            var spec = raw[i]!.AsObject();
            var id = Slug(spec["id"]?.ToString() ?? $"spot-{i + 1}");
            if (id.Length == 0 || anchors.ContainsKey(id) || string.IsNullOrWhiteSpace(spec["name"]?.ToString()))
            {
                errors.Add($"spot {i + 1} needs a name and a unique id (or leave id out)");
                continue;
            }
            var set = spec["set"]?.ToString() ?? string.Empty;
            if (!prefabs.TryGetValue(set, out var item))
            {
                errors.Add($"spot '{id}' needs a set from the catalogue, got '{set}'{Suggest(set, prefabs.Keys)}");
                continue;
            }
            var (width, depth) = (item.Size[0], item.Size[1]);
            if (width > 3 || depth > 3 || item.Wall)
            {
                errors.Add($"'{set}' needs a hand-drawn map; plan: auto takes freestanding sets up to 3x3");
                continue;
            }

            var x = 3 + i % columns * 5;
            var z = 1 + i / columns * 6;
            var stage = set is "star-stage" or "stage-mic";
            var dancing = stage || set is "dance-floor" or "dj-booth" or "jukebox";
            music |= dancing;
            var at = stage || !item.Solid ? z + 1 : z + depth;
            var ground = stage ? 'S' : outdoor ? 'd' : item.Seats > 0 ? 'm' : 'k';
            for (var dz = 0; dz < 3; dz++)
                for (var dx = -1; dx <= 1; dx++) map[z + dz][x + dx] = ground;

            spec["id"] = id;
            spec["seat"] ??= item.Seats > 0;
            spec["capacity"] ??= Math.Clamp(item.Seats > 0 ? item.Seats : 4, 2, 6);
            spec["poses"] ??= dancing ? new JsonArray(Poses.Dance) : item.Seats > 0 ? new JsonArray(Poses.Lounge, Poses.Perch) : new JsonArray(Poses.Lean);
            anchors[id] = new JsonObject { ["at"] = new JsonArray(x, at) };
            var prop = new JsonObject { ["p"] = set, ["at"] = new JsonArray(x - width / 2, z), ["spot"] = id };
            foreach (var field in new[] { "tint", "text", "do", "gives", "leaves", "feeds" })
                if (spec[field] is { } value) prop[field] = value.DeepClone();
            props.Add(prop);
            void Add(string p, int px, int pz) => props.Add(new JsonObject { ["p"] = p, ["at"] = new JsonArray(px, pz), ["spot"] = id });
            if (set == "star-stage" && spec["do"] is null) Add("stage-mic", x - 1, z + 2);
            if (set == "dance-floor") Add("disco-ball", x, z + 1);
            if (outdoor) Add(i % 2 == 0 ? "lantern" : "bush", x - 2, z);
            else if (dancing && z == 1) Add("neon-tube", x - 2, z);
            else Add(i % 2 == 0 ? "big-plant" : "lamp", x - 2, z);
            if (x != w / 2)
            {
                Add("planter", x + 1, z + 5);
                Add("planter", x - 1, z + 5);
                Add(outdoor ? "lantern" : "coffee-table", x, z + 5);
                if (!outdoor)
                    props.Add(new JsonObject { ["p"] = "candles", ["at"] = new JsonArray(x, z + 5), ["y"] = 0.35 });
            }
        }
        if (errors.Count != 0) return;
        scene.Remove("plan");
        scene["map"] = string.Join("\n", map.Select(line => new string(line)));
        scene["spots"] = anchors;
        scene["props"] = props;
        scene["accent"] ??= music ? "#713866" : "#33665f";
        if (!outdoor)
        {
            scene["floor"] ??= music ? "#483655" : "#bd895b";
            scene["wall"] ??= music ? "#38294f" : "#eed7b9";
            scene["wallStyle"] ??= music ? "stripes" : "panel";
            scene["light"] ??= music ? "neon" : "warm";
        }
        scene["ambience"] ??= outdoor ? "fireflies" : music ? "confetti" : "dust";
    }
}
