# Tester results: `preview/clouding-1216` (alexvixell35-stack, 2026-12-18)

The five tests of `docs/TESTING-PREVIEW-1212E.md` (1216 has no test guide of its own), plus the new occult far-Sim repro, run in the game from branch head `6bc327af0`. [measured] unless marked.

**Short version:** on this machine clouding never starts. The native code cannot find the user folder, so the first visit writes no mark and no lot is unloaded. The two sweeps that ran stopped at their first check (`marks 0`). The other three tests stop at the same point, so I did not run them. This is a setup case that the code does not handle (section "Blocker"), not a clouding regression. Nothing in this run tells whether clouding itself got better or worse since 1212e.

## Setup

- Steam Deck (SteamOS), Wine (TkG 11.6, 32-bit prefix) + DXVK, no Apex. Game `TS3W.exe` 1.67 with an ASI-loader import section: `host TS3W.exe base 0x00400000 pe 52DEC247 size 0x100C000` (docs/230: passes the host guard). The 1212e round ran on Windows 11 + Apex, so the platforms differ.
- The game's user folder is `C:\users\Public\Documents\Electronic Arts\The Sims 3`. The prefix's `Personal` shell folder is `%USERPROFILE%\Documents_Multilocale`, and that folder has no `Electronic Arts\The Sims 3`.
- Builds from `6bc327af0`:
  - asi `bc016bd9f868` (`ts3native 0.36.366-cc1216`) from this branch's CI (`native` job green, MSVC);
  - ini: the branch's `ts3native.ini` plus the queue job's `ini` keys (`Clouded.Born=1`, `Startup.DxDiagCache=1`, `Clouded.Verbose=0`, `Clouded.ReserveIds=1`, `Clouded.KeepScriptState=1`);
  - ts3fixes `0519590ca6aa`, ts3agent `543d45107e35` (Roslyn builds from this branch, normal build: release defaults; the log shows `kCloudedBorn`, `kCloudedRecloud` and the rest of the clouded set on).
- Mods: the player's set (simler90 extras, NRaas ErrorTrap and Overwatch). Far Sims: as the branch ships them (ON).
- Harness: `queue.ts` is Windows-only (the guide says so), so each test ran as `repro.ts run <id> --no-load` from the main menu in its own game launch, with the queue job's ini keys. The occult repro ran through the slot spool (docs/906) in a new Bridgeport game.
- Workaround as in 1212e: step 0 (wait for "Mod Scripts Found") best-effort, 160 s. Here the dialog came up after 22 s, so it made no difference. The other two 1212e workarounds (`gateBranch`, `TS3_BIN`) belong to `queue.ts` / `repin.ts`, which did not run here.
- The Bin pair matched the baseline before and after every run; the player's Mods packages were put back (checked by hash).

## Results

