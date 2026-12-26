# 4403. Last-decision trait assigned before the queue Test (inserttraitorder, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `inserttraitorder` (tuning `kInsertTraitOrder`), default ON (EA logic
order fix, cosmetic, no tuning change). Source `mods/ts3fixes/src/InsertTraitOrder.cs`, check
`Fixes.InsertTraitOrderCheck run|result`.

## Bug

- [verified, decompiled `Sims3.Gameplay.ActorSystems.InteractionQueue.InsertInteraction`] the private insert runs, in
  this order: the `kSelectableSimAutonomousActionInsertedIntoQueue` event, the 200-entry guard,
  `mActor.Autonomy.AssignTraitDeterminingLastDecision(entry.InteractionObjectPair)`, a null check of `entry` (dead: `entry`
  was already used), `entry.Test()`, and only then the insert.
- [verified, `Autonomy.AssignTraitDeterminingLastDecision`] for selectable Sims it picks the trait the UI shows as the
  reason for the last decision (`TryToSetTraitToDisplay`, from the outputs' trait commodities or, for socials, the actor's
  encouraging traits, which also bump the trait tip counters).
- So a push that fails its Test and never enters the queue still changes the trait shown and the trait tips. docs/592
  noted only the dead null check.

## Fix

Two swaps, installed only when the switch is on at load: `InsertInteraction` (original stub, chains with the census and
venue hooks on the same method) marks the entry's pair as held; `AssignTraitDeterminingLastDecision` records a request
for a held pair instead of running. After EA's insert returns true, EA's own method runs once for the entry; a failed
insert assigns nothing. A null entry returns false instead of EA's NullReferenceException. The queue, its order and every
Test are EA's: no player-queued interaction is reordered, cancelled or blocked. The telemetry event stays where EA sends it
(no gameplay listener).

`InsertInteraction` can yield inside `Test` (swap-stack-audit), so the held pairs are kept per pair, not in one slot.

Scope: selectable Sims only (EA's method does nothing for others). Unbounded worlds: per-push work only.

## Counters

| Slot | Meaning |
|------|---------|
| 40030 | assignment dropped for a failed insert, NPC (stays 0: EA's method is a no-op for them) |
| 40031 | assignment dropped for a failed insert, household or selected Sim |
| 40032 | errors (also a null entry) |
| 40033 | would: switch off, EA assigned the trait for an entry that then failed its Test |

## Proof status

Forced repro `inserttraitorder-force`, queue `tools/harness/queues/force-inserttraitorder-1222.json`. The agent pushes an
autonomous social whose Test fails onto the active Sim with EA's `InteractionQueue.Add`, off then on. Off: `would` 40033
rises (BROKEN). On: `fixed` 40031 rises (FIXED). Errors 40032 at 0. The line also shows the trait shown before and after.
Built from code, not yet run in game.
