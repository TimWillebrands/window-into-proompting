using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Moq;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.Services.Streaming;
using PartyTown.World.Mind;

namespace BackendTest;

public class SpeakingSessionTest
{
    private static SelfView MakeParticipant(string name) =>
        new(Guid.NewGuid(), name, DriverKind.LLM, $"Test bio for {name}", $"You are {name}.", 0.5, 0.5);

    private static ParticipantView AsView(SelfView s) => new(s.Id, s.Name, s.Driver);

    private static Mock<ILlmRouterGrain> RouterFor(Mock<ILlmEndpointGrain> endpoint)
    {
        var router = new Mock<ILlmRouterGrain>();
        router
            .Setup(r => r.RouteAsync(It.IsAny<JobComplexity>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(endpoint.Object);
        return router;
    }

    private static Mock<ILlmEndpointGrain> EndpointWith(
        IEnumerable<LlmGenerationEvent> chunks)
    {
        var chunkList = chunks.ToList();
        var endpoint = new Mock<ILlmEndpointGrain>();
        endpoint
            .Setup(e => e.GenerateAsync(It.IsAny<LlmGenerationJob>(), It.IsAny<CancellationToken>()))
            .Returns<LlmGenerationJob, CancellationToken>((_, ct) => Emit(chunkList, ct));
        return endpoint;
    }

    private static async IAsyncEnumerable<LlmGenerationEvent> Emit(
        IEnumerable<LlmGenerationEvent> chunks,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        foreach (var chunk in chunks)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return chunk;
        }
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_AccumulatesContentAndReasoningSeparately()
    {
        var chunks = new[]
        {
            new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, "Hello"),
            new LlmGenerationEvent(LlmGenerationEvent.ReasoningChunk, "because reasons"),
            new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, " world"),
        };

        var endpoint = EndpointWith(chunks);
        var persona = MakeParticipant("Alice");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var result = await session.GenerateResponseOnlyAsync(
            persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None);

        Assert.Equal("Hello world", result.Message);
        Assert.Equal("because reasons", result.Reasoning);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_InvokesOnEventForEachChunkThenDone()
    {
        var chunks = new[]
        {
            new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, "A"),
            new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, "B"),
            new LlmGenerationEvent(LlmGenerationEvent.ReasoningChunk, "R"),
        };

        var endpoint = EndpointWith(chunks);
        var persona = MakeParticipant("Bob");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var events = new List<(string type, string data, bool done)>();
        await session.GenerateResponseOnlyAsync(
            persona, [],
            (type, data, done) => { events.Add((type, data, done)); return Task.CompletedTask; },
            CancellationToken.None);

