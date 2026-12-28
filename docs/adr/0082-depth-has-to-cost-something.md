# Depth has to cost something, and a want can be crossed

> Status: accepted, built on 2026-12-28. Unit- and grain-tested; the weighing, the voice and the numbers were tried on
> recorded production data and on production's models. **Not yet read in production**, see "What is not verified".
> Amends ADR 0080 (Letting on, Give, the Unsaid, who sees an Aside), ADR 0073 (how an Aside is asked for and where it
> is kept) and ADR 0071 (the round caps). Vocabulary in `CONTEXT.md`.

## Context

Nine and a half days after ADR 0080 shipped we read the production logs and the Minds of the cast. It worked, too
well. The rare moment had become the usual one.

- **Something pressed on 44% of the lines** (1,751 of 3,959), and 1,086 of those let it show. The only dampers were
  per thing: a Knot for 45 minutes, an Unsaid for 20. With a Knot and up to six Unsaids there was always another.
- **Give only went up.** It moved by how a shown moment went, and almost every one went well (mean 0.61, where 0.5
  changes nothing). Anne stood at 1.00, Inês at 0.95, Mirjam at 0.94, Denise at 0.88. Nobody covered any more, so nothing
  was left for an opening to mean.
- **It fed itself.** Letting something show invites an Aside, the Aside becomes the next Unsaid, and that presses next
  time. About half of the 1,072 Unsaids were made right after something was shown.
- **Openings fell flat.** 411 of the 1,086 shown lines were followed within 25 seconds by a silent skip: in a Place a
  line that names nobody is addressed to nobody, also when only one other person is there to hear it.
- **Every thought was the same thought.** Asides went from about 45 to about 240 a day, and the share built on the same
  few words ("ik wil het hardop zeggen", "durf", "iemand") from 45% to 70%.
- **Nobody wanted anything from anyone.** Two people who both open up agree. The roleplay we hold the cast against runs
  on people who want different things and say so.

One evening shows most of it. Alone with Justin in his kitchen, Denise finally asks him to say that their night was good.
The chain brake skipped his turn (`urge=0.40, rounds=4`), and three minutes later he was catching up on the group chat.
The same evening Justin and Dan each wrote "Ik wil het niet meer zo doen", in the same words.

## Decision

- **Opening up spends something** (`CarriedRules.Spent`). One load per Persona per World, over everything they carry:
  a shown moment adds 1, a covered one 0.5, and half of it is gone after three hours. What presses is multiplied by
  0.45^load, and what is taken off goes to "none of it". The per-thing expectedness of ADR 0080 stays. It is the same
  idea one level up: having just done this at all is expected by now.
- **Give can fall, and it drifts home.** A moment that went badly takes off up to half of it, one that went well closes
  up to 15% of what is left, and with a half-life of four days it goes back to where it stood: 0.2, or what an author
  set. Trust in a person is the Tie's; Give is only how loose they are these days.
- **One Unsaid per person, three in all.** A new one doesn't replace one toward the same person until that has stood
  for a day. It fades after a week. After a shown moment nothing new is kept: they just said it. The bar for keeping one
  went from 0.5 to 0.65.
- **A want can be crossed** (`Crossing`). What presses can now also be something they want: a Desire on their mind, or
  a promise somebody here made them and has put off again (ADR 0079). It has its own question in the Gravity call
  (`cross`, "none of it" first), and what they do with it is two opposed ones: would they let this pass (`stand`), and
  would they rather keep the peace (`peace`). Drawn, the voice gets one cue: they don't let it pass, or they do and it
  costs them something. A crossing is drawn before the rest, and goes through the same load.
- **Just the two of them is addressed.** A line in a Place that only one other person can hear is said to that person,
  and a line that let something show is said to the one it was opened to (`OpenedTo`), whoever else is there. Both are facts
  in the Percept ("says to Mara, with nobody else near"). An exchange between generated lines stops after six rounds in a
  DM and eight face to face, two more after an opening, also when the last line is a question.
- **Rounds are counted from what they could hear.** The count was over the whole Place, so talk at one table braked the
  other, and somebody typing at one lifted the brake at the other. A private exchange counts only its own lines, so being
  taken aside after a long evening with everybody starts at zero.
- **A thought comes from a drawn angle** (`Angle`): a picture from before today, something petty, what the body is
  doing, an unfair thought about someone here. When something pressed also how this goes wrong, and when they cover it the
  small untruth in what they are about to say. The code draws where the thought comes from; the Persona writes it.
- **A tier for these lines** (`CharacterDepth`). When something pressed, the voice call goes to the providers of that
  tier, then to Character Voice, then to General. With nothing on the tier nothing changes. A Reserved provider stays out
  of it as out of every pool, so a model that is kept for pinned Personas needs an entry of its own for this tier.
- **An Aside is an author's to read.** It has a field of its own on the message (`Aside`) and is no longer kept as the
  provider's `Reasoning`. Only an admin gets either, over HTTP, over the socket and in a Papertrail. In Places it
  shows above the line under "All ears (author)". This answers open question 1 of ADR 0080.

### Why these shapes

A load, not a quota: a quota is a rule the cast would press up against, and a really heavy evening should still be
possible. It only has to be less likely than the first time.

An own question for crossing, because in one choice with the Knot and the Unsaids a want was picked where nothing was
crossed. What they do about it is two pulls, because "they would not let this pass" alone came out near 1 for everyone:
asked only that, a judge says yes. What a person does is what is left of it after wanting peace (opponent processing).

