# An answer owed is an Intention: getting back is how it's kept, never by fiat

> Status: accepted. Amends ADR 0043 (Promises), 0055 (settled off-screen) and Reflex's Intentions (ADR 0031, 0071).
> Builds on 0019 (System One weighs, the LLM voices). Vocabulary in `CONTEXT.md`.

## Context

Persona DMs were full of deferrals: "I'll get back to you", "let me check and I'll let you know", "call you tomorrow".
A census of last week's DMs in production (3617 Persona lines, the production FollowThrough judge on 60 lines per
origin) found that about 46% of lines put something off. They came from all four ways a Persona speaks in a DM:

| Where the line came from | Lines | Put something off | Share of all deferrals |
| --- | --- | --- | --- |
| Reflex's quick line ("saw this, I'll get back to you") | 481 | 85% | about 25% |
| Reflex getting back at a breakpoint | 996 | 42% | about 25% |
| A Life turn (following up, starting a chat) | 1061 | 52% | about 33% |
| A reply | 1079 | 25% | about 16% |

The promise machinery had no counter-pull for a promise to get back:

- **Nothing in it brings them back.** A Promise is a Desire. It adds one pull to the person on Initiative's menu, and
  Messenger only offers a follow-up three hours after their own unanswered line. Reflex's Intention, the one process
  that does bring someone back, only exists for a message Reflex itself put off.
- **It is settled by fiat instead.** Four hours after it was made (a "soon" promise), OffStage decides off-screen
  whether it was done and narrates the outcome to both. For "I'll ask the neighbour" that is right. For "I'll let you
  know" it is not: the answer is the thing, and it was never given. Those narrated outcomes then fed memories and
  Taking stock.
- **The quick line counted twice.** Reflex's quick line held an Intention, and the same line also became a promise
  Desire, with its own pull and its own off-screen settling.
- **Getting back defers again.** When Reflex brings them back and they don't have the answer yet, the voice puts it off
  once more (bench below). A second deferral restates the Desire but nothing comes back for it.

## Decision

- **A promise has a kind: come over, answer, or a deed.** FollowThrough's kind question gets a third option: get back
  to them, answer what they asked, tell them something, or call them. The deed option is what is done away from the
  chat: send, check, fix, find or make something. The Desire carries it as `Answer`.
- **A new answer promise in a DM holds a Reflex Intention.** When the speaker newly promises an answer in a DM (in a
  reply, a Life turn, or a get-back), FollowThrough adds the Desire and asks Reflex to hold an Intention for it
  (`PromisedAsync`), keyed to the Desire. A restated promise holds nothing new and doesn't move the first one's time.
  - *When it is due* follows the when they gave. "Soon" (now, later today, no time) is 20 to 80 minutes after the
    promise. "Tomorrow" is between 9:00 and 12:00 the next morning. A set day holds no Intention: the Desire carries it.
  - *How long it lasts* is ForgottenAfter (6 hours) past its due time, as for any Intention. One owed to a human
    surfaces by twelve minutes past its due time however busy they are, and is never forgotten.
  - *Asleep*, any Intention waits until they wake.
  - *The gist* is what the other person last said before the promise, which is what Reflex's get-back answers.
- **The promise's own line doesn't settle it, and talking on doesn't either.** Speaking in the chat clears Reflex's own
  holds there, as before. A promise's Intention stays until FollowThrough reads it kept or called off (then it is
  dropped at once), or until it comes due. When it comes due, Reflex first checks the promise is still open and says
  nothing if it isn't. ResponsePipeline now notes the line with Reflex before FollowThrough reads it, so the line that
  makes a promise can never clear the Intention it holds.
- **A held promise doesn't hold their next lines.** Reflex's own hold renews and swallows the next line from that person.
  A promise's Intention does neither: their next line is weighed as usual, and a hold Reflex makes on it sits beside the
  promise rather than replacing it. It isn't rendered in "Still on your mind" either; "What you owe" already says it.
- **The quick line is no longer also a promise.** If Reflex holds an Intention of its own for that person in that chat when
  FollowThrough reads a line that promises anything but coming over, that line is the quick line, and no Desire is
  made.
- **OffStage settles deeds only.** `SettlesAt` is empty for an answer, as it already was for coming over. An answer that
  is never given lapses as before (24 hours for "soon"), cools the Tie and is not narrated as kept.

This is tuning, not a new path: the Intention, its due time, the breakpoint, the deadline for humans and forgetting are
Reflex's; the kind, restating and lapsing are FollowThrough's and the Desire's.

## What we tried and did not build

Storing what is owed instead of the deferral line. "What you owe" quotes the line they put it off with ("You told Mara
"I'll come back to it", answering "..."). The candidate wording names the thing owed ("You told Mara you'd answer
"..."). On the bench it didn't lower deferral: in the voice, 12 of 40 lines put off again against 14 of 40 as shipped
(kept 0 against 1); in getting back, 34 of 48 against 31 of 48 (kept 14 against 15). Not built; the arm stays in
`Promise_Voice` and `Promise_GetBack` as "what".

## Bench

All on production threads, Haiku for the voice, the production System One judge (OpenRouter) reading every line the way
FollowThrough does. No fixture contains the line the Persona went on to say; the judge only sees the thread up to it.

- `Promise_Kind`: twenty-one real promise lines, hand-labelled. Answer promises read as answer 24 of 27 times (the
  other 3 are one line, "ik kom er zo op terug", read as coming over by the older "coming" question). Deeds read as deeds
  12 of 15 times; the 3 misses are one line ("het plafond krijg je vandaag nog van me"). The two extra lines,
  "ik kijk nu naar die site en bel je zo" and "die pastei, ik vraag het wel na", read as answer and deed 3 of 3. So an
  answer is rarely taken for a deed, and the off-screen settling deeds keep is not lost.
- `Promise_Kept`: three real promises to get back, made outside the quick line. *Before* is the first chance to keep it
  today, Life following up three hours later; *after* is Reflex getting back at the Intention's due time. Two runs,
  42 lines per arm: before kept 0 and put off again 37; after kept 4 and put off again 26. Before, if Life never picked
  the follow-up, OffStage would have settled the promise four hours in, by fiat.
- `Promise_GetBack` (six real get-backs after a quick line, the shipped instruction, 48 lines): 31 put off again, 15
  kept. Getting back keeps when the Persona has the answer in the thread (the risotto 5 to 7 of 8, Marijke 4 to 6 of 8,
  over three runs) and puts off again when the answer is something they would have to go and find (a time, a
  number) or a call.
- `Promise_Reflex`: when someone a Persona owes writes, having the promise as a fact in Reflex's state lowered p(now) for
  Dan and Mara and raised Yusuf's slightly. Unchanged by this decision; kept as a probe.

## Consequences

- A promise to get back now comes back once, at the time they gave, instead of maybe three hours later or never, and is
  not narrated as kept when it wasn't. The quick line no longer adds a Desire, a pull on Initiative and an off-screen
  settling of its own.
- The get-back is still the weak point. The voice keeps a promise only when it can: most of these promises are to find
  something out or to call, and in a chat the Persona has nothing new to give. Then it puts it off again, which restates
  the promise and holds nothing new, so this loop runs at most once per promise. The next step is in the voice or in
  what Reflex's get-back has to give, not in more holding.
- Old Desires without `Answer` behave as before until they lapse.
- New grain methods on `IPersonaReflexGrain`: `HoldsAsync`, `PromisedAsync`, `SettledAsync`, all aliased; new fields
  `Desire.Answer` (Id 16) and `Intention.PromiseId` (Id 12).
