# 4810: Rabbit-hole jobs go on to the next rabbit hole (`rhjobnext`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `rhjobnext` (tuning `kRhJobNext`), default ON: a logic improvement over an EA shortcut. Counters 42500-42503 (42504-42509 spare). Code: `mods/ts3fixes/src/RhJobNext.cs`, check `RhJobNextChecks.cs`, hook chained in `ComboRabbitHole.cs` (`ComboJobHook`).

## Cause

- [verified, decompiled `Occupation.InitializeBaseJobCreationSpec`] For the `RabbitHole` and `RabbitHoleLot` destination types, EA shuffles the rabbit holes of the job's type(s) and takes the first whose lot passes `IsJobValidForCreation`.
- If `AnySimInHouseholdHasJobOnLot` is true for that lot, the loop breaks. No job is made, although other valid rabbit holes may exist.
- The lot destinations (`SelectDestinationLotForRandomJob(lots, household)`) try every candidate, so the rabbit-hole branches look like a shortcut, not a design.
- Effect: fewer Ghost Hunter rabbit-hole investigations and Firefighter rabbit-hole rescues when the household already works one of those rabbit holes.

## Fix

- Runs only when EA's own body returned no job, so EA's pick stands whenever it found one.
- Same lists, the same `RemoveRabbitHolesThatCantHaveJobs` rule, the same shuffle and EA's own `IsJobValidForCreation` and `AnySimInHouseholdHasJobOnLot`. A rabbit hole the household already works is passed over, and the next valid one is used.
- Without validation (`enableValidationOnJob` false) EA takes the first valid rabbit hole with no household test, so nothing changes there.
- No second hook on the method: this rides combojob's `ComboJobHook` (always installed). Order: EA's body, then this pass, then combojob's piece pass. With this switch on, the piece pass also passes over a piece the household works, and a worked stand-alone rabbit hole no longer ends it.
- Off path: counts the would case without shuffling, so it does not draw from the game's random stream.
- Results differ from EA only by giving a job where EA gave none. No EA tuning value changes, no Sim is moved, and no player order is touched.

## Proof status

Pure-check repro `rhjobnext-force`, queue `tools/harness/queues/force-rhjobnext-1222.json` (Baseline-BP-Spring). A forced repro needs a household active-career Sim with a set-up job at one rabbit hole and EA's random job alarm drawing that rabbit hole first, so it is not forceable. `Fixes.RhJobNextCheck("probe")` runs the scan the live pass uses (`RjnScan`) on the world's rabbit holes, one per lot, all valid, with the first one worked by the household:
- EA's rule gives no job: would counter (42500) +1, verdict `BROKEN`.
- The fixed rule gives the second lot: fixed counter (42501) +1, verdict `FIXED`.

`RhJobNextCheck run` covers the scan rows offline. Built 2026-12-22 from code; not yet run in game.

## Overlap

Shares `Occupation.InitializeBaseJobCreationSpec` with combojob (docs/551) by design: one hook, chained. NRaas and simler90 code were not consulted.
