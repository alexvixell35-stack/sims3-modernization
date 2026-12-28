# 2986: Two questions that are asked far more often than the answer changes

2026-12-28. Code: `mods/ts3fixes/src/AskLess.cs`, called from the hooks in `AutOffload.cs` and `SpawnCap.cs`. Switches `camlotpace` and
`spawncapmemo`, both on by default. Test: `askless_force`, repro `askless-force`.

## 1. The lot under the camera

**[decompiled]** While the camera moves, `Camera.Simulate` calls `GetClosestVisibleLot` on every pass. Each call goes through all lots of the
town, asks each community lot for its opening hours, and measures the distance to each lot that counts. **[measured]** Icopolis at the
highest speed with a moving camera: 0.9 ms a pass.

An answer now holds 200 ms, as long as the camera stays within 10 m of the place the answer is for, the active lot is still the same and the
home lot too. A jump gets its own answer at once.

The game asks only when the camera has moved, or after 2 sim minutes. If the camera stops while an answer is kept, that answer could be the
lot next door, and in a paused game it would stay so. For that reason a kept answer clears the camera's last target. The camera then asks
again on its next pass, and the first question after the 200 ms gets the game's own answer.

## 2. Room for one more flower or small animal

**[decompiled]** The spawners of insects, stones, seeds and wildflowers ask on every try whether the town is full
(`Wildflower.CanSpawnWildflowers`, `MinorPet.CanSpawnMoreMinorPetsInWorld`). The answer makes a list of every wildflower or small animal in the
world and counts the free ones. **[measured]** Icopolis: 0.75% of all script time.

A "no" now holds for 60 sim minutes. After a Sim picks a flower in a full town, a new one can come up to an hour later than before. A "yes" is
never kept, so the limits themselves stay exact.

## 3. Test

**[ingame]** 2026-12-28, Bridgeport, simler90's core loaded, both switches off and then on in one job:

| Question | the game's own | with the switch on | wrong answers |
|---|---|---|---|
| lot under the camera | 194 us | 1 us | 0 |
| room for a wildflower | 26 us | 6 us | 0 |
| room for a small animal | 16 us | 5 us | 0 |

Off: `verdict: BROKEN`. On: `verdict: FIXED`; a jump gets its own answer, a kept answer ends after 200 ms, and room that comes free is seen
again after 60 sim minutes. Bridgeport has few flowers and animals; the lists on a full map are longer. No frame rate was measured.

## 4. Saves

Nothing is written.
