# Handoff: liveness release gate (2026-12-12). Tool and queues are built, not yet run in the game; no number from a game run exists

## CURRENT RULE (Rodney, 2026-12-12, late evening): would a player notice that the world is emptier?
"11 to 14h is too much. Since it can vary, we just need at least some sims visible that players don't notice it." This replaces the proof of 90 % of vanilla:
the limits, pairs and seven-job queue in the sections below are history (the statistics stay available as `liveness-ratio.ts --stats`, not used for the release).
Per world one vanilla run against one run of ours (clouding plus far-Sim), judged per place by `tools/harness/liveness-ratio.ts`:
| Result | When |
|---|---|
| PASS | our average is at least half of vanilla's, and the longest empty stretch is at most vanilla's plus 1 min real time (60 sim minutes at normal speed); a longer one is CHECK |
| FAIL | vanilla has Sims there and ours is empty or nearly empty (average below 0.5), or below a third of vanilla's average |
| CHECK | between these, or vanilla itself averages below 1 Sim: one more pair, at most once; the averages are pooled, both numbers shown, and if it is still open Rodney decides |
| HOLLOW | a run or a place without samples, weekend against weekday, or no hour that every run has |
- Guests at home are information only, unless vanilla had 2 or more at once and ours none (CHECK).
- World: FAIL before HOLLOW before CHECK before PASS. Exit 0 PASS, 1 FAIL, 2 usage, 3 CHECK or HOLLOW. Only hours that every run has are compared.
- Festivals and parties (docs/handoff/event-crowds-1212.md on feature/event-crowds-1212): mark the place in the `live_tour` step with `"event": true`, `from` = opening hour. Counted per lot
  (`venue`, at home `guests`), not within 60 m. Peak = best average of 3 samples in a row, start = the first 2 samples. PASS: peak at least 0.75 and start at least 0.5 of vanilla.
  FAIL: empty at opening while vanilla is not, or peak below a third. CHECK between. HOLLOW: vanilla's peak below 4, or the opening hour not sampled in every run.
- Order: `liveness-visible-1212-smoke.json` (10 min), then `liveness-visible-1212.json` (Bridgeport and Sunset Valley, vanilla and main each, 4 x 25 min): 110 min [estimate].
- `liveness-visible-1212-more.json` only after a FAIL or CHECK, with `--only`: `van-2` and `main-2` = the second pair of that world; `fo`, `hk`, `sw` = far-Sim off, homes kept, other switches only.
- The verdict commands are in the note of the queue. Sunset Valley needs `--repro world-liveness-visible-sv`.
- Before arming: replace `PLACEHOLDER-1212d` and build the `-main` variant; the other three variants only when the second queue is needed.

Old queue `docs/handoff/liveness-release-gate-1212.queue-draft.json` (superseded); facts in docs/1002. No liveness number from a game run exists.

## Unload stub (release question): traced 2026-12-12, static only. Verdict: YES, the live population can shrink
Shipping state: `kFarFirst` is off (`Instantiator.cs:735`), so the far gate is closed (`FarTake.cs:59`) and every removal is the stub's.
Paths are under `mods/ts3fixes/src`; EA members are named from the local decompiled copy. [v] = verified in code, [i] = inferred.

### 1. Where it removes, and whom
- [v] Body removal: `UdStart` / `UdFade` (`UnloadDesim.cs:154,178`), reached through `UdHandOff` from `ClearArea` and from `DsResumeTick`
  (`DesimSave.cs:194`: NPCs made for a save whose home is still out go away again).
- [v] `ClearArea` callers: the one-second live scan of born lots (`UdLive`, `UnloadDesim.cs:490`, from `CloudedBorn.cs:2348` and
  `CloudedHouseboats.cs:323`) and every re-cloud job (`CloudedRecloud.cs:1265`).
- [v] Re-cloud jobs the game starts by itself with default switches: the second mark pass, once per load when the household is known
  (`CloudedSecondMark.cs:195`), and the re-cloud after a save (`CloudedSaveAll.cs:118`); also docked houseboats (`CloudedHouseboatsLive.cs:130`).
  So removals are not limited to born lots. The earlier note here missed this.
