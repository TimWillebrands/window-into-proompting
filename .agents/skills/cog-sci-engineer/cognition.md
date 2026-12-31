# How a Persona thinks

A Persona is not scripted: a few modelled cognitive processes decide what it notices, does, says and keeps. Each process
is an instance of Relevance Realization, and each one splits the same way: **System One weighs** (a fast call that
returns probabilities, which the code samples) and **the LLM voices** (writes the thought or the line, and may decline).
Keep that split in view in every diagram below. The diagrams show the World with the Mind on (ADR 0073). Words are
used as in `CONTEXT.md`; method names are the code's.

## State diagrams

### 1. A Persona's day

Which coarse states is a Persona in over a day, and what moves them between them? A Life turn and a reply in a room can
run at the same time; this shows the main thread of the day.

```mermaid
stateDiagram-v2
    state "Awake, between turns" as Awake
    state "In a Life turn" as Life
    state "Resting, mind wandering" as Mulling
    state "In a conversation" as Talking
    state "At a bench" as Bench
    state "Heading to bed" as ToBed
    state "Asleep" as Asleep

    [*] --> Awake
    Awake --> Life : World clock picks them
    Life --> Awake : activity recorded
    Life --> Mulling : System One picks rest, a mull is drawn
    Life --> Bench : sits down with a ticket
    Bench --> Awake : the stint ends, what came of it goes into the Mind
    Mulling --> Awake : the mull goes into the Mind
    Awake --> Talking : Reflex answers a line, or gets back to someone
    Life --> Talking : opens or joins a chat
    Talking --> Talking : their next line, no Reflex weighing
    Talking --> Awake : 3 minutes without a line of theirs
    Awake --> ToBed : night, or turned in early
    ToBed --> Asleep : in bed at Home
    Asleep --> Awake : morning, Reserves rested
    note right of Bench : one stint of up to 25 minutes, no Life turns, channel lines reach the running session
    note right of Asleep : no Life turns, every line slept through, Consolidation runs on falling asleep
```

Code: `backend/World/Places/PlacesGrain.cs` (`SleepCycleAsync`), `backend/World/WorldClockGrain.cs` (`PickPersonaAsync`), `backend/World/Reflex/PersonaReflexGrain.cs` (Focus), `backend/World/Work/Cdu/TrackerGrain.cs` (the bench)

### 2. One Life turn

What happens between the World clock choosing a Persona and the activity it records? Only the states marked LLM voice;
every choice is System One's.

```mermaid
stateDiagram-v2
    state "Perceive every App, Recall, Body" as Perceive
    state "System One weighs the menu" as Weigh
    state Pick <<choice>>
    state RestTurn <<choice>>
    state "Take stock, LLM free text" as Stock
    state "Mull, LLM free text" as Mull
    state "Look, the App shows it" as Look
    state "Voice the pick, LLM" as Voice
    state "Thought better of it" as Declined
    state "App acts" as Act
    state "Fizzle" as Fizzle
    state "Error" as Error
    state "Recorded by the clock" as Recorded

    [*] --> Perceive : World clock picks them
    Perceive --> Weigh
    Weigh --> Stock : Grip lost, drawn
    Weigh --> Pick : sample a pick
    Stock --> Recorded : upshot kept
    Stock --> Pick : call failed
    Pick --> RestTurn : option 0, rest
    Pick --> Look : a Look
    Pick --> Voice : an Affordance
    RestTurn --> Mull : mull drawn
    RestTurn --> Recorded : taking it easy
    Mull --> Recorded : lost in thought, or plain rest when it came to nothing
    Look --> Perceive : look recorded, choose again
    Voice --> Declined : decline is true
    Voice --> Act : Mind notes thought and intent
    Declined --> Recorded
    Act --> Recorded : outcome
    Act --> Fizzle : App returns nothing
    Act --> Error : App throws
    Fizzle --> Recorded
    Error --> Recorded
    Recorded --> [*] : Mind notes the deed, rest may fold
    note right of Weigh : one System One call asks next, Lack, Grip, Arena fit and what weighs on them
```

