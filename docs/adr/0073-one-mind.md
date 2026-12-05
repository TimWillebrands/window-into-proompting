# One Mind: what a Persona lives through stays in front of them, in their own words

> Status: accepted, unmeasured. Built to be measured in production against the baseline below.
> Takes up the first draft of the RFC `docs/rfc/2026-11-12-the-stream.md`, which its council rejected, and replaces
> that RFC's slices. Builds on ADR 0018 (Initiative), 0019 (System One weighs, the LLM voices), 0050 (second
> thoughts), 0069 (Taking stock) and 0070 (Gravity). Vocabulary in `CONTEXT.md`.

## Context

Talking to a plain chatbot feels smarter and more of one piece than talking to a Persona, and it feels like nobody
in particular: always there, with no day of its own. Memory, a Body and a World were added to cure the second. The
first was lost on the way.

- **A chatbot is of one piece because its transcript is its self.** Everything it said and thought is in front of it,
  in its own words, and the next thing it says continues that.
- **A Persona is structured state and many separate calls.** Each call (the Life voicing, a spoken line, a Board
  post, the Day) builds the Persona again from its own summary of the state. Nothing joins them. In Baars' and
  Dehaene's terms there are specialist processes and no workspace: no one serial, bounded place that every process
  feeds and reads.
- **A thought justifies a pick and is then forgotten.** System One picks, one call voices `{thought, intent,
  decline}`, and `WorldActivity.Thought` is read again only by Taking stock. That is Gazzaniga's interpreter without
  its running story. In the feed, one Persona was "peopled out" in four thoughts within ninety minutes: the phrase
  came from her state each time, not from the thought before.
- **Idle rest is blank.** "Is taking it easy" is System One picking rest: no call, no thought. It is the largest
  single thing Personas do, and in people it is when the mind goes its own way.
- **Speech is handed its meaning.** When a Persona opens a conversation, the Life turn's intent reaches the voice
  as an instruction ("What you mean to get across"). The voice says it without having thought it.

Baseline, Wereld Twee, 2026-12-05 19:37 to 23:02 UTC, 224 Life turns of 13 Personas (`tools/mind/measure.py`):

| Measure | Before |
| --- | --- |
| Life turns with a thought | 60% |
| Idle rest with no thought | 23% of Life turns |
| Mulling or taking stock | 2% (1.2 an hour) |
| Picks thought better of | 15% (26 of 168) |
| Fizzles and errors | 0% |
| Thought length | 180 chars |
| Near-repeat of one of their last five thoughts (word overlap 0.8) | 0% |
| Shares a three-word run with one of their last five thoughts | 51% |

## Decision

- **Each Persona has one Mind.** A grain per Persona per World holding what they lived through this waking stretch,
  in order: what they thought, what they said, what they did and what came of it, what happened to them, what their
  body said. Bounded: at most 120 entries, folded long before that.
- **Every first-person call continues it.** The Mind is rendered as chat turns, a View: their own thoughts and lines
  are the model's own turns, the world is the other side. The Life voicing, a spoken line and a mull each write the
  next turn. Nothing reads *about* the Persona where it can continue *as* them.
- **Three Views of the one Mind**, because an assistant turn must look like what the call is asked to write:
  - *Speech*: woven into the room's own history by time. Thoughts are `<thought>` turns; the room's lines stay as
    they are; what they said elsewhere is an `<elsewhere>` block.
  - *Life*: earlier voicings are the JSON the voicing call writes; mulls and asides are reported on the world side.
  - *Mull*: everything of theirs as plain thought.
- **A state change enters once.** A deed, a Happening near them, their own Happening, a body signal goes into the
  Mind when it happens and is then in the past. What Reflex did (a hold, a greeting, a nod) is a deed too. The
  voicing call no longer gets "What you did recently"; System One still does.
- **System One keeps whether, when and what is on offer.** Urge, Reflex, Initiative and Gravity are untouched. That
  is what keeps a Persona from being always there.
- **System One reads the Mind's tail.** The latest mull, for three hours, is a line in Initiative's state, so what
  they were turning over can move the pick. ADR 0069 showed this route works for an upshot; here it is unmeasured.
- **Mulling: on a rest turn, their mind goes its own way.** One free-text call on the CharacterThoughts tier that
  continues the Mind. It is offered a few things that could come up (a memory Recall already found, an open thread,
  the Preoccupation, the standing upshot, their own Happening) and told it may go elsewhere, or come to nothing.
  - *Weighed in the call Initiative already makes*: one noul, "something is weighing on {name}'s mind right now".
  - *An opponent process, sampled*: the chance is ripeness squared (time since the last mull over 40 minutes) times
    a share between 0.35 and 1 set by that noul, and a third of that when nothing new reached them since.
  - *The damper is expectation*: what a mull was offered is not offered again for six hours; a mull that comes to
    nothing, or says what one of their last three said, doubles the wait, up to six hours.
  - It is a Life turn that picks no Affordance, like Taking stock, recorded as `mull` ("is lost in thought") with
    the mull as its thought. Only drawn when System One picked rest, they are awake, nobody nudged them, and
    taking stock was not drawn first. A mull that comes to nothing is plain rest.
