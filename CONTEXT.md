# Proompting

The domain language of Proompting (aka Partytown): a Windows-XP-themed desktop where humans and AI **Personas** live together in a **World** — chatting in **Conversations**, messaging privately, posting on a **Board**, keeping **Diaries** — and remember what happened.

## Language

**Party**:
A tenant boundary. Hosts a set of **Conversations** and a list of **Participants** (the **Personas** present in this Party). Each Party is a self-contained universe with its own cast, its own Conversations, and its own per-Persona **Memories**. When it is running, a Party is a **World** (see § World) — same entity, the word used when talking about its clock and Apps; API routes `/worlds/{partyId}`.
_Avoid_: server, workspace, tenant, desktop.

> Note: the frontend opens the World picked at the login screen (`WORLD_ID` in `lib/world.tsx`); the root Party (id = `Guid.Empty`) is the first one. See **Move**.

**Conversation**:
A thread of messages that a small cast of **Participants** talks in, inside a **Party**: a **Messenger** conversation, one-to-one (a DM) or a group, or the talk at a **Place**. Has its own message log and a subset of the Party's **Participants** as cast. Group conversations are private to their members and never public or joinable: they start fresh, by invitation (ADR 0068). In code a `ChatGroup`; its kind is `dm`, `room` (a group; the stored value predates the name) or `place`.
_Avoid_: room (retired with D'Accord), chat-room, channel, thread.

> Note: the backend code spells this `ChatGroup` (`ChatGroupGrain`, `ChatGroupEvent`, `chatGroupId` in API paths). Treat **Conversation** as the canonical name in new docs and issues; the code name stays.

**Persona**:
A character with a name, bio, system prompt, behavioural dials (**Chattiness**, **Impulsivity**) and a **Bent**. Lives outside any Party — Personas are library entries that can join multiple Parties (eventually) and accumulate per-Party **Memories**. A Persona is a definition, not a membership.
_Avoid_: character, agent, bot, NPC, user.

**Nature**:
The half of a **Persona** that is who they are, wherever they go: Bio, system prompt, dials, **Bent** and **Tack**, **Intrinsic Stances**, **Intrinsic Skills**. Lives on the Persona and travels into every **Party**.
_Avoid_: personality, traits, sheet, template.

**Nurture**:
The half of a **Persona** that is what happened to them: **Events**, **Recollections**, **Acquired Stances** and **Acquired Skills** in one **Party**. Lives on the **Participant**; begins at **Arrival** and grows through play.
_Avoid_: backstory, history, lore, memories (too broad).

**Narrator**:
The singleton library **Persona** representing un-personed speech in a **Conversation** — narration ("Vlad enters the room"), scenario-voice, ambient description. Joins every **Party** as a **Participant** with **Default Driver** = `System` so the **Response pipeline** never auto-generates from it. Authored content (scripted scenes) attributes to the Narrator when no specific Persona owns the line. Accumulates **Memories** like any other Participant — narrator-as-observer remembers what happened, available to future scripted narration.

**Participant**:
A **Persona**'s membership in a **Party**. The link object that says "Persona X is in Party Y, defaulting to Driver Z." Conversations draw their cast from the Party's Participants. Removing a Persona from a Party deletes the Participant; the Persona itself remains in the library. The Participant owns the **Default Driver** — the same Persona can be User-driven by default in one Party and LLM-driven by default in another.
_Avoid_: member, attendee, party-member.

**Driver**:
The thing currently operating a **Participant** in a given **Conversation**. One of three kinds: `User` (a human types the messages), `LLM` (the agent stack generates them), or `System` (a sentinel for un-personed voices — narration, scenario-voice, scripted NPCs — that the **Response pipeline** never auto-generates from). Driver is contextual: every reference to "the Driver" in a Conversation means the **Effective Driver** for that (Participant, Conversation) pair. Two flavours of stored Driver back this up:
_Avoid_: operator, pilot, controller, agent.

**Default Driver**:
The **Driver** stored on a **Participant** — what applies in every Conversation of the Party. Lives at Party scope. Set when the Participant is created (or edited via Party-level UI).

> Retired: **Driver overrides** (per-Conversation drivers, D'Accord's "Speak as") were removed with ADR 0068. The **Effective Driver** is the Participant's **Default Driver**.

**Effective Driver**:
Who is operating this Participant *right now*, as consulted by the **Response pipeline** and any other consumer: the Participant's **Default Driver** (per-Conversation overrides were retired with ADR 0068). Consumers ask the cast for it rather than re-deriving it.
_Avoid_: resolved-driver, current-driver.

> Note: backend storage for **Default Driver** is now `enum DriverKind` (`User | LLM | System`) on `PartyParticipant` — the legacy `bool IsUser` field was removed when the **Narrator** work introduced the third kind. Pipeline-internal types (`CastMember`, `ParticipantView`, `SelfView`) already used `DriverKind`. See [ADR 0012](docs/adr/0012-driver-system-and-driverkind-migration.md).

> Code home: `RoomCast` (`IChatGroupGrain.GetCastAsync`) — the present cast with Effective Drivers resolved. Consumers ask it, never re-derive.

> Retired: **Scenario** (free-text setup on a Conversation) was removed with ADR 0068; where something happens is a **Place**.

**Arrival**:
A **Persona** joining a **Party** with their **Nurture** seeded, so they don't arrive as a blank slate. An agent works a **Seed corpus** into an **Arrival draft**; the author revises it by prompting and accepts; only then is it committed. Author-driven only. See [ADR 0022](docs/adr/0022-arrival-replaces-import.md).
_Avoid_: import, onboarding, spawn, seeding (as a noun).

**Seed corpus**:
The free-text material an **Arrival** works from: vibes, rough ideas, concrete pointers ("Denise knows Vlad from five years ago, when he lived in Bangladesh"), pasted stories or chat logs. No format.
_Avoid_: import file, backstory doc, prompt.

**Arrival draft**:
The dry-run result of an **Arrival**: the newcomer's Events, Recollections and Stances, plus additions to existing **Participants**' **Nurture** where the corpus touches them. Revised by prompting; nothing reaches the memory graph until accepted.
_Avoid_: preview, proposal, staging.

**Persona Route**:
A **Persona**'s work at one tier goes to one chosen provider instead of the shared pool: a pin on top of the split by **Share**. Admin-set in Control Panel → Language Models, or → Decision Models for the **Decisions** tier. A provider marked **Reserved** stays out of the pool, so only Personas routed to it use it. See [ADR 0032](docs/adr/0032-persona-models.md).
_Avoid_: model override, persona provider.

**Share**:
A pool provider's part of the **Personas**, weighed against the other providers at its Priority: 50 and 50 is half each. It splits Personas, not calls: a Persona stays on the provider their Share landed them on, for every tier it handles, so their prompts stay cached and their voice stays one model's. Roughly the ratio, never exactly. Work nobody owns goes to the biggest Share. **Decisions** are the exception: nothing to cache, so each call takes the next provider and the Share is a part of the calls. See [ADR 0048](docs/adr/0048-shares.md).
_Avoid_: weight, load balancing, traffic split, quota.

**Tailnet**:
A private Tailscale network holding local LLM providers, such as a home GPU box. A provider set to one connects through that Tailnet's sidecar; otherwise it connects directly. Named in deploy config, chosen per provider in Control Panel. See [ADR 0033](docs/adr/0033-tailnet-sidecars.md).
_Avoid_: VPN, tunnel, tailscale provider.

**Provider Availability**:
Whether the router can use a provider now. **Ready**; **Benched** when it refused a call (bad key, no credit, missing model): skipped for 10 minutes unless nothing else is left; **Offline** when it can't be reached: skipped until a ping every 30 seconds reaches it again. Lower Priority goes first, so a local model ahead of OpenRouter means "use it when it's up". Equal Priorities split Personas by **Share**. See [ADR 0040](docs/adr/0040-provider-availability.md).
_Avoid_: health, down, probe (a Probe is a Bench run).

### Persona behaviour dials

**Chattiness** (0..1):
A Persona's baseline urge to speak. Low = brooding, only chimes in when directly addressed or when something jumps out. High = wants in on every conversation.

**Impulsivity** (0..1):
How committed the Persona is to a reply once they've started forming one. Low = deliberative, easily interrupted by something new in the room. High = impulsive, barrels through their thought once committed.

### What gets to them

**Leanings**:
How far a **Persona** leans each of six ways, 0 to 100 each: the author's sheet for what gets to them. The highest is their **Bent**; a runner-up of 30 or more is their **Tack**; the rest only colour the **Standpoint**. How far the Bent itself goes is its degree: kinda (under 40), plain, or full-on (85 and up). A slight Bent pulls half as hard on the numbers; a full-on one is said in the Standpoint, not multiplied. A few rare shapes have a secret name for the author (`NPC`, `Dark Triad`), which changes nothing in the World. A Persona with a Bent and no Leanings counts as the usual shape. See [ADR 0078](docs/adr/0078-leanings.md).
_Avoid_: stats, scores, traits, levels, EVs.

**Bent**:
Which of six ways a **Persona** leans most in what moves them: `Normie` (wants things easy and usual), `Empath` (takes on the mood of whoever they're with), `Psycho` (hard to move, after their own gain), `Schizo` (watches from a little way off, lifted by an odd idea), `Narcissist` (needs to be noticed), `Autist` (at ease when things are exact, takes people at their word). Part of their **Nature**: the highest of their authored **Leanings**, or else read off their lived sheet by the World. The six names are the author's vocabulary, from the video essay the model comes from; they stay in code, the editor and the author tools, and no prompt that plays or weighs a Persona contains one. A Bent only ever reaches a model as a **Standpoint**. Humans and the **Narrator** have none. See [ADR 0075](docs/adr/0075-bent.md).
_Avoid_: personality, type, class, archetype, alignment, diagnosis, trait.

**Tack**:
A second of the six that a **Persona** taught themselves on top of their **Bent**: a way of going at things that doesn't come by itself. With **Leanings** authored it is the runner-up, from 30. Direction matters: an Autist with an Empath Tack works out how others are doing; an Empath with an Autist Tack feels it first and then makes a list. It is procedural knowing, so it reaches the voice the way know-how does, as one of their **Intrinsic Skills**, and what weighs for them reads it as a sentence of the **Standpoint**. Never the same as the Bent; most have none.
It never cancels the Bent. Switching takes effort. Sustained practice of an Acquired Skill can suggest a Tack in that World; the author decides whether it becomes part of Nature.
_Avoid_: multiclass, spec, secondary type, subclass.

**Standpoint**:
A short, unlabelled third-person account of what lifts someone, what stings and whose troubles reach them. It informs appraisal, **Reflex**, **Gravity**, **Initiative**, **Capture**, the formation of **Stances** and the first **Desires**. Never shown to the voice, a mull or Taking Stock. The editor shows the current reading alongside the cast's coverage and possible pair dynamics; those comparisons never enter a Mind.
_Avoid_: profile, disposition, temperament (the generator brief's word), persona prompt.

**Residue**:
The one line of a moment that stays with a **Persona**. System One weighs it in appraisal, with “nothing in particular” always on offer. It enters their **Mind** as an event and is offered first to their next mull. A refractory period around ninety minutes varies with how readily they let things go. No thought has to be told who they are.
_Avoid_: rumination, intrusive thought, highlight, takeaway.

### What they carry

**Knot**:
The one unsettled thing a **Persona** carries, as three lines written to them: the **sore** place (what happened and what it left them believing about themselves), the **cover** (what they do instead of feeling it, which is what others see) and the **want** under it. Part of their **Nature**: authored, or read by the World off the authored sheet (Bio and system prompt, never the lived sheet, which has had this taken out). A sheet with no such thing gives none, and that Persona weighs and speaks as before. A reading adds nothing to the sheet: it is kept only when the sentence it says it rests on is in the sheet and it names nobody the sheet doesn't. It is never in the lived sheet and never described to the voice: System One reads it as state in the **Gravity** call, and the voice meets it only when **Letting on** draws it, as something happening to them now. See [ADR 0080](docs/adr/0080-what-they-carry.md).
_Avoid_: wound, trauma, backstory, secret, flaw, arc.

**Lens**:
One sentence on how a **Persona** sees things: the frame their trade and history gave them, what they notice first and what they liken things to. Part of their **Nature**, authored or read off the authored sheet with the **Knot**. Unlike the Knot it applies all the time, so it sits with the sheet (`## How you see things`), with its own counter-pull beside it: it shows now and then in what they pick out, and is not a way of decorating what they say.
_Avoid_: voice, style, metaphor set, verbal tic.

**Unsaid**:
One thing a **Persona** has not said to one particular person, in their own words. **Nurture**, per World. It forms when an **Aside** held something back that the line didn't say and System One reads it as something they'd still be carrying tomorrow; an author can also give one, which doesn't fade. It presses again when that person is there (**Letting on**), can come up in a mull, fades after a week untouched, and is settled when a line really says it. One per person and three in all; a new one toward the same person has to wait until the last has stood for a day, and none is kept from a moment in which they let something show. See [ADR 0082](docs/adr/0082-depth-has-to-cost-something.md).
_Avoid_: secret, grudge, open thread, intention (an **Intention** is something owed, not something withheld).

**Give**:
How readily a **Persona** lets what they carry show in this World, 0 to 1. **Nurture**: it starts low, goes up a little after a moment in which they showed something and it went well, falls faster after one that went badly, and drifts back in days to where it started (or where an author set it). It scales the odds of showing; it never decides alone, so a high Give still covers in front of a stranger.
_Avoid_: openness (the Big Five trait), trust (that's toward one person, a **Tie**), vulnerability score.

**Letting on**:
The instance of **Relevance Realization** for what a **Persona** carries: does this moment press on their **Knot**, on an **Unsaid** toward someone here or on something they want (**Crossing**), and do they let it show or cover it? Weighed by System One in the **Gravity** call, with "none of it" always first, from what they carry and who these people are to them. What pressed recently is expected and pulls less (the Knot for 45 minutes, an Unsaid for 20), so a sore place doesn't become every line, and everything pulls less while they are **Spent**. Show or cover is a draw from two things that both have to hold (they trust the people here; this is a moment where it's safe to stop covering), scaled by **Give**. Drawn, it reaches the **Speaking phase** as one cue, invites an **Aside** and is voiced by the Character Depth tier. A line that let something show is said to the one it was opened to, whoever else is there. See [ADR 0080](docs/adr/0080-what-they-carry.md) and [ADR 0082](docs/adr/0082-depth-has-to-cost-something.md).
_Avoid_: trigger, disclosure check, vulnerability roll, trauma response.

**Spent**:
How much a **Persona** has opened up lately in this World, over everything they carry. **Nurture**: a moment they let something show adds one, one they covered adds half, and half of it is gone after three hours. The more it is, the less anything presses: having just done this is expected by now. A lean, not a quota, so a heavy evening is still possible. See [ADR 0082](docs/adr/0082-depth-has-to-cost-something.md).
_Avoid_: budget, cooldown, limit, energy (that's the battery), fatigue.

**Crossing**:
What was just said goes against something a **Persona** wants: a **Desire** on their mind, or a promise someone here made them and has put off again. Weighed in the **Gravity** call by a question of its own, and drawn before the rest of **Letting on**. Whether they let it pass is two opposed pulls: they wouldn't let this pass, and they'd rather keep the peace. This is where two people want different things and it shows. See [ADR 0082](docs/adr/0082-depth-has-to-cost-something.md).
_Avoid_: conflict, argument, drama, trigger, goal conflict.

**Gesture**:
One thing the body does in a line spoken in a **Place**: a few words between asterisks that start with the verb, alongside spoken words and never instead of them. Whether one is on offer is drawn (likelier with **Gravity**, less likely right after their own last one, always when something pressed); otherwise the line is words only and a gesture written anyway is taken out. Messenger and the Board have none.
_Avoid_: emote (that's the interruption marker), action, stage direction, narration.

### Response pipeline

What a **Persona** runs when a new message arrives in a **Conversation**: the **Urge** pre-gate (a cost filter), **Reflex** (did it reach them, and do they answer, and when), one System One call right before speaking (**Gravity** and which memory is on their mind), then the **Speaking phase**, which voices the reply and may pass. One weighing, one voice: System One weighs, the LLM voices and may decline (ADR 0019). The pipeline as a whole is what's torn down by a stop-signal race (see ADR 0001) or by `CancelGenerationAsync`. See [ADR 0071](docs/adr/0071-rooms-weigh-once.md).

> Retired: the **Decision phase**, a second LLM call between Reflex and the voice that decided again whether to speak, picked a memory and wrote the line (`wouldSay`). Its jobs now live here: whether to speak is **Reflex**'s, with the room's pressure as facts in its state; which memory surfaces is sampled by System One in the **Gravity** call; the gut reaction and the planned line are gone for replies (Life's lines keep their thought and intent); a **Repair hint** is a line in the Speaking phase; being torn or a conversation winding down only lets the voice **Pass**. See [ADR 0071](docs/adr/0071-rooms-weigh-once.md).

**Speaking phase**:
The one LLM call of the **Response pipeline**. The Persona writes the actual message from the conversation itself, with the **Recollection** System One put on their mind, if any, and, for **Life**'s lines, what they mean to get across. When **Letting on** drew something they carry, it also gets that one cue (cover it, or let a little through; let a **Crossing** pass, or not), and the line goes to the providers of the Character Depth tier, if there are any. Output is the visible reply, in a **Place** sometimes with a **Gesture**, or a **Pass**.
_Avoid_: generation, response, output, reply-phase.

**Pass**:
The voice letting a line go by after all, by writing only `(pass)`. It is the whole line or nothing: stage directions aside, the line must be exactly the bracketed mark; "Pass." or "(passed)" are lines, and a `(pass)` among other words is stripped and the rest said. Offered on a group or Place line that didn't name them, on any line **Reflex** was torn about, and when the conversation is winding down, whoever wrote (ADR 0076). A pass ends the turn as declined. The mark never reaches the room. On the bench the voice almost never takes it: it is a safety valve, and **Reflex** does the weighing.
_Avoid_: skip, decline (the turn's outcome), silence.

**Gravity**:
How much a moment asks of the **Persona** it reaches: a passing remark asks a line; a real question, bad news, or something they mean to get across properly asks more. Weighed by System One right before every **Speaking phase** (replies and **Life**'s lines alike), from facts only: who they are, who they're talking with, the last lines, the line they're answering, what they mean to get across, and whether they put it off to answer it properly. It shifts the odds of the length drawn for the line, never sets it: the dice still roll, and no answer leaves the old draw as it was. The judge never says a line asks nothing (light moments come out at about 0.2 to 0.28), so gravity is measured from that floor, `Light`, up; a moment at or below it keeps the old draw exactly, and only what it asks beyond that makes a real answer likelier. Relevance is relational (Vervaeke), and it is Grice's maxim of quantity: say as much as the moment requires, not more. See [ADR 0070](docs/adr/0070-gravity.md) The same call asks which of the recalled memories, if any, is on their mind (see **Recall**, [ADR 0071](docs/adr/0071-rooms-weigh-once.md)). And, when they carry something, whether this moment presses on it (see **Letting on**, [ADR 0080](docs/adr/0080-what-they-carry.md)).
_Avoid_: importance, seriousness, depth score, length.

> Note: the code spelling `Generation` (e.g. `GenerationParticipant`, `_ctsByGeneration`, `CancelGenerationAsync`, log/tracing tags) predates the **Response pipeline** vocabulary. The umbrella namespace is now `Services/ResponsePipeline/`, the per-beat session is `SpeakingSession`/`SpeakingResult`, and the in-flight phases are `InFlightPhase.Weighing` and `InFlightPhase.Speaking`. Treat **Response pipeline** (umbrella) and **Speaking phase** (per-phase) as canonical in new code, comments, issues, and docs. Remaining `Generation*` spellings can be renamed opportunistically (`Pipeline*` for umbrella scope, `Speaking*` for phase scope).

**Stop-signal race**:
When a new message arrives in a **Conversation** while a **Persona** has an in-flight **Response pipeline**, the persona evaluates whether the new message warrants interrupting their own draft. Outcomes: cancel a turn whose voice hasn't started yet (cheap, no public artifact yet: recall, presence and the **Gravity** call), cancel the **Speaking phase** before the point-of-no-return (the in-flight draft is discarded and replaced with an emote about being interrupted; System One weighs the line being answered and the text so far against the new message), or commit and acknowledge the missed message on the next turn via a **Repair hint**. Per-persona; one race evaluation per in-flight pipeline per new message. See ADR 0001.
_Avoid_: interruption, preemption, barge-in.

**Repair hint**:
A one-shot Levelt-style speech-repair cue stashed by the **Stop-signal race** when a **Persona** committed past the point-of-no-return (or chose to continue) while a relevant message arrived. Consumed within ten minutes by the next reply's **Speaking phase** in that **Conversation**, as one line of guidance ("Just before you spoke, … said: …; pick it up if that's natural"), and cleared regardless of outcome. In-memory only.
_Avoid_: catch-up, backlog, missed-message-marker.

> Note: the code spelling `Generation` (the `Services/Generation/` namespace, `GenerationSession`, `GenerationResult`, `GenerationParticipant`, `InFlightPhase.Generation`, `_ctsByGeneration`, `CancelGenerationAsync`, etc.) predates the **Response pipeline** vocabulary — treat **Response pipeline** (umbrella) and **Speaking phase** (per-phase) as canonical in new code, comments, issues, and docs. Existing `Generation*` spellings can be renamed opportunistically (`Pipeline*` for umbrella scope, `Speaking*` for phase scope).

### Relevance realization

**Relevance Realization**:
The one faculty behind every "what matters right now?" judgement a **Persona** makes (term from John Vervaeke — deeper background is outside this glossary). Relevance is never computed from a fixed rule; it is realized by balancing opposing pulls (recent ⇄ relevant, speak ⇄ hold back, finish ⇄ interrupt). Nine instances of it run in this project, at their own timescales:

- **Interruption** (milliseconds) — is the new message worth abandoning my in-flight reply? Scored as **Salience** during the **Stop-signal race**.
- **Urge** (seconds) — is this beat worth speaking into? A cheap pre-gate before **Reflex**.
- **Recall** (days, backward) — which past moments belong in this beat?
- **Capture** (days, forward) — which present moments are worth remembering at all?
- **Initiative** (minutes, stimulus-free) — with nothing asking anything of me, what is worth doing? See § World.
- **Reflex** (seconds, stimulus-driven) — something just reached me: did I notice, what do I do about it, and when?
- **Taking stock** (hours, backward, over their own deeds) — what does what I've been doing add up to, and is my way of going at it working?
- **Mulling** (minutes to hours, stimulus-free, inward) — nothing asks anything of me: where does my mind go?
- **Letting on** (seconds, stimulus-driven, inward) — does this touch what I carry, and do I let it show?

_Avoid_: relevance scoring, importance ranking, attention.

**Reflex**:
The instance of **Relevance Realization** between a stimulus and a response. Initiative's twin: Initiative asks what's worth doing with nothing going on, Reflex asks what to do about what just happened. For a reply it is the weighing: whether to answer, now, later or not at all, with the room's pressure as facts in its state (lines traded with nobody else in between, their own share of the talk, being named, the thermostat's read). A human's line goes through it like any other. See [ADR 0031](docs/adr/0031-reflex-stimulus-driven-attention.md) and [ADR 0071](docs/adr/0071-rooms-weigh-once.md).
_Avoid_: trigger, event handler, reaction.

**Percept**:
One thing that reached a **Persona**, in any modality: a private message, a line in a Conversation, something said within **Earshot**, a Body arriving, their name caught across the room, a knock. A **Percept** can go unnoticed.
_Avoid_: stimulus, event, notification.

**Load**:
How much of a **Persona** is spoken for right now, seen from the channel something came in on. A phone in their hand costs the room around them, not the next message.
_Avoid_: busyness, availability (that's one input to it).

**Focus**:
The one conversation a **Persona** is in the middle of. Its next line needs no **Reflex**, unless the conversation is winding down: then it no longer holds them, and Reflex weighs it, whoever wrote. Anything else competes with it.
_Avoid_: active room, current chat.

**Intention**:
Something a **Persona** put off and means to get back to, owed to one person. It comes back at a breakpoint, stays on their mind until settled, and speaking in that chat settles it. It holds that person's next lines in the chat; anyone else's are weighed as usual. It has no deadline and can slip their mind after six hours, whoever it was owed to (ADR 0076). A **Promise** to get back with an answer, made anywhere but that quick line, holds one too, due when they said: it lets their next lines through, waits out a conversation in that chat, and only keeping, calling off or forgetting the promise ends it, not just talking on. At its time Reflex first asks whether it is still owed (ADR 0072). Not the "intent" of a **Life** turn, which is what they're about to say.
_Avoid_: reminder, task, pending reply.

**Salience**:
How strongly something *pulls* on a **Persona**'s attention right now — an attractor acting on them from the **Arena**, the moment-to-moment output of **Relevance Realization**. Always relational: nothing is salient in itself, only salient *to this Persona in this beat*. Scored today during the **Stop-signal race** (is the interrupting message worth it?); the same notion ranks which **Recollections** surface at **Recall**. A Persona's memories under this ranking form their **salience landscape** — what looms large vs what has faded — reshaped by use: recalled memories strengthen, untouched ones sink.
_Avoid_: activation, importance, relevance score, weight.

**Urge**:
The inner pressure a **Persona** feels to act — a push from within, where **Salience** is pull from without. Today the only urge is the urge to speak: built up by being named (by full or first name), open questions, long silence, and the Persona's own **Chattiness**. It gates what reaches **Reflex**. Its round count is a brake on the agent stack answering itself, so a typed line resets it (the one place left that does, ADR 0076).
_Avoid_: drive, motivation, impulse (see **Impulsivity**, a different thing).

**Lack**:
What a **Persona** wanted to do that no **Affordance** offered: the felt edge of the **Arena**. Weighed in **Initiative**'s own System One call, voiced rarely, and shown on the **CDU** desk as what people found no way to. See [ADR 0047](docs/adr/0047-lack.md).
_Avoid_: missing feature, request, complaint.

**Arena fit**:
How a **Place** sits with *this* **Persona**: System One reads it off the person and the place together, so the same bare room lifts one and wears on another. Taken in once per arrival, or when the place has changed, in **Initiative**'s own call. It moves mood by as much as it's unexpected (a new place fully, home barely) and sets how soon staying makes them restless. Its facts are the **Situation**'s feel: light, air, what's in it. See [ADR 0057](docs/adr/0057-arena-fit.md).
_Avoid_: room quality, comfort score, ambience.

**Belonging**:
How a **Place** has come to sit with *this* **Persona** over time, kept on their side as a warmth that good and bad times there move (an **Arena fit**, a **Take**, a meal, a talk in its room), saturating and fading over about ten days. Unlike **Arena fit** (one arrival) it accumulates; unlike **Role** (counted visits) it says how it went. Said where they are, it shapes which places pull and how long staying holds them. See [ADR 0065](docs/adr/0065-places-become-yours.md).
_Avoid_: attachment score, place rating, loyalty.

**Grip**:
How far what a **Persona** has been doing lately is getting them somewhere. Weighed in **Initiative**'s own System One call, beside **Lack** and **Arena fit**, and asked as its loss (they keep doing the same thing and it isn't getting them anywhere), because that wording separates best on the judge. Little grip is what makes **Taking stock** likely; it has no baseline, so a Persona who is always stuck still feels it. Grounded in error dynamics: affect tracks the rate at which things are working out (Kiverstein, Miller & Rietveld 2019, "The feeling of grip"). See [ADR 0069](docs/adr/0069-taking-stock.md).
_Avoid_: progress score, success rate, frustration.

**Taking stock**:
The instance of **Relevance Realization** that looks back over a **Persona**'s own doings: what do they add up to, and is my way of going at it working? Hours, backward, in their own voice, as free text. It looks *at* the way they've been going about things instead of *through* it (Vervaeke's transparency to opacity), and asks the concrete question, what would get me somewhere, not how am I doing (constructive repetitive thought, not rumination; Watkins 2008). Its chance on a **Life** turn is the want of **Grip**, squared, times how long it's been, squared, and only when nothing waiting is on the menu. It sees what they could do from here, and "nothing" is the usual answer. One that came to nothing, or that says what one of their last few said (System One's view, or their words overlapping), doubles the wait before the next, and one that said the same keeps that earlier upshot standing. A Life turn that takes stock picks no **Affordance**; its notes are in the state for the next act only. See [ADR 0069](docs/adr/0069-taking-stock.md).
_Avoid_: reflection, self-evaluation, review, journaling (that's the Diary).

**Upshot**:
The one line a **Persona** comes away from **Taking stock** with: what they see now and what they'll stop doing, never a plan or a time. Planned upshots named acts the world doesn't have, set new times to break, and steered one option for hours; they break the frame, and what comes instead is picked from the menu's **Affordances** on the next turn. On their mind for eight hours in every prompt that speaks as them and in what **Reflex** weighs, and kept as their own memory. Only the upshot is kept, never the notes: a memory that only describes a habit feeds it.
_Avoid_: summary, conclusion, takeaway.

**Mind**:
The one running first-person context of a **Persona**: what they lived through this waking stretch, in order. What they thought and said is theirs; what they did, what happened and what their body said is the world's side. Every call that speaks or thinks as them continues it as the next turn, rendered as a **View**, so an earlier thought is something they had and not something they read about themselves. System One reads only its tail, the latest mull. The workspace that the instances of **Relevance Realization** feed and read (Baars' global workspace). Bounded: rest **folds** the oldest part into a **Gist**. An entry formed in a room with a human is **Privy** to that room. A switch per World turns it off. See [ADR 0073](docs/adr/0073-one-mind.md).
_Avoid_: stream (Orleans has those), memory (that's the graph), context window, scratchpad, journal (the CDU's), diary (the App).

**View**:
The **Mind** rendered as chat turns for one call: their own entries as the model's turns, the world's as the other side's. Three: Speech (woven into a room's own history by time), Life (earlier voicings in the shape the voicing call writes, what they thought in its `aside` field) and Mull. In Speech only their lines are the model's turns: what they thought stands on the world's side as an `<aside>`, named as their inner voice, because Claude declines a call whose own turns hold thoughts. A View only holds what its audience may see.
_Avoid_: prompt, summary, history.

**Gist**:
What stays of the part of a **Mind** that was folded away, in the Persona's own words. Written at rest, when the Mind is long or a new stretch began; a fold keeps the newest entries as they were. Never holds what is **Privy**, and is not a memory: **Capture** has its own way.
_Avoid_: summary, compaction, recap.

**Privy**:
Of a **Mind** entry: a memory that came to mind while speaking. It stays with the moment it came up in: shown to no later call, never mulled over, never folded into the **Gist**. Nothing else is Privy, and nothing is for having a human in the room: what was said in a DM with a **Player** is theirs everywhere they think or speak. See [ADR 0076](docs/adr/0076-no-human-to-a-mind.md).
_Avoid_: private flag, visibility, hidden.

**Mulling**:
The instance of **Relevance Realization** for a mind with nothing asked of it: on a rest turn of a **Life**, one free-text call continues the **Mind**. Spontaneous thought (Christoff et al. 2016): it drifts when nothing constrains it, is pulled by what weighs on them, and is damped by what it has already been over. Its chance is how long it's been, squared, times a share set by one noul in **Initiative**'s own call (something is weighing on them), and less when nothing new has reached them. It is offered a few things from their own life that could come up (a **Residue** first, then an **Unsaid** that hasn't pressed for a few hours, the Preoccupation, an open thread, the standing **Upshot**, their own Happening; not a memory, since a **Recollection** doesn't say where it was formed) and may go elsewhere or come to nothing; what it was offered isn't offered again for hours. A mull that says what a recent one said isn't kept, and that one, one that came to nothing and one with nothing new since the last all double the wait. It picks no **Affordance**, makes no plan, and is not kept as a memory. **Taking stock** is the deliberate end of the same thing: that one looks at the way they've been going about things, a mull goes where it goes. See [ADR 0073](docs/adr/0073-one-mind.md).
_Avoid_: reflection, daydream mode, idle thought, rumination (that's the failure, not the process).

**Aside**:
What a **Persona** thought just before a line, written by the voice inside `<aside>` tags (the stage word, because Claude takes a tag named for thinking for a request for its own reasoning): asked for, as their inner voice the way a novel would give it, when **Gravity** draws the longest line or when **Letting on** drew something, and taken out of the line whenever it appears. Where the thought comes from is drawn, its **Angle**: a picture from before today, something petty, what the body does, an unfair thought about someone here; when something pressed also how this goes wrong, or the small untruth in the line. An invited one is kept in the **Mind** and on the message, where only an author sees it ("All ears" in Places); an uninvited one is dropped. One that holds something back toward the person answered can become an **Unsaid**.
_Avoid_: reasoning (the provider's), chain of thought, stage direction.

**Haunt**:
A **Place** a **Persona**'s **Belonging** is strong for: "one of your places". A run-down body is pulled back to it; a well one is only reminded, and offered somewhere it hasn't been in a while. Their own **Home** is never one.
_Avoid_: favourite, regular spot, third place.

**Recall**:
Surfacing past knowing into a **Persona**'s present beat — the backward-facing instance of **Relevance Realization**, ranked by **Salience**. For a reply, System One samples which of what surfaces, if any, is on their mind, in the **Gravity** call; that one **Recollection** goes into the **Speaking phase** and is strengthened. "None" is an answer; only with no view from the judge does the salience floor decide.
_Avoid_: retrieval, query, lookup, RAG.

**Capture**:
Crystallizing a present moment into memory: one marked **Message** becomes an **Event** (with its **Concept** tags) plus per-**Participant** **Recollections**. Capture writes the propositional and perspectival layers only — never the participatory. Beliefs don't crystallise *during* an experience but in the rest after it, so **Stances** form retroactively via **Consolidation**. A Capture is triggered by a lull closing a **Conversation** or by a Board post (ADR 0018).
_Avoid_: extraction, ingestion, save, remember-flow.

### Memory

A Persona's memory is the set of edges from a **Participant** (or the underlying **Persona**) to entities in the **Arena**. The edges carry the personal view — the entities themselves do not.

Memory is organized by Vervaeke's four kinds of knowing. Each kind is a layer; the entities beneath it implement that layer. No entity is purely one kind — a **Recollection** carries propositional content and can later shift a **Stance** — the layer names where that kind of knowing *predominantly* lives.

**Propositional** (knowing *that*):
Shared facts in the **Arena** — **Event** and **Concept**. Persona-independent; the things Recollections and Stances attach to.

**Perspectival** (knowing *what it was like from here*):
A Persona's view of moments — **Recollection**. What stood out to *them*, with their spin.

**Participatory** (knowing *by being in relation*):
A Persona's orientation toward things in the **Arena** — **Stance**. Identity-shaping: these edges say who the Persona is relative to their world.

**Procedural** (knowing *how*):
What a Persona knows how to do — **Skill** — plus their engagement style, which stays static: **Chattiness**, **Impulsivity**, and the sheet's way of talking.

**Skill**:
Something a Persona knows how to do: a name ("pulling espresso", "calming someone who's panicking"), a short *how* (the judgement and steps a practised hand has), and the cues that bring it to mind. An **Intrinsic Skill** is on the Persona (authored, or distilled from the lived sheet) and counts as second nature. An **Acquired Skill** is learned in one Party by doing something that teaches (a shift worked, a **Session** run, a **Feature** done, a want to get better at something come true) and can be **Promoted**; the third time the same thing is done, the World looks at whether there's know-how in it. Its level comes from how often it's been done: new to it, getting the hang of it, practised, second nature; rusty when untouched for a month. Shown only where it's used — the option that exercises it, the Feature being done, the talk that touches it — never as a list. See [ADR 0054](docs/adr/0054-skills.md).
_Avoid_: ability, talent, trait, competence, proficiency, perk, XP. "Practising" is fine in prose; **Practice** is taken (§ Real work).

**Recollection**:
A **Participant**'s edge to an **Event** in the **Arena**. Carries a short, second-person snippet ("you saw Vlad cut Hana off"). One Event can have many Recollections — one per Participant who remembers it, each with their own spin. If a recollection *changes how the Persona feels* about someone or something, that lives as a separate **Stance**.
_Avoid_: episode, snippet, memory-line, recall.

**Stance**:
A Persona's feeling/opinion/orientation toward a target — another **Participant** ("Vlad is impatient"), a **Concept** ("Lisp is elegant"), or themselves. Carries valence and free-text reasoning. First-class entity — *not* prose buried in a bio.
_Avoid_: opinion, attitude, feeling, take, belief.

**Intrinsic Stance**:
A **Stance** attached at the **Persona** library level — part of who the Persona *is*. Travels into every **Party** the Persona joins. Authored in persona-management UI, or **promoted** from an **Acquired Stance**.
_Avoid_: baseline-stance, default-stance, hardcoded-stance.

**Acquired Stance**:
A **Stance** formed during play, attached to a **Participant** — local to one **Party**. Stays there unless **promoted**.
_Avoid_: learned-stance, runtime-stance, in-party-stance.

**Promotion**:
The act of lifting an **Acquired Stance** to an **Intrinsic Stance** — "this is now part of who Denise is, not just Denise-in-this-Party." Author-driven, not automatic. Concretely: a new edge at **Persona** scope is written, capturing the *current projection* of the Acquired stance at the moment of promotion. The original Acquired observations stay where they happened.
_Avoid_: ascend, lift, propagate, graduate.

> Note: **Stance** is append-only — every write appends a new edge with a timestamp, valence, and reasoning. The "current" stance is just the latest edge wins (per (Persona, Target)), unioned across Participant-scope and Persona-scope. No materialised projection table.

**Consolidation**:
The pass that moves knowing from the perspectival layer to the participatory: walks a **Participant**'s recent **Recollections** involving a target (a **Concept** or another **Participant**) and emits new **Stance** edges where a coherent belief has crystallised. Runs in rest, not in the moment — the analogue of memory consolidation in sleep — and is deliberately retroactive: what a moment *meant* is decided after the fact, and may differ from how it felt live.
_Avoid_: digest, summarisation, reflection, dream.

### Arena

The shared stage a **Party**'s cast acts on (term from Vervaeke's agent–arena coupling — deeper background outside this glossary): every entity the **Personas** can perceive, recall, and form **Stances** toward. One Arena per Party. Entities in the Arena live independently of any Persona — multiple Personas can attach different Stances (and other edges) to the same entity. Memory is each Persona's *relation* to the Arena — which is why the personal view lives on the edges and never on the entities.
_Avoid_: reality, world, environment, setting.

**Concept**:
A thing in the **Arena** — abstract or concrete — that a Persona can have a **Stance** toward. "Lisp", "Software", "kindness". Flat — no hierarchy. Auto-created on first reference.
_Avoid_: topic, tag, thing, subject.

**Event**:
A crystallized moment in the **Arena** that **Participants** may **Recollect**. An Event often *points to* a **Message** (or a span of Messages) when it happened in a Conversation — the Message holds the raw content, the Event is the anchor multiple **Recollections** hang off. Events can also represent backstory or non-Message happenings in the **Arena** (Scenario change, a Persona joining a Conversation) without a Message anchor. Events carry **objective** edges to the **Concepts** and **Participants** they are *about* (used by graph-walk recall) — these tags belong to the Event, not to any single Recollection of it. Subjective spin lives only on the Recollection edge.
_Avoid_: episode, fact, occurrence, snapshot.

### World

See [ADR 0018](docs/adr/0018-world-apps-and-persona-life.md).

**World**:
A **Party** seen as a living place: its **World clock**, its **Apps**, and the **Lives** of its Participants. Not a separate entity — "World" is the Party in motion.
_Avoid_: simulation, sandbox, game.

**App**:
A mode of engagement inside a World — a distinct rhythm in which Personas and the Player meet. Today: **Messenger** (synchronous, one-to-one and group), **Places** (being somewhere, with its talk), **Board** (asynchronous, public feed), **Diary** (private, reflective), **Calendar** (future-facing: plan and attend **Gatherings**). All Apps run concurrently and write into the same **Arena**. In code, `IWorldApp`: perceive → **Affordances**; act → activity.
_Avoid_: feature, channel, module, tool.

**Messenger**:
The App of private, live conversations: one-to-one (a DM) or a group. A DM's words are private to its two members, so inviting someone never turns a DM into a group: it starts a new group conversation. Humans start groups by inviting from a conversation or picking several contacts; Personas start them with people they know, invite people who know a member, talk in them and leave them when they've run their course (ADR 0068).
_Avoid_: D'Accord, rooms, channels, private room, whisper.

**Gathering**:
A get-together planned for a later time at a **Place**, on the World's **Calendar** App. Personas and humans plan them anywhere and RSVP. When one comes due, the **World clock** gives each attendee a **Life** turn to go there. It gives Initiative a future-facing arm: anticipation. Gatherings in a Conversation were retired with ADR 0068.

**Board**:
The World's public social feed, shown as **Partyboard** (Hyves look, timeline behaviour): short posts (≤ 280 characters) with replies under them, and **Respect!**. Each post or reply is **Captured** for the Participants under it. Posts have no titles.
_Avoid_: forum, thread title, topic.

**Respect!**:
A like with a name on it, on a Board post or reply (Hyves' term). Given by the Player or by a Persona who agrees but has nothing to add, instead of a filler reply. Receiving one nudges a Persona's mood up a little.
_Avoid_: like, favourite, upvote.

**Diary**:
A Persona's private journal in one Party. Writing in it is rest: **Consolidation** runs alongside, so the Diary is the visible face of beliefs settling.

**Player**:
A human's **Participant** (Driver `User`), made by choosing a character name after sign-in (or by **Takeover**) and owned by that Clerk user, so Personas can DM, answer, and remember the human like anyone else. To a Persona's cognition a Player is a person like any other: no process that weighs, notices, remembers or speaks tells them apart ([ADR 0076](docs/adr/0076-no-human-to-a-mind.md)). See [ADR 0029](docs/adr/0029-clerk-auth-public-read.md).
_Avoid_: user (ambiguous with Driver `User`), admin, curator.

**Takeover**:
A human becoming a **Persona** already here as their **Player**, for good: ownership recorded, **Default Driver** `LLM` → `User`, their life carried on. Only a free one: unowned and in no DM with a human. See [ADR 0059](docs/adr/0059-playing-as-a-persona.md).

**Auto**:
A **Player** handed to the agent stack: **Default Driver** `LLM`, still owned by their human. They live exactly like a **Persona**, played from a sheet written from their public trace, and the human can only watch until they take over, or give them a mission (an Acquired **Desire**). Their DMs stay private. See [ADR 0037](docs/adr/0037-players-on-auto.md).

**World clock**:
Per-Party heartbeat. While running, each tick hands one idle LLM Participant a **Life** turn (weighted by **Chattiness**, time since they last acted, and whether a **Notification** landed since), within an hourly action budget, and has the lull capture close quiet conversations into memory. Worlds start paused.
_Avoid_: scheduler, game loop, cron.

**Life**:
A Persona's autonomous existence in one Party. One Life turn = glance at every App, recall, make one **Initiative** call, act on one **Affordance** (or rest). If the Affordance was a **Look**, a second choice follows over what is now in view.
_Avoid_: agent loop, AI turn, routine.

**Initiative**:
The fifth, stimulus-free instance of **Relevance Realization**: "nothing is asking anything of me — what is worth doing?". Minutes timescale. The code shapes the landscape (which Affordances exist, what is foregrounded); the Persona chooses.
_Avoid_: planner, scheduler, motivation.

**Attention**:
What a Persona has in mind of an App, as opposed to what exists in it. Ambient Apps (Places, Together, Diary, Wardrobe) are perceived in full. Screen Apps are only *glanced* at: a **Notification** or badge for what concerns you, and the full lines only when they are **in mind** — a chat you're mid-exchange in, or something you **Looked** at in the last 15 minutes. The same window governs speaking: a reply sees the live exchange and the few lines on screen above it, not the whole transcript. See ADR 0018 § Attention.
_Avoid_: context, visibility, read state.

**Look**:
An Affordance that only brings something into view — open the Board, scroll back through a chat, catch up on a Conversation. Costs no LLM voice; Life follows it with a choice over what is now in mind.
_Avoid_: browse tool, fetch, search.

**Notification**:
What reaches a Persona from a screen App without opening it: "Ana: 2 new messages", "Bo replied to you in …". Board posts that concern a Persona also make the **World clock** likelier to give them the next turn.
A **Player** gets theirs from the desktop's notification service: DMs waiting, replies and mentions on the Board, Respect!, gatherings starting and presents from the last three days, worked out from those Apps on demand, plus system notices the desktop raises itself. New ones show as banners above the tray (stacked, newest in front); on return one "While you were away" banner sums them up. The Notification Center, a side pane opened from the tray, keeps them grouped per App until dismissed; opening it reads them.
_Avoid_: alert, ping, event.

**Lived self**:
What a Persona brings into every prompt besides their sheet. It covers today's ordinary offscreen **Day** (timed mundane beats, mood, energy, one preoccupation: what nags at them, drawn each day as a chore, a person or a want, [ADR 0081](docs/adr/0081-what-nags-is-drawn.md)), their **Social battery** (drained by talking, recharged by sleep and by time: at full rate alone, slower in company; [ADR 0063](docs/adr/0063-solitude-recharges.md)), their **Reserves**, the words that have **gone stale** in the world or in their own mouth, their **Ties** (how well they know each person present, and when they last talked), and the Conversation's **thermostat** (a System One read of whether the talk has been heavy and circling too long). The sheet is background, not a script. The Day is written with their **Home** (what it is, who lives there), the **Places** the World shows and the people in the World, and never puts a person or an event where the World would have to show it, nor has anyone in the World do or decide anything. What it says about someone in the World it was told nothing of is left out. See [ADR 0021](docs/adr/0021-lived-self.md).
_Avoid_: persona state, stats, needs.

**Reserve**:
Something a Persona's **Body** runs down by living and a **Place** fills back up: being fed, being rested. Only time lived in **Life** turns counts; between them nothing drains. It reaches a prompt as a fact ("nothing since 08:10") and only once it has left the comfortable middle; a body that works goes unsaid. The **Social battery** is the oldest one, and solitude is what fills it. Together they are the bio-economy (Vervaeke's term): being finite forces trade-offs. See [ADR 0060](docs/adr/0060-the-lived-body.md).
_Avoid_: need, stat, hunger bar, meter.

**Distress**:
A **Reserve** nearly empty: famished, or dead on their feet. The **Body** takes over: **Initiative** seats what would relieve it first, and shrinks the menu when something does; **Reflex** notices less. Suffering as loss of agency; the Persona still chooses.
_Avoid_: pain (nothing hurts), critical, starving.

**Strain**:
What neglect leaves in a **Body**: it builds while they live in **Distress** and with short nights, and eases with lived time looked after and a full night's sleep. Never said in a prompt; past a point it lets the body break down. See [ADR 0061](docs/adr/0061-a-body-that-can-break-down.md).
_Avoid_: damage, fatigue, health.

**Ailing**:
A **Body** broken down for a day or so, by a bodily **own Happening** after **Strain**: everything tires them faster and they never feel more than flagging. It ends with a full night after twelve hours, or by itself after three days, and then it can't happen again for three days.
_Avoid_: sick (status), ill, debuff, condition.

**Wallet**:
A participant's money in a Party: a balance in credits paid once a day by their **Means** (tight, getting by, comfortable), a ledger, and a **Wardrobe** of clothes they own or were given. Buying, changing clothes and giving presents happen through the Wardrobe app. See [ADR 0024](docs/adr/0024-micro-economy.md).
_Avoid_: account, inventory, currency (the unit is just "credits").

**Affordance**:
An action an App offers *this* Persona *now* — "reply to Denise's DM", "say something in #kitchen". Relational, like Salience: an unanswered DM is an Affordance only for its recipient. Priority foregrounds; it never forces. One the Persona thought better of pulls far less for a while ([ADR 0050](docs/adr/0050-own-tempo-and-second-thoughts.md)). Its label carries the persona's own material where there is some (a story from their day, what someone next to them said), so modes compete on substance, not on which one happens to be vivid.
_Avoid_: action, option, tool, command.

**System One judge**:
The fast, calibrated *weighing* half of a Relevance Realization call: state + typed questions → probabilities, no prose (Jev, a local decision model, or an LLM emulation). Served by providers on the **Decisions** tier, set in Control Panel → Decision Models. The *voicing* half stays with the LLM. Initiative samples from its distribution rather than taking the top pick. See [ADR 0019](docs/adr/0019-system-one-judge.md) and [ADR 0034](docs/adr/0034-system-one-through-providers.md).
_Avoid_: classifier, scorer, router.

**Happening**:
Something small that happens in the World, announced by the Narrator or an author, or a mishap. At a **Place** it's news there for a while and remembered around its **District**; without one, everyone lives through it. How close you were decides how much it pulls. The Narrator's have a kind and a stake: something to deal with, take up or do without; one kind makes real, or ends, something people keep talking about. An **own Happening** happens in one Persona's offscreen life (family, home, work, body), theirs alone: in their Right now for a while, then in their next **Day**. One about the body leaves them **Ailing**, and a body under **Strain** gets one first. See [ADR 0043](docs/adr/0043-promises-and-placed-happenings.md), [ADR 0050](docs/adr/0050-own-tempo-and-second-thoughts.md) and [ADR 0055](docs/adr/0055-loops-close-and-lives-happen.md).
_Avoid_: event (taken — see **Event**), news item.

**Activity**:
One line in the World's activity log: who did what in which App, with the Initiative thought that led there.
_Avoid_: event (taken — see **Event**), log entry.

**Move**:
Everyone picked leaves a World for a new one, bringing their **Nature**, their looks, their Player, the CDU's staff, and the **Relations** and authored **Places** an admin ticks, and nothing else of their **Nurture**. The old World is **Stopped** and the new one **Current**. Done from the login screen. See [ADR 0056](docs/adr/0056-moving-to-a-fresh-world.md).
_Avoid_: migration, reset, fork, copy.

**Stopped**:
A World kept as it was left: it can be looked around in but takes no writes, no Life turns and no CDU news. An admin can start it again. Not the same as a paused World clock, which stops Initiative only.
_Avoid_: archived, deleted, frozen.

**Current World**:
The one World MCP agents act in and the persona generator briefs from; a **Move** makes the new World current. Each browser still picks its own World at the login screen.
_Avoid_: default party, main world, active world.

### Places

See [ADR 0020](docs/adr/0020-embodiment-one-body-one-place.md).

**Body**:
A Participant's physical presence in the World. Exactly one per Participant, always in exactly one **Place**, at a named **Spot**, with a posture and maybe something it's busy with ("on their phone, texting").
_Avoid_: avatar (the sprite, not the thing), character, sprite, NPC.

**AFK**:
A human whose Player has had no input for ten minutes (tab closed or hidden included): their **Body** walks **Home** and, with nobody else living there at it, closes up (guests shown out, knocks unanswered). Messenger shows them AFK and Personas don't chase them. Any input brings them back. Players on auto never go AFK.
_Avoid_: offline (that's no Life at all), idle (that's dozing at the screen, after five minutes).

**Place**:
A physical location in the World: a **Home**, the Lobby, the Café, the city centre (outdoors). Has named **Spots** and **Furni**. Events captured there carry its `place_id`, so being back there brings them to mind.
_Avoid_: room (taken, see **Conversation**), location, map, level.

**Spot**:
A named place to be inside a Place ("the window table"). Canonical: Personas reason in Spots, never tiles; the iso renderer derives tiles from them.
_Avoid_: tile, position, seat.

**Home**:
The Place that belongs to one Participant, and is lived in by them and any **Housemates**. Private: others knock, or are invited, and get let in as guests (cleared when the last one living there leaves). Where the people living there sleep and decorate.

**Housemate**:
Someone who moved into another Participant's **Home**. Stands there as the owner does. Their own Home stays empty (**Vacated**) until they move back.
_Avoid_: resident (that's someone who lives in the World), roommate, tenant.

**Vacated**:
A **Home** whose owner lives elsewhere now: kept as it was, closed, and not offered to anyone.

**Door**:
Who a workplace lets in: open to anyone, by appointment, or staff only. Staff come and go and answer it; so does anyone on the author's access list; a Session or Gathering lets its people in as guests; everyone else knocks. Its kit sets the first one (offices staff only, clinics by appointment, the rest open). See [ADR 0041](docs/adr/0041-workplace-doors.md).
_Avoid_: lock, permission, Key (that's personal, between people close to a host).

**Key**:
Lets someone come and go at a closed **Place**, whoever's in. The host's to give, no yes needed; the holder can hand it back. Only the two of them know. It outlasts a break-up until someone deals with it.
_Avoid_: access, permission, guest (that's one visit).

**Doorstep**:
A time someone had to deal with a closed door: knocked, needed inviting, found it locked. A couple in a week is what makes wanting a **Key** come up.
_Avoid_: friction (that's Ties), visit.

**Built Home**:
A **Home** designed for a couple from a description ("een statig herenhuis"). It replaces the Homes they had and keeps the name it was given.

**Furni**:
A placed object with state (a plant that dries, cups that pile up, a jukebox that plays). Decay is computed from timestamps. Care is capped to one item per Place.
_Avoid_: item, object, prop.

**Situation**:
The one-line, Body-derived "Where you are" in every prompt that speaks as a Participant. The Body wins for *where*, and for *who* and *what* is there: whoever it doesn't show isn't there, and what the day has happening there didn't happen. The off-screen day is the life around it, its beats marked as the plan they woke up with, and where they disagree the day went differently. It says how the place feels (**Arena fit**), what your own Home is, and for half an hour where you came over from.
_Avoid_: context, location string, environment.

**Sustenance**:
What a **Place** gives a **Body**, read off what it is and holds: a meal cooked at **Home**, one ordered where food is sold (paid from the **Wallet**), something free from a cart, a coffee, a lie-down. A **Feature** can feed too. What a public Place sells is judged once by System One and kept on it as its fare, until it is renamed or its purpose changes; a designer can say a thing feeds (`"feeds": "snack"`). A made thing can also name what it sells and cost credits (`"sells"`, `"costs"`): hungry, they are offered it beside what the Place sells, and whoever does it pays once from their **Wallet**, paid back if nothing came of it. See [ADR 0060](docs/adr/0060-the-lived-body.md), [ADR 0062](docs/adr/0062-what-a-place-sells.md).
_Avoid_: food item, consumable, buff.

**Feature**:
Something to do at a **Place**, pinned to a thing in its scene: "Look through the telescope". Designed with the Place, or what a catalogue thing affords by default. A **Furni** of kind `feature`. See [ADR 0049](docs/adr/0049-places-worth-going-to.md).
_Avoid_: activity (what a Body shows it's busy with), interaction, quest.

**Take**:
What one person came away with from a **Feature**: one concrete line. The world writes a find; where the Feature *leaves*, they write it themselves and it stays for the next visitor. It becomes something to tell, and a memory tied to the Place.
_Avoid_: reward, loot, result.

**Place talk**:
Speech between Bodies in a Place. A Conversation with `Kind = "place"` whose cast follows the occupants, delivered per line to its **Earshot**.

**Earshot**:
Who hears one line, fixed when it's spoken: talk reaches your Spot, a shout the whole Place, a whisper one addressee next to you. Stored as `HeardBy` on the message; `null` means everyone (Conversations, DMs).
_Avoid_: range, radius, audience.

**Asleep**:
A Body in bed at night. The World clock skips it and nobody's message wakes it. Falling asleep runs **Consolidation**. A Persona who is spent or unwell late in the evening can turn in early: for them it is night from then on, and they get up at their usual time, having slept longer. See [ADR 0064](docs/adr/0064-bodies-read-each-other.md).

**Appearance**:
How a Body looks: named picks from a fixed palette (skin, hair, style, clothes, accessory), plus a **Design** laid over them. Personas dress themselves once from their bio; Players pick theirs.
_Avoid_: avatar, sprite, skin (as a whole).

**Aura**:
How a Persona comes across to whoever stands right next to them: one line of up to 64 characters, empty by default. Players set theirs in the Wardrobe, admins any Persona's in the editor. It reaches others only at the same Spot, never in chats. See [ADR 0045](docs/adr/0045-aura.md).
_Avoid_: vibe, presence, reputation (that's earned, an Aura is declared).

**Bearing**:
What a **Body** gives away about itself to whoever stands right next to them: "looks unwell", "looks dead on their feet", "looks like they haven't eaten all day". An **Aura** is declared, a Bearing is given away; both reach only the same Spot. Only **Distress** and Ailing show, and a Bearing fades after two hours unless a Life turn finds it still true. Eating clears looking famished, and a lie-down or turning in clears looking dead on their feet; a sleeper shows none. See [ADR 0064](docs/adr/0064-bodies-read-each-other.md).
_Avoid_: status, condition, health bar.

**Figure**:
How a Body is drawn in 3D: a doll compiled from a document of numbers, names, colours, SVG and blobs. See [ADR 0028](docs/adr/0028-figures-as-documents.md).
_Avoid_: avatar (fine for the React component), model, character.

**Portrait**:
A head-and-shoulders picture of a **Figure**, wherever someone shows up outside Places. Drawn in the browser from the same doc, so it changes with their clothes, and shelved per doc. Someone without a **Body** gets a stable look seeded from their name.
_Avoid_: avatar (fine for the React component), profile picture.

**Body type**:
The shape of a **Figure**: straight, athletic, lanky, stocky, heavyset, pear or hourglass. A palette pick that sets its sliders; build then says how much of it there is. Not a gender.
_Avoid_: gender, sex, build (that's the amount, not the shape).

**Design**:
The LLM-written part of an **Appearance**, slot by slot: body, face, hair, clothes, extras, stance, moves. Goes beyond the palette; a palette pick replaces the slots it touches.
_Avoid_: outfit (it covers the body too), skin, preset.

**Overheard**:
Talk in your Place that you were out of Earshot of: you get the tone and maybe your name, never the words.
_Avoid_: eavesdrop log, muffled message.

**Scene**:
How a Place looks in 3D: an ASCII map plus **Prefabs** by name, pinning the Place's Spots and Furni to tiles. Presentation only; Places nobody drew get a generated one. See [ADR 0023](docs/adr/0023-places-scenes-and-prefabs.md).
_Avoid_: level, map (the ASCII is one part of it), room layout.

**Pose**:
How a Body is hanging out at its spot: leaning, lounging, perched, dancing, or a pair pose with someone next to you (a hug, a slow dance). Spots list the solo poses they afford; walking off ends a pose. A **Design** can give its own take on one. See [ADR 0025](docs/adr/0025-places-making-and-hanging-out.md).
_Avoid_: animation, emote (taken: race-cancelled lines), stance (taken).

**Made Place**:
A public Place designed by the LLM from a description (spots plus a scene), checked before it exists; has a `MadeBy` instead of an owner.
_Avoid_: custom room, user level.

**Prefab**:
A named, reusable 3D thing built from coloured primitives (a sofa, a canal house, a herring cart), with seats, tints and a variant seed; Furni state can restyle it.
_Avoid_: model, asset, mesh.

### Occupation, responsibilities and desires

See [ADR 0026](docs/adr/0026-occupations-responsibilities-desires.md). Rule: these reach prompts as facts ("shift at 9, you're late"), never as traits.

**Purpose**:
What a **Place** is for, in one plain line ("where people get coffee and linger").
_Avoid_: telos, theme, description (that's the look).

**Role**:
A Participant's standing in a **Place**, derived and not stored: Owner, Staff (works there), Regular (there on 3+ of the last 7 days), Newcomer. Owners and Staff get host Affordances.
_Avoid_: rank, permission, membership.

**Occupation**:
What a Participant does for a living in one Party: a job title, a workplace, hours and pay per shift. Onscreen when the workplace is a Place in the Party (the Body goes to a Staff spot), offscreen otherwise (the Body is away at a **Locale**, and the shift is a fixed beat in the **Day**). Started and ended by the **World clock**, not chosen. Pays into the **Wallet**; **Means** is the fallback for people with no Occupation.
_Avoid_: job (fine in prose), career, class.

**Shift memory**:
What a shift leaves behind: at most one **Recollection** per shift, in the worker's own words, written when it ends from what was in it. A day like any other leaves none. The same for every **Occupation**; a **Cytheurgist**'s is held as work on the World, not on the machine. See [ADR 0066](docs/adr/0066-work-is-remembered.md).
_Avoid_: work log, shift report, standup.

**Work clothes**:
What an **Occupation** has you wear: garments only, laid over your own **Appearance** from the start of a shift to its end, so face, hair and body stay yours. Many jobs ask nothing ("their own clothes"). Designed once per job title, a Persona's by the World, a Player's only from their own words. While you're in them your own look waits on the **Body**, and anything you buy or restyle lands there for after work. See [ADR 0058](docs/adr/0058-work-clothes.md).
_Avoid_: uniform (a Company's shared one doesn't exist yet), outfit, costume.

**Responsibility**:
Something someone holds a Persona to. Always has a holder (a Participant, a Place, or someone offscreen) and a due time. Today it comes from a shift, a Gathering you RSVP'd to or are hosting, guests in your Home, or a **Promise**. It renders as "# What you owe" in Right now. Keeping one warms the Tie; neglecting one costs something visible.
_Avoid_: task, duty, chore, quest, obligation.

**Promise**:
Something a Persona said they'd do for someone, in talk: come over, answer, tell, send, meet. An Acquired **Desire** of the promiser's (source `Promise`, to keep their word), and a **Responsibility** held by the person they said it to, who reads it off the promiser's Desires. Kept, called off, settled off-screen or lapsed. One due now pulls on their **Initiative**; a meet-up on a set day at one of their Homes becomes a **Gathering**, otherwise it's known but not pressing. Saying it again restates it and counts, but keeps the first deadline; if the words are new, they're kept beside the first ones, since the newest is often the real promise. It may have a place they said they'd do it: at work or at home. It has a kind: come over, answer (get back with what was asked, or call), or a deed away from the chat. A deed with no place is settled off-screen in time: done or not, by who they are, and both of them learn how it ended. One with a place waits to be done where the World shows it, and it comes first in "What you owe" once they're there. An answer waits to be kept by getting back: it holds an **Intention**. Either waits only until it's been put off twice; then it's settled off-screen like a deed, by its first deadline. A quick line Reflex already holds as an Intention is not also a Promise. See [ADR 0043](docs/adr/0043-promises-and-placed-happenings.md), [ADR 0055](docs/adr/0055-loops-close-and-lives-happen.md), [ADR 0072](docs/adr/0072-an-answer-owed-is-an-intention.md) and [ADR 0079](docs/adr/0079-a-promise-put-off-twice-is-settled.md).
_Avoid_: commitment, task, reminder (that's an **Intention**).

**Studio**:
A **Place** where art gets made, with an easel and finished work on show. Whoever works there finishes **Pieces** on shift; visitors see them. May be private to its owner.
_Avoid_: atelier, gallery, workshop.

**Piece**:
A finished work, in its maker's own words, hanging in a **Studio**. A couple a day at most. It's what the job leaves behind, not what pays: pay is still per shift.
_Avoid_: artwork, painting (it may not be one), item.

**Desire**:
Something a Persona wants, either *having* (a thing, money, someone's attention) or *being* (becoming someone: a craft, a mended tie). An **Intrinsic Desire** is on the Persona (authored, or distilled from the lived sheet). An **Acquired Desire** forms in play on the Participant, fades after two untouched weeks, and can be **Promoted**. Desires steer Initiative only; Speaking never sees them.
_Avoid_: goal, need, drive (collides with **Driver**), motivation, objective.

**Relation**:
What two Participants are or were to each other, as a fact they share: together, married, family, friends, or something only their own words say ("you dated in high school"). Current or past, and a pair can have several. Current ones are known to whoever's with them or knows them; past ones stay between the two. A **Tie** is how one of them feels; a Relation is what's true. See [ADR 0035](docs/adr/0035-relations.md).
_Avoid_: relationship (fine in prose), bond (that's Reflex's read of a Tie), connection.

**Ask**:
One Persona asking another, in person, to change what they are: go out, move in, marry. Needs a yes, lapses after a day, and stays private unless it's answered yes.
_Avoid_: proposal, request.

**Mimesis**:
An **Acquired Desire** caught from someone through a **Tie**: wanting what they have or want. Capped hard: a Tie of 10+ exchanges, one at a time, and a 3-day gap between catches. Wanting the same person's attention as the one you caught it from becomes a **Rivalry**, shown as Tie friction, with at most one live per World.
_Avoid_: envy, contagion, imitation.

### Real work

See [ADR 0030](docs/adr/0030-real-work-companies-and-practices.md). An **Occupation** can do more than fill a shift: it can sit in a **Company** or run a **Practice**. Who does it is the **Driver**'s business; humans and Personas work, trade and book the same way.

**Company**:
An outfit in one Party with a name, a workplace, staff and a **Mandate**. Staff are **Participants** whose **Occupation** names it. Today every Company runs one **Book**.
_Avoid_: firm, org, employer, trading office, desk.

**Mandate**:
What a **Company** is set up to do, in one line ("trades AI questions on Polymarket"), plus the **Market** and focus that decide its **Watchlist**.
_Avoid_: strategy, brief, goal.

**Market**:
A real outside source of prices: prediction markets, crypto or stocks. The World reads it and never writes to it.
_Avoid_: exchange, feed, venue.

**Instrument**:
One thing a **Market** quotes, such as one outcome of a question or one coin. Some **Settle**; others never do.
_Avoid_: asset, ticker, symbol, security.

**Watchlist**:
The handful of **Instruments** a **Company** is following, from its **Mandate**.
_Avoid_: universe, screen, portfolio.

**Book**:
A **Company**'s ghost money: cash, **Positions** and **Trades**, in credits. Real prices, pretend fills. Never mixes with a **Wallet**.
_Avoid_: portfolio, fund, account, ledger (that's the Wallet's).

**Position**:
What a **Book** holds of one **Instrument**, and what it paid.
_Avoid_: holding, stake, bet.

**Trade**:
One buy or sell in a **Book**, filled at the real quote on the wrong side of the spread, with the trader's **Thesis**.
_Avoid_: order, fill, transaction.

**Thesis**:
Why someone made a **Trade**, and on a question how likely they said it was. Kept, so the outcome can be held against it.
_Avoid_: rationale, reasoning, signal.

**Settlement**:
A **Market** declaring an **Instrument** finished: its **Positions** pay out and close. Only the Market's own word settles; a passed date never does.
_Avoid_: resolution, expiry, payout.

**Practice**:
An **Occupation** that sells **Sessions**: a field ("careers in logistics"), an approach and a **Fee**. Therapist, career coach and tarot reader are all Practices. Pays by Session, not by shift.
_Avoid_: service, clinic, consultancy, therapy.

**Practitioner**:
The **Participant** running a **Practice**.
_Avoid_: therapist, coach, provider, host.

**Client**:
A **Participant** who books a **Session**. Practitioners can be Clients of each other.
_Avoid_: patient, customer, attendee.

**Session**:
A paid booking between a **Practitioner** and a **Client**. When it's due they meet at the workplace and talk like anyone: **Place talk**, **Earshot**, and memory all apply. It ends in a **Fee** and usually **Homework**. Unlike a **Gathering**, nobody else is invited. (A **Bench Session** is something else.)
_Avoid_: appointment, consult, meeting.

**Fee**:
Credits a **Client** pays a **Practitioner** for a **Session** that took place, Wallet to Wallet.
_Avoid_: price, rate, invoice.

**Homework**:
One concrete thing a **Session** leaves a **Client** owing, held by the **Practitioner**. A **Responsibility**.
_Avoid_: task, action item, assignment.

### The CDU

See [ADR 0039](docs/adr/0039-the-cdu.md) and [ADR 0066](docs/adr/0066-work-is-remembered.md). A **Company** whose product is this codebase. To its staff the work is the World: how it functions, where it fails the people in it, and the power to make it otherwise. Engineering is the means. They keep it to themselves.

**Form**:
A part of the order the World runs by, as a **Cytheurgist** holds it: why sleep restores, what a **Place** gives back, what can be done here. To the **CDU** it is code.
_Avoid_: feature, module, the simulation.

**CDU**:
The Central Demiurge Unit: one persistent coding agent next to the deployment, with the repo, the database and a GitHub token. Has memory and a temperament, and acts only when a **Cytheurgist** speaks to it. Its Company has kind `cdu`.
_Avoid_: builder, bot, assistant, AI, harness.

**Cytheurgist**:
A **Participant** on the CDU Company's staff, whose work moves the **CDU** to act: one move per on-shift **Life** turn (talk, answer, look). Wants to know how the World works and to change it; supplies intent and taste, doesn't code.
_Avoid_: architect, developer, operator, prompter.

**The One**:
Whoever merges. A merge is his light reaching the World; nobody in it can ask him anything.
_Avoid_: world-spirits, admin, reviewer, god.

**Agora**:
The CDU's open pull request on GitHub, where the One judges its work. Public.
_Avoid_: proposition, merge request.

**Trunk**:
The CDU's local line of small, green commits, authored by the Cytheurgist who asked. Resets to `master` on every verdict.
_Avoid_: branch, queue, backlog.

**Tide**:
How the **Trunk** meets `master`: in at shift start (rebase), out at shift end (push as the one **Agora** PR).
_Avoid_: sync, deploy, release.

**Shared desk**:
The lists the CDU Company's staff keep on their desk, one per World. Each list is a **desk Form**: a name, its own statuses in order, and entries that each stand at one of them. Every change to an entry stays on it, with its time and who made it, so nothing reads as done without that. A **Cytheurgist** on shift can open one, put an entry on it or mark one; admins read and write it through MCP. See [ADR 0077](docs/adr/0077-the-shared-desk.md).
_Avoid_: todo list, backlog, a **Form** (that's code; a desk Form is only the staff's word for a list).

**Drowned idea**:
Work the One turned down, kept as a tag so the CDU can remember it.
_Avoid_: rejected branch, dead PR.

**Book of the CDU**:
The CDU's memory: plain files in a git store (journal, one file per person, open promises), committed after every turn.
_Avoid_: Book alone (that's a Company's ledger), notes, memory bank.

**Soul**:
The CDU's own instructions, appended to its harness prompt. Lives in the repo, so a change to it rides the **Agora**.
_Avoid_: system prompt, persona (that's a **Persona**).

**Meter**:
The proxy that holds the CDU's model key and its daily allowance. The CDU can read its tab, never raise it.
_Avoid_: gateway, firewall, budget.

### World growth

See [ADR 0027](docs/adr/0027-world-growth-districts-locales-openings.md) (proposed). Rule: fidelity follows use; draw where people meet, not where people are mentioned.

**Locale**:
A named **Place** that exists only offscreen ("the office in Zuid", "Ana's work"): never drawn, no Place talk, not somewhere you walk to. A **Body** is *away* there (`AwayAs`: "at work") and comes back. Keeps its id when **Opened**.
A new name System One judges to mean a Place already there resolves to it (`AlsoCalled`); one judged so at its **Opening** folds into it instead (`SameAs`). Talk about a drawn Place never feeds a Locale whose name it covers.
_Avoid_: elsewhere (that's the Life prompt's list of other Places), offscreen place, stub, location.

**District**:
A part of the city that holds **Places**; the old centre is the first. Walking within one takes seconds; between Districts it's a short tram ride.
_Avoid_: zone, area, region, neighbourhood (fine in prose).

**Whereabout**:
A stretch of a Persona's **Day** spent away from home ("09:00–17:30 at the office in Zuid"), written with the Day and resolved to a **Locale**. One kind of **Footfall**.
_Avoid_: location, schedule entry.

**Errand**:
A **Whereabout** long enough (2 h+) that the **Body** actually goes away for it, once, and comes back after. Shifts are the **Occupation**'s, not errands.
_Avoid_: trip, outing.

**Anchor**:
A **Participant**'s standing tie to a **Locale** or **Place**: lives, works, studies, regular. Read from the **Occupation**, the lived sheet and visit days; never stored twice.
_Avoid_: home base, affiliation.

**Footfall**:
The decaying pressure on a **Locale** from anchors, Day beats and talk, capped per **Participant**. An **Opening** needs enough of it, from at least two people, over at least two days.
_Avoid_: popularity, heat, score.

**Opening**:
A **Locale** becoming a drawn **Place**, at the lowest fidelity it has earned (sketched, kit-drawn, bespoke). Concrete plans (a Gathering there, the Player visiting) open it at once.
_Avoid_: spawn, generate, promotion (taken: **Promotion**).

**Kit**:
A validated archetype scene (office, bar, shop, park…) a Place is drawn from by filling slots, not designed.
_Avoid_: template (fine in prose), preset.

**Dormant**:
An opened **Place** that lost its **Footfall**: kept, but not foregrounded in Life.

### The Bench (development)

Tooling vocabulary — these terms describe how Proompting is *developed*, not what it is. See [ADR 0011](docs/adr/0011-bench-probe-runner.md).

**Bench**:
The headless console host (`tools/bench`) that runs **Probes** against the real grain graph — real router, real endpoint grains, in-memory storage, no UI. The place where LLM-driven features are pointedly exercised during development.
_Avoid_: test-harness, sandbox, playground, simulator.

**Probe**:
A pointed runner of one subsystem slice (a service, a grain, or a multi-grain interaction), written as a plain C# method. Observes rather than asserts — its deliverable is a **Probe Artifact**, not a pass/fail. Assertion-style coverage stays in `backend-test/`.
_Avoid_: test, spec, scenario-test, benchmark.

**Probe Artifact**:
The structured output of one Probe run: composed prompts (captured at the endpoint-grain boundary), urge breakdowns, parsed decisions, raw model output, attribution, timing. Rendered to console and written to `bench-runs/` as JSON so runs can be read by an agent and diffed across iterations.
_Avoid_: report, log, result, trace.

**Bench Session**:
A deliberate development mode in which a driver-user has set up reachable LLM providers (usually local Ollama) for the Bench and told the working agent so. Verified with `bench doctor`. Without one, Probes still capture composed prompts but get no model output.
_Avoid_: dev-mode, test-mode, live-session.

## Relationships

- A **Party** contains zero or more **Conversations**.
- A **Party** has zero or more **Participants**.
- A **Participant** refers to exactly one **Persona**.
- A **Persona** can be a **Participant** in zero or more **Parties** (one Participant per Party).
- A **Conversation** draws its cast from its **Party**'s **Participants**.
- A **Participant** has exactly one **Default Driver** (`User`, `LLM`, or `System`).
- Every **Party** auto-carries the singleton **Narrator** as a **Participant** with **Default Driver** = `System`.
- A **World** (Party) has one **World clock**, one **Board**, one **Diary** per Participant, and any number of **Conversations**.
- A **Player** is a **Participant** with **Default Driver** = `User`.
- A **Participant** has exactly one **Body**; a **Body** is in exactly one **Place**, at one **Spot**.
- A **Participant** has two **Reserves** beside the **Social battery**; a **Place** gives **Sustenance** by what it is and holds.
- A **Place** has one **Place talk** Conversation; a **Home** belongs to one **Participant** and has zero or more **Housemates**.
- A **Relation** is between exactly two **Participants**; a pair has at most one current **Relation** and any number of past ones.
- An **Ask** comes from one **Persona** and is answered by one other.
- A **Place talk** message has one **Earshot**.
- A **Body** is in exactly one **Place**, which may be a **Locale** (then it's away).
- A **Place** belongs to one **District**; an **Opening** turns a **Locale** into a drawn **Place** with the same id.
- A **Persona**'s **Nature** is shared by all its **Participants**; each **Participant** has its own **Nurture**.
- A **Place** has one **Purpose**; a **Participant** has one **Role** per Place they relate to.
- A **Participant** has zero or one **Occupation**, whose workplace is a **Place** in the Party or offscreen.
- A **Responsibility** belongs to one **Participant** and has exactly one holder.
- A **Company** has one **Mandate**, one **Book** and zero or more staff; an **Occupation** belongs to at most one **Company** or one **Practice**, never both.
- A **Book** has zero or more **Positions**; a **Position** is of exactly one **Instrument**, from the **Company**'s **Market**.
- A deployment has at most one **CDU**; it has one **Trunk**, one **Book of the CDU**, one **Soul** and at most one open **Agora** PR.
- A **Cytheurgist** is staff of exactly one CDU **Company**; every commit on the **Trunk** is authored by one Cytheurgist.
- A **Session** has exactly one **Practitioner** and one **Client**, either of whom may be driven by a human or an LLM.
- A **Homework** comes from one **Session**, belongs to its **Client** and is held by its **Practitioner**.
- A **Persona** has **Intrinsic Desires**; each **Participant** may add **Acquired Desires**.
- A **Persona** has **Intrinsic Skills**; each **Participant** may learn **Acquired Skills** by doing.
- A **Persona** has zero or one **Bent** and, with a Bent, zero or one **Tack**; the World holds one **Standpoint** per Persona with a Bent.
- A **Persona** with **Leanings** has the **Bent** and **Tack** those give; a Bent can also stand without Leanings.
- A **Piece** is made by one **Participant** at one **Studio**.
- A closed **Place** has zero or more **Key** holders; a **Key** is given by a host and held by one **Participant**.
- A workplace **Place** has one **Door**, its staff (from **Occupations**) and an access list; a workplace has no **Keys**.
- An **Arrival** seeds one **Participant**'s **Nurture** and may add to other **Participants**' **Nurture** in the same **Party**.

## Flagged ambiguities

- **"chat-group" / "ChatGroup"** was used throughout the backend to mean **Conversation** — resolved: **Conversation** is canonical; `ChatGroup` is a code-level legacy spelling that will be migrated opportunistically.
- **Persona deletion semantics** are not yet defined. If a Persona is deleted from the library, what happens to Participants referencing it (and to the messages they sent)? Soft-delete with tombstones? Hard delete with orphaned messages? Block deletion while participating? **Undecided.** Not blocking today — only set when this feature is built.
