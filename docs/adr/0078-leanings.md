# Leanings: a Bent is the highest of six, and how far it goes counts

> Status: accepted, built on 2026-12-14. Unit- and grain-tested with a scripted LLM; **no probe has run against the
> real judge or a real LLM**. See "What is not verified".
> Amends ADR 0075 (the author picks a Bent and a Tack; "Considered: scores instead of six names"). Vocabulary in
> `CONTEXT.md`.

## Context

ADR 0075 let an author pick a Bent and a Tack: a first and a second of six names. Two things were missing.

- **There was no "how much".** A Persona who is a bit ordinary and one who is aggressively normal were the same
  `Normie`. Everything downstream read the same Standpoint and the same numbers for both.
- **The sheet was a picker, not a character sheet.** Two dropdowns and a pad with two lamps. The request was for
  something closer to a stat screen: six stats that grow, where the highest and the runner-up decide what the
  Persona is called, and where an exotic shape has a name of its own.

ADR 0075 rejected scores on the two axes because nobody can author them or talk about them. That still holds. A score
per *name* is different: the author keeps the six words and adds a number to each.

## Decision

### Leanings

A Persona has **Leanings**: how far they lean each of the six ways, 0 to 100 (`Persona.Leanings`, part of Nature).
The Bent and the Tack are no longer picked. They are read off the Leanings:

- The **Bent** is the highest Leaning. With nothing above zero there is none, and the World reads the sheet as before.
- The **Tack** is the runner-up, when it is 30 or more. Under that it is only a colour.
- A tie goes to the one listed first (`BentRules.All`), in the World and in the editor.

`PersonaGrain.SetPersona` does the reading, so a stored Persona's Bent and Tack always agree with their Leanings.
A Persona saved with a Bent and no Leanings (every Persona before this, the generator's draw, `bent` and `tack` in the
author tools) keeps working: they count as the usual shape, Bent 70 and Tack 45, which is the plain degree.

### Degree: how far the Bent goes

The Bent's own Leaning gives one of three degrees.

| Degree | Bent's Leaning | In the Standpoint | In the numbers |
| --- | --- | --- | --- |
| Kinda | 1 to 39 | "With Noor this is slight: most days it hardly shows." | regard, feeling and focus halved |
| Plain | 40 to 84 | as ADR 0075 | as ADR 0075 |
| Full-on | 85 to 100 | "…strong, far more than with most people, and it shows every day." | as plain |

The words carry the strong end, not the numbers. ADR 0075 already said why: "feels more" is what the Standpoint tells
the judge, and a gain on top counts it twice. The levers are also clamped to what plain gives. So a slight Bent pulls
half as hard on temperature, wear, Recall and the rest, and a full-on one is told to the judge and the distiller.
`Normie` has no axes to scale, so its full-on Standpoint is written out: they need things normal and push to get them
back to ordinary.

The distill prompt for an authored Persona is told the degree in words, and which other Leanings of 20 or more colour
it. It is never given a number, and it is told not to write one.

### Secret builds

A few rare shapes have a name of their own, for the author only: `NPC` (all Normie, nothing else), `Dark Triad`
(Psycho, Narcissist and Autist all high), `Well-Adjusted` (everything level), and so on. `BentBuilds.Secrets` holds
them as a least and a most per Leaning; the first that fits wins. They change the label and the note in the editor
and in `get_persona`. They change nothing in the World: the Bent, Tack and degree under them do the work.

They are in the same register as the six names, comic and not clinical, and like the six they never reach a prompt.

### The sheet

The editor's Bent box is a radar (`RadarPad`, new in the kit): six spokes, one handle each, the shape filled in. The
author drags a point out to grow a Leaning. The Bent and Tack light up as 1 and 2, a dashed ring shows where a
runner-up starts to count, grey dots are the rest of the cast on the spoke of their Bent, and an outline shows what the
World read off the sheet when nothing is authored. Opposites sit across from each other (Empath and Psycho,
Narcissist and Schizo, Normie and Autist).

Next to it: the name (degree, Bent, Tack, or the secret one), the note, how far, what they taught themselves and
stamina. Roll draws a Bent and Tack with the generator's weights as before, then how far. Flip swaps the top two.
"Grew in play" takes a Tack that practice suggested (ADR 0075) and grows that Leaning past the ring.

The catalogue (`GET /api/Persona/bents`) carries the floor, the degrees and the secret shapes, so the editor reads a
shape the way the World does and holds no rules of its own beyond "highest, then runner-up".

## Considered and not done

- **A gain that follows the number.** A Leaning of 55 pulling a little harder than one of 50. Three degrees are what
  an author can see and name, and the label, the Standpoint and the numbers change at the same point.
- **A gain above plain for full-on.** The levers are bounded and tuned for plain; the Standpoint says the rest.
- **Leanings below the Tack that move numbers.** Blending six axes lets an Empath and a Psycho Leaning cancel out, which
  ADR 0075 ruled out. They reach the distiller as a colour and nothing else.
- **Leanings that grow by themselves in play.** Practice still only suggests; the author decides (ADR 0075).
- **Reading Leanings off the sheet.** The World still reads a Bent and a Tack; an unauthored Persona shows as the usual
  shape.
- **Deriving the label on the server per drag.** The editor would lag behind the handle.

## Consequences

- `Persona`, `CastMember`, `BentRead` and the lived sheet's state gained `Leanings`. Stored ones read as none. No
  migration.
- A Persona's read is kept per hash, and the hash now includes their Leanings. One without Leanings hashes as before,
  so nobody is read again until an author saves a shape for them.
- The HTTP surface changed (`Persona.leanings`, the catalogue, `PersonaBent.leanings`, `CastBentMember.leanings`);
  the client was regenerated. `edit_persona` and `move_in` take `leanings` as words with a number.
- The editor no longer has the Bent and Tack dropdowns. `AxisPad` is still in the kit and no app uses it.
- The secret names are in the catalogue's response, so they are secret from the sheet and not from the network tab.

## What is not verified

1. **Whether the judge reads "slight" and "far more than most" as meant.** `Bent_Appraisal` has no scene by degree
   yet. If kinda and full-on sit within noise of each other, the two sentences in `BentRules.Standpoint` need to be
   more pointed.
2. **Whether the distiller keeps the degree** in a Standpoint it writes in someone's particulars, and leaves the
   number out. The label filter does not check for either.
3. **The halving for kinda.** Its direction follows from the degree; its size is a first guess.
4. **A save against a live backend.** The sheet was driven in Storybook, in Chromium, in Luna Blue and Noir, against
   the catalogue fixture (the backend's own output). Olive and Silver were not looked at.
