# What they carry: a Knot, a Lens, the Unsaid, and letting on

> Status: built on 2026-12-18 on a direct request for a bold rework; **the design was not reviewed before it was
> built**, see "Open questions for the reviewer". Unit- and grain-tested; the weighing and the voice were probed on
> the Bench against the models production runs. Deployed the same day; the first readings in the live World
> invented backstory, which is fixed in the reader (see "What production showed"). See "What is not verified".
> Amends ADR 0021 and ADR 0038 (the lived sheet keeps no inner psychology), ADR 0070 and 0071 (what the Gravity call
> asks), ADR 0073 (when an Aside is invited). Vocabulary in `CONTEXT.md`.
> Amended by ADR 0082: opening up spends something, Give can fall, one Unsaid per person, a want can be crossed.

## Context

The cast of this World also exists as a long, hand-driven roleplay. Read side by side, the same six people are not
the same people. In the roleplay a line is a small scene: something the body does, what is said, and under it
something that is *not* said, which the reader is let in on. Each of them has one thing in their life that is not
settled, a habit that keeps them off it, and a particular way of seeing that comes from their trade. Between two of
them there is usually something one hasn't told the other. That is what makes them feel like people.

In the World they talk about errands. Reading their Minds and their sheets showed why, and it is not a model
problem:

- **The depth was removed on purpose.** ADR 0021 and ADR 0038 distil the authored sheet into a lived sheet with the
  wounds, the contradictions and the psychology taken out, because a voice that reads its wound in every prompt
  performs it in every line. That fix was right about the failure and wrong about the cure: it removed the thing
  instead of deciding when it applies.
- **Nothing is ever withheld.** An Aside (ADR 0073) is asked for only on the longest lines, and nothing reads what
  it says. A Persona can think one thing and say another, and the difference is gone a moment later.
- **There is no body.** A line in a Place was words only, by instruction.
- **Style rules flattened what was left.** "Skip metaphors" removes the trade-shaped way of seeing along with the
  decoration it was aimed at.

So the gap is not "more backstory in the prompt". It is a missing judgement: *does this moment touch what this
person carries, and do they let it show?* That is a question of relevance, so it belongs to System One, and its
answer is sampled.

## Decision

### The words

- **Knot**: the one unsettled thing a Persona carries. Three lines, written to them in the second person: the
  **sore** place, the **cover** (what they do instead of feeling it, which is what others see), and the **want**
  under it. Part of their Nature (`Persona.Knot`).
- **Lens**: one sentence on how they see things, from their trade and history. Part of their Nature
  (`Persona.Lens`).
- **Unsaid**: one thing a Persona has not said to one particular person, in their own words. Part of their Nurture,
  per World.
- **Give**: how readily a Persona lets things show in this World, 0 to 1. Nurture; it starts low and moves with how
  showing went.
- **Letting on**: the ninth instance of Relevance Realization. With something they carry in reach of the moment:
  does it press, and do they show it or cover it?
- **Gesture**: one thing the body does in a spoken line in a Place, between asterisks.

### The Knot and the Lens are Nature, and the lived sheet stays plain

An author writes them, or the World reads them off the **authored** sheet (Bio and SystemPrompt) with one
General-tier JSON call (`KnotPrompts.Distill`), kept by `LivedSheetGrain` next to the Bent. Not off the lived sheet:
that one has had exactly this taken out. A sheet that shows no unsettled thing gets no Knot ("none" is an answer),
and that Persona weighs and speaks as before. The reading still gives a Lens.

The reading adds nothing. The prompt says so, with the things it was seen to add (a relative, a death, a quarrel, a
missed occasion, a reason), and asks first for `from`: the one sentence of the sheet the sore rests on, word for
word. A Knot is kept only when that sentence is in the sheet (`KnotRules.Quoted`: the whole of it, or six words of
it in a row) and no line names someone the sheet doesn't (`KnotRules.Unnamed`). Otherwise there is no Knot, and the
Lens stays. Those two checks are a net, not the fix: a made-up sore with a real sentence quoted under it and no new
name passes them. What stops the inventing is the wording.

