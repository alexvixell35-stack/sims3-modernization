# Tester results: `preview/clouding-1212e` (alexvixell35-stack, 2026-12-13)

All five tests from `docs/TESTING-PREVIEW-1212E.md`, run in the game from this branch. [measured] unless marked.

## Setup

- Windows 11 (no Wine), Steam 1.67: the native log prints `host TS3W.exe base 0x00400000 pe 52DEC247 size 0xE5A000` (Steam 1.67 per docs/230). Game folder outside the Steam library, so `TS3_BIN` points at its `Game\Bin`.
- All EP1-EP11 and SP1-SP9 installed.
- Apex Radiance 4.0.1 (unified build) with its RTX Remix bridge.
- PC: Ryzen 9 7945HX, RTX 4070 Laptop GPU, 32 GB.
- Builds from branch head `30fbb0a5a`, name `mytest1212e`:
  - asi `16bfa7c312db`, ts3native 0.36.354-int1212d;
  - ini `2cd7a0ae2dcf`;
  - ts3fixes `1b60b68f0628`, tuning `38a00bd7892e`;
  - ts3agent `6ac8b2129ad3`.
- Native self-test: `selftest ok` on an idle PC. Pinned to 2 cores beside a running game, the timing check `P5b admitted wait per job drops` (`adm2 < adm1`, p5b-test.h:466) failed; with `CI=1` (timing checks skipped) it passed.
- Mods: the player's full set, not a small one: simler90 core Build 133 and NRaas (ErrorTrap, Careers and others). Far Sims off, no travel.
- Queues: one copy per test with only that job (same as `--only`), run one after another. Every run started from the main menu.

## Results

| test | job | time | result |
|---|---|---|---|
| `clouded-sweep-sv-smoke` | `sv-clouded-sweep-1208x3` | 10.2 min | sweep PASS 3 of 3; job FAIL on 2 soft steps (one page-in still pending) |
| `clouded-saveload-bp` | `sm-bp-saveload` | 7.2 min | FAIL: `household deferred 0 of 0` |
| `clouded-sweep-ip` | `ip-clouded-sweep-1208x3` | 9.6 min, then 7.5 min | run 1 FAIL: stuck on "Loading..." after Play; run 2: sweep PASS 3, SKIP 15, job FAIL on 1 soft step (recloud busy) |
| `clouded-sweep-ap` | `ap-clouded-sweep-1208x3` | 7.9 min | sweep PASS 1, SKIP 3; repro PASS; job FAIL on 2 NRaas Careers script errors |
| `recloud-ip-houseboat` | `ip-recloud-houseboat-laneb-rr2-1206` | 7.8 min | houseboat refused as expected; FAIL: the ordinary lot was held by the preload ring |

Rewind was off in every run: `snapshot refused: no cooperation block: the target cannot confirm it is quiet (ts3native [Rewind] off?)`. Crash dumps: 0.

### 1. `clouded-sweep-sv-smoke`

```
summary: clouded-sweep Sunset Valley.world: lots 3 PASS 3 FAIL 0 SKIP 0 N/A 0 not-reached 0 budget ok rewound 0 rewind-fails 0 tainted-possible 0
sweep 0x0908001D21C2C960: PASS census=equal objects=68/68 same=0 kept=0/0 tokens=27114 byref=2 ms=597.9 passes=61 pose=equal state=equal fields=614
sweep 0x0908001D2809F2B0: PASS census=equal objects=60/60 same=0 kept=0/0 tokens=27210 byref=4 ms=739.1 passes=61 pose=equal state=equal fields=624
sweep 0x0908001F397A8970: PASS census=equal objects=16/16 same=0 kept=0/0 tokens=27330 byref=0 ms=539.1 passes=3 pose=equal state=equal fields=232
SOFT FAIL step 15 reflect_call: reflect_call until [{"path":"","equals":0}] not met in 120 s: 1
SOFT FAIL step 16 reflect_call: clouded-ids: check lots 25 equal 25 differs 0 pending 1 marked 26 pageins 25/50/0 attached 0 dangling 0 refused 0 out 4 urns 0/0/0 held 0 ghosts 0/0 reserve 1376/0 remaps 0 static-pinned 0 career-unresolved 0 vehicle-unresolved 0 vehicle-new 0
```

Objects out = objects back on all 3 lots. `CloudedBornLeft` stayed at 1 for 120 s after the sweep, and the ids check counts `pending 1` (26 marked, 25 page-ins). The last lot's recloud log: `recloud: in asked 1 started 0 pending 0 deferred 0`.

### 2. `clouded-saveload-bp`

```
FAIL: repro step reflect_call answer does not match /cloudedsaveload: household deferred 0 of [1-9][0-9]* /: cloudedsaveload: household deferred 0 of 0 (household lots 1)
FAIL: events not fired: log /cloudedborn: saveload-roundtrip listed ([1-9][0-9]*) equal \1 differs 0 pend...
```

The queue note expects this case ("can still fail on household deferred 0 of 0 (hollow)").

### 3. `clouded-sweep-ip`

After `picker_play` on household Alto (Luxury Villa), the MiniLoad "Loading..." dialog stayed open for 300 s:

```
FAIL: picker_play until [{"path":"live","equals":true},{"path":"target_active","equals":true}] not met in 300 s: {"active_household":"Alto","live":false,"target_active":true,"modal":true,"model_ready":true,"modal_title":"Dialog: Loading... ","sub_state":"PlayFlowState",...}
```

The log before it: `ts3fixes: play: household active after 328 ms`, then `MiniLoad..ctor < MiniLoad.Show < PlayFlowModel.ActivateExisting` and nothing closed it. A moment before, during the household change, an access violation in Apex was logged and survived:

