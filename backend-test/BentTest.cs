using System.Text.Json.Nodes;
using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.Services.ResponsePipeline;
using PartyTown.Services.SystemOne;
using PartyTown.World.Mind;
using PartyTown.World.Reflex;
using PartyTown.World.Self;

namespace BackendTest;

public class BentTest
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 21, 0, 0, TimeSpan.Zero);

    private static long Ago(double minutes) => Now.AddMinutes(-minutes).ToUnixTimeMilliseconds();

    private static JsonObject Obj(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void Unset_ChangesNothing()
    {
        var none = BentRules.Axes(Bent.Unset, Bent.Empath);
        Assert.Equal(default, none);
        Assert.Equal(0.8, BentRules.ChoiceTemperature(0.8, none), 6);
        Assert.Equal(0.85, BentRules.MullTemperature(0.85, none), 6);
        Assert.Equal(0.6, BentRules.SameAt(0.6, none), 6);
        Assert.Equal(1, BentRules.Wear(none), 6);
        Assert.Equal(default, BentRules.Axes(Bent.Normie));
    }

    [Fact]
    public void TheFourCornersSitOnTheGrid_AndTheSixthIsFocus()
    {
        Assert.Equal(new BentAxes(1, 1, 0), BentRules.Axes(Bent.Empath));
        Assert.Equal(new BentAxes(-1, -1, 0), BentRules.Axes(Bent.Psycho));
        Assert.Equal(new BentAxes(-1, 1, 0), BentRules.Axes(Bent.Narcissist));
        Assert.Equal(1, BentRules.Axes(Bent.Schizo).Regard);
        Assert.Equal(-1, BentRules.Axes(Bent.Schizo).Feeling);
        Assert.True(BentRules.Axes(Bent.Schizo).Focus < 0);
        Assert.Equal(new BentAxes(0, 0, 1), BentRules.Axes(Bent.Autist));
    }

    [Fact]
    public void ATack_LeavesTheBaselineIntact_AndSystematicPracticeSharpensFocus()
    {
        var learnedCare = BentRules.Axes(Bent.Autist, Bent.Empath);
        var learnedSystem = BentRules.Axes(Bent.Empath, Bent.Autist);
        Assert.NotEqual(learnedCare, learnedSystem);
        Assert.Equal(BentRules.Axes(Bent.Autist), learnedCare);
        Assert.Equal(1, learnedSystem.Regard, 6);
        Assert.Equal(0.5, learnedSystem.Focus, 6);
        Assert.Equal(BentRules.Axes(Bent.Empath), BentRules.Axes(Bent.Empath, Bent.Empath));
    }

    [Fact]
    public void OpposingWays_CostMoreToExercise_WithoutCancellingSensitivity()
    {
        Assert.Equal(BentRules.Axes(Bent.Empath), BentRules.Axes(Bent.Empath, Bent.Psycho));
        Assert.Equal(BentRules.Axes(Bent.Psycho), BentRules.Axes(Bent.Psycho, Bent.Empath));
        var effort = BentRules.CrossGrainEffort(Bent.Empath, Bent.Psycho);
        Assert.True(effort > BentRules.CrossGrainEffort(Bent.Empath, Bent.Schizo));
        Assert.True(BentRules.CrossGrainEffort(Bent.Narcissist, Bent.Autist) > BentRules.CrossGrainEffort(Bent.Autist, Bent.Schizo));
        Assert.Equal(0, BentRules.CrossGrainEffort(Bent.Empath, Bent.Unset));
        Assert.True(BentRules.Wear(BentRules.Axes(Bent.Empath), effort: effort) > 1);
    }

    [Fact]
    public void NarrowFocus_StaysOnAThing_AndWideFocus_Wanders()
    {
        var narrow = BentRules.Axes(Bent.Autist);
        var wide = BentRules.Axes(Bent.Schizo);
        Assert.True(BentRules.ChoiceTemperature(0.8, narrow) < 0.8);
        Assert.True(BentRules.ChoiceTemperature(0.8, wide) > 0.8);
        Assert.True(BentRules.MullTemperature(0.85, narrow) < 0.85);
        Assert.True(BentRules.MullTemperature(0.85, wide) > 0.85);
        Assert.True(BentRules.MullTemperature(0.85, wide) <= 1.0);
        Assert.True(BentRules.SameAt(0.6, narrow) > 0.6);
        Assert.True(BentRules.SameAt(0.6, wide) < 0.6);
    }

    [Fact]
    public void TheSameTalkCostsDifferentAmountsDependingOnWhoIsThereAndWhatHappens()
    {
        var seen = BentRules.Axes(Bent.Narcissist);
        var care = BentRules.Axes(Bent.Empath);
        var exact = BentRules.Axes(Bent.Autist);
        var apart = BentRules.Axes(Bent.Schizo);
        Assert.True(BentRules.Wear(seen, new(Attended: true)) < 1 && BentRules.Wear(seen) > 1);
        Assert.True(BentRules.Wear(care, new(Tense: true)) > 1 && BentRules.Wear(care, new(Warm: true)) < 1);
        Assert.True(BentRules.Wear(exact, new(Noisy: true)) > 1 && BentRules.Wear(exact, new(Direct: true)) < 1);
        Assert.True(BentRules.Wear(exact, new(Skilled: true, Noisy: true)) < 1);
        Assert.True(BentRules.Wear(apart, new(Ideas: true)) < 1 && BentRules.Wear(apart) > 1);
        Assert.Equal(1, BentRules.Wear(BentRules.Axes(Bent.Psycho)), 6);
        Assert.Equal(1, BentRules.Wear(BentRules.Axes(Bent.Empath)), 6);

        var usual = SelfMath.Drain(1, 0.5);
        Assert.True(SelfMath.Drain(1, 0.5, BentRules.Wear(seen, new(Attended: true))) > usual);
        Assert.True(SelfMath.Drain(1, 0.5, BentRules.Wear(BentRules.Axes(Bent.Schizo))) < usual);
        Assert.Equal(usual, SelfMath.Drain(1, 0.5, 1), 9);
    }

    [Theory]
    [InlineData("empath", Bent.Empath)]
    [InlineData(" Psychopath. ", Bent.Psycho)]
    [InlineData("schizoid", Bent.Schizo)]
    [InlineData("Narcissistic", Bent.Narcissist)]
    [InlineData("autistic", Bent.Autist)]
    [InlineData("normie", Bent.Normie)]
    [InlineData("none", Bent.Unset)]
    [InlineData("", Bent.Unset)]
    [InlineData(null, Bent.Unset)]
    public void Parse_TakesTheWordsAModelWouldWrite(string? text, Bent bent)
        => Assert.Equal(bent, BentRules.Parse(text));

    [Fact]
    public void NoStandpointTheWorldWrites_NamesABent()
    {
        foreach (var bent in BentRules.All)
        {
            Assert.NotNull(BentRules.Clean($"Noor {BentRules.Lean(bent)}."));
            foreach (var tack in BentRules.All.Append(Bent.Unset))
            {
                var standpoint = BentRules.Standpoint("Noor Jansen", bent, tack);
                Assert.NotNull(BentRules.Clean(standpoint));
                Assert.StartsWith("Noor ", standpoint);
                Assert.DoesNotContain("Jansen", standpoint);
                Assert.Equal(tack != Bent.Unset && tack != bent, standpoint.Contains("taught themselves"));
            }
        }
    }

    [Theory]
    [InlineData("Noor is an empath who feels everything the people around her feel, all day long.")]
    [InlineData("Noor shows narcissistic traits: praise lifts her and being passed over stings for days.")]
    [InlineData("Noor is on the spectrum and likes things exact, and vagueness wears on her badly.")]
    [InlineData("too short")]
    [InlineData(null)]
    public void Clean_DropsAStandpointThatNamesAType_OrSaysNothing(string? standpoint)
        => Assert.Null(BentRules.Clean(standpoint));

    [Fact]
    public void Clean_KeepsAPlainOne_OnOneLine()
        => Assert.Equal("Noor lights up when the bar is full and someone asks for her by name. A quiet shift wears on her.",
            BentRules.Clean("  Noor lights up when the bar is full\nand someone asks for her by name.  A quiet shift wears on her. "));

    [Fact]
    public void State_SaysWhatGetsToThem_ByFirstName()
        => Assert.Equal("What gets to Noor: Noor needs the room.", BentRules.State("Noor Jansen", " Noor needs the room. "));

    [Fact]
    public void Read_AnAuthoredBentWins_AndTheModelOnlyWritesTheStandpoint()
    {
        var read = BentPrompts.Read(Obj("""{"bent": "empath", "tack": "psycho", "standpoint": "Sem is at ease when the timetable holds and someone asks him how it works. A change of plan nobody explains wears on him."}"""),
            "Sem", Bent.Autist, Bent.Unset);
        Assert.NotNull(read);
        Assert.Equal(Bent.Autist, read.Bent);
        Assert.Equal(Bent.Unset, read.Tack);
        Assert.True(read.Authored);
        Assert.StartsWith("Sem is at ease when the timetable holds", read.Standpoint);
    }

    [Fact]
    public void Read_WithNothingAuthored_TakesTheBentOffTheSheet()
    {
        var read = BentPrompts.Read(Obj("""{"bent": "Schizo", "tack": "empath", "standpoint": "Daan follows an idea wherever it goes and barely hears who's cross with him. When a friend is in real trouble he works out what to do and does it."}"""),
            "Daan", Bent.Unset, Bent.Unset);
        Assert.NotNull(read);
        Assert.Equal(Bent.Schizo, read.Bent);
        Assert.Equal(Bent.Empath, read.Tack);
        Assert.False(read.Authored);
    }

    [Fact]
    public void Read_FallsBackToThePlainLine_WhenTheModelNamesAType_AndGivesUpWithoutABent()
    {
        var labelled = BentPrompts.Read(Obj("""{"bent": "narcissist", "tack": "narcissist", "standpoint": "Lotte is a classic narcissist who needs every eye in the room on her at all times."}"""),
            "Lotte", Bent.Unset, Bent.Unset);
        Assert.NotNull(labelled);
        Assert.Equal(Bent.Unset, labelled.Tack);
        Assert.Equal(BentRules.Standpoint("Lotte", Bent.Narcissist, Bent.Unset), labelled.Standpoint);

        Assert.Null(BentPrompts.Read(Obj("""{"bent": "a kind soul", "standpoint": "Lotte likes people and people like Lotte, and that is about the size of it."}"""), "Lotte", Bent.Unset, Bent.Unset));
        Assert.Null(BentPrompts.Read(null, "Lotte", Bent.Empath, Bent.Unset));
    }

    [Fact]
    public void Distill_ListsTheSixInPlainWords_AndSaysWhenTheBentIsGiven()
    {
        var open = BentPrompts.Distill(Bent.Unset, Bent.Unset);
        foreach (var bent in BentRules.All) Assert.Contains($"- {BentRules.Key(bent)}: {BentRules.Lean(bent)}", open);
        Assert.Contains("Most people are normie", open);
        Assert.DoesNotContain("is given", open);

        var given = BentPrompts.Distill(Bent.Autist, Bent.Empath);
        Assert.Contains("This person's bent is given: autist.", given);
        Assert.Contains("the way of empath", given);
        Assert.DoesNotContain("Most people are normie", given);
    }

    [Fact]
    public void Draw_SpreadsACastOverTheGrid()
    {
        Dictionary<Bent, int> Tally(IReadOnlyList<Bent> taken)
        {
            var random = new Random(7);
            return Enumerable.Range(0, 4000).Select(_ => BentRules.Draw(random, taken)).GroupBy(d => d.Bent).ToDictionary(g => g.Key, g => g.Count());
        }

        var empty = Tally(Array.Empty<Bent>());
        Assert.Equal(BentRules.All.Length, empty.Count);
        Assert.Equal(Bent.Normie, empty.MaxBy(kv => kv.Value).Key);

        var crowded = Tally(new[] { Bent.Normie, Bent.Normie, Bent.Normie, Bent.Normie, Bent.Empath, Bent.Unset });
        Assert.True(crowded[Bent.Normie] < empty[Bent.Normie] / 2);
        Assert.True(crowded[Bent.Psycho] > empty[Bent.Psycho]);
    }

    [Fact]
    public void Draw_ATackIsNeverTheBentItself_AndTheWorkablePairsComeUpMost()
    {
        var random = new Random(3);
        var draws = Enumerable.Range(0, 6000).Select(_ => BentRules.Draw(random, Array.Empty<Bent>())).ToList();
        Assert.DoesNotContain(draws, d => d.Tack == d.Bent);
        var withTack = draws.Count(d => d.Tack != Bent.Unset) / (double)draws.Count;
        Assert.InRange(withTack, 0.45, 0.55);
        var schizo = draws.Where(d => d.Bent == Bent.Schizo && d.Tack != Bent.Unset).GroupBy(d => d.Tack).ToDictionary(g => g.Key, g => g.Count());
        Assert.True(schizo[Bent.Empath] > schizo[Bent.Narcissist]);
    }

    [Theory]
    [InlineData(Bent.Schizo, Bent.Empath, 5)]
    [InlineData(Bent.Autist, Bent.Psycho, 4)]
    [InlineData(Bent.Psycho, Bent.Schizo, 3.5)]
    [InlineData(Bent.Schizo, Bent.Psycho, 0.5)]
    [InlineData(Bent.Normie, Bent.Empath, 3)]
    [InlineData(Bent.Autist, Bent.Empath, 2.5)]
    [InlineData(Bent.Empath, Bent.Autist, 1)]
    [InlineData(Bent.Schizo, Bent.Normie, 2)]
    [InlineData(Bent.Psycho, Bent.Narcissist, 1.5)]
    public void TheDrawWeightsDependOnDirection(Bent bent, Bent tack, double workable)
    {
        Assert.Equal(workable, BentRules.Workable(bent, tack));
    }

    [Fact]
    public void TheCatalogue_HoldsEveryBuildOnce_WithWhereItLandsAndWhatItCosts()
    {
        var catalogue = BentBuilds.Catalogue;
        Assert.Equal(BentRules.All, catalogue.Bents.Select(k => k.Bent));
        Assert.Equal(36, catalogue.Builds.Count);
        Assert.Equal(36, catalogue.Builds.Select(b => (b.Bent, b.Tack)).Distinct().Count());
        Assert.DoesNotContain(catalogue.Builds, b => b.Bent == b.Tack || b.Bent == Bent.Unset);
        Assert.All(catalogue.Builds, b =>
        {
            Assert.False(string.IsNullOrWhiteSpace(b.Note));
            Assert.InRange(b.Stamina, 0, 1);
            Assert.InRange(b.Regard, -1, 1);
            Assert.InRange(b.Feeling, -1, 1);
            Assert.InRange(b.Focus, -1, 1);
            Assert.Equal(b.Tack == Bent.Unset, b.Learned is null);
            Assert.Equal(b.Tack == Bent.Unset ? BentBuilds.Solo : BentBuilds.Grade(b.Bent, b.Tack), b.Grade);
        });

        var solo = catalogue.Builds.Single(b => b.Bent == Bent.Narcissist && b.Tack == Bent.Unset);
        Assert.Equal(BentBuilds.Role(Bent.Narcissist), solo.Note);
        var apart = catalogue.Builds.Single(b => b.Bent == Bent.Schizo && b.Tack == Bent.Unset);
        Assert.True(apart.Stamina < catalogue.Builds.Single(b => b.Bent == Bent.Normie && b.Tack == Bent.Unset).Stamina);
        var learned = catalogue.Builds.Single(b => b.Bent == Bent.Autist && b.Tack == Bent.Empath);
        Assert.Equal(BentRules.Learned(Bent.Empath), learned.Learned);
        Assert.Equal(BentRules.Axes(Bent.Autist).Regard, learned.Regard);
        Assert.Equal(catalogue.NoTack, BentRules.NoTack);
    }

    [Fact]
    public void Brief_HandsTheGeneratorWhatGetsToThem_InPlainWords()
    {
        var (brief, bent, tack) = PersonaBrief.Compose("a tram driver", new Random(1), Array.Empty<string>(), Array.Empty<(string, string?)>(), new[] { Bent.Normie });
        Assert.Contains(BentRules.Brief(bent, tack), brief);
        Assert.Contains("- What gets to them: ", brief);
        Assert.Null(BentRulesLabel(brief));
        Assert.Contains("- What gets to them: ", BentRules.Brief(Bent.Autist, Bent.Empath));
        Assert.Contains("Taught themselves, and it still takes effort: to look out for how others are doing", BentRules.Brief(Bent.Autist, Bent.Empath));
        Assert.DoesNotContain("Taught themselves", BentRules.Brief(Bent.Autist, Bent.Unset));
    }

    private static string? BentRulesLabel(string text)
        => new[] { "empath", "narciss", "psycho", "schizo", "autis", "normie" }.FirstOrDefault(l => text.Contains(l, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Bents_AnAuthoredBentCountsAtOnce_AndAnotherOnesReadIsNotTheirs()
    {
        var noor = new CastMember { Id = Guid.NewGuid(), Name = "Noor", DefaultDriver = DriverKind.LLM, Bent = Bent.Narcissist, Tack = Bent.Narcissist };
        var read = Bents.Of(noor);
        Assert.NotNull(read);
        Assert.Equal(Bent.Narcissist, read.Bent);
        Assert.Equal(Bent.Unset, read.Tack);
        Assert.True(read.Authored);
        Assert.Equal(BentRules.Axes(Bent.Narcissist), Bents.Axes(noor));

        Bents.Remember(noor.Id, "h", new BentRead(Bent.Empath, Bent.Unset, "Noor takes it all in.", Authored: false, Distilled: true));
        Assert.Equal(Bent.Narcissist, Bents.Of(noor)!.Bent);
        Assert.Equal(Bent.Empath, Bents.Of(noor with { Bent = Bent.Unset, Tack = Bent.Unset })!.Bent);
        Assert.Equal("Noor takes it all in.", Bents.Standpoint(noor.Id));
        Bents.Forget(noor.Id);

        var unread = new CastMember { Id = Guid.NewGuid(), Name = "Sem", DefaultDriver = DriverKind.LLM };
        Assert.Null(Bents.Of(unread));
        Assert.Equal(default, Bents.Axes(unread.Id));
        Assert.Null(Bents.Of(noor with { DefaultDriver = DriverKind.User }));
    }

    [Fact]
    public void Appraisal_ReadsTheStandpointsBeforeTheTalk_AndNothingExtraWithoutThem()
    {
        Assert.Equal("Sem: hi", Appraisal.State(Array.Empty<string>(), "Sem: hi"));
        Assert.Equal("What gets to Noor: a.\nWhat gets to Sem: b.\n\nSem: hi",
            Appraisal.State(new[] { "What gets to Noor: a.", "What gets to Sem: b." }, "Sem: hi"));
    }

    [Fact]
    public void Reflex_AndGravity_ReadTheStandpoint()
    {
        var percept = new Percept(PerceptKind.Line, Guid.NewGuid(), "Sem Bakker", "got the call about my dad this morning", Guid.NewGuid());
        var sense = new Sense("Noor", "Noor is 34 and runs a bar.", null, null, 0, 1, new Bond(0, 0, null), Array.Empty<string>(), null, null,
            "Noor takes on the mood of whoever she's with.");
        var state = ReflexWeighing.State(percept, sense);
        Assert.Contains("What gets to Noor: Noor takes on the mood of whoever she's with.", state);
        Assert.DoesNotContain("What gets to", ReflexWeighing.State(percept, sense with { Standpoint = null }));

        var me = Guid.NewGuid();
        var present = new[] { new ParticipantView(me, "Noor", DriverKind.LLM) };
        var weighed = Gravity.State("Noor", "Runs a bar.", me, present, Array.Empty<ChatMessage>(), null, null, false, "Noor needs the room.");
        Assert.Contains("Runs a bar.\nWhat gets to Noor: Noor needs the room.", weighed.ReplaceLineEndings("\n"));
        Assert.DoesNotContain("What gets to", Gravity.State("Noor", "Runs a bar.", me, present, Array.Empty<ChatMessage>(), null, null, false));
    }

    [Fact]
    public void ARecollection_IsWeighedFromWhereTheyStand()
    {
        Assert.Equal("- Noor [OBSERVER]", MemoryExtractor.RosterLine(new RecollectionTarget(Guid.NewGuid(), "Noor", false)));
        Assert.Equal("- Noor [SPEAKER] (what gets to them: Noor needs the room.)",
            MemoryExtractor.RosterLine(new RecollectionTarget(Guid.NewGuid(), "Noor", true, " Noor needs the room. ")));
    }

    [Fact]
    public void Residue_AsksWhichLineStays_AndNothingIsAnAnswer()
    {
        var question = Residue.Question("Noor Jansen", new[] { "Sem: got the call about my dad", "Lotte: oh no sem" });
        Assert.Equal("Which one line of this, if any, is still with Noor a while afterwards?", question.Instructions);
        Assert.Equal(new[] { Residue.Nothing, "1", "2" }, question.Options.Keys);
        Assert.Equal("Sem: got the call about my dad", question.Options["1"]);
        Assert.Contains("just talk", question.Options[Residue.Nothing]);
    }

    private static SystemOneAnswers Answers(string key, params (string Option, double P)[] dist)
    {
        var answers = new SystemOneAnswers();
        answers.Choices[key] = dist.ToDictionary(d => d.Option, d => d.P);
        return answers;
    }

    [Fact]
    public void Residue_Pick_SamplesALine_OrNone_AndDropsWhatIsBarelyThere()
    {
        Assert.Equal(1, Residue.Pick(Answers("k", (Residue.Nothing, 0), ("1", 0), ("2", 1)), "k", 2));
        Assert.Null(Residue.Pick(Answers("k", (Residue.Nothing, 1), ("1", 0), ("2", 0)), "k", 2));
        Assert.Null(Residue.Pick(Answers("k", (Residue.Nothing, 0.97), ("1", 0.03)), "k", 1, new Random(1)));
        Assert.Null(Residue.Pick(Answers("k", (Residue.Nothing, 0), ("7", 1)), "k", 2));
        Assert.Null(Residue.Pick(new SystemOneAnswers(), "k", 2));
        Assert.Null(Residue.Pick(Answers("k", ("1", 1)), "k", 0));
    }

    [Fact]
    public void Residue_IsRefractory_SoNotEveryTalkLeavesSomething()
    {
        Assert.True(Residue.May(0, Now));
        Assert.False(Residue.May(Ago(30), Now));
        Assert.True(Residue.May(Ago(91), Now));
    }

    [Fact]
    public void Residue_IsWorded_AsWhatIsStillWithThem()
    {
        Assert.Equal("Still with you from #lake: Sem saying \"got the call about my 'dad' this morning\"",
            Residue.Text("#lake", "Sem Bakker", own: false, "got the call about my \"dad\" this morning"));
        Assert.Equal("Still with you from #lake: what you said yourself, \"so i finally finished the shelf\"",
            Residue.Text("#lake", "Noor", own: true, " so i finally finished the shelf "));
    }

    [Fact]
    public void Residue_Entry_IsKeyedByItsLine_AndKeepsItsRoom()
    {
        var thread = Guid.NewGuid();
        var sem = Guid.NewGuid();
        var line = new MomentLine(sem, "got the call about my dad", 5);
        var moment = new Moment(Guid.NewGuid(), MomentSources.Rooms, thread, new List<MomentLine> { line }, 0, new List<ParticipantView> { new(sem, "Sem", DriverKind.LLM) });
        var open = Residue.Entry(moment, line, "#lake", "Sem", false, 10);
        var privy = Residue.Entry(moment, line, "#lake", "Sem", false, 10);
        Assert.Equal(MindKinds.Stayed, open.Kind);
        Assert.Equal(open.Key, privy.Key);
        Assert.StartsWith($"stayed:{thread:N}:", open.Key);
        Assert.Null(open.Privy);
        Assert.Equal(thread, open.RoomId);
        Assert.False(MindKinds.Own(open.Kind));
    }

    [Fact]
    public void WhatStayed_CanStartAMull_WhereverItCameFrom_UnlessItWasOfferedAlready()
    {
        var room = Guid.NewGuid();
        var stayed = MindEntries.Stayed(room, "#lake", "Still with you from #lake: Sem saying \"got the call about my dad\"", Ago(30), "stayed:a");
        var chat = MindEntries.Stayed(room, "your chat with Tim", "Still with you from your chat with Tim: Tim saying \"I lost the job\"", Ago(10), "stayed:b");
        var mind = new MindSnapshot { Entries = new List<MindEntry> { stayed } };

        Assert.Equal(chat.Text, Assert.Single(Mulling.Offers(null, new MindSnapshot { Entries = new List<MindEntry> { chat } }, Now)).Line);
        var offers = Mulling.Offers(null, mind, Now);
        var offer = Assert.Single(offers);
        Assert.Equal(stayed.Text, offer.Line);
        Assert.StartsWith("stayed:", offer.Key);
        Assert.True(Mulling.Fresh(mind));

        var offered = mind with { Offered = new List<MindOffer> { new() { Key = offer.Key, At = Ago(60) } } };
        Assert.Empty(Mulling.Offers(null, offered, Now));

        var old = new MindSnapshot { Entries = new List<MindEntry> { stayed with { Ts = Ago(13 * 60) } } };
        Assert.Empty(Mulling.Offers(null, old, Now));
    }

    [Fact]
    public void WhatStayed_ComesFirstAmongWhatCouldComeUp()
    {
        var mind = new MindSnapshot
        {
            Entries = new List<MindEntry> { MindEntries.Stayed(Guid.NewGuid(), "#lake", "Still with you from #lake: Sem saying \"not great\"", Ago(20), "stayed:a") },
        };
        var self = new SelfState { Preoccupation = "The boiler needs looking at." };
        var offers = Mulling.Offers(self, mind, Now);
        Assert.Equal(2, offers.Count);
        Assert.StartsWith("stayed:", offers[0].Key);
    }

    [Fact]
    public void WhatStayed_ShowsInTheMind_AsSomethingThatCameToMind_WhereverItCameFrom()
    {
        var room = Guid.NewGuid();
        var open = MindEntries.Stayed(room, "#lake", "Still with you from #lake: Sem saying \"not great\"", Ago(20), "stayed:a");
        var chat = MindEntries.Stayed(room, "your chat with Tim", "Still with you from your chat with Tim: Tim saying \"I lost the job\"", Ago(10), "stayed:b");
        var mind = new MindSnapshot { Entries = new List<MindEntry> { open, chat } };

        var mull = string.Join("\n", MindView.Mull(mind, Now).Select(m => m.Content));
        Assert.Contains("<came-to-mind at=", mull);
        Assert.Contains("Sem saying", mull);
        Assert.Contains("lost the job", mull);

        var speech = MindView.Speech(mind, room, null, Now);
        Assert.Contains(speech, t => !t.Own && t.Text.Contains("lost the job"));
        Assert.Contains("stayed with you: Still with you from #lake", MindView.Reported(new[] { open }, Now));
    }

    [Fact]
    public void Same_CanBeHeldToAStricterOrLooserLine()
    {
        var earlier = new[] { "I keep thinking about my sister, moving away like that, and whether I should have said more." };
        var close = "I keep thinking about my sister moving away, and what I should have said to her then.";
        var overlap = TakingStock.Overlap(close, earlier[0]);
        Assert.InRange(overlap, 0.3, 0.95);
        Assert.True(Mulling.Same(close, earlier, overlap - 0.05));
        Assert.False(Mulling.Same(close, earlier, overlap + 0.05));
    }
}
