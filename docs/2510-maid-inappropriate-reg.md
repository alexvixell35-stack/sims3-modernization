# 2510. The inappropriate maid's nap, bubble bath and lick-dish actions are never registered (maidinappropriatereg, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `maidinappropriatereg` (tuning `kMaidInappropriateReg`), default ON (it restores EA's intended behavior).
Source `mods/ts3fixes/src/MaidInappropriateReg.cs`, check `Fixes.MaidInappropriateRegCheck run|result`
(`MaidInappropriateRegChecks.cs`). Counters 13240-13242 (13243-13249 spare).

## Cause [verified, decompiled]

- A maid is inappropriate with `Maid.kChanceToBeInappropriate` (.15). `MaidSituation.BeInappropriate.Init` picks a random
  entry from the cached `MaidSituation.InappropriateActions`, built from `Maid.InappropriateActionsWhenAlone` or
  `InappropriateActionsWhenNotAlone`.
- Every entry is added by a static constructor of an interaction definition (`Maid.AddInappropriateAction`). Three of
  them sit on private nested `ForceDefinition` types that only their own static constructor names:
  `Nap.ForceDefinition` (alone), `Bathtub.TakeBubbleBath.ForceDefinition` (alone) and
  `ServingContainerSingle.LickClean.ForceDefinition` (not alone).
- A type with an explicit static constructor runs it on first use only, and nothing uses these types (no static
  fields or tunables, so TuningControl does not touch them either). The working entries hang off types the game uses:
  `Sink.BrushTeeth`, `Computer.ChatRandom`, `Fridge_Have`.
- In game: the maid never naps on the couch, takes a bubble bath when alone, or licks a serving dish clean. The
  "alone" list holds only the computer chat.
- Sibling: the getter drops its cached list only on not alone -> alone. When the family comes home, the leftover
  "alone only" entries are still used until the list runs empty.

## Fix

- At load with the switch on, run the three static constructors once (`RuntimeHelpers.RunClassConstructor` on the
  nested type, found by name). A static constructor runs at most once per session, so this is exactly EA's own
  registration.
- A hook on the `InappropriateActions` getter drops the cached list also on alone -> not alone; EA's body then
  rebuilds it from the right list.
- Maids are never household Sims. No player order is touched. The hook and the registration happen only when the
  switch is on at load.

## Forced repro (not run yet)

1. `MaidInappropriateRegCheck run`. Off arm: at most 1 alone and 2 not-alone actions, verdict BROKEN. On arm: 3 and 3
   once a computer, sink and fridge type have been used, counter 13240 = 3.
2. Live: an empty lot with a couch and a tub with a bubble bath slotted. Request a maid, make her situation
   inappropriate (`IsInappropriate` true by reflection) and force `BeInappropriate`. On arm: Nap or TakeBubbleBath is
   pushed in some tries; off arm: only the computer chat.
3. Family comes home during the visit, force `BeInappropriate` again: on arm counter 13241 counts and only not-alone
   actions are picked.

Committed proof: repro `maidinappropriatereg-force`, queue `tools/harness/queues/force-maidinappropriatereg-1221.json`.
It forces step 3 with the agent step `maidinappropriatereg_force`: a maid who was alone, family home, then EA's getter.
Counters: would 14250 (switch off, EA keeps the alone list), fixed 13241, errors 13242. The registration at load
(13240) cannot be shown off at runtime: it happens once at load. Built from code, not yet run in game.

## Notes

- No overlap found in the repo, NRaas or the simler90 method list.
- Per-situation work only; no world-size assumptions.