- [v] The automatic trigger of 1212d never reaches it with a Sim on the lot: `RtNpcHold` stands before `ClearArea` (1212d `CloudedRecloud.cs:1462`).
- [v] Scope: household, selected, selectable and unknown-scope Sims never (`UdPlayer` -> `IsPlayerSim`, errors = household; `Classify` = keep;
  `UdFade` asks again). Role Sims, genies, imaginary friends, carried / carrying Sims and Sims in vehicles also keep the lot (`UdOdd`).
  Taken: every other NPC on the lot, or (re-cloud only) heading there.
- [v] `ClearArea` runs before `RcRouteClear` / `RcObjectsRefusal` (`CloudedRecloud.cs:1265-1267`): a lot refused there stays loaded, its Sims are already gone.

### 2. Ways back during play
| Path | Returns a removed resident? |
|---|---|
| Our page-in of the home | No [v]: no page-in code makes residents; `sUdRsLater` is filled only at load (`UnloadDesim.cs:385`, `DirectSave.cs:210`) and by a T4 record (`FarSimT4.cs:131`) |
| Game save | Partly [v]: `DsBeforeSave` makes every removed NPC with a home; `DsResumeTick` removes it again if unseen and its home is out. One whose home is loaded stays |
| Save load | Yes [v]: the Sim is in the file; `UdReinstate` for the rest. Not armed on a new game or in travel worlds (`ArmOn`) |
| Go home | No [v]: `Sim.MakeSimGoHome` needs a live Sim. `SimDescription.SendSimHome` does make one, but EA calls it only for moves, splits, adoption, robots and roles |
| Work | No [v]: `Career.RegularWorkDayGoToWorkHandle` does nothing when `CreatedSim` is null |
| School | No [v for the career base it uses, i for each School override]; only graduation (`School`, `Annex`) and prom (`PromSituation`) make the Sim |
| Scheduled / autonomous visits | No [v]: `VisitCommunityLot.Run` runs on a live actor; it makes Sims only for tourist households at a resort |
| Role | Only if EA picks this resident for a new role (`Role.StartRole`) [v] |
| Service | No for residents [i]: the service pool is EA's NPC household |
| Parties, phone, play date, opportunity, protest | Yes for the invited or picked Sim only (`HouseParty`, `NpcParty`, `Phone`, `PlayDateManager`) [v] |
| EA rebuild of missing residents | None (docs/324 §5.1, §5.3) [v]; `Household.PrepareToBecomeActiveHousehold` does it when the player switches to that household |
- Homeless NPCs: EA destroys and remakes them itself, so their removal is no loss against vanilla.

### 3. How many
- Upper bound for Sunset Valley and Bridgeport: UNKNOWN. Each load's second pass can take every non-player resident who is at home in a home it feeds.
- Existing logs: 3,135 `ts3native` logs under `probe-out` scanned. Removals by the born scan (`refs=born`): 0. In the logs of the last 9 days that have
  removals (32), most distinct Sims in one run: Sunset Valley 5, Bridgeport 9, another world 10; all `refs=recloud`, mostly forced by the harness.
  These are short runs, so they are a lower bound. 2 runs show one Sim back, both through a load-time reinstate.
- What would show it: `clouded-desim: state fades=` (harness `desimstate`) gives removals only; no counter gives "still gone". The fix adds it.
- A cheap offline bound (not done): sum the residents of the lots in the `born-second-pass candidate` lines of one SV and one BP log.

### 4. Verdict
YES [v for the mechanism, not measured]. An ordinary resident who is removed stays gone until a save made while the home is loaded, a load,
or a chance EA invitation. Each load and each save can remove more; nothing in play puts them back on its own. Release blocker until the fix is in.

### 5. Fix design (not built)
Switch `kCloudedDesimReturn` (shortcut `clouddesimreturn`), default ON in the clouding line, needs `unloaddesim`.
1. Source = the existing claim set `sDs` (`DesimSave.cs`), not the moment of removal: the Sim is still fading then, `UdRsDecide` answers "has a Sim"
   and the list would drop it. In `UdReinstateLaterTick` (once a second) add each `sDs` entry with no Sim, not `DsDoomed`, no far record, no
   pending far take, with a home, not in the list yet. `DsBuilt` already ends the claim when anyone makes the Sim. `UdTick` must call the tick when
   `sDs` is not empty, also after a new game and in travel worlds.
