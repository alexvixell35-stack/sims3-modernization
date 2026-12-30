# Handoff tester-results-1084-1213

Triage of the five failed clouding jobs from a tester's run (Steam 1.67, ts3native 0.36.354-int1212d, full mod set with NRaas). Compared with `merge/integration-1212e` eed9f922e.
Test faults are fixed on `bugfix/tester-results-1084-1213` (not run in game). Game code is not changed. We have his text, not his log files, so claims about his own run are inferred unless he printed the line.

## Verdicts, most important for a player first

| # | Item | Verdict | Player loses | Status |
|---|---|---|---|---|
| 3a | Isla Paradiso: "Loading..." open 300 s after Play, 1 of 2 | Open, owner unknown | Yes: the game must be killed | Log design in section 1 |
| 6 | ErrorTrap `Destroyed Object Found`, doors and stairs | Ours in part: no lasting leak, dead doors are held while a lot is out | No; memory only | Design in section 2 |
| 4 | NRaas Careers `OnHired` null reference | Another mod: missing null check [verified, source] | No: NRaas catches it and writes a script error file | Nothing to fix here |
| 2 | Bridgeport `household deferred 0 of 0` | Test fault: a race with the background fill [inferred] | No | Narrowed here, full fix in section 3 |
| 3b | Isla Paradiso `REFUSED busy with recloud-unit` | Test fault: the game's own houseboat feed holds the one job slot (`CloudedHouseboatsLive.cs:131`) [verified, code] | No | Fixed here |
| 3c | Sweep skipped 15 of 18 and 3 of 4 | Test fault: lots that play paged in first were skipped, so too little was tested | No | Fixed here |
| 5 | Houseboat job: ordinary lot held by the preload ring | Test fault; the ring works as designed (`CloudedRecloud.cs:1372`) | No | Fixed here |
| 1 | Sunset Valley `CloudedBornLeft` 1 | Test fault: the smoke sweeps 3 lots with the fill on hold, nothing asks for the fourth [verified on our own EA log, inferred for his] | No | Fixed here |

None of the test fixes is in eed9f922e.

## 1. "Loading..." that never closes

Known [verified, decompiled EA code]: `MiniLoad.WaitForLotsTask` runs four steps: the masked function (makes the household active), native `World.WaitForLot(lot, waitForSims, waitForObjects)`, `LotsLoadedFunc` (a 1.5 s sleep) and the unmask function (go live), then closes the window. Nothing has a time limit, and exceptions in the three managed steps are caught, so one step never returned.
His log shows the household became active, so it stopped after `ActivateSim` in the masked function or later. `World.WaitForLot` is the main suspect [inferred]: neither ts3fixes nor ts3native hooks or mentions it.
Not proven: that clouding causes it. docs/370 line 1270 has the same worry for the related `LiveModeState.WaitForLotLoad` ("a born lot would wait"). An inhabited home is not clouded at a new game's mark (sec. 217), which speaks against it. The Apex access violations he saw also appear in passing runs.

Next step, logging only, `mods/ts3fixes/src/PlayTrace.cs:267-296` (`PlayWatch`): it stops as soon as the household is active, exactly before the part that hung. Keep it running until `MiniLoad.Loading` is false. After 10 s, then every 10 s, write one line with: household active, live, whether the masked function returned, the home lot id, its row state (`CbIndex`, `RcIsOut`, `RcSlicing`, `SpiLoading`), its native object count, pending page-in checks and the sim speed.
- Row out or loading: ours. Page that lot in through `CbFirst` before the wait starts (the hook is `MaskedHook`, `PlayTrace.cs:243`).
- Lot complete: EA or Apex; take a hang capture.

Ask the tester for the `play:` lines after "household active" and the `clouded:` lines of that run. `play: activation returned True` present means it hung in `World.WaitForLot` or later.

## 2. Doors and stairs: what still refers to them

`Lot.mObjectCaches` (EA `Lot.cs:993`, class `ObjectCache` at 429) holds every `IPortalConnectionObject` of a lot per room: doors, stairs, ladders, elevators. EA refreshes it when an object changes lot, on build/buy exit and on lot import, not when an object is destroyed [verified, decompiled].