```
exception C0000005 at 0x683E934A (ApexRadiance.asi+0xF934A) (info 00000000 02FD13E0) thread 13964 ...
```

The same Apex access violations (+0xF89D8, +0xF934A, +0x102957, +0x1609BF and others) appear in every run, the passing ones too, so they are not linked [inferred].

Run 2 (same queue, right after) loaded fine. So the stuck load happened 1 time in 2:

```
summary: clouded-sweep IslaParadiso.world: lots 18 PASS 3 FAIL 0 SKIP 15 N/A 0 not-reached 0 budget ok ...
sweep 0x08F300519EC0E570: PASS census=equal objects=53/53 same=0 ...
sweep 0x08F300519EC0E590: PASS census=equal objects=109/109 same=0 ...
sweep 0x08F3005353628150: PASS census=equal objects=115/115 same=0 ...
(15 lots) SKIP paged in before its turn (fill, move-in or a reader)
SOFT FAIL step 12 reflect_call: answer does not match /^recloud: begun recloud$/: recloud: REFUSED busy with recloud-unit:0x08F300536B484D00
```

No script errors in run 2.

### 4. `clouded-sweep-ap`

```
summary: clouded-sweep AppaloosaPlains.world: lots 4 PASS 1 FAIL 0 SKIP 3 N/A 0 not-reached 0 budget ok ...
sweep 0x08F3003CEC427C40: PASS census=equal objects=64/64 same=0 kept=0/0 tokens=22494 byref=0 ms=526.5 passes=61 pose=equal state=equal fields=108
sweep 0x08F3003CEC427830 / 0x08F3003CEC427C70 / 0xE898003E1C935BC0: SKIP paged in before its turn (fill, move-in or a reader)
clouded-sweep-ap: PASS: steps done (no watch)
FAIL: 2 new script errors (max 0, 1 known EA ignored)
```

Both script errors are from NRaas Careers, the same Sim twice:

```
System.NullReferenceException
#0: NRaas.CareerSpace.Helpers.AcademicHelper:OnHired (Sims3.Gameplay.EventSystem.Event)
#1: NRaas.Common+EventListenerTask+Func:Invoke
#2: NRaas.Common+DelayedEventListener+DelayTask:OnPerform ()
```

The Sim: Donna Parr-Teague, teen, no household, object id 0x0, position (0,0,0), `WorldLot`, flags `InWorld, IsUsed`. A delayed hire event reached a Sim with no live object [inferred: a Sim whose object was taken away]. Whether clouding caused it is not known.

### 5. `recloud-ip-houseboat`

```
recloud: recloud refused lot=0x08F300536B484DF0: houseboat unit (ext word not carried)
FAIL: reflect_call until [... "recloud: recloud out lot=... objects=[1-9][0-9]* census=0x... same=0 "] not met in 120 s: "recloud: REFUSED lot 0x08F300546D514280 is held by the preload ring (docs/384 sec. 4)"
```

The houseboat part works. The ordinary lot the repro picked (`recloud`) was held by the preload ring the whole 120 s.

### NRaas ErrorTrap correction logs (not counted as script errors)

In the houseboat, sv-smoke and ap runs, ErrorTrap logged `Destroyed Object Found:` for doors and one stair (`DoorSingletraditionalInside`, `DoorDoubleContemporary3x1`, `DoorFrenchTwoTile`, `DoorSingleStenciledGlassMission`, `DoorSlidingPatio`, `Stairs`, `DoorSingleMission2x1`, `DoorSingleColonialContemporary`, `DoorSingleMission`, `DoorSingleCountry`). Something still referred to a door or stair that was already destroyed [inferred: a paged-out lot's portals].

## Pin classes per world (the mark's `mark blockers` line, new games)

| world | pinned lots | pin classes (lots) | sole blockers |
|---|---|---|---|
| Sunset Valley | 3 | resident vehicle 17, urnstone 3, rabbit hole 1 | always 2 classes together |
| Bridgeport | 15 | ElevatorInterior 9, role giver 9, PublicRoomMarker 8, rabbit hole 8, resident vehicle 8, BuildableShell 7, urnstone 3 | rabbit hole 3, then combinations |
| Isla Paradiso | 29 | Gangway 18, Houseboat 10, resident vehicle 9, named warp 5, rabbit hole 4, urnstone 3, role giver 2 | Gangway + Houseboat 10, Gangway 8, named warp 5, urnstone 2 |
| Appaloosa Plains | 7 | resident vehicle 17, urnstone 6, stray gnome 3, rabbit hole 1 | urnstone 2, then combinations |

## Problems with the test setup (not clouding)

1. **Every repro's step 0 waits for the "Mod Scripts Found" dialog** (`game_state until auto_dialog ... [{"path":"title"}]`, 330 s, hard). A game that does not show that dialog never passes it: the first sv-smoke run failed there after 5.5 min (`{"open":false}`). In my copy the step is best-effort (`"soft": "ok"`) with `maxS` 60, or 160 where `until.progress.maxS` is 150; `maxS` under `progress.maxS` is refused by the harness.
2. **The `clouded-1208z-harness-rerun1-1212f` queue names `gateBranch: bugfix/clouded-1208z-regex-1212`.** A tester has no gate stamp for it, so the run refuses to start: `refusing to start: no gate pass for the sha the pinned set of bugfix/clouded-1208z-regex-1212 was built from`. `--dry-run` skips that check, so the guide's dry-run step does not show it. I removed the key in my copy.
3. **Without `TS3_BIN`, repin's dry-run fails** with `world not installed: Sunset Valley.world not in ...InstalledWorlds nor the game's GameData worlds`. The guide mentions `TS3_BIN`, but the message does not point at it.
4. The native self-test timing check above fails under load.