A drawn angle, because the wording was the cause. The old ask ("what X doesn't say: the thing under the line") has one
commonest answer, and a cast converges on it (ADR 0021 #32). We first suspected the history, since old Asides are woven
into the chat; cutting it made no difference.

## What the recorded data and the bench show

**The load**, replayed over the 9.5 days of logged presses: 17% of the lines press instead of 44%, 10.5% show, and per
Persona per day the median is 5 presses, the 90th percentile 8, the most 14. **Give**, replayed over the same
appraisals: median 0.31, 5th percentile 0.17, 95th 0.55, highest 0.70.

**`Depth_Crossing`** (`pplx-decider-v1.2`, 36 calls, none lost): 0.99 where a line goes against something they want, 0.14
where it doesn't (highest 0.38; it takes 0.5 over all their wants together to be drawn, since a line can go against
two at once). In one choice with the rest: 0.98 and 0.23.

**`Depth_LettingOn`** still separates with the new options there: "none of it" 0.95 where nothing presses and 0.16 where
something does; showing 0.54 with one person they trust, 0.02 before a crowd. Judge median 350 ms, on a budget of 1200.

**`Depth_Crossed`**, the voice with the cue, five scenes, 30 calls on each model, none lost or declined. Told not to let
it pass, `claude-sonnet-5-5` held its ground in 10 of 10 lines ("Nee. Ik ben geen agendapunt voor morgen. Zit.") and
`claude-haiku-5-5` in 9; the tenth was a gesture with no words. Told to let it pass, neither said they minded: "Mooi.
Dan ben ik zo klaar met leren."

**The angle**, six recorded voice prompts of production replayed on `claude-haiku-5-5` (120 calls, none declined). The
score is the share of Asides built on the formula words.

| Ask | Formula |
| --- | --- |
| as recorded | 0.67 |
| "the thing itself, not that you want to say it" | 0.92 |
| only the last two Asides woven into the history | 0.75 |
| both | 0.83 |
| **a drawn angle** | **0.51** |

The score undersells it. Read side by side, the drawn ones are about something: "Ik zeg dat ik niet kwaad ben, maar
mijn vingers zijn wit om de hals van de gitaar."

**The model.** The same prompts on `claude-sonnet-5-5` (36 calls over six angles, none declined) gave the best lines by
far: "Voor dit hier heb ik nooit een la gehad, alleen een functietitel en een glimlach." At about $0.015 a line and some
90 pressed lines a day that is about $1.30 a day, next to $1.75 for everything Haiku says. That is why it is a tier and
not the voice.

**Keeping an Unsaid** (45 labelled pairs of Aside and line): from 0.65 it keeps 16 of the 18 that last and 3 of the 27
that don't; from 0.5 it kept 12 of those 27. Two other wordings did no better.

## Considered

- **Raising the bar for pressing.** The judge is right that a line presses; the point is that it is the fifth today.
- **Fewer openings by lowering trust.** Trust is what the Tie says. Making it say less to get rarer openings would hide
  a true fact from the rest of the pipeline.
- **A plot engine that sets two Personas against each other.** The World already knows what each wants and who owes
  whom. A collision should come from that.
- **Sonnet for every line.** ADR 0081 put it at about twenty times the cost of the voice tier.
- **Showing Asides to everybody.** What someone thinks about you is not what you heard. An author reads it as a reader
  does; a Player in the room doesn't.

## Consequences

- The first pressed line after a quiet stretch is worth more, and the fifth in an evening is unlikely.
- Every stored Give starts from home again: nothing recorded when it was set, so all of the climb counts as old.
- Two Personas alone together answer each other more often, so there are somewhat more lines in Places.
- `Reasoning` no longer goes to clients who aren't admins. Nothing in the UI showed it.
- A pressed line can be another model's than the rest of what that Persona says. A Persona pinned to a voice model keeps
  the pool's Depth model for these lines, unless Depth is pinned too.
- The Gravity call reads the Desires of everyone present (at most four), each bounded at 400 ms and side by side; a
  read that fails costs only that person's part.
- Talk at separate tables no longer brakes each other, so a busy Place can be a little livelier.

## What is not verified

- The replay of the load takes each press as it was logged. In the World a press that doesn't happen changes what is
  said next, so the 17% is an estimate. Count "is pressed on" per line in the logs, with `spent`.
- Whether two Personas who cross each other stay crossed, or make up in the next line. The cue asks them not to take
  it back in the same breath; what the other does with it is up to the other.
- Whether an exchange face to face now runs on until its cap.
- The formula share per week. The angles are six; if one of them becomes the new formula, it needs more, not a ban.

## Open questions

1. Should the load differ per Persona? Some people are open all day. The Bent or Give could carry it.
2. Should what was opened to someone make them owe something (they know it now), instead of only being addressed?

## Files

- `backend/World/Self/Carried.cs`, `LettingOn.cs`, `Crossing.cs`, `Carrying.cs`: the load, Give, the Unsaid, crossing.
- `backend/Services/ResponsePipeline/`: `Angle.cs`, `MindSpeech.cs`, `Gravity.cs`, `SpeakingSession.cs`,
  `ResponsePipeline.cs`, `UrgeMath.cs`.
- `backend/World/Reflex/`: `Percepts.cs`, `ReflexMath.cs`, `ReflexWeighing.cs`.
- `backend/Services/Auth/AccessRules.cs`, `backend/Services/Realtime/`: who gets an Aside.
- `backend/Grains/Generation/LlmCall.cs`: the tier. `frontend/src/apps/config-panel/`, `frontend/src/apps/places/`.
- `tools/bench/Probes/DepthProbes*.cs`: `Depth_Crossing`, `Depth_Crossed`, `Depth_Unsaid` with `BENCH_PAIRS_FILE`.