        Assert.Equal(4, events.Count);
        Assert.All(events.Take(3), e => Assert.False(e.done));
        var terminal = events[^1];
        Assert.True(terminal.done);
        Assert.Equal(MessageStreamEvent.GenerationComplete, terminal.type);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_EmptyStream_StillFiresTerminalEvent()
    {
        var endpoint = EndpointWith([]);
        var persona = MakeParticipant("Charlie");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var events = new List<(string type, string data, bool done)>();
        var result = await session.GenerateResponseOnlyAsync(
            persona, [],
            (type, data, done) => { events.Add((type, data, done)); return Task.CompletedTask; },
            CancellationToken.None);

        var terminal = Assert.Single(events);
        Assert.True(terminal.done);
        Assert.Equal(string.Empty, result.Message);
        Assert.Equal(string.Empty, result.Reasoning);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_CancelledToken_ThrowsOperationCancelledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var endpoint = EndpointWith([
            new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, "unreachable"),
        ]);
        var persona = MakeParticipant("Dana");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var events = new List<(string, string, bool)>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            session.GenerateResponseOnlyAsync(
                persona, [],
                (t, d, done) => { events.Add((t, d, done)); return Task.CompletedTask; },
                cts.Token));

        Assert.Empty(events);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_CancelledMidStream_StopsAfterCancelPoint()
    {
        using var cts = new CancellationTokenSource();

        var endpoint = new Mock<ILlmEndpointGrain>();
        endpoint
            .Setup(e => e.GenerateAsync(It.IsAny<LlmGenerationJob>(), It.IsAny<CancellationToken>()))
            .Returns<LlmGenerationJob, CancellationToken>((_, ct) => TwoChunksThenCancel(cts, ct));

        var persona = MakeParticipant("Eve");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var events = new List<(string, string, bool)>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            session.GenerateResponseOnlyAsync(
                persona, [],
                (t, d, done) => { events.Add((t, d, done)); return Task.CompletedTask; },
                cts.Token));

        Assert.Single(events);
        Assert.Equal("first", events[0].Item2);
    }

    private static async IAsyncEnumerable<LlmGenerationEvent> TwoChunksThenCancel(
        CancellationTokenSource cts,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        yield return new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, "first");
        await Task.Yield();
        cts.Cancel();
        ct.ThrowIfCancellationRequested();
        yield return new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, "second");
    }

    private static (Mock<ILlmEndpointGrain> endpoint, Func<LlmGenerationJob?> getJob) CapturingEndpoint()
    {
        LlmGenerationJob? captured = null;
        var endpoint = new Mock<ILlmEndpointGrain>();
        endpoint
            .Setup(e => e.GenerateAsync(It.IsAny<LlmGenerationJob>(), It.IsAny<CancellationToken>()))
            .Returns<LlmGenerationJob, CancellationToken>((job, ct) =>
            {
                captured = job;
                return Emit([], ct);
            });
        return (endpoint, () => captured);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_WithMemoryToReference_RendersMemoryBlockAtRecencyPosition()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Eiko");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(
            persona, [],
            (_, _, _) => Task.CompletedTask,
            CancellationToken.None,
            turnInstruction: null,
            memoryToReference: "you watched Denise pivot toward CTO ambition");

        var systemContent = getJob()!.Messages[0].Content;
        Assert.Contains("# A memory surfacing for you", systemContent);
        Assert.Contains("you watched Denise pivot toward CTO ambition", systemContent);

        var styleIdx = systemContent.IndexOf("# Style", StringComparison.Ordinal);
        var memoryIdx = systemContent.IndexOf("# A memory surfacing for you", StringComparison.Ordinal);
        Assert.True(styleIdx >= 0, "Expected # Style block in system prompt");
        Assert.True(memoryIdx > styleIdx,
            $"Expected memory block after # Style (recency position). style={styleIdx}, memory={memoryIdx}");
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_NullMemoryToReference_OmitsMemoryBlock()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Eiko");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(
            persona, [],
            (_, _, _) => Task.CompletedTask,
            CancellationToken.None,
            turnInstruction: null,
            memoryToReference: null);

        var systemContent = getJob()!.Messages[0].Content;
        Assert.DoesNotContain("# A memory surfacing for you", systemContent);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_WhitespaceMemoryToReference_OmitsMemoryBlock()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Eiko");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(
            persona, [],
            (_, _, _) => Task.CompletedTask,
            CancellationToken.None,
            turnInstruction: null,
            memoryToReference: "  \n  ");

        var systemContent = getJob()!.Messages[0].Content;
        Assert.DoesNotContain("# A memory surfacing for you", systemContent);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_BioOnly_RendersBioAsIdentity()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = new SelfView(Guid.NewGuid(), "Vlad", DriverKind.LLM,
            Bio: "A centuries-old vampire, world-weary and dry.",
            SystemPrompt: null, Chattiness: 0.2, Impulsivity: 0.3);
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(
            persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None);

        Assert.Contains("A centuries-old vampire, world-weary and dry.", getJob()!.Messages[0].Content);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_BioAndSystemPrompt_RendersBoth()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = new SelfView(Guid.NewGuid(), "Vlad", DriverKind.LLM,
            Bio: "A centuries-old vampire.",
            SystemPrompt: "Speak in short, dry sentences.", Chattiness: 0.2, Impulsivity: 0.3);
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(
            persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None);

        var systemContent = getJob()!.Messages[0].Content;
        Assert.Contains("A centuries-old vampire.", systemContent);
        Assert.Contains("Speak in short, dry sentences.", systemContent);
        Assert.True(
            systemContent.IndexOf("A centuries-old vampire.", StringComparison.Ordinal) <
            systemContent.IndexOf("Speak in short, dry sentences.", StringComparison.Ordinal),
            "Expected Bio before SystemPrompt in the identity block");
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_ALifeLinesFeelingAndIntent_RenderInGuidance()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(
            persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            turnInstruction: "Congrats on the bakery.",
            feeling: "Fifteen years, gone like that — that's actually huge.");

        var guidance = getJob()!.Messages[^1];
        Assert.Equal("system", guidance.Role);
        Assert.Contains("Fifteen years, gone like that", guidance.Content);
        Assert.Contains("Congrats on the bakery.", guidance.Content);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_WithPickedMemory_RestatesMemoryInGuidance()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(
            persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            turnInstruction: "Say hi.",
            memoryToReference: "Denise announced she is opening a bakery called Rise & Grind.");

        var guidance = getJob()!.Messages[^1];
        Assert.Equal("system", guidance.Role);
        Assert.Contains("Rise & Grind", guidance.Content);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_MemorySubjectPresent_RendersAddressCueInBlockAndGuidance()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var vlad = MakeParticipant("Vlad");
        var denise = MakeParticipant("Denise");
        var session = new SpeakingSession(
            RouterFor(endpoint).Object, new ParticipantView[] { AsView(vlad), AsView(denise) });

        await session.GenerateResponseOnlyAsync(
            vlad, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            turnInstruction: "Say hi.",
            memoryToReference: "Denise announced she is opening a bakery called Rise & Grind.");

        var systemContent = getJob()!.Messages[0].Content;
        Assert.Contains("Denise is here in the room with you", systemContent);

        var guidance = getJob()!.Messages[^1];
        Assert.Contains("Denise is right here in the room", guidance.Content);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_MemorySubjectAbsent_OmitsAddressCue()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var vlad = MakeParticipant("Vlad");
        var hana = MakeParticipant("Hana");
        var session = new SpeakingSession(
            RouterFor(endpoint).Object, new ParticipantView[] { AsView(vlad), AsView(hana) });

        await session.GenerateResponseOnlyAsync(
            vlad, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            turnInstruction: "Say hi.",
            memoryToReference: "Denise announced she is opening a bakery called Rise & Grind.");

        var systemContent = getJob()!.Messages[0].Content;
        Assert.DoesNotContain("here in the room", systemContent);
        Assert.DoesNotContain("here in the room", getJob()!.Messages[^1].Content);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_MemoryNamesSelfOnly_OmitsAddressCue()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var vlad = MakeParticipant("Vlad");
        var hana = MakeParticipant("Hana");
        var session = new SpeakingSession(
            RouterFor(endpoint).Object, new ParticipantView[] { AsView(vlad), AsView(hana) });

        await session.GenerateResponseOnlyAsync(
            vlad, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            turnInstruction: "Say hi.",
            memoryToReference: "You were invited for coffee Thursday; Vlad rarely leaves the castle.");

        Assert.DoesNotContain("here in the room", getJob()!.Messages[0].Content);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_NoHandoffFields_GuidanceCarriesLengthCueThenOnlyTheLine()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(
            persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None);

        var job = getJob()!;
        Assert.Equal(2, job.Messages.Count);
        Assert.StartsWith("Length:", job.Messages[1].Content);
        Assert.EndsWith(SpeakingSession.OnlyTheLine("Vlad", false), job.Messages[1].Content);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_Guidance_EndsOnOnlyTheLine_AndNeverCallsTheIntentADraft()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Yusuf Halloran");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(
            persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            turnInstruction: "Tell Anne the dunes bit made me laugh.", avoidWords: new[] { "ferry" });

        var guidance = getJob()!.Messages[^1].Content;
        Assert.DoesNotContain("Draft", guidance);
        Assert.Contains("Tell Anne the dunes bit made me laugh.", guidance);
        Assert.EndsWith("no summary of what others said.", guidance);
        Assert.Contains("what Yusuf sends", guidance);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GenerateResponseOnlyAsync_ALineTheyStart_IsNotAnswerToTheLastMessage(bool inPerson)
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Mara");
        var sanne = new ParticipantView(Guid.NewGuid(), "Sanne", DriverKind.User);
        var session = new SpeakingSession(RouterFor(endpoint).Object, new[] { AsView(persona), sanne });
        var history = new[] { new ChatMessage { MessageId = 1, SenderId = sanne.Id, SenderType = "user", Content = "zondag kom ik misschien even langs" } };

        await session.GenerateResponseOnlyAsync(persona, history, (_, _, _) => Task.CompletedTask, CancellationToken.None,
            turnInstruction: "Ask Sanne whether she still wants to come by on Sunday.", inPerson: inPerson, opening: true);

        var guidance = getJob()!.Messages[^1].Content;
        Assert.StartsWith(SpeakingSession.Opening(inPerson), guidance);
        Assert.EndsWith(SpeakingSession.OnlyTheLine("Mara", inPerson, opening: true), guidance);
        Assert.Contains("Now write only what Mara", guidance);
        Assert.DoesNotContain("reply", guidance);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_AReply_StaysAsItWas()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Mara");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None);

        var guidance = getJob()!.Messages[^1].Content;
        Assert.DoesNotContain("Nobody just", guidance);
        Assert.EndsWith("Now reply with only what Mara sends, word for word: no plan, no notes on length, language or wording, no summary of what others said.", guidance);
    }

    [Theory]
    [InlineData("[ERROR: Can't parse response]", "")]
    [InlineData("Lena asks in Dutch whether I've eaten. Reply in English, short, under 12 words, avoid stale words and \"boat, foam, ferry, real\". I'm tired, cold toast earlier, so admit that lightly.\n\nnothing but cold toast, and that was a crime too",
        "nothing but cold toast, and that was a crime too")]
    public async Task GenerateResponseOnlyAsync_NeverReturnsAPlaceholderOrANoteAsTheLine(string raw, string expected)
    {
        var persona = MakeParticipant("Yusuf Halloran");
        var endpoint = EndpointWith(new[] { new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, raw) });
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var result = await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None);

        Assert.Equal(expected, result.Message);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_NoCharacterVoiceProvider_FallsBackToGeneral()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var router = new Mock<ILlmRouterGrain>();
        router
            .Setup(r => r.RouteAsync(JobComplexity.CharacterVoice, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("No model-providers available for job complexity CharacterVoice"));
        router
            .Setup(r => r.RouteAsync(JobComplexity.General, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(endpoint.Object);

        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(router.Object, new ParticipantView[] { AsView(persona) });

        var result = await session.GenerateResponseOnlyAsync(
            persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(JobComplexity.General, getJob()!.JobComplexity);
        router.Verify(r => r.RouteAsync(JobComplexity.CharacterVoice, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Once);
        router.Verify(r => r.RouteAsync(JobComplexity.General, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_RouterThrows_ExceptionBubblesUp()
    {
        var router = new Mock<ILlmRouterGrain>();
        router
            .Setup(r => r.RouteAsync(It.IsAny<JobComplexity>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("no endpoints available"));

        var persona = MakeParticipant("Frank");
        var session = new SpeakingSession(router.Object, new ParticipantView[] { AsView(persona) });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.GenerateResponseOnlyAsync(
                persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None));
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_DropsEmptyMessages_SoNoPhantomSenderReachesTheModel()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Denise");
        var anne = MakeParticipant("Anne");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new[] { AsView(persona), AsView(anne) });
        var history = new List<ChatMessage>
        {
            new() { MessageId = 1, SenderId = Guid.NewGuid(), SenderType = "persona", Content = "" },
            new() { MessageId = 2, SenderId = anne.Id, SenderType = "persona", Content = "Lentils at mine later?" },
            new() { MessageId = 3, SenderId = persona.Id, SenderType = "persona", Content = "   " },
        };

        await session.GenerateResponseOnlyAsync(persona, history, (_, _, _) => Task.CompletedTask, CancellationToken.None);

        var messages = getJob()!.Messages;
        Assert.DoesNotContain(messages, m => m.Content.Contains("sender=\"Unknown\""));
        Assert.DoesNotContain(messages, m => m.Role == "assistant" && string.IsNullOrWhiteSpace(m.Content));
        Assert.Single(messages, m => m.Role == "user");
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_InPerson_TalksOutLoud_AndPeopleAreJustPeople()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Vlad");
        var stranger = new ParticipantView(Guid.NewGuid(), "Medevortius", DriverKind.User);
        var session = new SpeakingSession(RouterFor(endpoint).Object, new[] { AsView(persona), stranger });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None, inPerson: true);

        var system = getJob()!.Messages[0].Content;
        Assert.Contains("You're here in person, talking out loud", system);
        Assert.DoesNotContain("chat app", system);
        Assert.Contains("- Medevortius\n", system);
        Assert.DoesNotContain("(human)", system);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_InAChat_StillTypes()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new[] { AsView(persona), new ParticipantView(Guid.NewGuid(), "Tim", DriverKind.User) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None);

        var system = getJob()!.Messages[0].Content;
        Assert.Contains("typing in a chat app", system);
        Assert.Contains("- Tim\n", system);
        Assert.DoesNotContain("(human)", system);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_APassOnOffer_IsTheLastWordOfTheGuidance()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None, pass: Passing.Cue);

        Assert.EndsWith(Passing.Cue, getJob()!.Messages[^1].Content);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_NoPassOnOffer_NoCue()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None);

        Assert.DoesNotContain("(pass)", getJob()!.Messages[^1].Content);
    }

    [Theory]
    [InlineData("(Pass).", true, true, null)]
    [InlineData("(pass)", false, true, null)]
    [InlineData("pass", true, false, "pass")]
    [InlineData("Sure (pass)", true, false, "Sure")]
    [InlineData("Math (passed), physics was harder.", false, false, "Math (passed), physics was harder.")]
    public async Task GenerateResponseOnlyAsync_OnlyTheWholeMarkIsAPass(string written, bool offered, bool passed, string? line)
    {
        var endpoint = EndpointWith(new[] { new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, written) });
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var result = await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None, pass: offered ? Passing.Cue : null);

        Assert.Equal(passed, result.Passed);
        Assert.Equal(line, result.Message);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_ARepairHint_SaysWhatTheyMissed()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            repair: new RepairHint(7, "Mira", "wait, it's cancelled"));

        Assert.Contains("Just before you spoke, Mira said: \"wait, it's cancelled\". You hadn't seen it when you wrote your last line; pick it up if that's natural.", getJob()!.Messages[^1].Content);
    }

    private static (Mock<ILlmEndpointGrain> endpoint, Func<LlmGenerationJob?> getJob) Scripted(string content)
    {
        LlmGenerationJob? captured = null;
        var endpoint = new Mock<ILlmEndpointGrain>();
        endpoint
            .Setup(e => e.GenerateAsync(It.IsAny<LlmGenerationJob>(), It.IsAny<CancellationToken>()))
            .Returns<LlmGenerationJob, CancellationToken>((job, ct) =>
            {
                captured = job;
                return Emit(new[] { new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, content) }, ct);
            });
        return (endpoint, () => captured);
    }

    private sealed class Heard : ILogger
    {
        public readonly List<string> Lines = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add($"{logLevel}: {formatter(state, exception)}");
    }

    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static long Ago(double minutes) => Now.AddMinutes(-minutes).ToUnixTimeMilliseconds();

    private static readonly MindTurn[] SomeMind = { new(Ago(30), false, "<aside at=\"x\">quiet day</aside>") };

    [Fact]
    public async Task GenerateResponseOnlyAsync_WithMindTurns_TheMessagesAreTheWovenSequence()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var vlad = MakeParticipant("Vlad");
        var sanne = new ParticipantView(Guid.NewGuid(), "Sanne", DriverKind.User);
        var session = new SpeakingSession(RouterFor(endpoint).Object, new[] { AsView(vlad), sanne });
        var history = new[]
        {
            new ChatMessage { MessageId = 1, SenderId = sanne.Id, SenderType = "user", Content = "how was the market?", SendAt = Ago(20) },
            new ChatMessage { MessageId = 2, SenderId = vlad.Id, SenderType = "assistant", Content = "busy", SendAt = Ago(10) },
            new ChatMessage { MessageId = 3, SenderId = sanne.Id, SenderType = "user", Content = "and the fish?", SendAt = Ago(5) },
        };
        var turns = new[]
        {
            new MindTurn(Ago(30), false, "<did at=\"x\">walks to the market</did>"),
            new MindTurn(Ago(12), false, "<aside at=\"y\">don't mention the fish</aside>"),
            new MindTurn(Ago(7), false, "<came-to-mind at=\"y\">the fish was off</came-to-mind>"),
            new MindTurn(Ago(1), false, "<aside at=\"z\">she knows</aside>"),
        };

        await session.GenerateResponseOnlyAsync(vlad, history, (_, _, _) => Task.CompletedTask, CancellationToken.None, mind: turns);

        var messages = getJob()!.Messages;
        Assert.Equal(new[] { "system", "user", "user", "user", "assistant", "user", "user", "user", "system" }, messages.Select(m => m.Role));
        Assert.Equal("<did at=\"x\">walks to the market</did>", messages[1].Content);
        Assert.Contains("how was the market?", messages[2].Content);
        Assert.Equal("<aside at=\"y\">don't mention the fish</aside>", messages[3].Content);
        Assert.Equal("busy", messages[4].Content);
        Assert.Equal(vlad.Id.ToString(), messages[4].Name);
        Assert.Equal("<came-to-mind at=\"y\">the fish was off</came-to-mind>", messages[5].Content);
        Assert.Contains("and the fish?", messages[6].Content);
        Assert.Equal("<aside at=\"z\">she knows</aside>", messages[7].Content);
        Assert.DoesNotContain(messages, m => m.Role == "assistant" && m.Content.Contains("<aside"));
    }

    [Theory]
    [InlineData(1.0, true, true)]
    [InlineData(null, true, false)]
    [InlineData(1.0, false, false)]
    public async Task GenerateResponseOnlyAsync_TheMindsThreeGuidanceCases(double? gravity, bool withMind, bool invited)
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            gravity: gravity, mind: withMind ? SomeMind : Array.Empty<MindTurn>());

        var guidance = getJob()!.Messages[^1].Content;
        Assert.Equal(withMind, guidance.Contains(MindSpeech.InTheirHead("Vlad")));
        Assert.Equal(invited, BackendTest.Infrastructure.Invited.Angles(guidance, "Vlad").Count == 1);
        Assert.Equal(withMind && !invited, guidance.Contains(MindSpeech.LineOnly));
        if (withMind && !invited) Assert.EndsWith(MindSpeech.LineOnly, guidance);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_ALineClaudeDeclines_IsDeclined_AndTheRoomSeesNoError()
    {
        var endpoint = new Mock<ILlmEndpointGrain>();
        endpoint
            .Setup(e => e.GenerateAsync(It.IsAny<LlmGenerationJob>(), It.IsAny<CancellationToken>()))
            .Returns<LlmGenerationJob, CancellationToken>((_, ct) =>
                Emit(new[] { new LlmGenerationEvent(LlmGenerationEvent.GenerationError, "refusal (reasoning_extraction)") }, ct));
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });
        var seen = new List<string>();

        var result = await session.GenerateResponseOnlyAsync(persona, [], (type, _, _) => { seen.Add(type); return Task.CompletedTask; },
            CancellationToken.None, mind: SomeMind);

        Assert.True(result.Declined);
        Assert.True(string.IsNullOrWhiteSpace(result.Message));
        Assert.DoesNotContain(LlmGenerationEvent.GenerationError, seen);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_ALineClaudeDeclinesHalfway_IsDeclined_AndTheHalfIsNotTheLine()
    {
        var endpoint = new Mock<ILlmEndpointGrain>();
        endpoint
            .Setup(e => e.GenerateAsync(It.IsAny<LlmGenerationJob>(), It.IsAny<CancellationToken>()))
            .Returns<LlmGenerationJob, CancellationToken>((_, ct) => Emit(new[]
            {
                new LlmGenerationEvent(LlmGenerationEvent.ContentChunk, "<aside>careful now</aside>Well, the thing is"),
                new LlmGenerationEvent(LlmGenerationEvent.GenerationError, "refusal"),
            }, ct));
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var result = await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            gravity: 1.0, mind: SomeMind);

        Assert.True(result.Declined);
        Assert.Null(result.Message);
        Assert.Null(result.Aside);
        Assert.False(result.OnlyThought);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_AnotherStreamError_IsNotDeclined_AndIsPassedOn()
    {
        var endpoint = new Mock<ILlmEndpointGrain>();
        endpoint
            .Setup(e => e.GenerateAsync(It.IsAny<LlmGenerationJob>(), It.IsAny<CancellationToken>()))
            .Returns<LlmGenerationJob, CancellationToken>((_, ct) =>
                Emit(new[] { new LlmGenerationEvent(LlmGenerationEvent.GenerationError, "max_tokens") }, ct));
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });
        var seen = new List<string>();

        var result = await session.GenerateResponseOnlyAsync(persona, [], (type, _, _) => { seen.Add(type); return Task.CompletedTask; },
            CancellationToken.None, mind: SomeMind);

        Assert.False(result.Declined);
        Assert.Contains(LlmGenerationEvent.GenerationError, seen);
    }

    [Theory]
    [InlineData(null, JobComplexity.CharacterVoice)]
    [InlineData("Something in this lands on a sore place in you.", JobComplexity.CharacterDepth)]
    public async Task GenerateResponseOnlyAsync_ALineSomethingPressesOn_GoesToTheDepthTierFirst(string? stirred, JobComplexity expected)
    {
        var (endpoint, _) = CapturingEndpoint();
        var router = RouterFor(endpoint);
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(router.Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None, mind: SomeMind, stirred: stirred);

        router.Verify(r => r.RouteAsync(expected, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Once);
        router.Verify(r => r.RouteAsync(It.IsAny<JobComplexity>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_WithoutADepthModel_TheVoiceModelWritesIt()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var router = RouterFor(endpoint);
        router.Setup(r => r.RouteAsync(JobComplexity.CharacterDepth, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("No model-providers available for job complexity CharacterDepth"));
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(router.Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None, mind: SomeMind, stirred: "It lands.");

        Assert.Equal(JobComplexity.CharacterVoice, getJob()!.JobComplexity);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_AnInvitedThought_IsTheAside_AndNotInTheMessage()
    {
        var (endpoint, _) = Scripted("<aside>she means it, I think</aside>\n\nThen I'm in.");
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var result = await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            gravity: 1.0, mind: SomeMind);

        Assert.Equal(UtteranceRhythm.Length.Full, result.Length);
        Assert.Equal("she means it, I think", result.Aside);
        Assert.Equal(string.Empty, result.Reasoning);
        Assert.Equal("Then I'm in.", result.Message);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_AnUninvitedThought_IsDroppedAndLogged()
    {
        var (endpoint, _) = Scripted("<aside>she means it</aside>Then I'm in.");
        var persona = MakeParticipant("Vlad");
        var log = new Heard();
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) }, log);

        var result = await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            mind: SomeMind);

        Assert.Null(result.Aside);
        Assert.Equal(string.Empty, result.Reasoning);
        Assert.Equal("Then I'm in.", result.Message);
        Assert.Contains(log.Lines, l => l.StartsWith("Information: Aside Vlad uninvited, dropped", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_AThoughtThenAPass_IsAPass()
    {
        var (endpoint, _) = Scripted("<aside>not my fight</aside> (pass)");
        var persona = MakeParticipant("Vlad");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        var result = await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            pass: Passing.Cue, mind: SomeMind);

        Assert.True(result.Passed);
        Assert.Null(result.Message);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task GenerateResponseOnlyAsync_AnIntentThatIsTheirOwnLastThought_IsNotSaidAgain(bool theirs, bool said)
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Mara");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            turnInstruction: "Ask whether Sunday still stands.", feeling: "restless", opening: true,
            mind: SomeMind, intentIsTheirs: theirs);

        var guidance = getJob()!.Messages[^1].Content;
        Assert.StartsWith(SpeakingSession.Opening(false), guidance);
        Assert.Equal(said, guidance.Contains("What you mean to get across: Ask whether Sunday still stands."));
        Assert.Equal(said, guidance.Contains("How this moment hits you: restless"));
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_WithoutMindTurns_TheIntentStaysEvenIfFlagged()
    {
        var (endpoint, getJob) = CapturingEndpoint();
        var persona = MakeParticipant("Mara");
        var session = new SpeakingSession(RouterFor(endpoint).Object, new ParticipantView[] { AsView(persona) });

        await session.GenerateResponseOnlyAsync(persona, [], (_, _, _) => Task.CompletedTask, CancellationToken.None,
            turnInstruction: "Ask whether Sunday still stands.", mind: Array.Empty<MindTurn>(), intentIsTheirs: true);

        Assert.Contains("What you mean to get across", getJob()!.Messages[^1].Content);
    }

    [Fact]
    public void IntentIsOwn_OnlyTheirFreshLastThought_InTheTurnsTheyGet()
    {
        var thought = MindEntries.Thought("she might have forgotten", "Ask whether Sunday still stands.", false, Ago(1));
        var mind = new MindSnapshot { Entries = new List<MindEntry> { thought } };
        var room = Guid.NewGuid();
        var turns = MindView.Speech(mind, room, null, Now);
        var hidden = new MindSnapshot { Entries = new List<MindEntry> { thought with { Declined = true } } };
        var stale = new MindSnapshot { Entries = new List<MindEntry> { thought with { Ts = Ago(3) } } };

        Assert.True(MindSpeech.IntentIsOwn(mind, turns, "  Ask whether Sunday still stands. ", Now));
        Assert.False(MindSpeech.IntentIsOwn(mind, turns, "Ask about the bakery.", Now));
        Assert.False(MindSpeech.IntentIsOwn(mind, turns, null, Now));
        Assert.False(MindSpeech.IntentIsOwn(hidden, MindView.Speech(hidden, room, null, Now), "Ask whether Sunday still stands.", Now));
        Assert.False(MindSpeech.IntentIsOwn(stale, MindView.Speech(stale, room, null, Now), "Ask whether Sunday still stands.", Now));
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_WithoutMindTurns_TheMessagesAreTodays()
    {
        var persona = MakeParticipant("Vlad");
        var sanne = new ParticipantView(Guid.NewGuid(), "Sanne", DriverKind.User);
        var history = new[]
        {
            new ChatMessage { MessageId = 1, SenderId = sanne.Id, SenderType = "user", Content = "hoi", SendAt = Ago(5) },
            new ChatMessage { MessageId = 2, SenderId = persona.Id, SenderType = "assistant", Content = "hey", SendAt = Ago(4) },
        };

        async Task<(IReadOnlyList<LlmChatMessage> Messages, SpeakingResult Result)> Ask(IReadOnlyList<MindTurn>? mind, bool passArgument)
        {
            var (endpoint, getJob) = Scripted("<aside>hm</aside> fine");
            var session = new SpeakingSession(RouterFor(endpoint).Object, new[] { AsView(persona), sanne });
            var result = passArgument
                ? await session.GenerateResponseOnlyAsync(persona, history, (_, _, _) => Task.CompletedTask, CancellationToken.None,
                    turnInstruction: "Say hi.", feeling: "fine", gravity: 1.0, mind: mind, intentIsTheirs: true)
                : await session.GenerateResponseOnlyAsync(persona, history, (_, _, _) => Task.CompletedTask, CancellationToken.None,
                    turnInstruction: "Say hi.", feeling: "fine", gravity: 1.0);
            return (getJob()!.Messages, result);
        }

        var today = await Ask(null, passArgument: false);
        var off = await Ask(null, passArgument: true);
        var empty = await Ask(Array.Empty<MindTurn>(), passArgument: true);

        Assert.Equal(today.Messages, off.Messages);
        Assert.Equal(today.Messages, empty.Messages);
        Assert.Equal("<aside>hm</aside> fine", today.Result.Message);
        Assert.Equal(today.Result, off.Result);
        Assert.Equal("fine", empty.Result.Message);
    }

    [Fact]
    public async Task GenerateResponseOnlyAsync_SomeoneWhoSpokeAndLeft_KeepsTheirName()
    {
        var persona = MakeParticipant("Anne");
        var vlad = new ParticipantView(Guid.NewGuid(), "Vlad", DriverKind.LLM);
        var ines = Guid.NewGuid();
        var history = new[]
        {
            new ChatMessage { MessageId = 1, SenderId = ines, Content = "ik ga voor de bacalhau", SendAt = Ago(9) },
            new ChatMessage { MessageId = 2, SenderId = vlad.Id, Content = "iets simpels voor mij", SendAt = Ago(8) },
        };

        async Task<string> Prompt(IReadOnlyDictionary<Guid, string>? gone)
        {
            var (endpoint, getJob) = CapturingEndpoint();
            var session = new SpeakingSession(RouterFor(endpoint).Object, new[] { AsView(persona), vlad }, gone: gone);
            await session.GenerateResponseOnlyAsync(persona, history, (_, _, _) => Task.CompletedTask, CancellationToken.None, inPerson: true);
            return string.Join("\n", getJob()!.Messages.Select(m => m.Content));
        }

        Assert.Equal(new[] { ines }, Speakers.Gone(history, new[] { AsView(persona), vlad }));
        Assert.Empty(Speakers.Gone(history.Skip(1), new[] { AsView(persona), vlad }));

        var named = await Prompt(new Dictionary<Guid, string> { [ines] = "Inês Moreira", [vlad.Id] = "Someone else" });
        Assert.Contains($"<message sender=\"Inês Moreira\" senderId=\"{ines}\">", named);
        Assert.Contains("<message sender=\"Vlad\"", named);
        Assert.DoesNotContain(Speakers.Unnamed, named);
        Assert.DoesNotContain("- Inês Moreira", named);

        Assert.Contains($"<message sender=\"{Speakers.Unnamed}\" senderId=\"{ines}\">", await Prompt(null));
    }
}
