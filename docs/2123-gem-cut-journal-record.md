# 2123: the journal's best-cut record of a gem is the cut gem's value (gemcutrecord)

Status (2026-12-19): static + decompiled, built, not run in game. Switches `gemcutrecord` and `gemcutrecordhh`, both default off.
Code: `mods/ts3fixes/src/GemCutRecord.cs`, rule `GemCutRecordCore.cs`, self-check `tools/selftest/gemcutrecord`.

## Bug

The Collection Journal's gem page shows, per gem type, the most valuable cut made (`Collecting.GemStats.mostExpensiveCutValue`,
written by `Collecting.UpdateGemRecords(guid, value, cutName)`). Both normal cut paths pass the cut multiplier twice
[verified, ilspycmd Sims3GameplayObjects]:

- `Gem+GetCut.MailedSuccesfully` (cut by mail) runs `gem.CutGem(data, null)`, which stores `Cost * multiplier`, then records
  `gem.Value * data.Multiplier`;
- `Gem+CutWithMachine.RunFromInventory` (the cutting machine) cuts the gems in its animation event handler
  (`UpdateGemsGeoState`, same `CutGem`), then records `gem.Value * mGemCutData.Multiplier`.

`GameObject.Value` reads the stored cost, which already holds the multiplier, so a gem worth 600 after a 1.5x cut is recorded as
900. EA's other writers record the value as it is: `ArcadeClawMachine` passes `gem.Value`, and `Collecting.Collected` sets
`mostExpensiveCutValue = item.Value`.

## Fix

A hook on `Collecting.GemCut()` (both cut paths call it just before `UpdateGemRecords`, the claw machine does not) marks that
Sim's Collecting skill for the current sim tick. The next `UpdateGemRecords` of that skill in the same tick gets EA's value
divided once by the multiplier of the cut EA names (looked up in `RockGemMetalBase.sCutData` and `Gem.sToughestCut` by
`CutData.Name`; unknown or ambiguous names keep EA's number). There is no yield between the two calls on either path. Other
`UpdateGemRecords` calls run as EA.

The record lives in the Sim's Collecting skill (household data): household Sims need `gemcutrecordhh` too. Records written
before the fix stay as they are (the best record only rises when a later cut is worth more).

## Counters

[10403] records corrected, [10404] cut records left doubled (switch off or Sim out of scope), [10405] errors.

## Repro

Collect a raw gem, cut it on the gem cutting machine (or mail it for a cut), open the Collection Journal, Gems: with the switches
off the record reads the cut gem's value times the cut multiplier (compare the gem's own value in the inventory); with both on it
reads the gem's value and [10403] counts the cut. Mod overlap: none known (NRaas Hybrid's gem cheat calls `UpdateGemRecords`
with the plain value, like EA's claw machine; PR #1142 / docs/2070 `gemcutgatherer` hooks other methods of the same paths and
leaves the record alone).
