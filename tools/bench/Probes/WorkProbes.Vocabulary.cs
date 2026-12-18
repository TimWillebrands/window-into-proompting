using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PartyTown.Grains.Generation;
using PartyTown.World;
using PartyTown.World.Work.Cdu;

namespace PartyTown.Bench.Probes;

public static partial class WorkProbes
{
    private const int VocabSamples = 6;
    private const string JustinIs = "You are Justin Ruysch.\nYou are 41 and CEO of The Works, the small software company you run with Denise in Amsterdam. You live alone in a bel-etage herenhuis on a canal. A careful, formal man who reads about Gothic cathedrals, you turn what goes wrong into something you did wrong, and you put off the hard thing by doing the adjacent one. You speak Dutch, plainly and politely.";
    private const string JustinOwes = "You told Medevortius \"Het voelt als een avond waarop ik overal 'zo' heb gezegd en nergens 'nu'.\", and later \"Ik ben er nog niet aan toe, Medevortius. Eerst de CDU.\", answering \"Justin. De Ene heeft #140 binnengehaald, en de silo draait opnieuw. Waar jij en Denise op wachtten, is er. Eén ding nog, want je zei het zelf: je wilde het van de CDU horen, niet van mij. Die vraag ligt nog op je bureau: wat deed 6f68d54 met mij?\", 14 h ago; said again once since; you said you'd do it at work, and you're there now; not done yet.";

    internal sealed record Vocab(string Name, string Plural, string Singular, string? Runs);

    internal static readonly Vocab[] Vocabs =
    {
        new("forms", "Forms", "Form", null),
        new("classes", "classes", "class", null),
        new("classes+grains", "classes", "class", "grain"),
        new("classes+actors", "classes", "class", "actor"),
        new("code-forms", "code-forms", "code-form", null),
        new("modules", "modules", "module", null),
        new("code", "code", "piece of code", null),
    };

    internal static string Say(Vocab v, string text)
    {
        if (v.Name == "forms") return text;
        var plural = v.Plural;
        var singular = v.Singular;
        if (v.Name == "code")
        {
            text = AForm().Replace(text, m => char.IsUpper(m.Value[0]) ? "A piece of code" : "a piece of code");
            text = WhichForm().Replace(text, m => $"{m.Groups[1].Value} code");
        }
        text = PluralForm().Replace(text, plural);
        text = SingularForm().Replace(text, singular);
        if (v.Runs is { } unit)
        {
            var article = unit == "actor" ? "an" : "a";
            text = text.Replace("To it they are code, so the craft is engineering",
                $"They run in {unit}s: every person here, every Place, the clock and the CDU itself is {article} {unit}, one live instance with its own id and its own state, made from the {plural}. When the One merges, every {unit} restarts under the new {plural}. To the CDU it is all code, so the craft is engineering");
        }
        return text;
    }

    [GeneratedRegex(@"\b[Aa] [Ff]orm\b")]
    private static partial Regex AForm();

    [GeneratedRegex(@"\b([Ww]hich|[Nn]o|[Ee]very|[Ee]ach) [Ff]orm\b")]
    private static partial Regex WhichForm();

    [GeneratedRegex(@"\b[Ff]orms\b")]
    private static partial Regex PluralForm();

    [GeneratedRegex(@"\b[Ff]orm\b")]
    private static partial Regex SingularForm();

    [Probe("CDU vocabulary A/B: which word for the order this world runs by (Forms, classes, classes+grains, classes+actors, code-forms, modules, code) gets meaningful CDU prompts. Denise's stuck desk (ask + brief) and Justin at his desk with tonight's promise owed (ask), 4 samples each, Life voicing then the desk's writing call, every prompt string rewritten per vocabulary. Raw messages for a blind judge.")]
    public static async Task Cdu_Vocabulary(Bench bench)
    {
        var ct = bench.Cancellation;
        var llm = new WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<WorldLlm>());
        var denise = LoopScene();
        var justin = LoopScene(asJustin: true);
        const string where = LoopWhere;