Code: `backend/World/PersonaLifeGrain.cs` (`LiveAsync`, `LiveCoreAsync`, `ActOnAsync`, `TakeStockAsync`, `MullAsync`), `backend/World/Self/TakingStock.cs`, `backend/World/Mind/Mulling.cs`, `docs/adr/0073-one-mind.md`

### 3. One message reaching a Persona

A line lands in a Room the Persona is in: what do they do about it? Urge is plain math, Reflex and Gravity are System
One, only Speaking is the LLM. The Gravity call also weighs Letting on: whether the moment presses on what they carry.

```mermaid
stateDiagram-v2
    state "Urge pre-filter, math" as Urge
    state "Reflex, System One picks an option" as Reflex
    state "Reply lag" as Lag
    state "Holding an Intention" as Holding
    state "Gravity call, System One" as Weighing
    state "Speaking, LLM voice" as Speaking
    state "Spoke" as Spoke
    state "Declined" as Declined
    state "Interrupted, an emote instead" as Interrupted
    state "Not taken" as Skipped
    state "Moves away" as Moves

    [*] --> Urge : a line lands
    Urge --> Skipped : urge too low, or DM cap
    Urge --> Reflex
    Reflex --> Lag : now or speak, or mid-conversation
    Reflex --> Skipped : listen, leave, or not noticed
    Reflex --> Holding : brief or soon
    Reflex --> Moves : move, said in person
    Lag --> Skipped : a newer line, read on
    Lag --> Weighing
    Holding --> Holding : their next line renews it
    Holding --> Weighing : at a breakpoint, gets back
    Holding --> [*] : forgotten after 6 hours
    Weighing --> Declined : asleep, or a new line cancels it
    Weighing --> Speaking
    Speaking --> Declined : writes the pass mark, where offered
    Speaking --> Interrupted : a new line pulls harder, before 80 tokens
    Speaking --> Speaking : a new line, carries on, repair hint kept
    Speaking --> Speaking : only a thought came, asked again
    Speaking --> Spoke : line sent
    Spoke --> [*] : Mind, Reflex, follow-through and what the line held back noted
    Skipped --> [*]
    Declined --> [*]
    Interrupted --> [*]
    Moves --> [*]
    note right of Reflex : DM or named line now, brief, soon, leave. Group line speak, listen. In person speak, listen, move
    note left of Speaking : when Gravity draws the longest line or something they carry is pressed, the voice thinks first, kept as an Aside
    note right of Weighing : gravity, which memory, and Letting on. Does it cross a want, or press on their Knot or an Unsaid, shown or covered
```

Code: `backend/Services/ResponsePipeline/ResponsePipeline.cs` (`HandleAsync`, `TurnAsync`), `backend/World/Reflex/PersonaReflexGrain.cs` with `ReflexWeighing.cs`, `backend/Services/ResponsePipeline/RaceTrigger.cs`, `backend/World/Self/LettingOn.cs`

### 4. A Mind entry's life

What becomes of one thing noted in the Mind: who may see it, and when is it folded into the Gist or dropped? A gap of
4 hours between entries starts a new stretch.

```mermaid
stateDiagram-v2
    state "Noted" as Noted
    state "Open, any View may show it" as Open
    state "Privy, a memory that came to mind" as Privy
    state Fold <<choice>>
    state "Folded into the Gist" as Gist
    state "Dropped" as Dropped

    [*] --> Noted : a call notes it, clipped
    Noted --> [*] : key already seen, or body unchanged
    Noted --> Open : a thought, a deed, a line, what stayed, whoever was in the room
    Noted --> Privy : recalled while speaking
    Open --> Open : shown in Speech, Life and Mull Views
    Privy --> Privy : shown to no later call
    Open --> Fold : rest, and 50 entries or a 4 hour gap
    Privy --> Fold : rest, and 50 entries or a 4 hour gap
    Open --> Fold : any turn, 90 entries
    Fold --> Gist : open entry
    Fold --> Dropped : Privy entry
    Open --> Dropped : over 120, the oldest
    Privy --> Dropped : over 120, the oldest
    Gist --> [*]
    Dropped --> [*]
    note right of Gist : the newest 20 never fold, and a failed gist call removes nothing until 90
    note left of Open : Views show the last 12 hours only, the latest mull is System One's Tail for 3 hours
```

