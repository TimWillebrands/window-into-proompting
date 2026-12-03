# Taking stock: looking at the way you've been going about things

> Status: accepted. Builds on ADR 0018 (Initiative), 0019 (System One weighs, the LLM voices), 0047 (Lack) and 0066
> (work is remembered). Vocabulary in `CONTEXT.md`.

- **Nobody looked back.** A Life turn is System One picking an option, one call voicing `{thought, intent, decline}`,
  and the App acting. `WorldActivity.Thought` was stored and no prompt read it. Every turn saw the world through the
  way they'd been going at it, never that way itself.
- **What it did.** Two Cytheurgists asked the CDU twenty questions of the same shape in a row and concluded nothing
  from the answers.
- **What broke it.** One extra call, first person and free text ("look back over all of it together: what did it add
  up to, is this getting you anywhere, what would?") broke the loop in 25 of 25 samples on both models. Its notes,
  put in the state System One reads, moved the pick itself: p(ask) fell from 0.36 to 0.05 to 0.12 (`Cdu_FrameLoop`,
  `Cdu_FrameLoopPick` on the bench).
- **What didn't.** One remembered line that only described the habit did not help and raised p(ask). What is kept
  has to say what they'll do differently, not what they did.

In Vervaeke's terms this is the shift from transparency to opacity: looking *at* the frame instead of *through* it.
Rumination (abstract: how am I doing?) and constructive repetitive thought (concrete: what would get me somewhere?)
differ in exactly that question (Watkins 2008). And the feeling of grip, how fast things are working out, is what
tells a person it's time (Kiverstein, Miller & Rietveld 2019).

## Decision

- **A seventh instance of Relevance Realization: Taking stock.** Hours, backward, over their own deeds, in their own
  voice.
- **Weighed in the call Initiative already makes.** Beside Lack and Arena fit, System One gets one noul, and **Grip**
  is one minus it: how far what this Persona has been doing lately is getting them somewhere. It is asked as its
  loss ("{name} keeps doing the same thing and it isn't getting them anywhere"), because that wording separates
  stuck from going well best on the judge (`Stock_Grip`). First look only.
- **An opponent process, sampled.** The chance a turn becomes a stock-take is `(1 − grip)² × ripe²`, where ripe is the
  time since they last took stock over a window of 3 h. Squared, a day that is going fine rarely gets there and a stuck
  one does within a few turns once ripe. Having just taken stock, doing it again is expected and pulls
  little; the pull comes back over hours. There is no baseline: a Persona who is always stuck would have a low usual
  and never feel it.
- **Only when there's something to look back on, and nothing waiting.** At least three things lived since the last one
  (as the Diary counts them: resting, looking, writing and taking stock aren't), no nudge, no Distress, nothing
  pressing on the menu (an option at priority 3 or more that isn't for the body: someone or something waiting; Distress
  already speaks for the body, so "Turn in early" doesn't block it), and an answer from the judge. No answer is no
  view.
- **Voiced once, as free text.** The JSON shapes are part of what kept thought shallow. They get the world as the
  voicing call sees it and their own deeds since they last took stock, oldest first, with what they were thinking at
  each: the first reader `Thought` has, then what they could do from here (the options seated this turn and the rest
  line, as System One reads them). It ends with one line, "So: …": what they see now and what they'll stop doing,
  the kind of thing and not only the last case of it, never a plan or a time. That is the **Upshot**, and only its
  first sentence stands: a plan added after it steered one option for hours in the probe. "So: nothing" is the usual
  answer, and the brief says so.
- **The upshot breaks the frame; the Arena makes the next one.** When it was a plan, it named acts the world doesn't
  have (phoning, "the partner"), set new clock times that the next act promised again, and kept steering one option
  for its 8 h (`Stock_Take`). In Vervaeke's terms insight is breaking a frame and making a new one: they break it, and
  what comes instead is realized on the next pick, from the menu's Affordances, with the notes in view for that act.
- **A turn that takes stock picks nothing.** It's recorded as `stock` on `life`, the upshot as its thought.
- **What it leaves.** The notes are in Life's state for the next act only, with what's on their mind, so both System
  One and the voice read them; they go once one thing has been lived since, and after 2 h at the latest. The upshot is in
  "Right now" for 8 h, in every prompt that speaks as them. The upshot alone is kept as their own memory (source
  `stock`), never the notes.
- **Counter-pulls.** It reads deeds and what the Apps show now, not its own earlier notes. A stock-take that came to
  nothing doubles the window before the next, up to 12 h; one that came to something resets it. One whose upshot says
  what the one still standing says (the share of the shorter one's words the other has, `SameAt` 0.6) is expected and
  counts as nothing: nothing new is kept or captured. All the numbers sit together in `TakingStock`.

## Considered

- **The Stream** (`docs/rfc/2026-11-12-the-stream.md`): a day of thoughts replayed as one conversation, read back
  every turn. More context alone gave about half the effect in the probe; the look back is what moved it. And a day of
  the model's own words as its turns is a second identity nobody reviews.
- **A to-do or mission document.** ADR 0051 already learned that a want written down ahead of the world turns into
  invention. A stock-take reads what happened.
- **A baseline like Lack's.** Lack is a surprise against their usual. A Persona who is chronically stuck has a low
  usual grip and would never trip it, which is the case this is for.
- **An Affordance on the menu.** "Think things over" would compete with what they're stuck doing, scored by the same
  frame that has them stuck. Looking at the frame has to come from outside the menu.
- **Keeping the notes as memory.** The probe's descriptive memory fed the habit. Notes describe; the upshot says what
  they let go of.
- **An upshot that plans.** Tried first; see above.

## Consequences

- One more noul on a first look when a stock-take is possible, and now and then one more CharacterThoughts call
  instead of the voicing call.
- Without notes for one act, the pick after a stock-take collapsed onto what the upshot named (p 0.97 on the bench).
  Bounding them to one act keeps that to one pick; the upshot line still colours the next 8 h.
- An unanswered DM from a human who's at the keyboard is pressing, so a loop with a real person isn't looked at while
  they wait.
- The upshot is in Rooms, the Board and the Diary too: it's something of their own on their mind.
- A Persona who has never taken stock counts from their first deed in the last day, so the first one after a deploy
  comes soon for anyone with little grip.
- If the call fails, the turn goes on to the pick as before; nothing is recorded.
- The window and the count of fruitless ones live on the Self grain; the notes age from when they were written, so a
  fruitless stock-take leaves the last upshot standing until it expires.

## Amendment, 2026-12-03: the upshot reaches Reflex, and sameness is weighed

A week in production, 110 of 214 upshots said one thing: they keep putting people off with "later" and will stop. Mara came to it seven times in a row, Vlad seven, Pieter six. It was true. Reflex, which decides whether a private message is answered now, with a quick line, after finishing up or not at all, never saw the upshot, so the next message was put off like the last. And the word-overlap rule, against only the one upshot still standing, caught 5 of 201 repeats, because the wording changes and the motif comes back across days.

- **The standing upshot is a fact in Reflex's state where they could put someone off.** That is a private message, or a group line that names them: the same two kinds that get the now, quick line, after finishing up and leave options. While it stands, the state says, in the third person like the rest of it, that they thought over how they've been going about things and made up their mind, with the upshot in their own words. Elsewhere (a line nobody named them in, speech, someone arriving) it isn't there, because it hasn't been measured there. On the bench (`Reflex_Defer`, real Persona-to-Persona threads, 8 samples a cell, the real judge), p(now) went from 0.04 to 0.41 for Dan in a thread full of his own put-offs, and from 0.22 to 0.89 for Vlad when Pieter asks for the look he promised. At load 0.8 Dan still defers two times in three, and for small talk Vlad's p(now) goes from 0.17 to 0.41 with deferring still the likelier. An unrelated upshot moved Vlad by about 0.13 and the others not at all. The first wording ("came away with") moved Dan only to 0.12. Mara's upshot did not move her with the beat her plan gives for that hour: it says what she resolved, and whether it bears on a message is left to System One.
- **The Direct options keep their wording.** Saying `now` without "dropping what they're doing" raised p(now) by 0.06 at most at load 0. What holds `now` down when they are free is what they are doing: for Mara and Vlad p(now) was 0.21 to 0.29 with a day-plan beat in the state and 0.59 to 0.71 with nothing in it; in Dan's thread of his own put-offs it stayed low either way (0.04, 0.15). That is the state being honest about the plan, not the options weighing it twice.
- **Sameness is asked of System One, against the last few.** The last five upshots are kept with when they came, and those from the last three days are what a new one is held against. After a stock-take with an upshot, System One is asked whether it is something they had already come to, about the same habit, in the same or other words, and which of the earlier ones it is closest to. It counts as the same when the judge says so at 0.5 or more, or when its words overlap one of them at the old bar, so a near-verbatim repeat can't slip through. With no answer from the judge, word overlap alone decides. On real upshots (`Stock_Same`, 4 samples a case) that held for 9 of 9 that said the same and 0 of 10 that didn't, a "putting off eating" trap among them; the highest different scored 0.34, the lowest same 0.71. Word overlap alone found 2 of the 9. Three near-verbatim repeats scored 0.97 or more. Twelve cases kept out of the tuning, six of each, came out 6 of 6 and 0 of 6.
- **Coming back to the same renews it.** A stock-take that lands where an earlier one did still counts as coming to nothing: the window doubles, and nothing new is kept or captured as memory. But the upshot it landed on stands again for eight hours from now, in its earlier words, so what they keep coming back to stays in front of them, and in Reflex's state, for as long as the habit is still running. That time is kept apart from when the notes were written, so the old notes don't come back with it. Damping the look back is the expectation; the counter-pull it gave should not fade while the habit it was for goes on.

What this leaves: a Persona who keeps coming back to the same thing takes stock less often and writes nothing new down, while what they resolved stays standing. The memories the motif already left (source `stock`) are untouched.
