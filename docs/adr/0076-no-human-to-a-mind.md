# No human to a mind: a Persona's cognition tells no Player from a Persona

> Status: accepted, built on 2026-12-10. Unit-tested; **no probe has run against the real judge**. See "What is not
> verified".
> Amends ADR 0020 and 0064 (who wakes a sleeper), 0031 (a human is never left on read), 0071 (the room settles a
> human's line, the pass), 0072 (the deadline for humans), 0073 (Privy) and 0075 (Residue in a room with a human).
> Vocabulary in `CONTEXT.md`.

## Context

A Player was a different kind of thing to a Persona's mind, in about twenty places. Each rule had a reason of its own
when it was written: a human waiting on a reply reads as a broken app, and what a human says in a DM is theirs. Read
together they made a second psychology.

What showed it was a Persona who was told something that mattered to them by a Player, in a DM. They answered it well
and promised to act on it. Then nothing: every entry from that DM was `Privy`, so their mulls, their Gist, their Life
turns and every other conversation ran without it. They were two people, one per room. The promise was made by someone
the rest of them never met.

The same split ran through the rest:

- **Mind.** An entry formed with a human present reached only calls speaking in that room.
- **Reflex.** A human added salience, could not be left on read, got a quick line on `soon`, was owed the answer
  within 12 minutes, and cost nothing from the hourly budget.
- **Speech.** The pass was never offered toward a human who wrote to or named them. A human's message woke a sleeper.
  A human's line kept Focus when the conversation was winding down.
- **The room.** When every listener let a human's line go, the room made the keenest one answer, with no pass.
- **Initiative.** People were labelled "(a real human)", sorted first and given more pull. Intimate touch, asks and
  keys were never offered toward one.

A world where one kind of person is always answered, never bored of and never thought about elsewhere is not a
simulation of people living together. It is a help desk with a town around it.

## Decision

**In every cognitive process a Player is a person like any other.** Where the two rules differed, the Persona rule
is now the rule.

- **Mind.** Nothing is Privy for having a human in the room. What was said in a DM with a Player is theirs: in a mull,
  in the Gist, in another room's View. Entries stored as Privy before this are read as their own too. One thing stays
  behind as it always did among Personas: a memory that came to mind while speaking (`recalled`) is shown to no later
  call and is kept out of the fold. `MindRules.Bound` says which.
- **Reflex.** No human term in `Strength`. `leave` is on offer for anyone. `soon` holds an Intention and sends
  nothing; `brief` still sends its quick line. An Intention has no deadline: it comes back at a breakpoint and is
  forgotten after six hours, whoever it was for. The hourly budget counts every spoken Reflex act. Focus yields when
  the conversation is winding down.
- **Speech.** The pass is offered by one rule: a line that didn't name them, a line Reflex was torn about, a
  conversation winding down. A sleeper sleeps through a message, whoever sent it.
- **The room.** Nobody is owed an answer for being at the keyboard. `OwedAnswers`, `PersonaGrain.AnswerAsync` and the
  owed turn are gone. A typed line nobody takes up stays unanswered, and is there to reply to on their next Life
  turns, as a Persona's is.
- **Initiative.** No label, no ordering, no extra pull. Touch, asks and keys go by the tie alone.
- **The lines traded.** The fact Reflex reads ("Ada and Sam have traded the last 4 lines here") counts typed lines
  like any other.

### What stays keyed on the Driver, and why it is not cognition

- **Who has a simulated mind and body.** Life turns, Reflex, memory, a Bent, a Day, feeding: only for someone the
  agent stack plays. A Player's mind is their own.
- **What a viewer may see.** `FeedPrivacy`, `AccessRules`, and a thought about a private conversation kept out of the
  public feed (`PersonaLifeGrain.HiddenAsync`). That is who may read a screen, not what a Persona knows.
- **A Body's state.** AFK is a fact about a Body, like being asleep, and reaches Initiative as that.
- **The loop brake.** See below.

### Not decided: the Urge pre-filter still counts generated lines

`UrgeMath` counts the lines the agent stack wrote in a row since a typed one, and uses that for the round penalty and
the DM cap. A typed line resets it, so a Player's line always reaches Reflex and a Persona's fifth in a chain may not.

It is left as it is, on purpose. It is a brake on generation feeding generation, and it only works because a skipped
turn ends a chain. Counting typed lines too would not make it fair, it would break it: a Player who keeps typing keeps
the window full, and the Persona across from them would stay muted for as long as they did. Taking it out lets two
Personas talk until the thermostat stops them, which no probe has measured. So the asymmetry that remains is this one,
at the cost gate, before any weighing. Removing it means moving the brake into Reflex and the thermostat, with a probe.

## Consequences

- What a Player tells a Persona in a DM can come up anywhere that Persona thinks or speaks, and so in the public feed.
  The DM's own lines stay private to its two members. Tell a Persona a secret and you have told a person.
- A Player can be left on read, be put off without a word, be passed on, and write to someone who is asleep and
  hear nothing until morning.
- A Persona may ask a Player out or offer a key. A Player has no way to answer an ask yet.
- A promise made to a Player is now something the rest of that Persona's mind knows about.
- Issue #129 ("A human is never left on read, out loud too") asks for the opposite. This decision overrides it.

## What is not verified

- No probe ran. `Reflex_Calibration`, `Room_Speech` and `Mind_Reply` each have scenes with a typed line; they should
  be run to see how often a Player now goes unanswered, and whether that is a rate anyone would call lifelike.
- What a Mind does with a long Player DM in a mull is untested against a real model.
