# 2560. SimBot short-out: the "alone" timeout ignores pets (shortoutalone, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `shortoutalone` (tuning `kShortOutAlone`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/ShortOutAlone.cs`, check `Fixes.ShortOutAloneCheck run|result`
(`ShortOutAloneChecks.cs`).

## The bug

- [verified, decompiled `Sims3.Gameplay.ActorSystems.BuffShortOut`] `OnAddition` sets the buff's timeout to
  `kTimeOutLengthIfAlone` (60 min; tuning comment: "time out length used if the only member of the household is a
  Frankenstein") only when `actor.Household.NumMembers == 1`. Otherwise the buff keeps its XML timeout (240 min), so a
  housemate has time to repair the SimBot (`OccultFrankenstein.RepairFrankenstein`).
- [verified, decompiled `Household`] `NumMembers` is `mMembers.Count`, which reads `mAllSimDescriptions`. `Members.Add`
  puts every description there and also sorts it into `mSimDescriptions` (humans) or `mPetSimDescriptions` (pets). So
  `NumMembers` counts pets.
- Effect: a SimBot that lives alone with a cat, dog or horse stays shorted out for 240 min instead of 60. A pet can't
  run RepairFrankenstein, so the longer timeout EA keeps for households with a repairer never helps.

## Fix

A swap of `BuffShortOut.OnAddition` (method-body swap with an original stub). After EA's body, when EA did not apply the
alone timeout (`NumMembers != 1`), the household has pets, and `NumMembers` minus the pet descriptions is 1 (so EA's
`IntroTutorial` hidden-member count is kept), the hook sets `BuffInstance.mTimeoutCount` to EA's
`BuffShortOut.kTimeOutLengthIfAlone`. It reads EA's value at use; no EA tuning value changes.

- The same field EA writes, on the same call. Travel re-additions follow EA's own rule (EA also resets the timeout there).
- Scope: all Sims, household included. A buff timeout is not a teleport, a fake or a save change (CLAUDE.md, docs/1024).
- Babies and toddlers still count as members, as in EA's test; only pets are taken out.
- Cost: the hook goes in only when the switch is on at load; it runs once per ShortOut buff added.
- Unbounded worlds: per-buff work on one household; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 13500 | alone timeout applied, NPC |
| 13501 | alone timeout applied, household or selected Sim |
| 13502 | errors (EA's timeout kept) |
| 14360 | would: switch off at run time (hook in), a Sim alone but for pets kept EA's long timeout |

## Proof status

Built 2026-12-21 from code, not yet run in game. Forced repro `shortoutalone-force`, queue
`tools/harness/queues/force-shortoutalone-1221.json`. The agent step `shortoutalone_force` adds ShortOut to the only human
of a household with a pet (a pet borrowed for the one call when no such household exists) and reads the timeout.
Off: 240 min, would 14360 counts. On: 60 min, fixed 13500/13501 count. Errors 13502 stay 0.