Code: `backend/World/Mind/Mind.cs` (`MindRules`), `backend/World/Mind/Minds.cs` (`TidyAsync`), `docs/adr/0073-one-mind.md`

## Sequence diagrams

### 5. Someone sends a DM and the Persona answers

Who calls whom, in order, from a typed DM to the Persona's line and what is written after it? System One weighs
twice before the line: Reflex, then Gravity. A third time after it, off the reply's path, when the line came with an
Aside.

```mermaid
sequenceDiagram
    actor Sender
    participant Room as Room, ChatGroupGrain
    participant Pipe as ResponsePipeline
    participant Reflex as PersonaReflexGrain
    participant S1 as System One weighs
    participant Recall as PersonaRecall
    participant Mind as Minds
    participant Carry as Carrying
    participant Voice as LLM voices

    Sender->>Room: SendNewMessageAsync
    Room-)Pipe: NotifyMessageAsync, via PersonaGrain
    Note over Pipe: RaceTrigger.EvaluateAsync first, on any reply of theirs in flight
    Pipe->>Pipe: HandleAsync, UrgeMath, a DM always gets through
    Pipe->>Reflex: PerceiveAsync, a Direct Percept
    Reflex->>S1: AskAsync act, weighing 1 of 2, Reflex
    S1-->>Reflex: now, brief, soon, leave
    alt brief or soon
        Reflex-->>Pipe: Taken, an Intention is held
        Note over Reflex: brief sends a quick line, soon nothing, the real answer later through InitiateAsync
    else now
        Reflex-->>Pipe: Reply, after a lag
    end
    Pipe->>Room: BeginTurnAsync
    Pipe->>Recall: ForBeatAsync
    Recall-->>Pipe: Recollections and Stances
    Pipe->>Mind: ReadAsync, for the Speech View
    Pipe->>Carry: ReadAsync, their Unsaid, Give and Spent, with the Knot from Knots
    Pipe->>Carry: WantsAsync, their Desires and what those present promised them and put off
    Pipe->>S1: Gravity.WeighAsync, weighing 2 of 2, Gravity
    S1-->>Pipe: gravity, which memory is on their mind, and what this presses on
    Pipe->>Pipe: LettingOn.Pick, a crossed want first, damped by what pressed lately and by Spent, show or cover drawn
    Pipe->>Voice: GenerateResponseOnlyAsync, the Mind woven into the chat, the cue and the Depth tier if something pressed
    opt Gravity drew the longest line, or something pressed
        Voice->>Voice: asked for their inner voice in aside tags first, from a drawn angle, the Aside
    end
    Note over Voice: no pass cue on a DM, unless Reflex was torn or it is winding down
    Voice-->>Pipe: the line, aside tags taken out by the ThoughtGate
    opt Claude declines the call
        Pipe->>Voice: asked again without the Mind
    end
    Pipe->>Room: EndTurnAsync, Spoke, with the Aside and who it opened to
    Pipe-)Mind: NoteAsync recalled, aside, said, or stirred when no Aside came
    Pipe-)Carry: After, what pressed is noted
    opt an Aside came and nothing was shown, or the line was drawn to say an Unsaid
        Carry->>S1: AskAsync kept, out
        S1-->>Carry: held back and lasting, or really said
        Note over Carry: kept, the Aside becomes an Unsaid toward the one answered. Out, that Unsaid is settled
    end
    Pipe->>Reflex: NoteSpokeAsync, settles Intentions, starts Focus
    Pipe-)Reflex: FollowThrough, PromisedAsync if System One hears a promise
```

Code: `backend/Services/ResponsePipeline/ResponsePipeline.cs` (`HandleAsync`, `TurnAsync`, `RunSpeakingPhaseAsync`), `backend/World/Reflex/PersonaReflexGrain.cs`, `backend/Services/ResponsePipeline/Gravity.cs`, `backend/World/Self/LettingOn.cs`, `backend/World/Self/Carrying.cs`

### 6. A Life turn in which they act

How does an ordinary Life turn run, from the clock to the record? System One picks the Affordance; the LLM only voices
the pick it was handed.

