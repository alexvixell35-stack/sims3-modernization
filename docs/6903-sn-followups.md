# 6903. Follow-ups of the witch fixes (three switches, 2026-12-22)

Status: built from code, runs in game are listed in PR #1673. Source `mods/ts3fixes/src/SnFollowups.cs`, checks in `SnFollowupsChecks.cs`. These are the open
follow-ups of docs/6200, docs/6202 and docs/6300. Each fix has its own switch, all ON (EA bugs with EA's own right version next to them).
Swaps are installed, with original stubs, only when on at load. No tuning value changes. All code claims are [verified, decompiled];
in-game effects are inferred from the code.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `motivefillswap` | `kMotiveFillSwap` | 58080 / 58081 / 58082 |
| `unbreakablemore` | `kUnbreakableMore` | 58083 / 58084 / 58085 |
| `graffitiqueue` | `kGraffitiQueue` | 58086 / 58087 / 58088 |

58089-58099 are spare.

## motivefillswap

EA switches Hygiene off for a mermaid and gives her hydration instead, and Energy for an alien, who has brain power. Five fills name only the
old motive: the end of a Power Nap, the Energized moodlet, the genie's Clean, the Soulpeace Statue and the purple Mood Lamp. The Sim gets the
animation and the moodlet, and the bar on the panel does not move. Fix: after EA's fill the replacement motive is filled too. This is the
rule `motivecharmoccult` (docs/6300) uses for charms. A vampire's hunger is `vampmotivefill` (docs/6601).

Bathing and showering are left alone: water already gives hydration its own way.

## unbreakablemore

Normal wear, resort wear, the umbrella and Ice Blast test the Unbreakable upgrade. The evil gnome, a problem child's tantrum and an alien's
shockwave do not. Fix: the gnome picks among the objects that can break (or another mean action), the tantrum is not offered on an
Unbreakable object, and the shockwave skips it. The alien's action itself runs as ordered.

Left as EA has them: meteors (they also burn and destroy), haunted objects and the flood scenario (the job needs something to repair), and
the opportunity that hands out a broken object.

## graffitiqueue

`GraffitiSurface.Start.Cleanup` and `Continue.Cleanup` clear the painter and destroy the tip jar, whoever is painting. Two Sims can be sent to
the same wall before the first one starts. When the second is turned away or cancelled, the first one's mural counts for nobody, the tip jar
is gone, and a tip that is on its way fails on an empty painter. Fix: while another Sim paints, that Sim, its skill level and its jar stay. The same for the painter's own second order that is cancelled while it waits: the first one goes on.

Not covered: queueing also rolls the picture for the Sim that was sent last, so the first one can paint the second one's motif.

## Checked and not built

| Follow-up | Result |
|---|---|
| `CaughtSituation` disables socials and never enables them | Dead code: nothing creates `GoToCar` or `WaitByCar`, the two states that do it. |
| `CaughtSituation` sends the player's Sim home | Deliberate: the officer arrests the Sim, drives it home and presents the fine. |
| A cancelled cheat sheet takes the textbook from the table | Deliberate. The interaction exists only after the same Sim fetched that book and put it there, and EA puts the book in its inventory at the normal end too. |

## Works with

- `unbreakablespell` (docs/6300) swaps `RepairableComponent.BreakObject` too, for two spells. The swaps chain.
- `lifeoppnotice` swaps the `Run` of both graffiti interactions, not their Cleanup.

## On a trip (corrected 2026-12-22)

A trip takes every moodlet off, and `travelbuffsideeffects` (main) then keeps the Power Nap from filling the needs. `motivefillswap` sits above it and filled brain power or hydration all the same. It now asks the same
rule. The shockwave part works with `shockwavelot` (#1687) in any order: that fix asks for Unbreakable itself.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force` (`ForceSnFollowupsHandlers.cs`). Off must
read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `motivefillswap` is forced for the Power Nap and
`unbreakablemore` for the gnome; the other callers use the same helper. `undo` takes every test change back.

`graffitiqueue` was started in game on 2026-12-23 and stopped at its setup: the painter sat on a park bench on another lot. The step now prefers a
Sim who stands, has EA's own order take a seated one off his seat, waits until he stands (at most 90 s) and puts him beside the mural. Not run in
this form yet, no verdict.