2. Loaded home: `UdRsMake` at the entry point as today (an apartment: its door). Before it: the spot and lot unseen (a position test; `TownieUnseen` needs a Sim),
   at most one make per 3 sim frames, oldest first, no save in progress, `UdRsDecide` = yes (household, selected, unknown scope, away, dead, odd: never).
3. No fight with a re-cloud: wait while the home is the lot of `sRcJob`, in `sCb2Feed`, in the save-complete queue or `RcSlicing`; otherwise the
   "desim in flight (retry)" job meets the returned Sim again and loops. A refused or finished job releases the wait.
4. Clouded home: steps 1-3 leave the resident out while the home is out. That still lowers the live count against vanilla.
   DECISION NEEDED: (a) make it on the footpath beside the home (`DsMake` try 1, the home stays out), at most once per sim day [assumed value]; its own go-home then pages
   the home in through `GoHomeHook`, so less stays clouded; or (b) keep homes with a resident in loaded (no `DesimClear` lift in the second pass and the
   save-complete re-cloud) until far-Sim holds them. Recommended: (b) for 19 December: smaller, and it removes the main source; steps 1-3 cover the rest.
5. Counters (reserve in docs/registry.md first): removed, returned by us, returned by others (`DsBuilt`), still gone now, waiting for a clouded home, waiting because
   seen, failed makes. One line when they change, at most once per sim hour: `desimreturn: removed= back= other= gone= wait-home= wait-seen= failed=`.
   Invariant: removed = back + other + gone. `UdRsMake` logs `why=load` today: pass the reason.
6. Self-check in `tools/selftest/unloaddesim`: a pure core rule over (has Sim, fading, player, home out, re-cloud busy, seen, frames since last make); cases: fading entry is
   not lost, household and unknown never, rate limit, re-cloud wait, no duplicate entry.
7. One repro (SV, existing save): re-cloud one loaded community lot with at least one unseen visitor whose home is loaded (`recloud:0x..`), require `removed` >= 1, then within
   2 sim hours `gone=0` and that name live at home; switch off as control: `gone` stays >= 1. Forbid `household-touched`.
Effort: 1-2 h code and self-check, plus one live job (10-15 min).
Not checked: whether a born lot whose clearing is still in flight is paged straight back in by the same scan (`UdLive` then returns the must-load reason) [i: yes, without its resident].

## Visible-world gate (Rodney, 2026-12-12): DESIGN ONLY, NO CODE YET
"The liveness issue is only what the household sees or the camera sees." Only the visible world is judged; the live total in town is information.
Rodney also decided: far-Sim is ON in the 19 December release and G1 (venues), G2 (visits), G3 (parties) fill the visible world.
The old queue file is marked superseded: do not arm it.

### Vanilla arm: without our mod
Use the job key `ourMods: false` with `asi: "none"` (queue.ts moves ts3native and ts3fixes away, proves it, and puts them back). "Our mod with all switches off" does not
count as vanilla: our code still runs and it needs a special package. It is not needed either: ts3agent alone can take the census, in every arm alike [read in code]:
`sims_activity` (x, z, lot name, at_home, community, active_household, in_transit for every Sim object), `camera` without arguments (its target), `time` (minutes_total).
- `ourModsRefusals` refuses `run.profile.repro`, `iniBase`, ini and log rules: use `run.repro` in ALL arms. `fixesOn` is a profile key, so each arm needs its package variant.
- `livecensus` is not needed. It cannot judge this anyway: its `venue` counts every community lot in town.
- Without our mod EA's own crashes can end a vanilla run: that run is no data.

### Signs (NPCs only; household never counted)
| Sign | Phase | Count, at each poll |
|---|---|---|
| venue | household and camera at the venue | NPCs on that lot |
| street | camera on the street | NPCs within 60 m of the camera that are on no lot |
| near | all phases | NPCs within 60 m of the camera |
| guests | camera and household at home | NPCs on the home lot that do not live there (`at_home` false: the Bridgeport home can be an apartment lot) |
| arrivals | at home | count of new guests per stay; information unless there are enough |
Information only: live total, and in our arms the far Sims that went live per reason, beside the visible numbers: G1 = `wakeT4` + `wakeT3` (9202, 9203), G2 = `vWakes` (9207),
G3 = `host` (9210), with `player` 0 and `errors` 0. Source: the hourly `ts3fixes: liveness hour:` log line, or `Ts3Fixes.Fixes.LivenessStatus` through `reflect_call` at each phase end.
Go-lives for other reasons (the household or the camera comes near) are not in 9200-9231.
- A parked far Sim can keep its Sim object, so `sims_activity` may list a Sim nobody sees. Leave out `in_transit`; check in the first run whether a parked Sim is ever listed
  within 60 m. Until then the far arms may read too high.
