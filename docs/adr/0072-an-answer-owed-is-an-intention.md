# An answer owed is an Intention: getting back is how it's kept, never by fiat

> Status: accepted. Amends ADR 0043 (Promises), 0055 (settled off-screen) and Reflex's Intentions (ADR 0031, 0071).
> Builds on 0019 (System One weighs, the LLM voices). Vocabulary in `CONTEXT.md`.
> Amended by [ADR 0076](0076-no-human-to-a-mind.md): there is no deadline for humans. Every Intention comes back at a breakpoint and is forgotten after six hours.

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
- **Only a deed and an answer are told apart, and only from like.** An open promise restated absorbs a new one only
  of the same kind (person, come over, answer). An old deed promise doesn't swallow a new answer, and the reverse.
- **A new answer promise in a DM holds a Reflex Intention.** When the speaker newly promises an answer in a DM (in a
  reply or a Life turn), FollowThrough adds the Desire and asks Reflex to hold an Intention for it (`PromisedAsync`),
  keyed to the Desire. Nothing new is held when:
  - the promise restates an open one (and its time doesn't move);
  - the same line also kept or called off an open answer promise to that person ("getting back to you: still nothing,
    I'll let you know later"), so it doesn't start a fresh loop. Keeping a deed or a come-over in the same line doesn't
    count: an answer newly promised beside it holds its Intention. The new promise is still a new Desire, not one said
    again;
  - Reflex got back to them in that chat within the last ten minutes: a promise made while getting back holds nothing;
  - the other one, a Persona, got back to them in that chat within the last ten minutes. Putting them off then is the
    talk going on, not a new loop; without this, two Personas who each owe the other could re-arm each other's get-back
    for good. FollowThrough asks the other's Reflex (`GotBackAsync`), so no grain calls another's.
- **When it is due follows the when they gave.** "Soon" (now, later today, no time) is 20 to 80 minutes after the
  promise. "Tomorrow" is between 9:00 and 12:00 the next morning. A set day the judge can name ("I'll call you Monday")
  is between 9:00 and 12:00 that morning; a set day it can't name holds nothing. The day question now asks for the day
  they settled on for it, not only for a meet-up.
  - *How long it lasts* is ForgottenAfter (6 hours) past its due time, as for any Intention. One owed to a human
    surfaces by twelve minutes past its due time however busy they are, and is never forgotten.
  - *Asleep*, any Intention waits and looks again every 20 minutes. *In a conversation in that chat* (they spoke there
    in the last three minutes, or are answering there now) a promise's get-back waits three minutes and looks again.
    Waiting never leaves a deadline behind the next look: a human's deadline that has passed moves to the next look, so
    Reflex never looks back in time and loops. One still ahead stays where it is.
  - *The gist* is what the other person last said before the promise, which is what Reflex's get-back answers. If they
    said nothing in the last few lines, the get-back is "with what you told them you'd get back to them about".
- **The promise's own line doesn't settle it, and talking on doesn't either.** Speaking in the chat clears Reflex's own
  holds there, as before. A promise's Intention stays until FollowThrough reads it kept or called off (then it is
  dropped at once), until the Persona says it again unprompted (an initiated turn restating it, from Life or Reflex,
  is already getting back, so the Intention goes), or until it comes due. ResponsePipeline notes the line with Reflex before FollowThrough reads it,
  so the line that makes a promise can never clear the Intention it holds.
- **At its time, Reflex asks whether it is still owed.** If anything was said in the chat after the promise's line
  (by message id; by time for an Intention held before ids were kept), one System One call reads the promise's line and
  the lines since, with ten seconds to answer: has the Persona already given it, or has the other let them off (or have
  they said they won't)? Either above 0.6 marks the promise kept or called off and nothing is said. No view (a timeout
  or any failure reading the Desire or the chat), or nothing said since, and they get back as before. This also covers a get-back that FollowThrough's judge was too late for.
- **A held promise doesn't hold their next lines.** Reflex's own hold renews and swallows the next line from that person.
  A promise's Intention does neither: their next line is weighed as usual, and a hold Reflex makes on it sits beside the
  promise rather than replacing it. It isn't rendered in "Still on your mind" either; "What you owe" already says it.
- **The quick line is no longer also a promise.** When the quick line is spoken, Reflex records its message id on its
  hold. FollowThrough makes no promise of that line, and only that line: a reply that lands while the quick line is
  still on its way, or a later line, is read as usual.
- **OffStage settles deeds only.** `SettlesAt` is empty for an answer, as it already was for coming over. An answer that
  is never given lapses as before (24 hours for "soon"), cools the Tie and is not narrated as kept.

This is tuning, not a new path: the Intention, its due time, the breakpoint, the deadline for humans and forgetting are
Reflex's; the kind, restating and lapsing are FollowThrough's and the Desire's.

## What we tried and did not build

Storing what is owed instead of the deferral line. "What you owe" quotes the line they put it off with ("You told Mara
"I'll come back to it", answering "..."). The candidate wording names the thing owed ("You told Mara you'd answer
"..."). On the bench it didn't lower deferral: in the voice, 12 of 40 lines put off again against 14 of 40 as shipped
(kept 0 against 1); in getting back, 34 of 48 against 31 of 48 (kept 14 against 15). Not built; the arm stays in
`Promise_Voice` as "what".

## Bench

All on production threads, Haiku for the voice, the production System One judge (OpenRouter) reading every line the way
FollowThrough does. No fixture contains the line the Persona went on to say; the judge only sees the thread up to it.

- `Promise_Kind`: twenty-one real promise lines, hand-labelled. Answer promises read as answer 24 of 27 times (the
  other 3 are one line, "ik kom er zo op terug", read as coming over by the older "coming" question). Deeds read as deeds
  12 of 15 times; the 3 misses are one line ("het plafond krijg je vandaag nog van me"). The two extra lines,
  "ik kijk nu naar die site en bel je zo" and "die pastei, ik vraag het wel na", read as answer and deed 3 of 3. So an
  answer is rarely taken for a deed, and the off-screen settling deeds keep is not lost.
- `Promise_Kept`: three real promises to get back, made outside the quick line. *Before* is the first chance to keep it
  today, Life following up three hours later; *after* is Reflex getting back at the Intention's due time. What they are
  doing is a neutral beat of their day, as production takes it from the day plan. Each line falls in one bucket: kept,
  kept and promised again, put off again, or neither. 24 lines per arm: before kept 0, put off again 21, neither 3;
  after kept 0, kept and promised again 1, put off again 13, neither 10. Two of the three are a call, which a chat
  line can't keep; after, the call to Denise about her father isn't put off again (8 of 8 neither) but answered for
  what she last said. Before, if Life never picked the follow-up, OffStage would have settled the promise four hours in,
  by fiat. An earlier run with the Doing drawn from the thread ("looking up the number on the site") kept 4 of 42 after
  and 0 before: that text nudged toward keeping, so it was neutralised.
- `Promise_GetBack`: six real get-backs after a quick line, the shipped instruction, 48 lines. The quick line is no
  longer in "What you owe", as in production now. Kept 6, kept and promised again 10, put off again 18, neither 14. Ten
  of the sixteen keeps also read as a new promise. In the risotto get-backs most of those are offers, not deferrals
  ("Bord staat warm op het fornuis, neem het gerust wanneer je er bent"). Either way, a line that keeps one promise and
  makes another no longer holds a new Intention, so it can't re-arm a get-back every hour. Getting back keeps when the
  Persona has the answer in the thread (the risotto, Marijke, the real answer) and puts off again when the answer is
  something they would have to go and find, or a call.
- `Promise_Reflex`: when someone a Persona owes writes, having the promise as a fact in Reflex's state lowered p(now) for
  Dan and Mara and raised Yusuf's slightly. Unchanged by this decision; kept as a probe.

## Consequences

- A promise to get back now comes back once, at the time they gave, instead of maybe three hours later or never, and is
  not narrated as kept when it wasn't. The quick line no longer adds a Desire, a pull on Initiative and an off-screen
  settling of its own.
- The get-back is still the weak point. The voice keeps a promise only when it can: most of these promises are to find
  something out or to call, and in a chat the Persona has nothing new to give. Then it puts it off again, which restates
  the promise and holds nothing new; one made while getting back, or in the same line that kept the last one, holds
  nothing either, so the loop runs at most once per promise. The next step is in the voice or in
  what Reflex's get-back has to give, not in more holding.
- Old Desires without `Answer` are settled off-screen as before until they lapse.
- Old Desires without `Answer` don't absorb new answer promises.
- New grain methods on `IPersonaReflexGrain`: `IsAckAsync`, `PromisedAsync`, `SettledAsync`, `GotBackAsync`, all
  aliased; `NoteSpokeAsync` also takes the message id and whether the turn was initiated. New fields `Desire.Answer`
  (Id 16), `Intention.PromiseId` (Id 12), `Intention.AckedId` (Id 13), `Intention.SaidId` (Id 14) and
  `Promised.SaidId` (Id 7).
