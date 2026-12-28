# 12569. Three details that depend on the town (2026-12-28)

Status: proven in game (2026-12-28, Moonlight Falls): `vaulthistory-force`, `photohome-force` and `comboconvict-force` BROKEN with the switch off, FIXED with it on, all controls OK. Source `mods/ts3fixes/src/TownDetails.cs`, checks in `TownDetailsChecks.cs`. No tuning file changes.
Code claims are [verified, decompiled] (`VaultOfAntiquity.TakeHistoryLesson`, `Reminisce`, `DrillHole`). simler90's core has the same bodies. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `vaulthistory` | on | 120588 / 120589 / 120590 | Moonlight Falls tells its own stories in the history lesson |
| `photohome` | on | 120591 / 120592 / 120593 | a photo of the own home town counts as one of home |
| `comboconvict` | on | 120594 / 120595 / 120596 | convicts also come out at a police station in a combined building |

## Cause

- `vaulthistory`: the lesson at the Vault of Antiquity shows `VaultMoonlightFallsHistoryTNS0` to `4` when the town is `WorldName.StarlightShores`, not `MoonlightFalls`. So Moonlight Falls, where the Vault stands, only tells the general stories.
- `photohome`: `Reminisce.GameUtils_IsBaseWorld` is true for Sunset Valley and Riverview only. For everybody else a picture of home, looked at abroad, gives the good memories of any photograph.
- `comboconvict`: after a drilling, `DrillHole.OnDrillingComplete` asks for a `PoliceStation` on the lot. In a combined building (Moonlight Falls: city hall, military and police) the station is a part made out of the world, and its lot is the world lot (docs/551). No alarm, no convicts.

## Fix

- `vaulthistory`: the two towns change places. All other towns run EA's code.
- `photohome`: also true when the photo is from the home town of the Sim who looks. Sunset Valley and Riverview stay as EA has them. Only the origin of the moodlet changes, not its strength.
- `comboconvict`: only when no station stands on the lot itself and a combined building there has one. Then EA's wait (`kConvictAlarmTime`) and EA's convicts (`TriggerConvictEscape`, numbers, uniform, cooldown, reward) run with the part as the station. Our alarm is `NeverPersisted`: nothing of it is in a save, and a reload in those minutes means no convicts.

## Test

- `vaulthistory-force`: one round of EA's lesson loop for the selected Sim with a story due; the town is given with EA's `CheatOverrideCurrentWorld`. Off: a general story, `verdict: BROKEN`. On: a Moonlight Falls story, `verdict: FIXED`. Control, Sunset Valley: a general story.
- `photohome-force`: EA's question for a photo of the home town. Off: not home. On: home. Control: France is not home, Sunset Valley is.
- `comboconvict-force` (Moonlight Falls): a hole on that lot, EA's `OnDrillingComplete`, then the wait ends at once. Off: no convicts. On: one to three. Control: a lot without police.