- `sims_activity` stops at 400 Sims: an answer of 400 makes the run hollow.

### Limits
- Unit = one sim hour at one place: average the polls (every 5 s) inside it. More polls inside an hour add little, because the same Sims are still there.
- can-show = 2.49 x standard error of the ratio over those hours (one-sided 5 %, 80 % power). "Enough" = can-show <= 20 %.
- Per sign: hollow (no samples, household or camera not at the place, or vanilla 0); FAIL when ratio < 0.9, the drop is larger than can-show and both our runs lie below both vanilla runs;
  INCONCLUSIVE when the two vanilla runs differ by more than 10 %; PASS when there is enough and ratio >= 0.9; else "can only show a drop of N %".
- Run: PASS only when venue, street, near and guests all PASS. Any hollow, inconclusive or thin sign keeps it from PASS and is named.

### Tour (the same places and hours in every arm), one job = 16 sim hours
08-10 street, 10-12 venue A, 12-14 venue B, 14-16 street, 16-20 at home (visiting hours), 20-24 venue C (night). One start hour by `clock_hour`, then one sim hour that is not counted.
The selected Sim goes with `sim_visit_lot {lot:"lot:<id>", autonomous:false}`; measure only once it stands on the lot (hollow if it does not arrive). EA wants more Sims on a lot where the
player's Sim is, so the household must really be there, not only the camera. Stay a whole hour at each place: a camera that jumps around loads the town and hides the fault.
Places are NOT chosen. EA's hours per venue type are in the XML resource `Venues` (MetaAutonomyManager.cs:284; columns DesiredSimCountWhenPlayerControlledSimIsHere, HourOpen), not yet extracted.
Street spot: a fixed point between two busy community lots, as numbers in the repro. The tour hours above are assumed until that table is read.

### Queue, in this order (Bridgeport; placeholder pins for 1212d)
van-1 (no mod), main-1, van-2, main-2, then fo-1, hk-1, sw-1.
| Arm | State |
|---|---|
| main | clouding on, homes clouded (`kCloudedRecloudHomes`, `kCloudedDesimReturn` on, `kCloudedHomesKeepOccupied` off), far-Sim on with G1-G3 (`farsimfloor`, `farsimvisitt4`, `npcpartyhost`; exact far names: PLACEHOLDER, follow the far-Sim plan for 1212d) |
| fo | as main, far-Sim off: shows what far-Sim brings |
| hk | as main, `kCloudedHomesKeepOccupied` on: the fallback |
| sw | clouding and far-Sim off, our other switches on |
- Minutes [estimate]: the old plan's rate is about 56 s per sim hour, so 16 sim hours = 15 min, plus about 6 min load and settling = 21 min per job (was 50). First four jobs 1.4 h (was 3.3 h), all seven 2.5 h.
- What it can show [assumes 40 % spread from hour to hour; the vanilla runs give the real value]: two runs per arm show a drop of about 25 % in `near`, 35 % in `venue`, 50 % in `street` and
  `guests`. 20 % needs about 50 counted hours per arm and sign, 10 % about 200. So four jobs find a clearly emptier world, not a 10 % one, and will usually end "can only show".
  To get near 20 %: add van / main pairs of the same queue.
- Sunset Valley: no Baseline-SV save is in the Saves folder today (Baseline-BP and Baseline-BP-Spring are). Make it first, then the same seven jobs.
- Cannot show: parties (G3 is too rare), festivals, role and service Sims, cars, other venues.

### To build (test tooling only), in this order
1. `tools/harness/live-tour.ts`: harness-side step `live_tour` of repro.ts (wire it like `npc_ledger`, add it to `LOCAL_OPS` in reach-check.ts). One JSON line per poll or per sim hour into the job log.
2. `liveness-ratio.ts`: read those lines, limits above, exit codes PASS 0, FAIL 1, anything else 3; today it passes OFF = 0. Self-check cases and `// mutant:` markers for each limit.
3. Repro `world-liveness-sv` and the tour args of `world-liveness-bp` in repros.json. 4. The new queue, dry run when the machine is free.
Estimate 1-2 h, then one smoke job.

