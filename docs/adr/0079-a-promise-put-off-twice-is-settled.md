# A promise put off twice is settled off-screen, whatever its kind

> Status: accepted, built on 2026-12-15. Unit-tested; **no probe has run against the real judge**. See "What is not verified".
> Amends ADR 0072 ("OffStage settles deeds only") and the place rule of 551adbd ("one with a place is never settled
> off-screen"). Builds on ADR 0055 (loops close). Vocabulary in `CONTEXT.md`.

## Context

On 2026-12-15 Justin had been promising Denise for a whole day that he would read "the desk Form clause" aloud. In
the DM and at the coffee bar at The Works he said it more than ten times between Mon 16:32 and Tue 16:29: "Ik begin nu
aan de eerste regel", "Ik ben begonnen. Eerste regel gelezen", "Ik zit halverwege". He never said a word of the clause.
Denise asked every time. Their Minds were full of it, and so were other people's: Mara's "ik bel je straks" to Lena,
Vlad and Mirjam, and Denise's "ik laat je weten wanneer ik hem open heb" to Dan.

ADR 0055 ended a loop like this one (the VAT form) by having the World settle promises off-screen. Two exemptions have
since been added, each assuming the promise can be kept some other way:

- **An answer** (ADR 0072) is kept by getting back. Reflex brings them back once at the time they gave.
- **A promise with a place** (551adbd) is kept where the World shows it, and comes first in "What you owe" once they're
  there ("you said you'd do it at work, and you're there now; not done yet").

Neither way can hold "read the clause aloud" or "I'll call you". A spoken line is short (`UtteranceRhythm`: under 12 or
30 words, usually) and may not narrate an action. The clause exists nowhere the Persona can see. Nothing on any menu at
The Works reads it, and a chat has no call. So when they get back, or are at the place, the voice can only say it again.
ADR 0072 foresaw this: getting back puts it off again "when the answer is something they would have to go and find, or
a call", and the loop then runs on "What you owe" until the promise lapses 24 hours later. Saying it again is how an
announced intention stands in for the act (Gollwitzer, Sheeran, Michalski & Seifert 2009, symbolic self-completion).
Each time, `Restate` counts it, and the count makes the next reminder sharper.

## Decision

- **The exemptions are a first chance, not a forever.** An answer or a promise with a place waits for its own way of
  being kept only while it has been said again fewer than twice (`PromiseRules.PutOff`, `PromiseRules.Waits`).
- **Then it is settled like a deed**, by the deed's first deadline: 4 h after a "soon", 14:00 on a "tomorrow", 2 days
  after a set day. One already past that is settled at the promiser's next Life turn. OffStage is unchanged: System One
  reads *being who they are, did they get it done?* with the put-off count in the read, the outcome is drawn from that p,
  and a narrator line says how it ended either way. Both of them remember it and the holder is notified.
- **Every promise now stores its deed deadline**, except a come-over. `Restate` no longer clears it when a place is given.
  Whether it is used is decided when read, in `SettlesAt`.
- **A come-over is still never settled for them**: it's kept by being there (`ComeOverAsync`), however often it's put off.

This is tuning, not a new path: Restate's count, OffStage and its settling times are all as before.

## Considered

- **Counting only put-offs made where it could have been kept** (at the get-back, or while at the place). That needs
  where they were at each restate, which FollowThrough doesn't know. Two put-offs anywhere is a good enough sign that
  their own way didn't work.
- **One put-off.** On ADR 0072's bench a get-back that puts off again is common, and "still on it, I'll let you know"
  in the same talk is a single restate. Two leaves the get-back its full chance.
- **Settling at once, with no deadline.** The first deadline keeps ADR 0055's rule that saying it again moves nothing.

## Consequences

- An answer can again be narrated as given when it wasn't, which ADR 0072 removed. Now it only happens once it has been
  put off twice. A promiser who keeps putting things off will mostly be read as not having done it, and the holder cools
  toward them as a no-show.
- A promise for tomorrow at work, said again twice the evening before, settles at 14:00 the next day, whether or not they
  have been at work yet.
- Old answer or place promises have no stored deadline. Put off twice, they settle 4 h after they came due.

## What is not verified

No production census of how many open answer or place promises have been said again twice or more. Read a week of
`life`/`offstage` activities whose promise was an answer or had a place, and check `Promise_Kept` in
`tools/bench/Probes`, before tuning `PutOff`.