```mermaid
sequenceDiagram
    participant Clock as WorldClockGrain
    participant Life as PersonaLifeGrain
    participant Apps as IWorldApp, every App
    participant Recall as WorldMemory
    participant S1 as System One weighs
    participant Mind as Minds
    participant LLM as LLM voices

    Clock->>Clock: PulseAsync, PickPersonaAsync
    Clock-)Life: RunLifeAsync, LiveAsync
    Life->>Mind: NoteAsync body, Happenings near them, their own Happening
    Life->>Mind: ReadAsync, a new Mind is seeded once from their recent activities
    Life->>Apps: PerceiveAsync
    Apps-->>Life: what is in view, and Affordances
    Life->>Recall: RecallAsync
    Life->>S1: AskAsync next, Lack, Grip, Arena fit, weighing on them, the Tail in its state
    S1-->>Life: a distribution, Life samples one Affordance
    Note over S1: Initiative, the pick is made here
    Life->>LLM: CompleteJsonAsync, the Life View as earlier turns
    LLM-->>Life: the thought as aside, intent, decline false
    Life->>Mind: NoteAsync thought with intent
    Life->>Apps: ActAsync with intent and thought
    Apps-->>Life: ActOutcome
    Life->>Mind: NoteAsync deed
    Life-->>Clock: WorldActivity
    Clock->>Clock: RecordAsync
    Life-)Mind: TidyAsync, folds only when due
```

Code: `backend/World/PersonaLifeGrain.cs` (`LiveCoreAsync`, `ActOnAsync`), `backend/World/WorldClockGrain.cs` (`RunLifeAsync`), `backend/World/Apps/WorldApp.cs`

### 7. A Life turn in which they open a conversation

How does a Life pick become a first line in a chat? The intent reaches the voice as the Persona's own previous turn,
not as an instruction.

```mermaid
sequenceDiagram
    participant Life as PersonaLifeGrain
    participant S1 as System One weighs
    participant LV as LLM voices the pick
    participant Mind as Minds
    participant App as MessengerApp
    participant Pipe as ResponsePipeline
    participant Voice as LLM voices the line
    participant Room as Room, ChatGroupGrain

    Life->>S1: AskAsync next
    S1-->>Life: a Messenger Affordance
    Life->>LV: CompleteJsonAsync
    LV-->>Life: the thought as aside, intent
    Life->>Mind: NoteAsync thought with intent
    Life->>App: ActAsync
    App->>Pipe: InitiateAsync with intent and thought, via PersonaGrain
    Pipe->>Room: BeginTurnAsync
    Pipe->>Mind: ReadAsync, the Speech View
    Pipe->>S1: Gravity.WeighAsync, the intent in its state
    Pipe->>Voice: GenerateResponseOnlyAsync
    Note over Voice: the last thing in their head is that thought and intent, the What you mean to get across line is left out
    Voice-->>Pipe: the opening line
    Pipe->>Room: EndTurnAsync, Spoke
    Pipe-)Mind: NoteAsync said
    Pipe-->>App: the line
    App-->>Life: ActOutcome dm
    Life->>Mind: NoteAsync deed
```

Code: `backend/World/Apps/ChatApps.cs` (`MessengerApp.ActAsync`), `backend/Services/ResponsePipeline/ResponsePipeline.cs` (`InitiateAsync`), `backend/World/Mind/MindView.cs`

### 8. A rest turn in which they mull, and the fold after it

What does a rest turn do when the mind wanders, and how does rest keep the Mind bounded? Both the mull and the Gist are
free-text LLM calls; whether to mull is drawn, not asked of the LLM.