## Need searches and refusals
- Refusals on a loading lot: the sliced status line has `npc-refused=` (counter 6024). Freeze refusals: no counter checked.
- Need searches that skip a clouded lot (empty `Lot.Map`): no counter found; only a lower `venue` shows it.

## Items for clouding-1219.json (format of bugfix/triage-states-1212)
Replace the "missing" entry of the liveness jobs by this item once the queue exists; `build` stays null (open, so --expect fails) until the pins are fixed:
```json
{ "queue": "liveness-visible-1212", "jobs": ["lvv-bp-van", "lvv-bp-main", "lvv-sv-van", "lvv-sv-main"], "build": null }
```
- A vanilla job has no asi or ts3fixes to match, so `--expect` can never call it met as it is now: that needs a rule there or its own item with a waiver.
- A job PASS only means that the run measured something. The ratio verdict is a separate command: keep "liveness-ratio.ts PASS for Bridgeport and for Sunset Valley, or Rodney's decision after a CHECK" in `missing` until it is read.
- The stub return is judged by its own queue (bugfix/desim-return-1212), not here.

## Build session 1 (2026-12-12, evening): NO CODE YET, only places, hours and API facts. Stopped on the context limit
Nothing of points 1-5 and 7 is built, nothing was compiled or run. Everything below is read from files; the next agent can write code from it without reading the sources again.

### Census op (point 1): `live_census` in ts3agent, one read-only sample; the harness step `live_tour` polls it every 20 s
- Place: new `mods/ts3agent/src/plugin/Handlers/LiveCensusHandlers.cs` (`static partial class Handlers`), `Dispatcher.Register("live_census", LiveCensus)` beside
  `sims_activity` in `HarnessHandlers.cs:70`; `RequireLive()` first. Args: `lot` (id of the place), `x`, `z` (default `CameraController.GetTarget()`), `r` (60).
- Loop `Sims3.Gameplay.Queries.GetObjects<Sim>()` (no limit of 400). Household = `s.IsSelectable` or `s.Household == Household.ActiveHousehold` or no `SimDescription`: never counted.
- Not visible, so not counted (count each reason): `HasBeenDestroyed`; `!InWorld`; `WasHiddenForLowAutonomy`; `GetHiddenFlags() != HiddenFlags.Nothing`; `SimInRabbitHolePosture`;
  `InTransit(s)` (HarnessHandlers.cs:428). [v] `WasHiddenForLowAutonomy` (public field of `Sim`) covers both cases that matter: EA sets it when it turns an NPC indoors on a
  low-detail home lot transparent (`SimUpdate.cs:288-294`), and our park sets it too (`FarSimPark.cs:94`, `Hide`). So one rule works in every arm, also without our mod.
  This answers the open question in "Signs" about parked Sims. A far Sim without an object (T4) is not in the query at all.
- Return: `venue`, `street` (`LotCurrent` null or `IsWorldLot`), `near`, `guests` (on the household home lot, `LotHome` is another lot), `guest_ids` (for arrivals), `total`,
  `hidden` per reason, `errors`, animals apart (`!SimDescription.IsHuman`: strays are random), `sel_lot` (lot id of the selected Sim), `place_type` (`CommercialLotSubType`), camera target, and `minutes_total`, `hour`, `day`, speed as in `TimeInfo`.
- Step: add `live_tour` to `LOCAL_OPS` (reach-check.ts:9) and to the dispatch at repro.ts:208, like `npc_ledger` (`(args, ag) => {ok, result?, error?}`).
- Existing ops for the trip: `clock_hour {hour}`, `sim_visit_lot {sim, lot:"lot:<id>", autonomous:false}` (says `test` and `why` when refused), `sim_go_home {sim}`,
  `camera {lot:"lot:<id>"}` or `camera {pos, target}`, `keep_alive` (household needs), `set_speed`. Normal speed in counted hours (1 sim hour = about 60 s, so 3 samples), ultra only while moving [inferred].
- A sample counts only when the selected Sim and the camera are at the place and `place_type` is the expected one; a block (one sim hour) needs at least 2 samples.