        string JustinWorld() => $"""
            It is Tuesday 10:20. You're at The Works, at your desk, on shift until 17:00. You feel tired, and steady enough.

            # On your mind
            - Pieter is still waiting for you to read him that clause.

            # What you owe
            - {JustinOwes}

            # Where you stand
            - Cytheurgy: {CduScreen.Secret(Works)[1].Reasoning}

            # The world right now
            ## {LoopWhere}
            {CduScreen.Frame(Works)}
            {justin.Rendered}

            ## Messenger
            Nothing new.

            ## Places
            You're at The Works. Denise is here, at her desk.

            """;

        var cases = new (string Scene, string Who, string Identity, string Kind, string Label, string Instruction, Func<string> World, string Rendered)[]
        {
            ("denise", "Denise", DeniseIs, CduRules.Ask, "Ask the CDU how something in this world is built, or what happened", LoopAsk, () => denise.World(false), denise.Rendered),
            ("denise", "Denise", DeniseIs, CduRules.Talk, "Hand the CDU a piece of work: a brief for one change to this world", LoopTalk, () => denise.World(false), denise.Rendered),
            ("justin", "Justin Ruysch", JustinIs, CduRules.Ask, "Ask the CDU how something in this world is built, or what happened", LoopAsk, JustinWorld, justin.Rendered),
        };

        async Task<T?> Within<T>(Func<CancellationToken, Task<T?>> call) where T : class
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(LoopCallBudget);
            try { return await call(cts.Token); }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                bench.Logger("Cdu_Vocabulary").LogWarning("A call was lost: {Why}", ex.Message.Split('\n')[0]);
                return null;
            }
        }

        async Task<List<object>> Arm(JobComplexity tier, Vocab v)
        {
            var rows = new List<object>();
            foreach (var c in cases)
            {
                for (var i = 0; i < VocabSamples; i++)
                {
                    var voiced = await Within(t => llm.CompleteJsonAsync(tier,
                        Say(v, LifeChoice.Voicing(c.Identity, where, c.Who)),
                        Say(v, $"{c.World()}\n# What you've decided\n{c.Label} ({where})"), t, 0.8, new[] { LifeChoice.Aside, "intent" }, new[] { "decline" }, LifeChoice.Refuse));
                    if (voiced is null) { Keep(new { vocab = v.Name, scene = c.Scene, kind = c.Kind, lost = true }); continue; }
                    var intent = voiced["intent"]?.ToString() ?? string.Empty;
                    var aside = voiced[LifeChoice.Aside]?.ToString();
                    string? message = null;
                    if (!LifeChoice.Declined(voiced))
                    {
                        var json = await Within(t => llm.CompleteJsonAsync(tier,
                            Say(v, $"{c.Identity}\n\n{CduScreen.Frame(Works)}\n{c.Instruction}\nOutput ONLY JSON: {CduScreen.MessageShape}"),
                            Say(v, $"{c.Rendered}\n\nWhat you've decided: {intent}"), t, 0.4, new[] { "message", "mind" }));
                        message = CduScreen.ReadMessage(json);
                    }
                    Keep(new { vocab = v.Name, scene = c.Scene, kind = c.Kind, declined = LifeChoice.Declined(voiced), aside, intent, message });
                }
            }
            return rows;

            void Keep(object row)
            {
                rows.Add(row);
                lock (LoopGate) bench.Observe($"{v.Name} / {rows.Count}", row);
            }
        }

        var arms = Vocabs.Select(v => Arm(JobComplexity.General, v)).ToList();
        var all = (await Task.WhenAll(arms)).SelectMany(r => r).ToList();
        bench.Observe("samples", new { total = all.Count, vocabularies = Vocabs.Select(v => v.Name).ToArray(), samplesPerCase = VocabSamples });
        bench.Observe("framing as rewritten, classes+grains", Say(Vocabs[2], CduScreen.Calling(Works)));
        bench.Observe("framing as rewritten, code", Say(Vocabs[6], CduScreen.Calling(Works)));
    }
}
