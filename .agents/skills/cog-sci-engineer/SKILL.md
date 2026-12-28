---
name: cog-sci-engineer
description: Use when adding, changing or debugging how personas behave, such as when they speak, notice, act, remember, feel or want; or when touching Reflex, Life/Initiative, the response pipeline, Recall/Capture, the lived self, Desires or System One questions.
---

# Cognitive Science Engineering

Personas aren't scripted. Their behaviour comes from modelled cognitive processes, so change the process, not the outcome.

## Frame

Vocabulary, not knobs: name what you're building in these terms before touching a mechanism. Full definitions are in `CONTEXT.md`.

**Relevance Realization (RR)**: the one faculty behind every "what matters now?" judgement, realized by balancing opposing pulls, never by a fixed rule. It runs as nine instances (state, sequence and interface diagrams in [cognition.md](cognition.md); keep them in step when a process changes):

| Instance | Timescale | Question |
| --- | --- | --- |
| Interruption | ms | Is this worth dropping my draft for? |
| Urge | s | Is this beat worth speaking into? |
| Reflex | s, stimulus-driven | Did I notice it, what do I do, and when? |
| Initiative | min, stimulus-free | Nothing asks anything of me: what's worth doing? |
| Recall | days, backward | Which past moments belong in this beat? |
| Capture | days, forward | What's worth remembering at all? |
| Taking stock | hours, backward, own deeds | What does what I've been doing add up to, and is it working? |
| Mulling | min to hours, stimulus-free, inward | Nothing asks anything of me: where does my mind go? |
| Letting on | s, stimulus-driven, inward | Does this touch what I carry, and do I let it show? |