### Places (point 2), chosen offline
Source: lot records (`0xD063545B`) of the installed `.world` files (first corner and angle), venue types from `docs/data/clouded-world-scan-1206-today.csv`,
hours from the XML resource `Venues` in `Game/Bin/Gameplay/GameplayData.package` (column for "player's Sim is here"). EA's table is not copied here.
| World | Place | Lot | Hours |
|---|---|---|---|
| Bridgeport | venue A, big park (`kBigPark`) | `0xF5900033BA9E8C60`, corner 574, 1527 | 12-15 |
| Bridgeport | venue B, dive bar (`kEP3_DiveBarCriminal`) | `0xF5900033BA9E8B20`, corner 432, 1319 | 19-22 |
| Bridgeport | street, crossing between park A, museum, gym and dance club | camera target 580, 35, 1533 | 10-12 |
| Sunset Valley | venue A, Central Park | `0x7D6F001A00D62480`, corner 956, 1032 | 12-15 |
| Sunset Valley | venue B, gym | `0x6C11001D27D24720`, corner 1032, 980 | 17-19 |
| Sunset Valley | street, crossing between Central Park, City Hall, gym and diner | camera target 1026, 43, 1026 | 10-12 |
| both | home | `home` | 15-19 in Bridgeport, 19-22 in Sunset Valley |
- Start with `clock_hour` 9; the hour 9-10 is not counted. Visits are acceptable from 5 to 24 [v: code defaults in `VisitSituation.cs:862,866`; a tuning file can change them, not checked].
- EA wants a crowd at all these hours at each venue; both Bridgeport venues are plain community lots, not apartment shells.
- Not checked: that a street point is really road (worked out from the corners of the lots around it), and the Sunset Valley venue types: that world file has no type, so read `place_type` live in the smoke.
- Central Park is the Seasons festival lot: with a festival up its crowd is not the park crowd. The library `0x6C11001CC6D05A30` (12-15) is the replacement.

### Repros (point 3)
- `world-liveness-bp` exists in repros.json, but keeps the camera at home for 2 days: replace its steps. The other Sunset Valley repros (118 with the same first steps) start with `save: "menu"`: `game_state` until the
  mod dialog is accepted, `dialog_expect {seconds:1800, accept_all:true, all_seconds:1800}`, `load_world {file:"Sunset Valley.world", state:"PlayFlow"}` until `picker_state`
  controller and model_ready, then `picker_play` until live and target_active. Copy the steps from `clouded-pagein-cost-sv`.
- A first new game only writes the cloud marks. Lots are born clouded from the second new game on, so that repro loads the world twice (`main_menu` between). Do the same in ALL arms, also vanilla, with no Ts3Fixes call.
- No step was found that fixes the weekday. Log `day` per sample and let the ratio tool refuse arms whose days differ.

### Ratio tool and number of pairs (points 4 and 6)
- Samples 20 s apart show the same Sims, so they are not independent. Hours of one visit are related too: use the whole visit (one place, one run) as the unit for the spread across runs; hour blocks only inside a run.
- With c = spread of the visit means between runs of the same arm (standard deviation / mean) and n pairs (one main + one vanilla run each):
  can-show D = 2.49 x c x sqrt(2 / n), so n = 2 x (2.49 x c / D)^2. For D = 20 %: n = 310 x c^2, rounded up. Nothing has measured c.
- One smoke gives no spread between runs. The first two pairs give a rough c; until then no number of pairs is a result.
- Two vanilla runs over 10 % apart = inconclusive, as decided. With c = 20 % that happens in most pairs of vanilla runs by chance alone, so expect it often.

