# They sit at the bench themselves

> Status: accepted, built on 2026-12-30. Unit- and grain-tested, and run for an hour and a half in a throwaway World
> with the real backend, service, opencode and model, and a stand-in for GitHub. **Not yet run in production**, see
> "What is not verified". Replaces how ADR 0039 works (its lore, Meter and place next to the deployment stay), and all
> of ADR 0051 and ADR 0077. Builds on ADR 0047 (Lack), 0066 (what a shift leaves) and 0073 (one Mind). Vocabulary in
> `CONTEXT.md`, § The Works.

## Context

The Works existed so that Personas could change the code they live in. By December it hardly did.

- **It had been dead since 15 December and nobody knew.** The model provider ended the subscription (`403`), every turn
  failed, and the World told the Cytheurgists the CDU was "resting". They kept asking it things for two weeks. The
  reason was in the service's log only.
- **They rarely went near it.** On shift, a Cytheurgist picked the CDU in about 1 of 41 and 3 of 59 choices. The options
  said "ask the CDU how something is built" and "hand it a piece of work": work in general, for nobody in particular.
- **The person who wanted it was never the one who built it.** A brief was one shot, written from the World's words by
  someone who can't see a file, to an agent that knew nothing of who they were. What came back was a summary. So they
  asked again, and ADR 0051, 0066 and 0077 each repaired one end of that telephone line.
- **Everything shared one trunk and one pull request.** One bad commit held up the rest, and nobody but the One read any
  of it.
- **The shared desk stayed empty.** It let them define lists with their own statuses. No list was ever opened.

We tried the alternative before building it. The same job (one real change in this repo, checked by 13 hidden cases that
the unchanged code fails 6 of) went to a generic agent with a written brief, and to an agent running *as* Denise with
the ticket. As Denise, three runs failed 0, 1 and 0 cases in 50 to 65 seconds for about $0.008 each. By brief, the run
beside them failed none, in 306 seconds for $0.019. First runs, before the prompts were fixed, failed 1 as Denise and 2
by brief. That is a handful of runs of one job. It shows that being someone costs the work nothing, not that it makes it
better.

## Decision

**A Persona who works at The Works is the coding agent.** There is no CDU to ask any more.

- **Bench and stint.** In Life they pick "sit down at your bench with ticket 14". The service (`tools/cdu`) starts an
  opencode server in their own clone, with their sheet as the identity and the ticket as the first message, for one
  bounded **stint** of at most 25 minutes. They read, change, test and hand in with opencode's own tools. A session
  belongs to a ticket, so the next stint goes on where the last stopped.
- **The tracker** (`TrackerGrain`) is an issue tracker and nothing else: tickets with a type, a fixed row of statuses
  (inbox, ready, doing, review, waiting, merged, live, dropped), a reporter, an assignee, comments and a history. People
  file tickets in the World; an open GitHub issue labelled `ready-for-agent` is one too. One ticket is one branch and
  one pull request.
- **A colleague reviews first.** A hand-in opens a draft PR. Someone who didn't build on it sits down for a review stint
  with that branch checked out, and approves or asks for changes. Only then is it the One's to merge. At most four wait
  there at a time; when it's full, nothing new is started.
- **A question sends someone to look.** When the talk in the channel turns on something nobody knows, they can sit down
  to find it out, in the code, the data or a test run, and tell the others. No ticket, no branch. Twice in an hour and a
  half at most, since every answer invites the next question.
- **A ticket can wait**: for the One, with a question whose answer hands it back to whoever asked, or for another ticket
  to land first.
- **The team channel** is an ordinary Messenger group that the Company keeps. Its members follow who works there. The
  tracker posts what changed. What they say there from the bench goes out word for word, as them; tickets, code and pull
  requests are plain engineering English.
- **At the bench they are at the bench.** The Clock doesn't pick them and the channel doesn't call for a reply. What a
  colleague says there, and what is written on their ticket, goes straight into the running session.
- **The World owns what is wanted, the service owns the code.** The service never calls the World. The World reads its
  feed, and answers the tools that are about tickets and people. The GitHub token stays in the service: it pushes and
  opens the pull requests. The repo is public, so only what its owner, members and collaborators write reaches an agent.
- **An unknown outcome stays unknown.** The tracker writes a stint down before it asks for it. A refusal undoes that; no
  answer doesn't, and nothing is sent twice.
- **What the benches do is a fact, good or bad.** Who sits at one, that nothing is read, built or run when nobody does,
  and that they work again after a restart. The reason for an outage and since when are on the desk, in the channel, in
  the window and in error tracking, with the words "nobody here can fix it". Bench options leave the menu until it's
  over.

**What moves them** is now something particular.

- An option names the ticket and who ran into it: "Take #3 (Lena ran into it)".
- What people in the World ran into is offered before what the team found itself.
- What lies half-done and what waits for their review pull harder than anything new.
- Filing is offered for what they found no way to do *themselves*, and otherwise only when the tracker is nearly empty
  and they haven't filed in three hours. What others ran into comes in through sorting. Always on offer, it took a third
  to a half of every menu.
