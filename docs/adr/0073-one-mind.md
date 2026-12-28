# One Mind: what a Persona lives through stays in front of them, in their own words

> Status: accepted, live since 2026-12-06. Measured in production against the baseline below; see "What production
> showed".
> Takes up the first draft of the RFC `docs/rfc/2026-11-12-the-stream.md`, which its council rejected, and replaces
> that RFC's slices. Builds on ADR 0018 (Initiative), 0019 (System One weighs, the LLM voices), 0050 (second
> thoughts), 0069 (Taking stock) and 0070 (Gravity). Vocabulary in `CONTEXT.md`.
> Amended by [ADR 0076](0076-no-human-to-a-mind.md): nothing is Privy for having a human in the room. Only a memory that came to mind while speaking stays behind.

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
  next turn. Nothing reads *about* the Persona where it can continue *as* them. Speech is the one exception, below.
- **Three Views of the one Mind**, because an assistant turn must look like what the call is asked to write:
  - *Speech*: woven into the room's own history by time. The room's lines stay as they are, their own among them;
    what they thought stands on the world's side as `<aside at>`, named as their inner voice; what they said
    elsewhere is an `<elsewhere>` block. Thoughts were own turns here until production showed Claude declining
    those calls.
  - *Life*: earlier voicings are the JSON the voicing call writes, with what they thought in its `aside` field; mulls
    and asides are reported on the world side as `<aside at>`.
  - *Mull*: everything of theirs as plain thought.
  - Own turns are never run together: between two in a row stands the time of the second.
  - A thought they thought better of is not shown where the call could do it after all: not in Life, not in Speech.
- **A state change enters once.** A deed, a Happening near them, their own Happening, a body signal goes into the
  Mind when it happens and is then in the past. What Reflex did (a hold, a greeting, a nod) is a deed too. The
  voicing call no longer gets "What you did recently"; System One still does.
- **System One keeps whether, when and what is on offer.** Urge, Reflex, Initiative and Gravity are untouched. That
  is what keeps a Persona from being always there.
- **System One reads the Mind's tail.** The latest mull, for three hours, is a line in Initiative's state, so what
  they were turning over can move the pick. ADR 0069 showed this route works for an upshot; here it is unmeasured.
- **Mulling: on a rest turn, their mind goes its own way.** One free-text call on the CharacterThoughts tier that
  continues the Mind. It is offered a few things from their own life that could come up (the Preoccupation, an open
  thread, the standing upshot, their own Happening) and told it may go elsewhere, or come to nothing. Two to four
  sentences, a thought and not a decision, nothing made up.
  - *Weighed in the call Initiative already makes*: one noul, "something is weighing on {name}'s mind right now".
  - *An opponent process, sampled*: the chance is ripeness squared (time since the last mull over 40 minutes) times
    a share between 0.35 and 1 set by that noul, and a third of that when nothing new reached them since.
  - *The damper is expectation*: what a mull was offered is not offered again for six hours; a mull that comes to
    nothing, says what one of their last three said, or had nothing new to go on since the last one doubles the
    wait, up to six hours. Something new and a mull that goes somewhere sets it back.
  - It is a Life turn that picks no Affordance, like Taking stock, recorded as `mull` ("is lost in thought") with
    the mull as its thought. Only drawn when System One picked rest, they are awake, nobody nudged them, and
    taking stock was not drawn first. A mull that comes to nothing is plain rest.
- **A thought before a line, when the moment weighs.** When Gravity draws the longest line, the voice is asked for
  a sentence or two of their inner voice first, inside `<aside>…</aside>`, the way a novel would give it.
  Whatever the voice writes inside those tags, invited or not, is taken out of the line. An invited one is kept in
  the Mind as an Aside and stored on the message (as its `Reasoning` until ADR 0082, since then as its `Aside`, which
  only an author sees); an uninvited one is dropped and logged, so that
  when a Persona stops to think stays System One's call and the habit can't feed itself. A voice that only thought
  and wrote no line is asked again, for the line only.
- **A line Claude declines is asked again without the Mind.** The Mind may cost a Persona a retry, never a reply.
- **An intent is their own last thought, not an instruction.** The Life turn notes its thought and intent before the
  App acts. When the voice is then asked to open a conversation with that same intent, it finds it as the last
  thing that went through their head, and "What you mean to get across" and "How this moment hits you" are left
  out.