```mermaid
sequenceDiagram
    participant Clock as WorldClockGrain
    participant Life as PersonaLifeGrain
    participant S1 as System One weighs
    participant Minds as Minds
    participant Grain as PersonaMindGrain
    participant LLM as LLM, CharacterThoughts tier

    Clock-)Life: LiveAsync
    Life->>Minds: ReadAsync
    Minds->>Grain: GetAsync
    Grain-->>Life: entries, Gist, MulledAt, Offered
    Life->>S1: AskAsync next, and what weighs on them
    S1-->>Life: option 0 rest, and p weighing
    Life->>Life: Mulling.Chance from ripeness squared, that p, anything new, drawn
    Life->>LLM: CompleteAsync, the Mull View and a few things of their own that could come up, a Residue first, then an Unsaid
    LLM-->>Life: a mull, or nothing
    alt a mull that goes somewhere
        Life->>Minds: NoteAsync mull
        Life->>Minds: MulledAsync, what was offered, the wait doubles only if nothing new reached them
        Life-->>Clock: WorldActivity mull, is lost in thought, the mull as its thought
    else nothing, or what one of their last three mulls said
        Life->>Minds: MulledAsync, fruitless true, the wait doubles
        Life-->>Clock: WorldActivity rest, is taking it easy
    end
    Life-)Minds: TidyAsync at rest
    Minds->>Grain: GetAsync
    Minds->>Minds: FoldUpTo, 50 entries or a 4 hour gap
    Minds->>LLM: CompleteAsync, FoldBrief and the open entries only
    LLM-->>Minds: the Gist
    Minds->>Grain: FoldAsync up to that point, with the Gist
    Note over Grain: the newest 20 stay, recalled memories in the fold are dropped
```

Code: `backend/World/PersonaLifeGrain.cs` (`MullAsync`), `backend/World/Mind/Mulling.cs`, `backend/World/Mind/Minds.cs` (`TidyAsync`, `MulledAsync`), `backend/World/Mind/PersonaMindGrain.cs`, `docs/adr/0073-one-mind.md`

### 9. A conversation going quiet becomes memory

How does a lull in a Room become an Event with Recollections, and later Stances? System One gates and appraises; the
LLM extracts and consolidates. The appraisal reads each Persona's Standpoint (ADR 0075) and also asks which one line,
if any, stays with them: that Residue goes into their Mind.

```mermaid
sequenceDiagram
    participant Clock as WorldClockGrain
    participant Lull as LullCaptureGrain
    participant Room as Room, ChatGroupGrain
    participant S1 as System One weighs
    participant Mem as WorldMemory
    participant LLM as LLM, Thoughts tier
    participant Con as ConsolidationService
    participant Places as PlacesGrain
    participant Minds as Minds

    Clock->>Lull: PulseAsync, CaptureLullsAsync, SweepAsync
    Lull->>Room: GetRecentMessagesAsync
    Lull->>Lull: ClockPolicy.Lulled, 3 new lines and 90 s quiet
    Lull->>S1: AskAsync memorable, kept from 0.35
    Lull->>Mem: CaptureAsync, anchored on the most answered line
    Mem->>LLM: ExtractEventAsync, the Event and its Concepts
    Mem->>LLM: ExtractRecollectionsAsync, one per Persona who heard it, each with what gets to them
    Mem->>Mem: writes Event, Concepts and Recollections to the graph
    Mem-)S1: MomentAppraisal.AppraiseAsync, Standpoints in the state, mood, warmth and which line stays
    S1-->>Mem: valence, warmth, and per Persona a line or none
    Mem-)Minds: NoteAsync stayed, sampled, none for 90 minutes after one
    Mem-)Mem: AppraisedAsync on what they carry, Give moves if they showed something in the last 45 minutes
    Mem-)Con: TriggerGaugedRuns, when recollection weight reaches 3
    Lull->>Clock: RecordAsync, a moment became a memory
    Note over Places: later, in rest
    Places->>Places: SleepCycleAsync, in bed at night, asleep
    Places->>Mem: RestAsync
    Mem->>Con: RunAsync
    Con->>LLM: ProposeStancesAsync over unconsolidated Recollections
    Con->>Con: AppendStanceAsync, MarkConsolidatedAsync
```

Code: `backend/World/LullCaptureGrain.cs`, `backend/World/WorldServices.cs` (`WorldMemory`), `backend/World/Self/MomentAppraisal.cs`, `backend/World/Self/Residue.cs`, `backend/World/Self/Bent.cs`, `backend/Services/Memory/ConsolidationService.cs`, `docs/adr/0075-bent.md`

## Interface diagram

### 10. Who exposes what

Which grains and services carry the cognition, what does each expose, and who calls whom? A map, not a class reference.