The lived sheet is unchanged. The Knot never goes into it and never into a prompt as a description of the
character. It reaches the judge as state, and reaches the voice only in the moment it is drawn, as something
happening to them now.

The Lens is different, because a way of seeing is not a wound and applies all the time. It is appended to the sheet
under `## How you see things`, with its own counter-pull in the same breath: it shows in what they notice, now and
then, and is not a way of decorating what they say. It reaches every call that builds its identity through
`WorldLlm.Identity`, and the Speaking phase.

The Persona generator now gives a new sheet one such unsettled thing ("ordinary in size, the kind of thing most
families have one of") and makes one of the contradictions the thing they do instead of going near it.

### The Unsaid forms from what a line held back

After every spoken line that came with an Aside, one System One call (`Carrying.AfterAsync`, off the reply's path)
reads the Aside and the line and answers one noul: there is something felt or wanted toward this person that the
line holds back, and it would still be there tomorrow. From 0.5 the Aside is kept as an Unsaid toward the person
answered (or the only other person there).

- At most two per person and six in all; the oldest untouched one makes room.
- One that repeats what is already held refreshes it instead of adding a second.
- It fades after fourteen days untouched. An authored one (`hold_unsaid`) does not fade.
- When a line was drawn to say it, the same call asks whether the line really did (the substance is out in the
  open, not hinted at). From 0.6 it is settled and dropped.

A Persona's own Unsaid is theirs to think about: it is offered to a mull right after what stayed with them, and it
is a line under what is on their mind in a Life turn, when it hasn't pressed for three hours.

### Letting on is weighed in the Gravity call

The Gravity call (ADR 0070, 0071) is the one System One call before every line. It now also carries, when the
Persona has a Knot or an Unsaid toward someone present:

- in the state: `# What X carries` (the Knot's sore and want, each Unsaid with who it is toward and for how long)
  and `# Who these people are to X` (their Ties, one line per person). The cover is not told: it describes what
  they do every day, so everyday talk that resembles it read as a pressing moment;
- a choice, `stir`: which of these, if any, does this moment press on? "None of it: this is just the conversation
  it looks like" is always the first option;
- two nouls: X trusts the people here enough to let them see this; and this is a moment where it is safe to stop
  covering: someone close, and nobody else listening.

Code shapes the landscape and then samples:

- **Expectedness.** A Knot that pressed in the last 45 minutes, or an Unsaid in the last 20, is expected and pulls
  as little as 0.15 of its weight, rising back as time passes. What it loses goes to "none of it", not to the
  other things they carry: an expected moment is just the conversation again. This is the counter-pull that keeps
  a wound from becoming every line. There is no ban and no cooldown.
- Options the judge gave under 0.08 are dropped; the rest are sampled at temperature 0.8, moved by the Bent's
  temperature like every other choice.
- Show or cover is a draw: `sqrt(trust × safe) × (0.5 + Give)`, kept between 0.02 and 0.98. Both have to hold, and
  Give scales the odds instead of adding to them, so a guarded Persona covers with a stranger whatever their Give.

No answer from the judge means nothing pressed.

### What the voice gets

When something is drawn, the Speaking phase gets one cue, one of four. For a Knot: the sore line, then the cover as
what they do "almost before you notice", then either "this time you don't quite manage it, and a little of what's
under it gets through", with the want, or "you don't mention it or anything about it: it only shows in how you
answer". For an Unsaid: "this could be the moment, say it now, as much of it as you can bring yourself to", or "you
don't say it. It still colours what you do say."

The cue is an event in the second person. It names no trait and uses none of the words above.

- **An Aside is invited** whenever something pressed, not only on the longest line, and it is asked for as "what X
  doesn't say: the thing under the line". This is where subtext comes from: the voice writes the held-back thing
  down, so the line doesn't have to carry it.
- **A `stirred` entry** goes into the Mind only when no Aside came. With an Aside the Mind already has it in their
  own voice.
- **Give moves** at the moment's appraisal: if something was shown in the last 45 minutes, Give goes up or down by
  at most 0.08 with how the moment went for them.

### A body, in person

In a Place a line may carry one Gesture: a few words between asterisks that start with the verb, alongside spoken
words and never instead of them. Whether one is on offer is drawn: 0.2, plus 0.45 × Gravity, times 0.35 for each
of their own last two lines that had one, and always when something pressed. Without the offer the instruction is
words only, as before, and a gesture written anyway is stripped. Messenger and the Board stay plain.

A span between asterisks counts as a gesture by its shape (`SpeechCleanup.IsGesture`): it reads like something a
body does, not like a stressed word or two ("*so done*" stays in the line). The frontend keeps the same rule
(`frontend/src/lib/gestures.ts`): the Place's talk log shows a gesture in muted italics without the asterisks, and
the bubbles over a Figure show spoken words only.

The style line about metaphors now reads: your own everyday words; a comparison is fine when it is really how you
see the thing, never as decoration.

### For the author

`get_persona`, `edit_persona` and `move_in` carry `sore`, `cover`, `want` and `lens` ("none" hands it back to the
World's reading). `get_carried`, `hold_unsaid`, `drop_unsaid` and `set_give` read and set what a Persona carries in
a World. `GET /Persona/{id}/carries` gives the editor the current reading.

## Grounding

- **Three selves.** Henriques' tripartite model: an experiential self, a private narrator and a public self, with a
  filter between feeling and narrating and another between narrating and saying. The Persona had the public self
  and, since ADR 0073, a narrator. The Knot is what the first filter guards; the Aside and the line are either side
  of the second.
- **Front and back.** Goffman: what is shown depends on the audience. Hence two facts in the state (who these
  people are, who else is listening) and not a trait.
- **Opponent processing.** Show ⇄ cover is kept as a tension and sampled. A Persona who always covers is a wall,
  one who always shows is the failure ADR 0021 removed.
- **Unfinished business.** Zeigarnik, and Pennebaker on inhibited disclosure: what is held back stays active and
  costs something, and saying it settles it. So an Unsaid presses again, comes up in a mull, and is dropped once
  said.
- **A damper is an expectation** (Andersen, Miller and Vervaeke 2022): what just pressed is predicted, so it pulls
  less.
- **Perspectival knowing.** The Lens is the frame through which a situation shows up at all, which is why it sits
  with the sheet and the Knot does not.

## Considered and not done

- **Putting the wound back in the lived sheet.** Always on is what ADR 0021 measured as "performing the sheet".
- **A second LLM call that plans the subtext.** ADR 0071 took that call out. The Aside does the same work inside the
  one voice call.
- **A rule for when it presses** (keywords, topics, a timer). Relevance is not a rule; the judge reads the moment.
- **A cooldown.** A ban cannot tell a new reason from a repeat; expectedness fades and can be overcome.
- **Give as a bias added to the odds.** Tried first. On production's judge it let a guarded Persona open up to a
  stranger. Scaling keeps trust and the moment in charge.
- **Showing Asides to viewers.** The roleplay shows the reader what is not said. Who may read a thought is ADR
  0073's question and is left as it is.
- **A long arc** (a Knot that loosens, McAdams' narrative identity). Give is the only thing that moves. A Knot is
  Nature and only an author changes it.
- **Importing the roleplay as memories.** A separate job with its own risks (Arrival).
- **Gestures in Messenger.** Nobody narrates their own hands in a chat.
- **A retry for a line that is only a gesture.** None was seen in any probed line.

## Consequences

- A Persona with no Knot and no Unsaid toward anyone present gets the same Gravity call and the same prompts as
  before, apart from the Lens section, the reworded style line and the chance of a Gesture in a Place.
- The Gravity call grows by one choice, two nouls and a few state lines, only when there is something to weigh.
- A line with an Aside costs one more System One call, after the reply and off its path.
- More Asides are written: every pressed line now invites one.
- A voice told to cover can still leak, and one told to show can overshare. The cue asks, it cannot enforce.
- A Player on auto is weighed like anyone else (ADR 0076). Nothing here asks who is human.
- One more grain per Persona per World (`PersonaCarriedGrain`). Removing someone from a World clears theirs and
  drops what others held toward them.

## How it is measured

`tools/bench/Probes/DepthProbes.cs`, with a bench cast of four with authored Knots and thirteen in-person scenes,
each marked for what should press:

| Probe | Asks |
| --- | --- |
| `Depth_LettingOn` | Does the judge tell a pressing moment from a plain one, pick the right thing, and tell a trusted listener from a crowd? Also times the call. |
| `Depth_Show` | Which wording of the show question separates those two? |
| `Depth_Unsaid` | Does `kept` tell a lasting held-back thing from a passing remark, and `out` a said thing from a hinted one? |
| `Depth_Voice` | The voice with and without the cue: does it cover, show, write an Aside, name its own Knot, break form? |
| `Depth_Knot` | Is a Knot read off deep sheets and not off plain ones, and what does the generator now write? |
| `Depth_Replay` | A moment from a live World, weighed again: does the judge press where nothing should? |
| `Depth_Grounded` | Is a read Knot in its sheet? Several reads a sheet, on sheets from a file, printed with the sentence each rests on, to be read against the sheet. |

`BENCH_JUDGE_MODEL` picks the judge and `BENCH_ANTHROPIC_MODEL` the voice, so a run can use what production runs.

## What the Bench showed

Run on production's route: `perplexity/pplx-decider-v1.2` as the judge and Anthropic `claude-haiku-5-5` as the
voice. Jev, the fallback judge, in brackets.

- **Letting on** (13 scenes, twice each): where nothing should press, "none" got 0.92 (0.91); where something
  should, 0.10 (0.02). The Knot where it was meant: 0.90 (0.97). The Unsaid where it was meant: 0.24 (0.45); when a
  Knot and an Unsaid about the same thing both press, the Knot usually wins.
- **Show**: at Give 0.2, odds of showing with one trusted person 0.52 on average (0.37), from 0.39 to 0.67 by pair;
  a stranger in front of a crowd 0.02 (0.06). The first wording asked ("would let it show") did not separate them
  at all (0.20 against 0.23).
- **One leak**: a neutral work question to one of the four gets about 0.25 for their Knot on both judges.
- **Latency**: median 247 ms, slowest 339 ms (182 ms median). None of 26 calls over the 1200 ms budget.
- **Unsaid**: `kept` 0.59 to 0.99 for lasting things against 0.11 to 0.18 for passing ones; `out` 0.97 and 0.98 for
  said against 0.02 for hinted.
- **Voice** (6 scenes, 150 lines over two runs on the final wording; three earlier runs of 44 calls counted the
  same on these): nothing lost or declined, and no line that is only a gesture. An Aside on 30 of 30 pressed lines
  in each arm, against 23 of 90 without the cue. A gesture taken on 59 of 114 lines where one was offered. Lines stay
  about the same length (25 to 35 spoken words in every arm), and the errand scene stays an errand. Covering reads
  as the authored cover: the therapist asks a question back, the builder asks where the corkscrew is, the loud one
  gets louder, and the Aside says why. Told to cover in front of a stranger and a crowd, none of 6 lines named
  the story; it went into the Aside instead. The arms with no cue named it in 3 of 12, so that comes from the sheet,
  and the cue with its Aside is what keeps it in.
- **Afterwards** (18 lines): with a `stirred` entry from 50 minutes earlier in the Mind and no cue now, no call
  was declined and the errand scene stayed an errand, 3 of 3.
- **The probe's own check**: 4 of 150 lines were flagged by its word-overlap check for repeating the Knot. Read,
  none quotes it; two are from arms that never saw the Knot, and two are the want coming through in other words,
  once in a line drawn to show and once in one drawn to cover.
- **Habits**: the same small gesture (a glass set down, a glass turned a quarter) keeps coming back for the same
  Persona across arms. Form slips: one line wrapped in quotes, and in an earlier run one narration in quotes where
  a gesture was meant.
- **Knot** (three runs, judged by whether a Knot read as fitting and not against its sheet, which turned out to be
  the wrong check: see "What production showed"): four deep sheets gave fitting Knots every time; three plain sheets gave none and still a
  Lens. A sheet written about its person in the third person, in an archetype-and-wound format, came back in the
  third person once ("She goes on the attack…"), and one generated sheet came back with a line about the
  description ("…is not mentioned, so the wound here is…"). The prompt now says both, and the reading drops a line
  that is not written to them or that talks about the description; the run after that had neither. The generator,
  three seeds a run: 6 of 9 sheets had a readable Knot before the change, 9 of 9 after. Both arms run long, about
  620 to 660 words against a limit of 550.

## What production showed

Deployed on 2026-12-18. At warm-up the reader wrote Knots for nine of the live cast, and several were made up: a
philosopher whose sheet says "second son of a big family" got a younger brother by name and a dead father; a
student whose sheet says "eldest of three" got a sibling who stopped speaking to her over a missed occasion; and one
whose sheet says his mentor sided with the board was told he had sided with the board himself. A Knot is state for
System One and a cue for the voice, so each of these would have become that Persona's past.

The Bench had not caught it. `Depth_Knot` was judged by whether a Knot read as fitting, never against its sheet, and
its plain sheets were too plain to tempt the reader: the live ones hint at a family and stop.

What was done:

- All thirteen live Personas got a Knot and a Lens by hand, from their sheets only. An authored one wins, so no
  reading is left in that World.
- The reader was reworded and given the two checks above (`KnotPrompts.Version` 2, so every reading is made again).
- `Depth_Grounded` on five live sheets, five reads each, on production's General model, every line read against
  its sheet. The wording as it was: 14 of 25 reads state something the sheet doesn't or turn one of its facts
  round (4 of 5, 5 of 5, 4 of 5, 1 of 5 and 0 of 5 by sheet). The wording as it is, two runs: 1 of 45. That one
  turns the mentor who sided with the board into one "left to face the board alone"; nobody and nothing new was
  added in any of them. The student's sheet gives "none" and a Lens nine times out of nine, the other four a Knot
  every time.
- Same probe, the wording as it is: the five deep bench sheets gave a Knot in 15 of 15 reads and the three plain
  ones none in 9 of 9. Six generated sheets, four reads each, twice: 48 Knots, each resting on a sentence of its
  sheet. One of the first 24 was dropped by the quote check for leaving two words out of the sentence it copied,
  which is why a run of six words now counts; the 44 reads after that change lost none.
- The checks on their own catch little: of the 14 bad reads under the old wording, one named someone new, and the
  one bad read under the new wording passed both.

## What the first live scene showed

An hour after the deploy a Player walked into a Place with two Personas whose Knots were authored. In seven
minutes one of them was pressed three times and covered each time, and her cover is feeding people: the same
pastry was offered in line after line. The Player left calling it cringe. The other was pressed once by a plain
kindness and covered; the Aside held the thing back, it became an Unsaid on its own, and two minutes later he let
it show to the one person it was toward, which settled it (`out` 0.95). That is the arc this was built for.

Two things were wrong, and neither had shown on the Bench:

- **The damper did not bite when the judge was sure.** It scaled the pressed option and the draw then renormalised,
  so a Knot at 0.9 against "none" at 0.05 was still drawn about three times in four a few minutes after it had
  pressed. The unit test for it used an even judge. What an expected option loses now goes to "none"; with a sure
  judge it is drawn again in under one in five right after, and an Unsaid about half the time ten minutes on
  (tested, and the new tests fail on the old code: 307 of 400 right after).
- **Talk that resembles the cover read as a pressing moment.** `Depth_Replay` weighs a moment from a live World
  again. The scene above, four samples a cell: with the cover in the judge's state the Knot got 0.28 and 0.26 on
  two lines of banter, 0.17 and 0.21 without it; two made-up moments that should press stayed at 0.98 and 0.97.
  `Depth_LettingOn`, three samples, with and without: "none" where nothing presses 0.92 to 0.96, the known leak
  0.25 to 0.10; the Knot where it is meant 0.90 to 0.84, most of that from one scene where someone names the
  cover to their face (0.67 to 0.44). The cover is no longer told to the judge. That trades some true presses for
  fewer false ones, on the view that a false press is seen and a missed one is not.

Not fixed: banter about someone else's state still gets the Knot about 0.2 in that scene, so a first press there
stays likely; the cue then plays the same authored cover every time it is drawn, which is what made the repeat so
visible. Seen in the same scene and not from this change: a strained Persona's Reflex missed a question put to
him by name three times running (load 0.95).

## What is not verified

- The World has only just started running with this. How often an Unsaid really forms, how Give drifts over days,
  and whether the 45 and 20 minute windows are right are all untested outside unit and grain tests. Letting on
  being drawn in the live World was not yet looked for in its logs.
- The reader's grounding was read on nineteen sheets by one reader, on Haiku. It still turned a fact round once in
  45 reads of the live sheets, and the checks do not catch that, nor an invention that names nobody new. A sheet
  of another kind, or another General model, can tempt it more. A second call that checks each line against the
  sheet was not built.
- The Standpoint is read by a call of the same kind (ADR 0075) and was not checked against its sheets here.
- A gesture that becomes a habit. The offer is damped by their own last two lines; whether the same gesture keeps
  coming back over a long evening was not run.
- A line told to show can explain itself ("I keep making the company into the apology"): seen once in 15.
- `Mind_Replay` replays the unpressed Aside wording only. The pressed wording and a `stirred` entry in the Speech
  view went through `Depth_Voice` instead: no declines in 60 pressed lines and 18 after a `stirred` entry.
- The Lens's effect on its own was not isolated: every voice arm had it.
- Only Haiku was probed as the voice. Production also sends a share of General calls to other models.
- The Knot-over-Unsaid order when both press is read off the numbers, not probed on its own.
- The editor group ("What they carry") and the Place log's gestures have unit tests and story play tests. They
  were not tried in the running app against a real backend and sign-in.

## Open questions for the reviewer

1. Should an Aside be shown to a viewer when something pressed? It is most of what makes the roleplay read the way
   it does, and today it is stored as the message's reasoning and shown as before. *Answered by
   [ADR 0082](0082-depth-has-to-cost-something.md): to an author, in a field of its own.*
2. Is one Knot enough? The roleplay's people have one main thing each, so one was built.
3. Should Give be authorable per Persona as Nature (a guarded person), instead of only set per World?
4. The existing cast has rich authored sheets, so the World read Knots off them at the first warm-up, and badly
   (see "What production showed"). They are authored by hand now. Should a read Knot be shown to an author to
   accept before it counts, the way a Tack is suggested and not written?

## Files

- `backend/Model/Knot.cs`, `backend/World/Self/Knot.cs`: the Knot, the reading, the cache.
- `backend/World/Self/Carried.cs`: Unsaid, Give, `PersonaCarriedGrain`.
- `backend/World/Self/LettingOn.cs`: state, questions, dampers, the draw, the cues.
- `backend/World/Self/Carrying.cs`: what happens after a line.
- `backend/Services/ResponsePipeline/Gesture.cs`, `SpeechCleanup.cs`, `LivedSelf.cs`, `MindSpeech.cs`,
  `SpeakingSession.cs`, `Gravity.cs`, `ResponsePipeline.cs`: the voice side.
- `backend/World/Mind/Mulling.cs`, `backend/World/PersonaLifeGrain.cs`: the Unsaid in a mull and a Life turn.
- `backend/Mcp/AuthorTools.cs`, `backend/Controllers/PersonaController.cs`: the author's side.
- `frontend/src/lib/gestures.ts`, `frontend/src/apps/places/` (log and bubbles),
  `frontend/src/apps/personas/components/CarriesSheet.tsx` with `carries.ts`: what a viewer and an author see.
- `backend-test/DepthTest.cs`, `backend-test/CarriedGrainTest.cs`, `backend-test/KnotDistillTest.cs`,
  `tools/bench/Probes/DepthProbes.cs`.

## Log

- 2026-12-18: built; probed on production's judge and voice.
- 2026-12-18: deployed. The reader invented backstory on live sheets: the live cast authored by hand, the reader
  reworded and checked against the sheet, `Depth_Grounded` added.
- 2026-12-18: after the first live scene: what an expected option loses goes to "none"; the cover is no longer in
  the judge's state; `Depth_Replay` added.