- After a page-out the cache keeps the destroyed doors and stairs until the lot returns [verified, code: `RcSliceTick`, `CloudedRecloud.cs:1770`, only calls `Destroy`]. Bounded: one list per lot that is out.
- After a page-in it is right again: `CbFinish` calls `RefreshObjectCaches` (`CloudedBorn.cs:2120`), and the check waits until the dropped twins have left the lot (`CbStillOnLot`, `CloudedBorn.cs:1904`). The refresh raises the cache version, so Sims compute their allowed rooms again. No wrong routes after a page-in [verified, code]. Between the page-in and `CbFinish` the old list is still there (a few frames).
- It cannot get into a save: `LotFormatter` writes a lot as its id only [verified, decompiled].

The ErrorTrap lines are a different thing. ErrorTrap reports only references that were read from the file, in one scan one game minute after the load. A page-in during that window destroys the second copies of doors and stairs (`CbDropArchTwins`, `CloudedBorn.cs:1490`), and their own parts still refer to them [inferred: same classes, same window]. ErrorTrap then clears those references, which is harmless for a destroyed copy. Vanilla Bridgeport also has dead doors at load (docs/552 sec. 11), so some lines may be EA's. eed9f922e has the ErrorTrap guard (2f7977f12, 890dd58ea); it keeps ErrorTrap from deleting live objects, but `EtcKeep` (`ErrorTrapCloud.cs`) knows only re-cloud drops, so lines for twins can still appear.

Design:
1. `RcSliceEnd` (`CloudedRecloud.cs:1858`), after `left` is read: `s.Lot.RefreshObjectCaches()` in a try. It leaves the kept objects only and frees the dead ones. Applies to every lot that goes out; household lots never do. Count the entries released in the end line.
2. Log only: in `CbDropArchTwins` remember the dropped ids for the load and let `EtcKept` name them `reason=twin`. Then one run tells our lines from EA's.
Proof: the sweep on Sunset Valley with ErrorTrap, and a count of destroyed objects in the caches of lots that are out: 0.

## 3. Bridgeport save and load

Step 12 (`status`) passed and step 13 found no deferred lot. Step 12 accepts "0 left, N already in", step 13 does not. So the lots were deferred and were paged in by the background fill before the pause came (up to 15 s after the load; an earlier run filled everything in 1 s) [inferred]. The second failure line (`saveload-roundtrip`) follows from the first: the repro stops at step 13, the round trip is step 16.

Done here: `clouded-saveload-bp` polls every second and pauses at once after the first load. This narrows the race, it does not remove it.
Full fix: harness op `holdnext` beside `hold` (`CloudedBorn.cs:2678`), read where the world start clears `sCbHold` (lines 484 and 535), so the fill never starts after that load. 23 more repros have the same 10 s wait before this check and would use it.

## 4. NRaas Careers

NRaas handles the hire event in a task that runs later and reads `sim.CareerManager` without a null check. EA's `SimDescription.Dispose` is what sets it to null, so the Sim's whole description was removed in between. Our removal of a neighbour's body keeps the description, the household and the career manager, so it cannot cause this [verified, code]. Who removed the Sim is unknown.

## 5. Pins: which change frees the most lots

His counts (54 pinned lots): Isla Paradiso 29, Bridgeport 15, Appaloosa Plains 7, Sunset Valley 3.

**Houseboat ports: 18 lots, all in Isla Paradiso** (Gangway and Houseboat together 10, Gangway alone 8). No other class comes close as the only holder: named warp 5, urnstone 4, rabbit hole 3. The rest are combinations.

Much of this is built. At the mark of a new game the household is unknown, so every keep kind stands down (docs/370 sec. 217, "Two gates block it"); the lots are meant to go out after Play through the live keep re-cloud. That path never ran in a default install: the ini had no `RecloudKeep` row. eed9f922e lacks the fix [verified], his build too [inferred].
**The one change is to take the ini row, commit 183b12e48 (on `bugfix/ini-recloudkeep-1213` and on this branch).** By design it covers the 8 empty ports and the 4 lots held only by urns; not yet proven in game. The 10 ports with a hull need the houseboat units (`kCloudedHouseboats`, live feed), which already ran in his build.
Count pins after Play as well: the `mark blockers` line alone overstates them.

## Next commands

- `node tools/harness/clouded-sweep.ts --self-test` and `node tools/harness/repro-loop.ts --self-test` (both PASS here).
- In game: `clouded-sweep-sv-smoke`, `clouded-sweep-ip`, `recloud-ip-houseboat`, `clouded-saveload-bp` on the next candidate.
- The sweep is stricter now: a lot that play pages in and that differs is FAIL, before it was SKIP.
