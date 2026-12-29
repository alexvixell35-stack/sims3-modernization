# 12560. A parent laughs at his own toddler (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/OwnChildFan.cs`, check in `OwnChildFanChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`Sim.PlayReaction`, `IdleManager`, `ReactionInteraction`). Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ownchildreact` | on | 120541 / 120542 / 120543 | a parent does not show his own baby or toddler a reaction EA refuses for own children |

## Cause

- EA's reaction data marks about 23 reactions `DisallowedForOwnChild`: LaughAt, PointLaugh, Boo, Annoyed, Angry, Yawn, Retch, ViewHate and others.
- `Sim.PlayReaction` turns that mark on only when `Genealogy.IsParentOrStepParent(sim.Genealogy)` is true for a toddler or baby `sim`. The question is the wrong way round: it asks whether the small child is a parent of the one who reacts. The answer is always no, so the mark never counts.

## Fix

- Two hooks, on `Sim.PlayReaction` and `IdleManager.TestReactionAnimation`. When the target is the Sim's own (or step) baby or toddler and EA's data refuses every animation of the reaction, EA's body runs with the right answer.
- A reaction that EA puts into the queue gets the same mark (`SetCheckOwnChild`), so EA's own test drops it, with the callbacks as EA has them.
- Allowed reactions, other people's children and children older than toddlers: nothing changes.
- `reactoverlay` (docs/686 §26) had the same reversed question in our own copy; it now uses the right one.

## Not covered

- Reactions EA did not mark, and moodlets or relationship changes that go with a refused reaction.

## Test

Repro `ownchildreact-force`, queue `tools/harness/queues/force-ownchildreact-1227.json`. `make_sim` adds a toddler; the selected Sim (teen or older, idle, standing) is his parent for one command. He is asked for LaughAt and for Giggle, and EA's own test of the queued reaction is read. The family tie is put back in the same command; the animation itself is not watched.

- off: LaughAt plays, Giggle plays: `verdict: BROKEN`
- on: LaughAt refused, Giggle plays: `verdict: FIXED`
