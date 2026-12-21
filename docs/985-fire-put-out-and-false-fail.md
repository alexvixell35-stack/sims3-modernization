# 985: Fire, second pass: put-outs that never end (`fireputout`) and false "can't reach" (`firefalsefail`)

2026-12-04 (UTC). Static: EA code read in a local decompile (not committed), run logs from ~1,280 runs. Nine switches
built, default off, **built from code, not yet run in game**. Follows docs/570, 681, 862-868 (firefighter career), docs/941
(emergency lag), docs/995 (`firereplanmemo`), docs/546 §10.1 (`petfireplan`); none of that is redone here.

Tags: **[verified]** = read in the decompiled code or a log file; **[inferred]** = reasoning, not yet confirmed.

## 1. What the logs show

Fire frames in `ts3native.log`, `ts3native-full.log`, `cycle-*.log` and user logs (rows across log copies):

| Rows | Line | Read |
|---|---|---|
| 23,512 | `ReactToFire` (route failures, act delays) | covered by `firereplanmemo` (docs/995) |
| 39 | `alarmtime` 20-76 ms in `Fire.TestSpread` / `Fire.TestGoingOut` | lead 1 (§5) |
| 14 / 7 / 3 | stall watch with `Fire.GetObjectsOnFireTile` / `FirefighterSituation.IsSimOnFire` / `FireManager..ctor` on the sim stack (213-402 ms stalls) | lead 1; the two read were route-lock waits with a fire frame on top |
| 10 | route failures of the fire department's `RouteCloseToSimAndWarnToBeCareful` | the leaving walk; no fix |
| 0 | `ExtinguishSim`, `BeExtinguished`, `RouteCloseToFire` | no run has put out a burning Sim, so §2 and §3 are code-only |

No script error with a fire frame is in the logs. The harness has no step that sets a Sim on fire.

## 2. `fireputout` / `fireputouthh`: one Sim puts out another

`Sim.ExtinguishSim` (the helper) and `Sim.BeExtinguished` (the burning Sim) are used by the fire department, the
firefighter career and brave household Sims. The two are linked interactions: when one ends, EA cancels the other.

**Frozen burn timer [verified].** After the burning Sim answers, `ExtinguishSim.Run` pauses the timeout of its `OnFire` and
`Torched` buffs, then runs a 15 sim-minute timed loop. A put-out that completes removes the buffs. No code unpauses them:
of the 9 buffs the game pauses, 6 have an `UnpauseBuff` call; `OnFire`, `Torched` and `MalePregnancy` have none (§4). So a
put-out that stops after the pause leaves the Sim on fire with a timer that never runs: the flames, the `OnFirePanic` push
every sim-minute and the buff stay until someone completes a put-out. The save keeps the paused flag. The timed loop ends
on any default exit reason: the helper catches fire (`OnFirePanic` has the higher priority), is pushed, is reset.

**Sleep with no exit [verified].** After the timed loop the helper runs `while (!beExtinguished.OutfitReady) Sleep(5)`.
Only the burning Sim's outfit task sets the flag, and only if that Sim was allowed to change clothes when its side
started. The helper reads the same "may change clothes" test 15 sim-minutes later. If the answers differ, or the outfit
task dies, the helper sleeps for good and the burning Sim waits in its loop for the helper's `Finished`. Neither
interaction can be cancelled by the player. [inferred] rare.

**Fix** (`FirePutOut.cs`, `FirePutOutCore.cs`, counters 7160-7166). One hook on `Sim.ExtinguishSim.Run` records the pair
and runs EA's body. A sim-minute alarm exists only while a pair is recorded:

- When the helper's run is over and the burning Sim's side has ended, a still-paused `OnFire` / `Torched` timer is
  unpaused unless that Sim is being put out by someone else. EA's burn time and its outcome then apply as EA wrote them.