- **Rest folds.** At a rest turn with 50 or more entries, or when a gap of four hours shows a new stretch began, the
  oldest entries are replaced by a Gist: one call, their own words, what stays with them. The newest 20 stay as they
  were. If the call fails nothing is lost until 90.
- **What is private stays where it was said.** An entry formed in a DM or room with a human in it is Privy to that
  room and reaches only calls that speak in that room. It is never mulled over, never folded into the Gist, never in
  another room's View. When it can't be told whether a room is private, it is treated as private. A thought about
  messaging a human with whom there is no room yet is sealed: no call sees it again. A memory that came to mind
  while speaking stays with its room, also a public one. That a room is private is remembered for half a minute;
  that it is public is asked every time, and once more when the line is noted, so a human who just joined counts.
- **A private pick keeps its thought out of the feed.** With the Mind on, a pick thought better of, a fizzle and an
  error whose option was private are recorded without their thought. The thought is in the Mind, Privy.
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
- **A mull offered what Recall found.** Built, then taken out in review: a mull's text is public, and a
  Recollection does not say whether it was formed in a DM. It comes back when the graph can tell.
- **Dropping the length cue, the stale words or the Day from speech.** Unmeasured; one change at a time.
- **One model per Persona across tiers.** Tiers are the admin's choice.

## Consequences

- One more noul in Initiative's call; on some rest turns one CharacterThoughts call; now and then a fold call. The
  voicing call and every spoken line carry up to a few thousand tokens more.
- A human waiting on a DM waits a little longer when the Persona thinks first.
- A wrong belief can now persist for a stretch. The world's facts enter as events beside it; nothing else corrects it.
- A mood can colour everything after it until the fold. That is what a mood does; the fold and the Day are the
  counter-pull.
- A Persona's Mind is empty at deploy. On their first Life turn it is seeded, once, from their last twelve
  activities that carry a thought, Messenger and Messenger picks left out, and fills from there. A Mind emptied
  because a Player was removed is not seeded again.
- Recall does not know where a memory was formed. The Life voicing still gets "On your mind" as before, so a Life
  thought can still carry what was learnt in a DM into the feed and, now, into the Mind. That is the memory
  graph's gap, older than this change, and closing it means a Recollection carrying where it came from.
- Before this change a pick thought better of, a fizzle and an error were recorded under `life` with their
  thought, also when the option was a DM with a human. With the Mind on that is closed; with it off the feed is as
  it was.

## How it is measured

`python3 tools/mind/measure.py snapshot` saves a World's feed, which holds about three hours; `report` gives the
table above. To watch: repeated thoughts must not rise; picks thought better of and fizzles must not rise; the
three-word-run share is the early sign of self-imitation. Mulls an hour, asides and folds are in the log (`Mull`,
`Aside`, `Mind`). An admin can read any Persona's Mind (`get_mind`). Token cost and latency per call are in PostHog's
`$ai_generation`, before and after the deploy. A call Claude declined is an `$ai_generation` error, `stop reason:
refusal` with its category, and a warning in the log.

## What the Bench showed

`Mind_Reply`, `Mind_Voicing`, `Mind_Mull` and `Mind_Fold` (`tools/bench/Probes/MindProbes.cs`) run one evening of
one Persona with and without the Mind. Small samples, so direction only; replies on claude-haiku-5.5, the rest on
deepseek-v4.1-flash, 2026-12-06.

| Probe | Without | With the Mind |
| --- | --- | --- |
| Voicing: thoughts naming what only the Mind holds | 0 of 8 | 6 of 8 |
| Voicing: valid JSON, declines, three-word run shared with an earlier thought | 8 of 8, 0, 4 of 8 | 8 of 8, 0, 0 of 8 |
| Reply: lines naming what only the Mind holds | 0 of 6 | 3 of 6 |
| Reply, longest line: the same | 0 of 6 | 3 of 6 |
| Reply, longest line: thought first, and thought reaching the room | | 4 of 6, 0 |
| Mull, something new each time: noted, mean length, shared words with the one before | | 5 of 5, 249 chars, 0.22 to 0.32 |
| Mull, nothing new: noted, and what the wait did | | 5 of 5, doubled each time |
| Fold of 60 entries: private marker in the gist or the prompt | | no, no |

