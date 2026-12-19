# What nags at them is drawn: a chore, a person or a want

> Status: accepted, built on 2026-12-19. Bench on production's General model (`Day_WhatNags`); **not yet read in
> production**. See "What is not verified".
> Amends ADR 0021 (the Day's "one practical preoccupation"). Builds on ADR 0080 (what they carry) and ADR 0047
> (Desires). Vocabulary in `CONTEXT.md`.

## Context

The evening ADR 0080 shipped (2026-12-18), the talk in the World was errands and caretaking on a loop. At the
Sterrenwacht "gebakje" came by six times in one conversation, next to "heb je gegeten?" and "morgen de koelkast,
beloofd". The roleplay we hold the cast against has people whose subject is each other: what one wants from the other,
what was never said, who is jealous of whom.

ADR 0080 gave depth a gate: a Knot or an Unsaid presses, Letting on weighs it, and a cue reaches the voice. That is the
rare moment. What a line is about the rest of the time comes from the Lived self, and there the material is chores
from top to bottom. A recorded voice prompt of that evening (8.5k tokens) held the Day's beats, "Nagging at you", "Going
on in your life lately", "What you owe" and a Mind full of the same boiler.

The source is the Day's ask. It asked for "a practical thing from their own life nagging at them today" and for Threads
such as "an errand they keep putting off". ADR 0021 did that on purpose, to cure a cast that performed its sheets in
metaphors. But a writer asked for a practical thing writes the same one for everybody: on the bench every Day of every
sheet nagged about the boiler quote, the plumber or the tax letter, whoever they were (14 of 14).

It also feeds itself. An errand on their mind is said in talk, becomes a promise ("morgen, beloofd"), comes back as
"What you owe", fills the Mind and is carried into tomorrow's Threads. That is parasitic processing, and the pull that
would oppose it (a person or a want on their mind) was never on offer.

Taking the chores out of one line's prompt does not help. We replayed twelve recorded voice prompts with the Day's
chore lines cut and the lines came out the same: the errands are also in the history, the Mind and the Ties by then.
So the change belongs upstream, where a day gets its subject.

## Decision

- **What nags is drawn, once per Persona per day** (`SelfMath.NagKind`, a hash of who and which day, as Small things
  already are): a practical thing (8), a person (7) or a want (5). The draw goes into the Day's material as a fact,
  "What nags at them today is …" (`SelfMath.WhatNags`), and the ask points at it. The writer still chooses which chore,
  which person and which want.
- **A person** is someone their description names, and something between the two that they haven't said or settled.
  It is all on their own side: what they think, want to say or keep putting off. The other hasn't written, called,
  asked or done anything about it, so the Day still never has someone in the World act (ADR 0021).
- **A want** is something they want for themselves and keep not going after: one of "What they want, lasting" (their
  Desires) when they have any.
- **Threads lead with people** ("someone they are getting closer to, drifting from or keep avoiding") and hold no more
  than one errand, repair or piece of paperwork: given several, the one that matters most is carried and the others go.
- **The preoccupation is one sentence about them, with no "I" and no "you"**. It is read back both to them ("Nagging at
  you") and about them (Thread review, own Happenings).
- **A line about a stranger is left out** (`SelfMath.Stranger`). The Day knows the people in the World by name only, so
  that it keeps them out of its beats. A preoccupation or Thread that names one of them is kept only when something the
  Day was given names them too: their description, their Home, "Fixed today", "At work" or what they want. A first name
  or a family name is enough, so Justin may think of Pieter Voss for Arend Voss. Anything else was made up between two
  people who would both have to remember it, and is dropped and logged ("left out a line about"). The same idea as a
  Knot read off a sheet: a reading adds nothing (ADR 0080).

Unchanged: the Day stays mundane, plain and a little boring, with no metaphor or epiphany. The beats, the voice prompt
and how the preoccupation is rendered are as they were.

A draw, because the code shapes the landscape and the Persona chooses in it. Asked openly what nags, the writer gives
the commonest answer every time, and a cast converges on it (ADR 0021 #32). No System One question, because there is
no state here it could read the answer from.

## What the bench shows

`Day_WhatNags`, on `claude-haiku-5-5` (production's General model), the seven lived sheets of the cast, each from the
same errand-heavy yesterday (three open Threads: bank, boiler, tax letter). Preoccupations counted by reading, Threads
by the probe.

| Arm | Days | Preoccupation is an errand | Says what someone in the World did |
| --- | --- | --- | --- |
| before | 14 | 14 | 0 |
| after, a chore | 14 | 14 | 0 |
| after, a person (first wording) | 14 | 0 | 4 |
| after, a person | 21 | 0 (1 with an errand added) | 1 |
| after, a want | 21 | 0 (4 with an errand added) | 0, 1 in a Thread |

What a person day reads like: Justin "keeps circling back to Arend Voss and the thing he still has not told Arend's
family", Denise "keeps circling the night she slept with Justin and hasn't said a word about it since", Mara keeps
"turning over whether to tell Lena how the year she left still sits in me", Anne has not told her father whether she is
coming for Christmas. A want day: Justin wants to paint again, Denise keeps not booking Kyoto, Mara wants a workshop
she can keep, Dan keeps not sending the book to a publisher.

The first wording ("someone in their life … never what the other did or said") made things up about the cast: "Pieter
Voss has been writing to you", "Justin has been messaging about nothing much all week", and twice something between
them and a person the Day knows only by name. Naming whose description it has to come from, and saying as a fact that
the other did nothing, brought that to one in 21 ("Lena asked again about the spring show").

The sentence form: 5 of 14 preoccupations were written as "I" or "you" before, 9 of 42 after without the rule, none of
28 with it.

The guard, on 28 more Days (14 a person, 14 a want): four lines left out, all of them something made up with a person
the sheet doesn't name (Dan and "the section Mirjam Hoekstra objected to", Anne "letting the coffees with Pieter Voss
stay casual"). One kept line still said what someone in the World did.

Errand Threads fall less: 31 of 35 before, about half after (30 of 57 and 25 of 46). The three they start with are
carried rather than dropped, so "no more than one" is a lean, not a cap.

## Considered

- **Cutting the chores from the voice prompt.** Replayed: no difference to a line.
- **Asking the voice for more** (rewording `ChatStyle` and `InPersonStyle`). Replayed on the same twelve prompts:
  marginal on the model that speaks today.
- **A person every day.** Depth that is always on is what ADR 0080 took out. A chore stays the commonest single kind.
- **Giving the Day their Ties**, so the person can be anyone they met in the World. More state in a prompt nothing
  checks. What is unsaid toward someone they met is the Unsaid (ADR 0080), formed from what they really said.

## Consequences

- On about a third of their days "Nagging at you" is about a person. When that person is in the World and in the room,
  the sentence is in every voice prompt of that day, with only "(your own life, not this conversation)" and Voice wear
  against saying it each time. If it turns into a refrain, the cure is expectedness (something said is expected by
  now), not removing it.
- It is not weighed by Letting on. If production shows it should be, offer the preoccupation there as something
  carried; don't add a second gate.
- A Day still makes up offscreen people where the sheet leaves room (a brother gets a name), as before.
- Threads from before the change fade only as fast as Threads do.

## What is not verified

- Nothing in production yet: no Day has been written with it. Read a few days of `Self day` output and what was said
  in rooms before tuning the weights.
- The bench has no Desires, so "one of What they want, lasting" was not exercised.
- Whether a person on their mind changes what they say to that person. That needs the room read, not the Day.
- The guard reads names as written. A Day in Dutch that opens a sentence with "Dan" would lose that line when someone
  in the World is called Dan. Count "left out a line about" in the logs before trusting it.

## Not decided here

- **Which model speaks.** The same twelve recorded prompts, replayed unchanged on `claude-sonnet-5-5` and
  `claude-opus-5-5`, gave lines with wit, pickup of the other's words and a Gesture taken; on `claude-haiku-5-5` they
  gave the errand again. It is the larger lever and costs about twenty times as much for the voice tier.
- **Own Happenings** are mostly paperwork too (a letter or a bill, the home needs attention, work wants something).