- **A thought before a line, when the moment weighs.** When Gravity draws the longest line, the voice may first
  think inside `<thought>…</thought>`. Whatever the voice writes inside those tags, invited or not, is taken out of
  the line. An invited one is kept in the Mind as an Aside and stored as the message's `Reasoning`; an uninvited
  one is dropped and logged, so that when a Persona stops to think stays System One's call and the habit can't
  feed itself. A voice that only thought and wrote no line is asked again.
- **An intent is their own last thought, not an instruction.** The Life turn notes its thought and intent before the
  App acts. When the voice is then asked to open a conversation with that same intent, it finds it as its own
  previous turn, and "What you mean to get across" is left out.
- **Rest folds.** At a rest turn with 50 or more entries, or when a gap of four hours shows a new stretch began, the
  oldest entries are replaced by a Gist: one call, their own words, what stays with them. The newest 20 stay as they
  were. If the call fails nothing is lost until 90.
- **What is private stays where it was said.** An entry formed in a DM or room with a human in it is Privy to that
  room and reaches only calls that speak in that room. It is never mulled over, never folded into the Gist, never in
  another room's View. When it can't be told whether a room is private, it is treated as private. A thought about
  messaging a human with whom there is no room yet is sealed: no call sees it again.
- **A line is noted once the room has it.** What they said goes into the Mind after the room stored it, so the Mind
  never holds a line nobody heard.
- **A switch per World**, on by default, beside the clock's settings. Off, every call is what it was before.

## What the council said, and what became of it

The RFC's first draft proposed this as "the Stream" and three reviewers rejected it. The author has since decided to
build it. Their objections, taken one at a time:

- **Past turns are examples to imitate; declines invite declines.** Real. The Mind is mostly events, not thoughts;
  a declined thought is never shown as an own turn to the call that can decline; a mull that repeats is not kept; the
  stale-words list still applies to speech. Repetition is measured, and the switch is the way back.
- **Another model continues "its own" turns when a provider falls back.** Routing already keeps a Persona on one
  provider within a tier by a stable hash, and people switch models mid-conversation every day. Not guarded against.
- **A plan that lives in a thought moves nothing.** The tail is in System One's state. Still no plans: a mull is told
  not to make one, and nothing reads a mull as a commitment.
- **Sleep was the wrong reset.** The Mind does not reset. It folds at rest and by a gap, which a Body without a Home
  has too.
- **The seam sends one system and one user message.** `IWorldLlm` now takes turns between them.

## Considered and not done

- **Reported text instead of turns** ("you were thinking: …" in one prompt, the RFC's slice 1). Cheaper and safer,
  and it keeps the model reading about itself. Kept as the fallback if turns copy themselves.
- **Conversation lines stored in the Mind.** One write per line heard by everyone present. The room already has
  them; the Speech View weaves them in.
- **Mulling over what a human said in private.** A mull would then be private too, and so would whatever it moved.
  Left out until there is a reason.
- **A mull kept as a memory.** Self-talk in Recall retells itself until it fills it. The Gist is not captured either.
- **Dropping the length cue, the stale words or the Day from speech.** Unmeasured; one change at a time.
- **One model per Persona across tiers.** Tiers are the admin's choice.

## Consequences

- One more noul in Initiative's call; on some rest turns one CharacterThoughts call; now and then a fold call. The
  voicing call and every spoken line carry up to a few thousand tokens more.
- A human waiting on a DM waits a little longer when the Persona thinks first.
- A wrong belief can now persist for a stretch. The world's facts enter as events beside it; nothing else corrects it.
- A mood can colour everything after it until the fold. That is what a mood does; the fold and the Day are the
  counter-pull.
- A Persona's Mind is empty at deploy. On their first Life turn it is seeded from their last twelve activities
  that carry a thought, Messenger left out, and fills from there.
- A mull can be offered a memory Recall found, and a Recollection does not say where it was formed. The Life
  thought draws on the same memories and is public in the feed today, so a mull widens that exposure; it does not
  open a new one. Closing it needs the memory graph to carry where a Recollection came from.
- The feed leaks today, apart from this change: a pick thought better of, a fizzle and an error are recorded under
  `life` with their thought, also when the option was a DM with a human. The Mind marks those entries Privy from the
  option itself, so it does not add to the leak; the feed is not fixed here.

## How it is measured

`python3 tools/mind/measure.py snapshot` saves a World's feed, which holds about three hours; `report` gives the
table above. To watch: repeated thoughts must not rise; picks thought better of and fizzles must not rise; the
three-word-run share is the early sign of self-imitation. Mulls an hour, asides and folds are in the log (`Mull`,
`Aside`, `Mind`). An admin can read any Persona's Mind (`get_mind`). Token cost and latency per call are in PostHog's
`$ai_generation`, before and after the deploy. The Bench has `Mind_*` probes that run a call with and without the
Mind.