- While the helper runs, `OutfitReady` is set when the burning Sim is deleted, its `BeExtinguished` is over, or 25
  sim-minutes (EA's `kTimeToExtinguishSim` + 10) have passed since `BeingPutOut`. EA's loop then leaves and finishes.
- At world load, each Sim with a paused `OnFire` / `Torched` and no put-out in progress is unpaused once (saves that
  already hold the frozen state; the pair records are not saved).

Scope: `fireputouthh` when the helper or the burning Sim is a household Sim (or of unknown scope), `fireputout` for an NPC
pair. The hook is installed only when one of the two is True in the package. Note for testers: with the household switch
on, a household Sim whose put-out failed can burn out and die as EA designed, where vanilla left it burning for good.

To prove in game: set a Sim on fire next to a brave Sim, interrupt the helper inside the 15 sim-minutes (push or a
higher order). Off: the buff's timer stays frozen (`mTimeoutPaused`). On: `fireputout_buffs_released` counts 1 and the
timer runs.

## 3. `firefalsefail`: the fire department's fail count

[verified] `FirefighterSituation` states `ExtinguishFire` and `ExtinguishSim` send every failed interaction to
`HangAroundThenExtinguish` with the fail flag: walk to the target, Embarrassed, the "can't reach" notice, and
`mFailedAttemptsToReachBurningObject++`. At `kNumAttemptsBeforeFirefighterLeaves` (6) the lot is marked "unreachable fires
left", the firefighters leave and the lot's fires are removed. The count is never reset. Two failures are not reach
failures:

| Case | EA | Fix |
|---|---|---|
| Target gone: the tile was put out by a household Sim, sprinkler, rain or its lifetime; the Sim was put out or deleted | counts 1, fail walk to a tile that no longer exists (`RouteCloseToFire.Run` reads `Target.LotCurrent.LotId`) or to a Sim who is fine | go on as a success does (EA's next-target state) |
| Stale callback: `Fire.Extinguish` finds a burning Sim (`ExtinguishBase.CheckForBurningSims`), which already moved the situation to `ExtinguishSim`, then returns false; the old state's failure callback replaces the new state | counts 1, fail walk first, the burning Sim waits | a callback of a state that is no longer the situation's state changes no state; the Sim lists are kept as EA keeps them |

Every other failure runs EA's body, so six real reach failures still end the visit. Service NPCs only: no household Sim
is steered, so there is no `hh` variant. `FireFalseFail.cs`, `FireFalseFailCore.cs`, counters 7170-7175.

To prove in game: a kitchen fire of 6+ tiles, the fire department called, a household Sim putting tiles out next to the
firefighter. Off: "can't reach" notices with every tile reachable. On: `firefalsefail_fire_gone` counts, no notice.

## 3a. `firebrave` / `firebravehh`: EA's unused Brave multiplier

[verified] `Sim.ExtinguishSim.Run` copies `kTimeToExtinguishSim` (15) into a local and multiplies the local by
`kBraveSimExtinguishMultiplier` (0.5) for a Brave or OddlyPowerful helper. The tunable's own comment: "Multiplier on the
amount of time it takes a Brave Sim to extinguish another Sim. If set to 0.5f, a Brave Sim extinguishes twice as fast."
The next line calls `DoTimedLoop(kTimeToExtinguishSim)`: the local is never read, so the multiplier does nothing.

Fix (`FirePutOut.cs`, counters 7176-7178): the timed loop's argument is read inside EA's body with no call to hook
between, so for a Brave / OddlyPowerful helper the hook of §2 runs `FbrRun`, the same steps in the same order with the
time EA computed (both tunables are read live, so tuning mods are followed). Every other helper runs EA's body.
`FbrRun`'s outfit wait also ends when the burning Sim is deleted. `firebravehh` when either Sim is in the household.
This changes gameplay as EA intended it: such a put-out takes 7.5 sim-minutes, not 15 (owner decision 2026-12-04).

## 3b. `firegonetile` / `firegonetilehh`: spraying a tile that is gone

[verified] After the walk, `ExtinguishBase.RemoveFire` tests the tile only for `UseCount != 0` (someone else is on it: go
on to the next tile). A tile destroyed during the walk has `UseCount` 0, so the Sim sprays the empty spot for the full
`Fire.TimeToExtinguish` (15 sim-minutes for a full fire, 5 for a smolder).

Fix (`FireSmallFixes.cs`, counters 7180-7182): `Fire.TimeToExtinguish` answers 0 for a destroyed tile. EA's timed loop
ends on its next tick and the Sim goes on to the next tile, as it does for a tile in use. Not changed: EA's code after
the loop still runs for that tile (its second `ExtinguishFire` call and the `kFirefighterPutOutFire` event), so the tile
still counts as put out by that Sim. Removing that needs a hook inside `Run`.

## 3c. `firewatchlist` / `firewatchlisthh`: a failed watch stays in the watcher list

[verified] `FireSource.WatchFire.Run` adds the Sim to `mSimsWatchingFire` first. Its three failed-route exits (route to
an outdoor fire, route to the front door or mailbox, turn to face) return false without removing it; the exit for a
Brave / Daredevil Sim who will not watch does remove it. `FireSource.FireReaction` skips every Sim in the list, so a Sim
whose walk failed no longer reacts to that fire, and the list's count picks the road spots of later watchers.

Fix (`FireSmallFixes.cs`, counters 7184-7186): a watch that returns false or throws removes its Sim from the list. A
watch that ran keeps EA's list.

## 4. Siblings

Rules in `tools/static/semgrep-fire2/` (run with `--no-git-ignore --max-target-bytes 0` on the decompile; `Sim.cs` is
large, the same regex with ripgrep gives the same list).

`pause-buff-no-unpause.yml`, 11 `PauseBuff` call sites, 9 buffs [verified]:

| Buff | Unpause sites | Verdict |
|---|---|---|
| Seasick, MeditativeFocus, MummysCurse, Frostbitten, ShortOut, Soaked | 1-4 each | paired |
| OnFire, Torched | 0 | fixed here |
| MalePregnancy | 0 | lead: paused at 1 minute left when the birth is pushed; if that interaction fails the buff stays paused [inferred], not read further |

`sleep-wait-no-exit.yml`, 26 loops that sleep on one flag with no exit test [verified list]. Fixed here: `Sim.cs:2321`.
Own-object flags (doors, elevator, stage light, mystery box, sculpture / CAS / Sim model loads, game state: 12) end
with their own animation or load [inferred, not read one by one]. Leads, a flag another Sim's interaction owns (13, not read further): `WalkerClassic.cs:661`, `PlaypenClassic.cs:1163` and `:1392`,
`Shower.cs:650`, `PingPongTable.cs:317`, `Seesaw.cs:748`, `TattooChair.cs:198`, `DJTurntable.cs:347`, `BabyBasket.cs:47`,
`PrivateEyeInteractions.cs:1069`, `BarAdvanced.cs:358`, `FairyHouse.cs:1655`, `Sim.cs:44852`. Our mods: 0 hits for both rules.

## 5. Leads, not built

| # | Where | What | Why not built |
|---|---|---|---|
| 1 | `Fire.GetObjectsOnFireTile` | a 2 m object query plus fire positions per object, from every tile's spread / burn alarms; 39 alarm rows of 20-76 ms | performance; needs a measured run (docs/941 track) |
| 2 | `ExtinguishBase.RemoveFire` | the spraying of a destroyed tile is built (§3b); its put-out event is still sent | needs a hook inside `Run` |
| 3 | `ExtinguishBase.Run` | the chain stops at the first route that fails while walked (docs/862 row 2) | by design / not confirmed |
| 4 | `Sim.ExtinguishSim.Run` | the Brave multiplier | built (§3a) |
| 5 | `FirefighterSituation.HangAroundThenExtinguish.Init` | the `as RouteCloseToFire` result is used with no null test | no path to null found |
| 6 | `FireSource.WatchFire.Run` | the watcher list is built (§3c); the non-emergency watch loop has no exit callback when the fire ends [inferred] | needs a run with 10+ tiles and passers-by |
| 7 | `FireManager.UnregisterFire` | insurance is paid from `mHouseholdValuePreFire`, which is only set when the lot's household is active at the first tile | EA's intent for other households is not clear from the code; not built |
| 8 | `Firefighter.NeedsAssignment` | `HasBeenRequestedOnce` survives a firefighter who exits another way (docs/570 row 7) | open from docs/570 |
| 9 | `FireManager.RemoveAllFires` | loops `mFires` while tiles are destroyed | ruled out [inferred]: `Dispose` runs later as its own task (docs/74 §11: every sampled Dispose has no script caller), and EA's reaper path relies on it |
| 10 | `FireFightingJob.SetupTask`, `GoToOccupationJobLocation` (docs/968 §5) | not reached in this pass | - |

## 6. Checks

- `node tools/selftest/fireputout/run.ts` (also the rules of §3a-§3c), `node tools/selftest/firefalsefail/run.ts`.
- In game: `FirePutOutCheck run`, `FireBraveCheck run`, `FireSmallFixesCheck run`, `FireFalseFailCheck run` (rules,
  handles, live swaps); agent read-back `fireputout_*`, `firebrave_*`, `firegonetile_*`, `firewatchlist_*`,
  `firefalsefail_*`.

## 7. Forced repros (2026-12-21)

Queue `tools/harness/queues/force-pr937-1221.json`, one job per repro, agent steps in `ForceFireHandlers.cs`:
`fireputout-force` (helper interrupted after EA's pause), `firebrave-force` (loop time of an OddlyPowerful helper),
`firefalsefail-force` (EA's failure callback for a Sim who no longer burns), `firegonetile-force` (EA's spray time for a
destroyed tile), `firewatchlist-force` (a watch cancelled on its walk). Off arm: `verdict: BROKEN` and a `would` count; on
arm (and the hh arm): `verdict: FIXED` and a `fixed` count, errors 0. Each `XxxCheck result` (`FireGoneTileCheck` and
`FireWatchListCheck` are new) logs `<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n`.
fireputout now keeps counting with the switch off after a dead outfit wait (the row was dropped before its frozen buff was
counted). Built from code, not yet run in game.