- **Weigh ⇄ voice**: System One weighs (probabilities, sampled, no prose); the LLM voices and may decline. Ask which one a change is first (ADR 0019).
- **One Mind**: a chatbot is of one piece because its transcript is its self. Each Persona has one bounded running context (the Mind, ADR 0073) that every first-person call continues as its own turns: a global workspace, not another summary. Reading *about* themselves is the failure; let the call continue *as* them.
- **Opponent processing**: keep tensions as tensions (recent ⇄ relevant, speak ⇄ hold back, finish ⇄ interrupt, explore ⇄ exploit). Never fold them into one formula or an argmax.
- **Parasitic processing**: a loop that feeds itself (the story retold until it fills recall, a motif spreading through the cast). The cure is restoring the counter-pull, not a ban.
- **A damper is an expectation**: what a persona has already seen, said or done is predicted, so it pulls less; something new resets it (Andersen, Miller & Vervaeke 2022). Bans push voices together (ADR 0021 #32).
- **The code shapes the landscape, the persona chooses**: RR can't be formalized, only emulated (Jaeger et al. 2024). Code decides what's on offer and foregrounded, never what's relevant.
- **Salience ⇄ Urge**: Salience is pull from the Arena, always relational; Urge is push from within. Memories under salience form the salience landscape: use strengthens, disuse fades.
- **No human to a mind** (ADR 0076): no process here tells a Player from a Persona. Never add a human flag to a Percept, a pull, a prompt or a Mind entry; who has a simulated mind and what a viewer may see are the only things keyed on the Driver.
- **Agent–arena**: a Persona's view lives on edges to shared entities, never on the entities. Affordances are relational too: what an App offers *this* Persona *now*.
- **Consolidation in rest**: Capture writes facts and recollections; beliefs (Stances) form later.
- **Having ⇄ being**: having-desires want a thing; being-desires want to become someone.
- **Bio-economy**: a Body is finite, so living costs something a Place has to give back (Reserves, ADR 0060). A working body is absent: say a Reserve only once it has left its middle. Distress is loss of agency: it narrows the menu, it never chooses. Neglect leaves Strain, and a strained body breaks down (Ailing, ADR 0061).

**Four kinds of knowing (4P)** map onto memory layers:

| Knowing | Layer |
| --- | --- |
| Propositional (that) | Event, Concept |
| Perspectival (what it was like from here) | Recollection |
| Participatory (by being in relation) | Stance, Role, Desire |
| Procedural (how) | Chattiness, Impulsivity, Occupation |

## Mechanisms

Paths are from the repo root. Find symbols by name, since line numbers drift.

| Instance | Code | Rule today |
| --- | --- | --- |
| Interruption | `backend/Services/ResponsePipeline/RaceTrigger.cs`, `PersonaSalienceService` | System One noul vs `CancelThreshold`, before `PnrTokens` |
| Urge | `backend/Services/ResponsePipeline/UrgeMath.cs` | cheap math pre-filter before Reflex; named by full or first name; its round count brakes generated chains, so a typed line resets it; a line only the two of them can hear, or one that opened up to them, is addressed to them (`JustUs`, `OpenedTo`) and brakes later |
| Reflex | `backend/World/Reflex/ReflexMath.cs`, `ReflexWeighing`, `PersonaReflexGrain`, `ResponsePipeline.PerceptOf` | notice filter, System One choice × trait bias, sampled; the room's pressure and the thermostat as facts in the state; torn → the voice may pass; Focus yields when winding down |
| Initiative | `backend/World/PersonaLifeGrain.cs` (`Pull`, `ChoiceTemperature`), `backend/World/Apps/*`, `backend/World/Self/Hooks.cs` | integer pulls prune the menu, System One samples, voicing may decline |
| Recall | `backend/World/Self/PersonaRecall.cs` (every beat), `backend/Services/Memory/SalienceMath.cs`, `RecallRanking.cs`, `Gravity.Recall` | weight × decay + use bonus × refractory, two arms, 3-day horizon, then the recall dampers; for a reply System One samples which one is on their mind (or none) in the Gravity call |
| Capture | `backend/Services/Memory/MemoryExtractor.cs`, `backend/World/LullCaptureGrain.cs` | System One gate, then LLM extraction |
| Taking stock | `backend/World/Self/TakingStock.cs` (`Grip`, `TakingStock`), `PersonaLifeGrain` | (1 − Grip)² × ripe², Grip asked as its loss in Initiative's call, nothing waiting on the menu; free-text look back over deeds and what is on offer; its Upshot (what they see, what they stop, no plan) kept |
| Mulling | `backend/World/Mind/Mulling.cs`, `PersonaLifeGrain.MullAsync` | on a rest pick: ripe² × (0.35 + 0.65 × "something is weighing on them", asked in Initiative's call) × ⅓ when nothing new reached them; free text that continues the Mind; offered only what is their own (no memories), not repeated for 6 h; a mull that comes to nothing, repeats or had nothing new doubles the wait |
| Letting on | `backend/World/Self/LettingOn.cs`, `Crossing.cs`, `Carried.cs`, `Carrying.cs`, `Gravity.WeighAsync` | two choices in the Gravity call: what they want that this goes against (`cross`, drawn first), and the Knot or an Unsaid toward someone present (`stir`); both damped by what pressed lately and by how much they opened up lately (Spent), sampled; show or cover drawn from trust × a safe moment, scaled by Give, and for a want from `stand` × (1 − `peace`); drawn → one cue, an invited Aside and the Depth tier |
| Who acts next | `backend/World/ClockPolicy.cs`, `WorldClockGrain.cs` | weighted by Chattiness, idle time, notifications, availability |

- **System One**: `backend/Services/SystemOne/SystemOne.cs` (`ISystemOneJudge`, `SampleChoice`). Always there (ADR 0044): never branch on "no judge". A missing answer means "no view", so keep the caller's fallback.
- **The Mind** (ADR 0073): `backend/World/Mind/` (`Mind.cs` entries and `MindRules`, `MindView.cs`, `Minds.cs`, `PersonaMindGrain.cs`, `LifeMind.cs`). One log, three Views (`Speech` woven into the room's history, `Life` as voicing JSON, `Mull` as plain thought), because an own turn must look like what the call writes. In Speech a thought is on the world's side as `<aside at>`: Claude declines (`reasoning_extraction`) a call whose own turns hold thoughts, that asks "what goes through your head", or whose tags are named for thinking (`thought`, `musing`, even `inner-speech`). Word it as the character's inner voice, by name and never as "you", keep the tag a stage word, and replay recorded prompts with the `Mind_Replay` probe before changing that wording or a tag name. The same holds for a JSON field: the Life voicing's is `aside` (`LifeChoice.Aside`), because one named `thought` or `reasoning` is declined in the same replay. A mull's plain prose is not. Speech side in `backend/Services/ResponsePipeline/MindSpeech.cs` and `ThoughtGate.cs`.
  - A state change enters once, as an event, and is then in the past: don't also restate it in the prompt.
  - Nothing is private to a room for having a human in it (ADR 0076): what was said in a DM is theirs in a mull, the Gist and other rooms. Only a memory that came to mind while speaking (`recalled`, `MindRules.Bound`) is shown to no later call and kept out of the fold.
  - A thought before a line (Aside) is asked for only when Gravity draws the longest line or something pressed; uninvited ones are dropped, so when a Persona stops to think stays System One's. What it is asked for is a drawn angle (`Angle.cs`, ADR 0082): one fixed wording has one commonest answer, and the cast converges on it. When Asides start to sound alike, look at the ask before the history.
  - Only an author sees an Aside (`AccessRules.Shown`); never send one, or the provider's reasoning, to another client.
  - A line Claude declines is asked again without the Mind, so the Mind can cost a Persona a retry and never a reply.
  - Own turns in a row are kept apart (`<later at>`), so a call never sees two of its own outputs run together.
  - Rest folds the oldest entries into a Gist; the per-World switch (`WorldClockState.Mind`) turns it all off.
  - Measure with `python3 tools/mind/measure.py` (feed snapshots) and read a Mind with the `get_mind` MCP tool.
- **What gets to them** (ADR 0075): `backend/World/Self/Bent.cs` (`BentRules`, `BentPrompts`, `Bents`), read off the lived sheet in `LivedSheet.cs` (`EnsureBentAsync`). A Bent and a Tack reach a model only as a Standpoint: one or two sentences, no label.
  - Standpoint is a fact in appraisal, Reflex, Gravity, Initiative, Capture, Stance consolidation and Intrinsic Desire distillation. Never amplify mood or warmth after weighing.
  - Never put it in speech or thought. Residue offers a line to the Mind. A Tack is a distinct Intrinsic Skill (`TackSkills`); sustained practice can suggest one to an author without writing Nature. Cast balance informs generation and Roll, not a Persona's choices.
  - Baseline sensitivity survives a Tack. Dynamics: attention, distress, noise, skill match, ideas and switching effort affect battery; focus shapes Recall, Residue and Mulling; Mimesis and rivalry vary by leaning, and company changes restlessness.
  - Unknown means nothing: no Bent, no line, and every call weighs as before. Humans have none.
  - Authored as Leanings (ADR 0078, `Leanings.cs`): six numbers, highest is the Bent, runner-up from 30 the Tack. Read axes off `BentRead.Axes`, never off the Bent alone: a slight Bent pulls half as hard. Full-on goes in the Standpoint's words, never a gain.
- **What they carry** (ADR 0080): `backend/World/Self/Knot.cs` (`KnotRules`, `KnotPrompts`, `Knots`), `Carried.cs` (`CarriedRules`, `PersonaCarriedGrain`), `LettingOn.cs`, `Carrying.cs`. Depth is gated by relevance, never always on.
  - A Knot (sore, cover, want) and a Lens are Nature: authored, or read off the authored sheet (`LivedSheetGrain.EnsureKnotAsync`), never off the lived sheet and never into it.
  - A reading adds nothing: it quotes the sentence it rests on (`from`), and `KnotRules.Grounded` drops a Knot whose sentence isn't in the sheet or that names someone new. The first wording made up relatives and deaths on live sheets; check a reader's output against its source with `Depth_Grounded`, never by whether it sounds fitting.
  - The Knot is state for System One (`# What X carries` in the Gravity call: the sore and the want, never the cover, which made everyday talk look like a pressing moment) and reaches the voice only as a cue when Letting on draws it: an event in the second person, with no label and none of these words. The Lens sits under the sheet (`KnotRules.WithLens`).
  - An Unsaid forms from an Aside that held something back (`Carrying.After`, one System One call after the line: `kept`, `out`), never from a shown moment. One per person, three in all. It presses when that person is present, is offered to a mull, fades, and is dropped once said.
  - Give scales the odds of showing, moves both ways in `MomentAppraisal` and drifts home. Never add it to the odds: trust and the moment have to hold first.
  - Depth has to cost something (ADR 0082). Spent damps everything that presses at once: before you add something that can press, check the press rate per line in the logs ("is pressed on"), not only the probe.
  - A want that is crossed has its own question. In one choice with the Knot it was picked where nothing was crossed, and `stand` without its opponent `peace` is near 1 for everybody.
  - No Knot and no Unsaid toward anyone present means no question and no line: every call weighs as before.
  - A Gesture (`Gesture.cs`, in a Place only) is offered by draw; without the offer the line is words only and `SpeechCleanup` strips one written anyway.
- **Dampers**:
  - recall: `SalienceMath.Refractory`, `backend/World/Self/StaleRecall.cs`, `RecallVariety.cs`
  - options: Life's recent-app count, `Settling`, `Shifts.Damping`, `BoardApp.ThreadFatigue`
  - attention: `ReflexMath.Habit` / `Surprise`
  - speech: `backend/World/Self/VoiceWear.cs`, `UtteranceRhythm.cs` (length drawn from the other's line, its odds shifted by Gravity, `Gravity.cs`, ADR 0070), `SpeechCleanup.cs`
  - room: `ConversationThermostat.cs`
  - mind: `Mulling.Same`, `Mulling.WindowAfter`, `MindState.Offered`, `Residue.Refractory`
  - what they carry: `CarriedRules.Willing` (Spent, over everything), `CarriedRules.Give` (drifts home), `CarriedRules.Expected` (a Knot or a want pressed in the last 45 min, an Unsaid in the last 20; what these lose goes to "none" in `LettingOn.Pick`, since scaling an option and renormalising does nothing against a sure judge), `CarriedRules.Faded`, `CarriedRules.QuietAfterPressed`, `Gesture.JustDid`
  - offscreen life: `OwnHappenings.KindMemory`, `OwnHappenings.Others` (the cast's recent own Happenings in the narrator's material, as expected by now); their Home goes in as a fact (`Homes.About`)
- **State**:
  - `SelfMath` in `backend/World/Self/PersonaSelfGrain.cs` (battery, valence, availability, threads)
  - the Day (`SelfMath.DayBrief`, `DayState`, `PlacesYouGo`, `People`) and `SelfRender.Presence` in the same file: the World wins over the Day for where, who and what happened (`SelfRender.Planned`); the Day is written with their Home (`Homes.About`), the Places the World shows and the people in it; what nags at them is drawn per Persona per day as a chore, a person or a want (`SelfMath.NagKind`, ADR 0081), a fact in the Day's material, so change the weights there and not the ask; a preoccupation or Thread naming someone in the World that nothing the Day was given names is left out (`SelfMath.Stranger`)
  - `Bio` in `backend/World/Self/Reserves.cs` (fed, rested, Distress); what a Place gives back in `backend/World/Places/Sustenance.cs`
  - `Ties` in `PersonaTiesGrain.cs`
  - `Belonging` in `backend/World/Self/Belonging.cs` (warmth per Place on the Persona's side, Haunts, ADR 0065)
  - `MomentAppraisal.cs` (mood, warmth and what stays), `FollowThrough.cs`, `ChatAttention.cs`
  - `Bents` in `backend/World/Self/Bent.cs` (Bent, Tack and Standpoint per Persona, kept by `LivedSheetGrain`)
  - `Knots` in `backend/World/Self/Knot.cs` (Knot and Lens per Persona, kept by `LivedSheetGrain`); `PersonaCarriedGrain` in `Carried.cs` (Unsaid and Give per World)
  - rendered by `backend/Services/ResponsePipeline/LivedSelf.cs`
- **Slow learning**:
  - `backend/Services/Memory/ConsolidationService.cs`, `StanceProjection.cs`
  - `backend/World/Desires/`
  - `backend/World/Relations/`
- **Bench**: `tools/bench/Probes/`:
  - `RoomSpeechProbes`, `ReflexProbes`, `RecallScenarioProbes`, `StanceProbes`, `GravityProbes`
  - `BoardProbes`, `PlacesProbes`, `WorkProbes`, `BodyProbes`, `MindProbes`, `BentProbes`, `DepthProbes`

## Building

1. **One question, one place.** Find every path that answers the question you're changing (Room pipeline, Reflex, Life, Board, Places), and change it where they converge. Recall converges in `PersonaRecall`. A Room message runs weigh → voice: the Urge pre-filter (cost), Reflex (System One, whether and when), the Gravity call (System One, how much and which memory), then the Speaking phase (System Two, may pass).
2. **Tune before you add.** If a process exists but misbehaves, fix the general process; don't add a special path beside it.
3. **Layer on an existing process.** Most behaviour is an input to one. For example, entering a room creates a Percept that Reflex weighs; it isn't a new trigger.
4. **Facts go in the state, not in pulls.** If System One can read it from the state, a bias on top counts it twice (ADR 0031). Biases are only for what the state can't carry: numeric traits and norms.
5. **Give every self-reinforcing pull its counter-pull,** written as expectedness, not as a ban.
6. **Show the behaviour it buys.** Change a lever only with a probe that shows the difference.
7. **A real gap needs a proposal.** Ground it in Vervaeke (or other cog-sci) and propose it to the user before building.
