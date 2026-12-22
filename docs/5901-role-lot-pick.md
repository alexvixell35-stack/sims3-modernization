# 5901: rolelotpick, explorers, hobos and time travelers visit tombs and the wasteland as often as tuned (2026-12-22)

Built from decompiled code, not yet run in game. Switch `rolelotpick` (tuning `kRoleLotPick`), default ON: it restores EA's evident intent. Counters 49010-49012.

## 1. Cause [verified, decompiled]

`Sim.GoToLotThatSatisfiesMyRole.Run` picks the next lot of a role Sim that has no role object. Three roles roll a tuned chance first:

| role | tuning | value | lots |
|---|---|---|---|
| explorer | `RoleExplorer.kChanceToGoToLandmarkTomb` ("Chance go to landmark tomb") | 0.4 | landmark tombs |
| future hobo | `FutureHobo.kChanceToGoToWasteland` | 0.5 | wasteland |
| time traveler | `TimeTravelerRole.kChanceToGoToWasteland`, `kChanceToGoToRecreationPark` | 0.4, 0.3 | wasteland, recreation park |

A passed roll only adds those lots to a list. The next loop adds every public venue that serves one of the role's motives, and one lot of the whole list is picked with equal weight. The real chance is the tuned one x T / (T + V) for T rolled lots and V venues.

## 2. Fix

After a passed roll the rolled lots are tried first, in EA's random order; the venues follow only if none of the rolled lots can be pushed. The roll, the venue test, the pushed interactions (`Shell.VisitShell`, `VisitCommunityLot`, `GoToLot`) and the tuning values are EA's. A failed roll, every other role, and roles with a role object behave as before. Role Sims are NPCs; no player order is touched.

A time traveler has one roll for both chances, as in EA: under 0.3 both lot kinds are rolled lots, from 0.3 to 0.4 only the wasteland.

The university mascot's branch (student unions added to the venues) has no tuned chance, so it is left alone.

The loop has no fixed sizes and scans the lots once per pick, as EA does.

## 3. Counters and check

49010 would (switch off: the roll passed, a venue was picked first), 49011 fixed (venues kept out of the first pick), 49012 errors (EA's body ran). `Fixes.RoleLotPickCheck run|result`.

## 4. Forced repro

`rolelotpick-force` (tools/harness/repros.json), queue `tools/harness/queues/force-rolelotpick-1222.json`, agent step `rolelotpick_force`: an NPC gets a temporary explorer role, one community lot reads as a landmark tomb, and EA's `Run` runs 30 times (each visit cancelled at once, everything put back). Off: passed rolls end at venues (BROKEN). On: about 40 % tomb (FIXED).