| test | repro | 1216 (this run) | with #1166 (ClRoot fix) | 1212e (2026-12-13, Windows) |
|---|---|---|---|---|
| `clouded-sweep-sv-smoke` | `clouded-sweep-sv-smoke` | FAIL at step 4 after 2.5 min: `marks 0` (no mark, nothing unloaded) | PASS: `marks 1 ok 26`; sweep 3 lots, PASS 2 (census equal, 71/71 and 50/50), SKIP 1, FAIL 0 | sweep PASS 3 of 3; job FAIL on 2 soft steps (page-in pending) |
| `clouded-sweep-ip` | `clouded-sweep-ip` | FAIL at step 4 after 2.5 min: `marks 0` | run 1 FAIL: 14 lots, PASS 7, SKIP 6, FAIL 1 (page-in `Dangling=2`, census equal 12/12); rerun PASS: 13 lots, PASS 6, SKIP 7, FAIL 0 | run 1 stuck on "Loading..."; run 2 sweep PASS 3, SKIP 15, FAIL on recloud busy |
| `clouded-sweep-ap` | `clouded-sweep-ap` | not run: blocked (same step 4) | PASS: 4 lots, PASS 2 (census equal, 64/64 and 148/148), SKIP 2 | sweep PASS 1, SKIP 3; FAIL on 2 NRaas Careers script errors |
| `clouded-saveload-bp` | `clouded-saveload-bp` | not run: blocked (needs born lots) | FAIL: save load clouded nothing (`deferred 0 holds 0`): the save mark refused every lot (`mark source=save lots=0`: a Sim is on the lot 27, pinned object 17, venue 14, ...). Run 1 was VOID (harness looked for the save in the wrong folder) | FAIL `household deferred 0 of 0` |
| `recloud-ip-houseboat` | `recloud-ip-houseboat` | not run: blocked (needs clouded lots) | run 1 FAIL: houseboat refused as expected, ordinary lot refused for 120 s (a tied Sim routes to it); rerun PASS: houseboat refused x2, ordinary lot out (196 objects) and back `census=equal 127/127` | houseboat refused as expected; ordinary lot held by the preload ring |
| new: `farsim-occult-roundtrip` (#1091) | `farsim-occult-roundtrip` | run 1 FAIL at step 2 (far Sims ON by default: 12 demotes before the off arm); rerun FAIL at the `held` step after 10 min: the armed vampire was never held | not rerun (see below) | not in 1212e |

I did not rerun the two failed sweeps: the cause is fixed by the setup and both games gave the same answer. Load-now (#1092) has no repro of its own. It only acts in a save load of a clouded game, and that cannot happen here.

Crash dumps: 0 (no new dump files in `Game\Bin` or the user folder). Native exceptions (`exception C0`) in the logs: 0 in all four games. Census and objects out = back: not measured. No lot was unloaded, so no sweep line was written.

### 1. `clouded-sweep-sv-smoke`

```
step load_world {"file":"Sunset Valley.world","state":"PlayFlow"}
step picker_play {}: {"lot":"Villa Alto - 2br, 2.5ba", ... "household":"Alto"}
  until met after 10 s: {"active_household":"Alto","live":true,"target_active":true, ...}
FAIL: repro step reflect_call answer does not match /cloudedborn: status left [0-9]+ marks [1-9]/: cloudedborn: status left 0 marks 0 ok 0 failed 0 refills 0 forced 0 manifests 0 unknown 0 differs 0 sitpending 0 checks 0 deferred 0 holds 0 heldpost 0 loadnow 0 savefail 0
```

Native log of the same game:

```
OK   clouded: born version 1 Born=1 SaveLoad=1 Verbose=0 KeepObjects=1 RabbitHoleCloud=0: lot vtable +0x24 slot 0x0106528C 0x00C70320 -> born thunk, read back ok
clouded: born open guid=yes set=0 thunk why [1 0, 2 0, 3 0, 4 0, 5 0, 6 92, 7 0, 8 0, 9 0, 10 0, 11 0] skipped 0 calls 92 src vt 0x00000000
ts3fixes: cloudedborn: world SunsetValley born lots -1 switch True vacant True
```

### 2. `clouded-sweep-ip`

Same failure in Isla Paradiso (`why 6 119`, `born lots -1`, `marks 0`).

### New: `farsim-occult-roundtrip` (occult far Sims, #1091)

New Bridgeport game (this machine has no `Baseline-BP` save; the repro needs only Bridgeport's vampire NPCs). Played household "Drama on TV".

Run 1 stopped 2 s into the repro at the off-arm check, because 1216 ships far Sims on:

```
step reflect_call {"path":"Ts3Fixes.Fixes.FarSimT4Check","args":["held expect broken"]}: ERROR InvalidOperationException: farsimt4 check: WRONG: farsimt4 False, held 0, demotes 12 (held expect broken)
```

Rerun with `farsimt4`, `farhold` and `farsimt3` off from the main menu (the repro turns them on itself): the far-Sim chain works, but the occult Sim did not go far:

```
until met after 0 s: "armed: forced go-far of Jessica Talon (Vampire); digest 19 hard + 46 soft fields: ..."
until met after 0 s: "armed: forced go-far of 4 of 4 (...); candidates 33, refused: live 180 ticks ago x1, not far x10, ..."
until met after 20 s: "as expected: 2 parked through the real path (parks 339, would park 2, aborted 0) (parked expect fixed)"
step reflect_call FarSimT4Check demote-arm 8: "armed: the next 8 demotes skip the dwell; held 1, demotes 37, rebuilds 36, conflicts 0, errors 0, holds ended 36 ..."
until met after 0 s: "as expected: 1 of 1 whole (no Sim, EA placeholder on the home lot, no far record, no park, no ownership row); held 1, demotes 37, rebuilds 36, conflicts 0, err..."
FAIL: game_state until [{"path":"","matches":"^as expected"}] not met in 600 s: "InvalidOperationException: faroccult check: WRONG: Jessica Talon (Vampire) held False, holds since arm 0, has a Sim True, parked False; t4 notParked (far record none, at home False, on home lot False, age ok True, career ok True, excl 0, on screen False, dist 174 m of 250 m) (held)"
```

The forced go-far of the vampire was armed, but in 10 minutes she never parked or was held. She was 174 m from the viewer, inside R_far 250 m (the repro sets `FarRadiusM 200`; the line says 250), and was not at home [inferred: the forced go-far needs her outside R_far or at home]. So `compare`, the occult round trip itself, never ran: N/A for the occult digest, FAIL for the job. 37 demotes and 36 rebuilds of ordinary NPCs with `conflicts 0, errors 0`.

## With #1166 (ClRoot fix), 2026-12-18 afternoon

Same machine, same harness, same ini keys, one game per test (`repro.ts run <id> --no-load` from the main menu). The asi is `preview/clouding-1216` + the #1166 commit, from the fork's CI (`5df7b1d5db4e`, `ts3native 0.36.366-cc1216`). ts3fixes and ts3agent are unchanged (`0519590ca6aa` / `543d45107e35`). Each failed test got one rerun. [measured]

- The native log now names the root: `clouded: user folder from Common Documents: 'C:\users\Public\Documents\Electronic Arts\The Sims 3\ts3native\lw\clouded\'`. The first visit writes the mark (`born mark-written lots=26` in Sunset Valley), so `marks 1`.
- Sweeps: 0 failed lots in the sv, ap and ip rerun games; every PASS lot has `census=equal`, `pose=equal`, `state=equal`. The only sweep failure was ip run 1, lot `0x08F3005363F382A0`: `FAIL page-in recloud in ... census=equal objects=12/12 ... Dangling=2`. The rerun's 13 lots did not include that lot, so it is open.
- SKIPs are re-cloud refusals by the safety rules (a Sim with a running situation or a tied Sim routes to the lot), as in 1212e.
- `clouded-saveload-bp`: the save is written (29.4 MB), but the save-time mark refuses all lots, so the reload defers nothing. Same result as 1212e (`deferred 0 of 0`). Run 1 was a harness miss: `save-written.ts` looks for `Saves` under `~/Documents/Electronic Arts/The Sims 3` unless `TS3_USER` is set, so it reported "no save folder" while the save was there. The rerun set `TS3_USER`.
- `recloud-ip-houseboat`: rerun PASS, the expected houseboat refusal plus one ordinary lot out and back with `census=equal 127/127`.
- `farsim-occult-roundtrip`: not rerun. The fail line says the vampire stayed 174 m from the viewer and away from home, so she was never far enough to park. A rerun would need the repro to move her or the camera; that is not a cheap fix.
- Crash dumps: 0. `exception C0` in the native logs: 0 in all 8 games. ErrorTrap `Destroyed Object Found` door reports again showed up (one ScriptError xml per game or two), as before the fix.
- The Bin pair matched the baseline and the player's Mods packages matched their hashes after every game. The test-made `ts3native` folder, `CloudedSL-bp.sims3` and `ts3native-vram.ini` were removed after each game.

## Blocker: the clouded root folder (`ClRoot`, clouded.cpp:495)

`ClRoot()` takes the `Personal` shell folder from the registry (or `%USERPROFILE%\Documents`) and adds `\Electronic Arts\The Sims 3`. When that folder does not exist, it returns false and never creates it (on purpose: "never create the game's own folder"). Then `ClDir()` fails, and `ClOpenImpl()` returns -1. ts3fixes reads that as `born lots -1`. Its mark runs only when the count is 0 (`sCbMarkPending = n == 0 && ...`, CloudedBorn.cs:509), so no mark is written. The world has no born list, so every lot load is refused with reason 6 (`not listed`) and nothing is ever unloaded.

On this install the game keeps its user folder under `C:\users\Public\Documents` (Common Documents), not under `Personal`. I have not checked which installs do this; repacks and some Wine/Proton setups may. The log has no line that says the root is missing, so the only signs are `born lots -1` and `marks 0`.

Ideas for the fix [inferred, not tried]:
- Take the root from the folder the game really uses (where `Mods\Packages`, `Saves` or `Options.ini` are), or also try `CSIDL_COMMON_DOCUMENTS`.
- Log one line when `ClRoot()` fails.
- Treat -1 as "clouding off for this load" in a status line, not as "the world was marked before".

`apex.cpp` reads the same `User Shell Folders\Personal` key, so it may have the same gap.

## NRaas ErrorTrap correction logs

At the quit of the Sunset Valley game, and in both Bridgeport games (`DoorSingleColonialContemporary`, several times), ErrorTrap wrote `Destroyed Object Found:` for `DoorFrenchTwoTile`, `DoorSingleStenciledGlassMission` and `DoorSlidingPatio`. None of these games unloaded a lot. The same door lines in 1212e were thought to come from paged-out lots [inferred there]; this run suggests they can happen without any clouding [inferred: three games].

## Other findings

- CI of `6bc327af0` on the fork: `native` and `native-ea169` green. `native-retail167` fails: `savewrite.cpp(457): error C2220` (a warning treated as an error). The `node` job fails 35 self-checks, among them `tools/harness/save-written.ts --self-check` and `tools/selftest/{clouded*,far*,savebarrier,saveguard,travelhold,...}/run.ts`. Not looked into further.
- `farsim-occult-roundtrip` assumes far Sims are off at load. 1216 ships them on, so the off arm found 12 demotes already done (`farsimt4 check: WRONG: farsimt4 False, held 0, demotes 12 (held expect broken)`). The rerun turned `farsimt4`, `farhold` and `farsimt3` off from the main menu.
- `Startup.DxDiagCache=1` writes `ts3native-vram.ini` into `Game\Bin`. The queue's restore does not remove it.