```mermaid
classDiagram
    class WorldClockGrain {
        +PulseAsync()
        +RecordAsync(activity)
        +RemindAsync(personaId, at)
        +TrySpendAsync()
    }
    class PersonaLifeGrain {
        +LiveAsync(nudge)
        -LiveCoreAsync()
        -ActOnAsync()
        -TakeStockAsync()
        -MullAsync()
    }
    class IWorldApp {
        <<interface>>
        +PerceiveAsync(ctx)
        +ActAsync(ctx, affordance, intent, thought)
    }
    class ChatGroupGrain {
        +SendNewMessageAsync()
        +BeginTurnAsync()
        +EndTurnAsync()
    }
    class ResponsePipeline {
        +HandleAsync()
        +InitiateAsync()
        -RunSpeakingPhaseAsync()
    }
    class PersonaReflexGrain {
        +PerceiveAsync(percept)
        +NoteSpokeAsync()
        +SurfaceAsync()
        +PromisedAsync()
    }
    class ISystemOneJudge {
        <<interface>>
        +AskAsync(state, questions)
    }
    class Minds {
        +OnAsync(partyId)
        +ReadAsync()
        +NoteAsync()
        +MulledAsync()
        +TidyAsync()
    }
    class PersonaMindGrain {
        +NoteAsync(entries)
        +GetAsync()
        +FoldAsync(upTo, gist)
        +MulledAsync()
        +ClearAsync()
    }
    class WorldMemory {
        +RecallAsync()
        +CaptureAsync(moment)
        +RestAsync()
    }
    class Carrying {
        +ReadAsync()
        +After(line, aside, stirred)
    }
    class PersonaCarriedGrain {
        +GetAsync()
        +HoldAsync(toward, text)
        +DropAsync(unsaid)
        +PressedAsync(unsaid, show)
        +AppraisedAsync(better)
    }

    WorldClockGrain --> PersonaLifeGrain : LiveAsync
    WorldClockGrain --> PersonaReflexGrain : SurfaceAsync at a reminder
    WorldClockGrain --> WorldMemory : CaptureAsync via LullCaptureGrain
    PersonaLifeGrain --> IWorldApp : PerceiveAsync, ActAsync
    PersonaLifeGrain --> ISystemOneJudge : Initiative
    PersonaLifeGrain --> WorldMemory : RecallAsync
    PersonaLifeGrain --> Minds : ReadAsync, NoteAsync, MulledAsync, TidyAsync
    IWorldApp --> ResponsePipeline : InitiateAsync via PersonaGrain
    ChatGroupGrain --> ResponsePipeline : HandleAsync via PersonaGrain
    ResponsePipeline --> ChatGroupGrain : BeginTurnAsync, EndTurnAsync
    ResponsePipeline --> PersonaReflexGrain : PerceiveAsync, NoteSpokeAsync
    ResponsePipeline --> ISystemOneJudge : Gravity
    ResponsePipeline --> Minds : ReadAsync, NoteAsync
    ResponsePipeline ..> WorldMemory : Recall through the same PersonaRecall
    WorldMemory --> ISystemOneJudge : MomentAppraisal, mood, warmth, what stays
    WorldMemory --> Minds : NoteAsync stayed
    PersonaReflexGrain --> ISystemOneJudge : Reflex
    PersonaReflexGrain --> ResponsePipeline : InitiateAsync, ack and get back
    PersonaReflexGrain --> WorldClockGrain : RemindAsync
    PersonaReflexGrain --> Minds : NoteAsync deed
    Minds --> PersonaMindGrain : NoteAsync, GetAsync, FoldAsync, MulledAsync
    ResponsePipeline --> Carrying : ReadAsync, After
    Carrying --> ISystemOneJudge : kept, out
    Carrying --> PersonaCarriedGrain : GetAsync, PressedAsync, HoldAsync, DropAsync
    WorldMemory --> PersonaCarriedGrain : AppraisedAsync, Give moves
    PersonaLifeGrain --> PersonaCarriedGrain : GetAsync, an Unsaid for a mull
```

Code: `backend/World/PersonaLifeGrain.cs`, `backend/Services/ResponsePipeline/ResponsePipeline.cs`, `backend/World/Mind/Minds.cs`, `backend/World/Self/Carried.cs`

## The nine instances of Relevance Realization

