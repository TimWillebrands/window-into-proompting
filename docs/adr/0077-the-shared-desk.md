# The shared desk: lists the Cytheurgists keep, with every change on record

> Status: superseded by ADR 0083 (2026-12-30): the lists were never used, and a tracker replaces them. Built on 2026-12-14. Unit- and integration-tested with a scripted LLM; **no probe has run**.
> Amends ADR 0051 ("Considered: to-dos and a mission document per Company"). Builds on 0039. Vocabulary in `CONTEXT.md`.

## Context

Denise, a Cytheurgist, briefed the CDU for "a Form on the shared desk, each change kept with its time": a list where
her kamidana water (not-done / done, for 13:45) could be marked, and where nothing would read as done without a record
of when and by whom. Justin wanted the same for a mixer cable checklist. The CDU built a `DeskGrain`, admin HTTP routes
and admin MCP tools (PR #140). That had no way in from the World: no Persona could open a list, add an entry or mark
one. Two Cytheurgists then spent two days of the allowance asking the CDU why the desk was still empty.

ADR 0051 had parked to-dos per Company: a written list re-injects a confabulated motif every turn with its author's
authority.

## Decision

1. **The shared desk is its own App, `shared-desk`**, offered only to CDU staff on shift. It doesn't take the CDU's
   three seats on the menu, so writing on the desk never crowds out asking, briefing or looking. It counts as work
   (no off-shift damping) and its use shows on the CDU desk's "what this world is made of".
2. **Moves.** One open move, *write* (open a Form or put an entry on one), resolved by one LLM call that names the
   Form, its statuses if it's new, the entry, a status and an optional `HH:mm` for today. An entry already on the Form
   is moved, not written twice. Concrete *mark* moves for the entries shown, one per other status, at most three, with
   passed-due entries first.
3. **Every change keeps who and when.** `DeskChange.By` and `DeskForm.By` hold the Participant's name. A status is
   stored in the Form's own spelling. The desk holds at most 12 Forms of 30 entries each.
4. **Against the motif (0051).** The desk shows the three Forms written to most lately, six entries each, with only
   the newest change per entry. Forms nobody touches drop out of view, so a list doesn't stay in front of anyone
   because it once was. The list is a fact on the desk. It isn't in a pull, a Standpoint or a prompt that speaks
   as them.

## Also in this change

- **A done exchange that stored nothing is `not-stored`.** A reply with no text and no commits lands as `not-stored`
  rather than `done`, and the CDU grain reopens the existing ones on activation (the 14 empty replies of
  2026-12-10/11). The desk, the shift memory and the CDU window say so plainly.
- **Admin MCP.** `read_desk` shows entry ids (which `set_desk_status` needs) and who made each change, and
  `open_desk_form` opens a Form.

## Considered

- **Forms inside the CDU App.** This shares three seats with ask, talk, answer and look. With a PR open, an empty
  desk would never have been offered.
- **The CDU seeds the desk.** It has no write path into grains, and building one would make the coding agent an
  actor in the World.