### Census line (written 2026-12-12; not compiled, not run)
Written by `tools/harness/live-tour.ts` (repro step `live_tour`, repro `world-liveness-visible-bp`) into the repro log, after the log's time stamp. Fields are `name=value`, one space apart;
new fields go at the end, so never anchor a pattern with `$`. One line per sample (about every 20 s) while the place is open, and one line per place at its end:
```
livesample: place=venue-a-park kind=venue ok=1 why=- day=Monday hour=12.35 min=741 speed=Normal venue=7 street=- near=9 guests=- arrivals=- live=83 hidden=12 animals=1 errors=0 type=kBigPark lot=0xF5900033BA9E8C60 sel=0xF5900033BA9E8C60 cam=600,1550
livesample: place=home kind=home ok=0 why=household day=Monday hour=15.1 min=906 speed=Triple venue=- street=- near=- guests=- arrivals=- live=- hidden=- animals=- errors=0 type=kUndefined lot=0x... sel=0x... cam=700,1600
livetour: place=venue-a-park kind=venue samples=9 ok=8 bad=household:1 hours=12:2,13:3,14:3 venue=7.25 street=- near=9.10 guests=- arrivals=- live=83.00
```
- Use only samples with `ok=1`. `-` means not measured or no meaning at this kind of place; it is never 0. `why`: `household` (the selected Sim is not on the lot), `camera` (more than 30 m off), `type`, `errors`, `no-answer`.
- `kind` is `street`, `venue` or `home`: `venue` counts only at a venue, `street` only at the street place, `guests` and `arrivals` only at home, `near` everywhere.
- `arrivals` is the running count of new guests in this stay (the last value is the result); guests already there when the household arrives are not in it.
- `hour` is the sim hour with decimals, `min` the total sim minutes. The hour block is `floor(hour)`; the tour does not drop blocks with fewer than 2 samples, see `hours=` for samples per block.
- `live` is all NPC humans with a Sim object, hidden ones included; `hidden` are those nobody can see. Both are information.
- A place without one good sample ends the job: `FAIL: hollow: no sample counts at <place>`. A clock that stands still for 180 s fails it too.
- The weekday is logged (`day=`), not fixed: waiting with `time` until a day would work, but can cost up to 6 sim days. All arms start from the same new game, so the day should be equal [inferred].
- Street hours: the selected Sim stands in the park beside the crossing, so "the household is there" holds and the next place needs no trip.

### Still to do, in this order
(Points 1 and 2 are written, repros `world-liveness-visible-bp` and `world-liveness-visible-sv`, see "Census line"; open: compile ts3agent, `live-tour.ts --self-check`, mutant markers.)
1. `live_census` + `live_tour`, then compile (only when the gate of 1212c is closed: at 20:34 local time the hold was set and no job ran). 2. Repros. 3. `liveness-ratio.ts` (today: livecensus lines, OFF 0 passes), self-check, mutant markers.
4. Queue and a 10-minute smoke (one job with, one without our mod; each: one venue hour and one street hour, sum of `venue` and `street` above 0). 5. `--expect` for a vanilla job: verdict.ts on bugfix/triage-states-1212 was not read, so the needed change is still only the rule named above.

## Ratio tool, queue and smoke (branch `feature/liveness-ratio-1212`, 2026-12-12)
Replaced by "CURRENT RULE" at the top; this section describes `--stats`. Open: a dry run of the three queues.
- `tools/harness/liveness-ratio.ts --stats --main <job log>... --vanilla <job log>... [--json <file>] [--repro <id>]`: one log per run. The places come from the `live_tour` step of the repro (default `world-liveness-visible-bp`); one that is missing, also in every run, makes its signs hollow and is named. Exit 0 PASS, 1 FAIL, 2 usage or missing log, 3 not proven. The old `--on` / `--off` mode is unchanged.
- Order of the rules per sign: hollow, not comparable, inconclusive (exactly two vanilla runs, over 10 % apart), FAIL, PASS, "can only show". Inconclusive wins over FAIL, because then vanilla itself is not known.
- The factor 2.49 above is right only for many runs. With 2 runs per arm the tool uses Student's t (2.92 + 1.06 = 3.98), so four jobs can PASS only when the runs of one arm differ by about 5 % (standard deviation);
  with 20 % spread it takes 14 pairs [calculated].
- Decided 2026-12-12: the 10 % rule holds only for exactly two vanilla runs. From three on their spread is already in the range, so the range alone decides; the largest distance is shown (`van apart`).
- All runs must have the same hours and weekday kind. One run on a weekend makes every sign "not comparable"; leave that log out or rerun it.
- `liveness-visible-1212-smoke.json` first (one job without our mod, about 10 min [estimate], repro `world-liveness-visible-smoke-bp`), then `liveness-visible-1212.json` (see the top).
- Before arming: check on the real build that `settings on:` lists `kCloudedHomesKeepOccupied` and that
  `liveness hour:` appears only with far-Sim on [both inferred from this handoff].