| Instance | Timescale | Question | In diagrams |
| --- | --- | --- | --- |
| Interruption | milliseconds | Is this new line worth dropping my draft for? | 3, 5 |
| Urge | seconds | Is this beat worth speaking into? | 3, 5 |
| Reflex | seconds, stimulus-driven | Did I notice it, what do I do about it, and when? | 1, 3, 5, 10 |
| Initiative | minutes, stimulus-free | Nothing asks anything of me: what is worth doing? | 1, 2, 6, 7, 10 |
| Recall | days, backward | Which past moments belong in this beat? | 2, 5, 6 |
| Capture | days, forward | What is worth remembering at all? | 9 |
| Taking stock | hours, backward, own deeds | What does what I've been doing add up to, and is it working? | 2 |
| Mulling | minutes to hours, stimulus-free, inward | Nothing asks anything of me: where does my mind go? | 1, 2, 8 |
| Letting on | seconds, stimulus-driven, inward | Does this touch what I carry, and do I let it show? | 3, 5, 10 |

## At the bench

A Cytheurgist's stint (ADR 0083) is not an instance of Relevance Realization and not a call of the Mind's. It is a coding
session as them, on the CDU. Initiative chooses to sit down, from options that name a ticket and who ran into it, or to
look up what the team channel turns on (at most twice in 90 minutes: an answer invites the next question). Who sits at a
bench, and that nothing runs when nobody does, is a fact in every call about the work, so talk can't stand in for it. The
rest crosses at three edges:

- **In**: their sheet, the ticket with its history and what they had in mind. No Bent, Tack or Knot.
- **During**: what they say in the team channel (`team_say`) goes out word for word (`IPersonaGrain.SayAsync`) and into
  the Mind as said. A line in the team channel while they sit reaches the session, and Reflex lets it pass.
- **Out**: one event in the Mind, what the stint came to, with the verdict if it was a review; the maker gets one too. Merged or live work moves mood (0.7), work that is turned down 0.3.
  The Shift memory is made from the stints like any other shift's.

Code: `backend/World/Work/Cdu/WorksScreen.cs` (`Affordances`, `Brief`), `backend/World/Work/Cdu/WorksSite.cs`, `backend/World/Work/Cdu/TrackerGrain.cs`, `docs/adr/0083-they-sit-at-the-bench-themselves.md`

## What the World shows and what the Day tells

Not a process either: a rule every call that speaks as them reads in `# Right now`. A Persona's Day (beats, the
Preoccupation, Threads) is written each morning by one LLM call and nothing checks it; the World (their Body, the
Place, who is there) is shared and seen. The Day is written with their Home, the Places the World shows and the people
in the World, so a beat never puts a person or an event where the World would have to show it, and never has someone
in the World do or decide anything. What nags at them (the Preoccupation) is drawn each day as a chore, a person their
sheet names or a want (`SelfMath.NagKind`, ADR 0081), so a cast doesn't all wake up to the same errand. A Preoccupation or
Thread about someone in the World that nothing the Day was given names is left out (`SelfMath.Stranger`). Where a Persona is on-screen, the Day's beats are marked as the plan
(`SelfRender.Planned`), and "Where you are" wins for where, for who is there and for what happened there.

| Source | Reaches them as | Standing |
| --- | --- | --- |
| The World | "Where you are", the body, the Mind's world entries | seen, true |
| The Day | "What your day had planned for now", "Earlier today, by your day's plan", "Next in your day's plan", the Preoccupation, Threads | planned or told; gives way to the World |
| An own Happening | "Happened in your own life", the Mind's `lived` entry | told, off-screen (a call, a letter) |

Code: `backend/World/Self/PersonaSelfGrain.cs` (`SelfMath.DayBrief`, `SelfMath.DayState`, `SelfMath.WhatNags`, `SelfRender.Presence`), `backend/World/Self/PersonaSelfGrain.Whereabouts.cs` (`SelfMath.PlacesYouGo`, `SelfMath.People`), `backend/World/Places/PlacesModels.cs` (`Homes.About`)

## What gets to them: the Standpoint

Not an instance: a fact about the Persona that the instances above read (ADR 0075). A Bent, and a Tack on top of
it, is authored or read off the lived sheet; it reaches a model only as a Standpoint, one or two sentences with no
label in them. An author sets Leanings, six numbers (ADR 0078): the highest is the Bent, a runner-up from 30 the Tack.
How far the Bent goes is a degree: a slight one halves the numbers below, a full-on one is said in the Standpoint.