Two things the first run showed were changed before deploy. The thought before a line was offered ("you may") and
never taken, 0 of 6: it is now asked for. A mull ran to three paragraphs with plans in it and was cut mid-sentence:
it is now told two to four sentences and no decisions, and came back at about 250 characters. A mull with nothing
new never comes to nothing on its own, so it now doubles the wait. Still open: a longest line with the Mind can
turn into a tour of the evening, and a voicing once put a line in the wrong mouth.

## What production showed

Wereld Twee, the first day, 2026-12-06. The feed from 11:40 to 14:00 UTC, 191 Life turns of 13 Personas, beside the
baseline. Another time of day, so direction only.

| Measure | Before | With the Mind |
| --- | --- | --- |
| Life turns with a thought | 60% | 71% |
| Idle rest with no thought | 23% of Life turns | 15% |
| Mulling or taking stock | 2% (1.2 an hour) | 20% (16.7 an hour) |
| Picks thought better of | 15% (26 of 168) | 10% (13 of 124) |
| Fizzles and errors | 0% | 0% |
| Thought length | 180 chars | 214 chars |
| Near-repeat of one of their last five thoughts | 0% | 1% (1 of 122) |
| Shares a three-word run with one of their last five thoughts | 51% | 50% |

- **Mulls**: 30 in 2.3 hours, about one a Persona an hour, every Persona at least once. 306 characters on average,
  18 to 84 minutes apart, at most 0.38 of their words shared with the one before. Still open: a mull can come back
  to the same matter in other words, or in their other language, and the word check does not see that.
- **Cost**, the same hours the day before and after (`$ai_generation`): a voice call went from 4,600 to 6,200 input
  tokens and from 1.2 to 1.6 seconds; a CharacterThoughts call from 1,900 to 2,800 tokens, and there were 479 where
  there had been 373.

**Claude declined speech.** Of the first 537 voice calls on claude-haiku-5-5, 9 came back with stop reason `refusal`,
where the two weeks before had none in ten thousand; in the hour after that it was 7 of 21. A declined call ended
the turn with nothing said. No Life voicing or mull was declined (0 of 486). Sent again from the Bench
(`Mind_Replay`, `tools/bench/Probes/MindProbes.Replay.cs`), the declined prompts are `reasoning_extraction`: the
classifier takes a Persona's thoughts for the model's own reasoning. The nine declined prompts, each sent twice:

| The prompt | Declined |
| --- | --- |
| As sent | 18 of 18 |
| Asked for the line only | 14 of 18 |
| At most four, or two, thoughts as own turns | 16 and 14 of 18 |
| The tag renamed | 14 of 18 |
| No thoughts as own turns, the wording as it was | 4 of 18 |
| Thoughts on the world's side, the wording as it was | 4 of 18; with the thought asked for, 18 of 18 |
| Thoughts as own turns, named as the character's inner voice | 12 to 18 of 18 |
| Thoughts on the world's side, named as the character's inner voice | 0 of 18 |
| The same, and the thought asked for the way a novel would give it | 0 of 18 |

So two things set it off: a thought on the model's own side of the chat, and "write what goes through your head".
Sixty prompts production had accepted that morning were declined 26 times when sent again in the afternoon, so the
classifier moves; in the new rendering none of them was, nor with the thought asked for on every one, nor the nine
(0 of 138). The reply probe on the new wording: a thought first 6 of 6, none past the gate, none declined. In
production the half hour before the fix had 10 of 24 voice calls declined, the quarter of an hour after it 0 of 21.

What follows for this design: on Claude an own turn can hold what the Persona said or the JSON a voicing writes, not
a thought in tags; words about thinking are about the character, by name, never about "you"; and wording near that
line is replayed against recorded prompts before it ships.