- When their work goes live, makers and reviewers feel it, the person who asked hears it, and the makers hear who that
  was.

The `Works_Pick` probe asks the real judge what Denise would do in six states of one invented shift (mean of 4):

| The tracker | sits down at the bench | before the filing rule |
| --- | --- | --- |
| two tickets ready | 0.58 | 0.26 |
| a colleague's work to review | 0.66 (the review itself 0.36) | 0.43 |
| one in hand | 0.69 | 0.45 |
| one in hand, four sittings without progress | 0.44, as often to Justin instead | 0.24 |
| asked in the channel for a test run she promised and never did | 0.91 (to look it up 0.78, to answer 0.05) | |

With the same bench offered as "do some work", two tickets ready gave 0.27.

## What an hour and a half of it showed

Two Personas, one ticket filed by a barista ("Hired for Saturdays, and I'm on the rota all week"), nobody steering
beyond merging and answering a question as the One. They found her report partly wrong against the code, filed and built
what was really broken (Dutch day names weren't read, any "7" meant every day), and in time six pull requests of theirs
were reviewed, merged and live. The benches spent $0.28. Of ten verdicts three asked for changes, one over a regression
that would have thrown at runtime. When #4 landed and #2 no longer merged, Justin settled the conflict by keeping both
intentions and Denise read it again. It also broke in ways no test had, and most of the rules above come from that:

- A restart read as "the bench broke down", and nothing ever said it was over. Both waited ten minutes for an outage
  that had ended, with a review lying there. Good news has to be told as well as bad.
- "Still running, will post it when it finishes", from someone who wasn't at a bench. Told who sits where, nearly every
  sampled answer owned up to it. But 11 of 12 then said they were running it *now*, while they had only picked talking,
  and other wording for that option didn't help. What was missing was the option to go and look.
- With it, they checked, corrected each other and themselves, and couldn't stop: seven look-ups in eight minutes over a
  port number. Hence the limit.
- Whoever built it reviewed it, because a colleague had only handed it in.
- Three of the seven tickets were about their own tools. Hence the order.

## What two fresh reviewers found

Before the first deploy two agents who hadn't built it read it with orders to break it. What they could show is fixed:

- **The bench could read the World's own model key**, in the grain state the prompt told them how to query. The `cdu`
  role can't see that row any more, and it no longer writes: until now it could, on the live database.
- **An outsider could have got a pull request approved** by naming a branch in a fork like a ticket's. And an approval
  covered whatever had been pushed since the reviewer looked. Now a verdict is on the commit that was read.
- **Unfinished files went into public history**, also when they were thrown away later. They come back uncommitted now.
- **An approval beat failing checks**, so the One was sent work that couldn't be merged, and the reviewer's name was
  lost.
- **A ticket could come back to someone who had left**, and nobody could take it.
- **One hanging command kept a stint open for good**, a git lock from a restart broke a bench for good, and during a
  deploy two services shared one home.
- **Calls at the same moment could each spend the last of the allowance.**

All benches still run as one Unix user, so an agent who goes looking can act as the colleague at the other bench. The
review keeps honest people honest. What keeps the world safe is that only the One merges.

## Thrown out

Pi, the soul, the Book, `ask`, `talk` and `answer`, choosing a mind for a job, the trunk and the tide, the drowned
ideas, and the shared desk with its Forms, routes and MCP tools. What the Book remembered is in the tracker and in the
session; the rest had no reader. Nothing of it is migrated: the old grain states stay unread in the database.

## Considered

- **The World voicing what they say from the bench.** Built first, so they would sound like themselves. In the first run
  two of five lines came out wrong: one said the opposite of what she had found, one promised something she hadn't. They
  already sound like themselves at the bench.

- **Keep the CDU and give it better briefs.** That is what 0051, 0066 and 0077 were.
- **Real Jira, Linear or Teams.** The people live here. A ticket has to reach their Mind, their mood and whoever ran
  into it. GitHub stays the outside edge: issues in, pull requests out.
- **Their Mind as the agent's transcript.** A session holds thousands of lines of code. It would push everything else
  out of the Mind, and code and first-person thought in one context is what ADR 0073 keeps apart. They meet at the
  edges: what they had in mind goes in with the ticket, and what the stint came to goes back as one event.
- **A stronger model for hard tickets.** Not built. One model runs every bench; a ticket nobody gets through shows its
  sittings and cost, and can be put down for a colleague or for the One.

## What is not verified

- Nothing of this has run in production. The provider has to change (see `config/deploy.cdu.yml`), and that is the One's
  choice and money.
- GitHub was a stand-in that keeps pull requests in a file. Real checks, permissions and rate limits were not in play.
- The tickets were small. Whether a small model gets a larger one through review is open, and so is whether the team
  keeps reviewing honestly once it knows each other's work. Count `changes` against `approve`.
- Two benches at once were not measured in the memory production gives them.
- The numbers above are one persona, one invented shift, one judge.
- On a Move, tickets nobody has built yet go along. Open pull requests stay with the old World.