| Where | How it gets there | In diagrams |
| --- | --- | --- |
| Appraisal of a moment | a line per Persona at the top of the state; also asks what stays (Residue) | 9 |
| Reflex | a line after the bio in `ReflexWeighing.State` | 3, 5 |
| Gravity | a line after the bio; focus shapes recall sampling and inward attention shifts one quota slot toward relevance | 3, 5 |
| Initiative | a line after the identity in the `next` call's state; focus moves its sampling temperature | 2, 6 |
| Capture | a note per witness in the extractor's roster | 9 |
| Consolidation and Desires | third-person readers consider what gets to them; Mimesis varies susceptibility and rivalry | 9 |
| Company | attention, noise, ideas, skill match and switching effort change speaking costs; distress carries a battery cost in appraisal; solitude and company change restlessness | 2, 5, 9 |
| Mulling | never the Standpoint: a Residue is offered first; inward attention changes cadence, focus affects sampling and repetition | 8 |
| The voice | never the Standpoint: the Tack is separate know-how. Sustained practice can suggest a Tack to the author; cast balance is also author-only | 5, 7 |

Code: `backend/World/Self/Bent.cs` (`BentRules`, `BentPrompts`, `Bents`), `backend/World/Self/LivedSheet.cs` (`EnsureBentAsync`), `backend/World/Self/Residue.cs`, `backend/World/Self/Leanings.cs` (`LeaningRules`), `docs/adr/0075-bent.md`, `docs/adr/0078-leanings.md`

## What they carry: the Knot, the Lens and the Unsaid

What Letting on weighs (ADR 0080, ADR 0082). The lived sheet keeps no inner psychology (ADR 0021), so depth is not in every
prompt: it is state for System One, and reaches the voice only in the moment it is drawn. A Knot (sore, cover, want)
and a Lens are Nature, authored or read off the authored sheet. An Unsaid and Give are Nurture, per World.

| What | Where it lives | How it reaches a model | In diagrams |
| --- | --- | --- | --- |
| Knot | `Persona.Knot`, or read by `LivedSheetGrain.EnsureKnotAsync` | `# What X carries` in the Gravity call's state (sore and want, not the cover); one cue to the voice when drawn, never a description | 3, 5 |
| Lens | `Persona.Lens`, or read with the Knot | `## How you see things` under the sheet, in every call that speaks or thinks as them | 5, 8 |
| Unsaid | `PersonaCarriedGrain`, formed from an Aside by `Carrying.After` | a line in the Gravity call's state when that person is present; a cue when drawn; offered to a mull; a line under what is on their mind in a Life turn | 5, 8 |
| Give | `PersonaCarriedGrain`, moved by `MomentAppraisal` after something was shown, up or down, and drifting home | never: it scales the odds of showing in `LettingOn.Odds` | 5, 9 |
| Spent | `PersonaCarriedGrain`, added to by every pressed moment, half gone in three hours | never: it damps everything that presses in `LettingOn.Pick` | 5 |
| A crossed want | not kept: read from `DesiresGrain`, theirs and the promises of those present | an option of its own question (`cross`) with a line in the Gravity call's state; one cue to the voice when drawn | 3, 5 |
| Gesture | drawn per line in a Place by `Gesture.Offered` | one paragraph of the in-person instruction; otherwise words only | 5 |

The counter-pulls: what pressed lately is expected (`CarriedRules.Expected`), opening up at all is spent for a few hours
(`CarriedRules.Willing`), "none of it" is always the first option, show and cover are sampled, wanting to say so is
opposed by wanting peace, Give drifts home, an Unsaid fades, and a gesture just made makes the next one less likely.

Code: `backend/World/Self/Knot.cs`, `backend/World/Self/Carried.cs`, `backend/World/Self/LettingOn.cs`, `backend/World/Self/Crossing.cs`, `backend/World/Self/Carrying.cs`, `backend/Services/ResponsePipeline/Gesture.cs`, `backend/Services/ResponsePipeline/Angle.cs`, `docs/adr/0080-what-they-carry.md`, `docs/adr/0082-depth-has-to-cost-something.md`