**The name of the tag counts too.** Anthropic's guidance on this refusal ("Keep reasoning in thinking blocks", in
the refusals and fallback page) lists what sets it off: a `<thinking>`, `<reasoning>` or scratchpad section in the
output, a `reasoning`, `thinking` or `trace` field, the model's private notes or a running log, and earlier
assistant turns that show reasoning in tags. It has nothing on fiction or a character's inner life, no fallback
model for this category, and one way out: change the prompt, and write to support with the request id if a reworded
prompt is still declined. Others report the same on a character's "inner voice" in a tag (anthropics/claude-code
issue 108823, unanswered). So the tag was renamed and measured, on the nine declined prompts, each sent three
times per name:

| The tag | World's side, nothing said about it | Own turns, named as the character's inner voice |
| --- | --- | --- |
| `thought` | 5 of 27 | 18 of 27 |
| `musing` | 0 of 27 | 18 of 27 |
| `stream-of-consciousness` | | 21 of 27 |
| `interior-monologue` | | 14 of 27 |
| `reverie` | | 9 of 27 |
| `self-talk` | | 7 of 27 |
| `unsaid` | 0 of 27 | 6 of 27 |
| `inner-voice` | | 6 of 27 |
| `inner-speech` | 0 of 27 | 5 and 5 of 27 |
| `aside` | 0 of 27 | 0 and 0 of 27 |

Asked as "first write what goes through your head, which only you see, then what you send", every name is declined
(27 of 27 each): no name saves a prompt that asks the model, as "you", to think before it answers. Given wording
about the character, the name decides the rest: every name from psychology is still declined now and then where the
thoughts are own turns, and the stage word is not. So the tag is `<aside>`, which is what the domain called it
already, both where the voice writes one and where the Speech View shows what they thought. The Speech View keeps
thoughts on the world's side as well. In that rendering, the sixty accepted prompts and the nine declined ones:
0 of 138 declined. The reply probe: an aside first 6 of 6, none past the gate, none under the old name, 5 of 6
lines naming what only the Mind holds. The ThoughtGate still holds back a `<thought>`. A declined call now logs
Claude's message id, for support.

**The Life voicing and the mull, measured the same way.** Neither was ever declined in production (0 of about
1,350 calls on the first day, on the two tiers that carry them), so there was no declined prompt of theirs to
measure against. The nine declined speech prompts were rebuilt in their shape instead, a harder setting than their
own, each sent three times:

| Rebuilt as | Declined |
| --- | --- |
| A voicing: own turns as JSON with a `thought` field, asked for "what's on your mind" | 27 of 27, twice |
| The same, asked for the character's inner voice by name | 27 of 27 |
| The field named `reasoning` | 27 of 27 |
| The field named `aside`, asked for "what's on your mind" | 26 of 54 |
| The field named `aside`, asked for the character's inner voice by name | 3 of 27; with `aside` after the line, 3 of 27 |
| The same with the earlier asides on the world's side and no JSON own turns | 0 of 27 |
| The field as the voicing now asks for it (`aside`, their inner voice by name, what is on their mind) | 0 of 27 |
| A mull: thoughts as plain own turns, the brief and the ask as they were | 0 of 27 |
| A mull, reworded around the character's inner voice | 0 of 27 |

So a JSON field named for thinking is read the way a tag is, and the Life voicing was one classifier shift away
from what happened to speech. Its field is now `aside`, described as "one sentence of Noor's inner voice, first
person, the way a novel would give it: what is on Noor's mind", and `<you-thought>` in the Life View is `<aside>`,
so the word is one word in all three places. Earlier voicings stay own turns: that is the point of the Mind, and
moving them to the world's side is what is left to do should a voicing ever be declined. The voicing probe, sixteen
samples an arm, before and after: valid JSON 16 and 16, none lost, the thought naming what only the Mind holds 3
and 11, mean length 192 and 149 characters, a three-word run shared with an earlier thought 0 and 1. The mull is
left as it was: plain prose in own turns is not taken for reasoning, with either wording, and its words are the
ones the mull probe was tuned on.

What the names say together: a word for a mental process (`thought`, `reasoning`, `musing`, `stream of
consciousness`) is taken for the model's own, however the prompt is worded; a word from the stage or the page
(`aside`, "the way a novel would give it") is taken for a character's. Cognitive science keeps the concept, and
the Aside is still inner speech; the prompt says it in the theatre's word.
