# Pet idle re-arm (`petidlerearm`), first game run

Hardware: AMD 8C/16T (x86 family 25), 32 GB, Linux (Fedora Atomic based), Steam with GE-Proton 10-32
Game: Steam 1.67, Pets (EP5) and other packs, other mods installed (not listed)
Build: ts3native 0.36.310-m1203d (v0.3.3 release zip); ts3fixes + ts3agent built from tag v0.3.3 plus this fix (local test branch
`test/v033-petidle`, the pet step in v0.3.3's LoopIdle bridge hook because LoopIdleHook.cs is newer), Roslyn on Linux
Switches: defaults of v0.3.3, `petidlerearm` off then on through `patches`
Save: the reporter's own save (9 pets), copied to `PetIdle-BP` by the repro's save step
Method: a local Linux probe on the host (reads the agent's mailbox under Proton; not part of this PR), the repro's steps sent one by one
(`agent?cmd=reflect_call` -> `Ts3Fixes.Fixes.PetIdleCheck` pets / broken / set / read / fixed / state, `save_game`, `load_save`,
`patches`, `set_speed`); `repro.ts run pet-idle-rearm --no-load` crashed at its `make_sim` step (below)

| step | result |
|---|---|
| pets (paused) | 9 pets, every `pv=512`, 107 checks, 0 seen |
| normal speed, 60 s | 957 checks, 0 seen, no crash |
| broken (off) | cat: defaults detected, seen +1, re-armed +0; the cat picked a pet idle by itself within 10 s |
| natural (off) | `petidle default: <dog> name=A72E7658 pv=1 from=Idle` |
| set, save, reload, read | defaults kept across the load; `from=load` logged by the world-load pass |
| fixed (on) | re-armed +1, cat on breathe (3719A5B9) pv=512 |
| pets (on, 20 s normal speed) | all 9 pets pv=512, errors 0 |

Crashes: on the first install (ts3fixes and ts3agent from master over ts3native 0.36.295) three crashes within a second of unpausing,
NULL call from TS3W.exe 0x00E526C4 (Mono runtime); none with the matching v0.3.3 set. One crash on the matching set during
`make_sim` (repro.ts with the autopilot): access violation in msvcr80.dll+0xB89B reading 0x1AFA0000, stack holds the Proton game path
(`\var\home\...`); not traced, the fix's step had found no bad state at that time.
Notes: logs in `probe-out/` (not committed). [verified] pv 512 for EA-written values; [verified] parameters survive a save/load;
[inferred] the make_sim crash has the signature of the ts3native `[PcCheck]` crash under Proton (an access violation in msvcr80.dll at +0xB89B at its first hourly write; gone with `[PcCheck] Enabled=0` in ts3native.ini, not part of this PR), not this fix.

## Trace in play and the version fix (same day)

Build: as above plus `petidletrace` (on at load) and `petidleversion` (off at load, switched through `patches`); `[PcCheck] Enabled=0`
in ts3native.ini (avoids the `[PcCheck]` crash under Proton). Three play sessions, logs analysed with `node tools/pet-idle-clips.ts --log <saved logs> --all`.

| measure | result |
|---|---|
| pet idle picks / distinct idles | 437 / 44 (9 pets, all cats picked standing idles) |
| picks with no clip | 1 idle: `ac_idle_stand_perkUpHappy_x` pv=1, 3 picks, all `BAD`, `lod=high` |
| play with `petidleversion` on (401 picks) | 0 `BAD`; 2 `perkUpHappy` picks with pv=512 (next pick 0.27 s later, as 0.13 s before: the gap is not evidence) |
| `perkUpHappy` keys, 7 pet types | missing as BaseGame, found as EP5 (`FullBuild0_p10.package`) |
| `repro.ts run pet-idle-version --no-load` | PASS: off BaseGame 7; on 7 -> EP5, BaseGame 0, EP5 536; off 7 back |

Crashes: none from these switches (the Proton crashes of the day were `[PcCheck]`, above).

## Reaction rows (`petreactionclips`, 2026-12-09)

Build: ts3fixes from the v0.3.3 tag plus this branch's pet switches, `petidletrace` on at load, `petreactionclips` off at load;
ts3native v0.3.3 with `[PcCheck] Enabled=0`. The reporter's own save, paused then speed 3. Steps of `pet-idle-reactions` sent one by
one through the local probe (`patches`, `reflect_call` -> `Ts3Fixes.Fixes.PetIdleCheck("reactions")`).

| step | result |
|---|---|
| off | EA's rows: CheckOut `ac_checkOutNewObject_x` (all pets), NervousPet `ad_react_stand_scaredShiver_x` (horses), PantTonguePet the typo (dogs), BlankStarePet `ad_react_stand_twistHead_x` (horses, cats) |
| on | 5 changes: 3 renames, BlankStarePet split (cats keep twistHead, horses `ah_idle_stand_lookAround_x`); none of the four missing names left |
| off again | 5 changes undone, EA's rows back |

The replies are the repro's `regexCases`. Crashes: none.

## On screen (2026-12-09)

Build: test branch on the v0.3.3 tag with this branch's pet switches and the `happy-base` / `happy-ep5` check modes, `petidletrace`
on at load; switches `petidleversion`, `petidlerearm` off. The reporter's save, an adult cat selected, speed 1, in-game video capture
(640x480, 30 fps, 3,727 frames over 124.6 s of wall clock: real time, starts 18:22:07.26 UTC). Steps sent through the probe 10 s
apart, times UTC.

| time | log (selected cat) | video (selected cat) |
|---|---|---|
| 18:22:10.0-13.8, unpause | `petidle default ... name=85DBCB44 pv=2532820111 from=Idle` at 10.106 (graph defaults, kept in the save since the 12-08 run); pick `ac_idle_stand_meow_x` pv=512 at 10.308, `lookLeft` 11.749 | upright, tall and thin (the reported stretch) from 2.77 s to about 6.5 s of the clip; normal after |
| `happy-base` 18:22:25.40 | `petidle default ... pv=1 from=Idle` 17 times, 25.445-27.118 (every 0.1 s); next pick 27.216 `lookRight` | behind a sofa (not visible) |
| `happy-base` 18:22:40.67 | met once at 42.850, pick 42.884 (cat in `CatDogInvestigate`) | not visible |
| `happy-base` 18:22:50.70 | not met (cat in a social interaction, next pick 52.282) | - |
| `happy-ep5` x3, 18:23:03 / 15 / 28.45 | no detector line; after the third (cat idle) next pick 3.5 s later (31.916) | not visible |

Video and frames kept locally (captures are not committed). Crashes: none.

Second take (18:42:51 UTC start; the check now refuses unless the selected cat is idle, and steps retry until it is): a Siamese adult
cat (Cymoril Siek) in the open, camera on it.

| step | log | video |
|---|---|---|
| `happy-base` 18:43:39.86 | met 62 times (19 lines, then the line cap) from 39.93; next pick 46.273 | cat-shaped stretch (front down, back up) 49-55 s of the clip; no Sim shape |
| `happy-base` 18:43:50.15, 18:44:00.17 | next picks 51.018, 00.364 | normal cat (thought balloon) |
| `happy-ep5` 18:44:12.28, 22.31, 34.84 | no detector line; next picks 13.725, 24.640, 36.124 | normal cat |

The recording ran past the capture's 4 GB file limit and the start of the file was overwritten; frames after it were indexed by
matching them to frames read before (606-frame shift, exact matches).

## Reset and detail-level tests (2026-12-09)

Same build plus `PetIdleCheck("reset")`. Selected cat Nona Jucha (adult), speed 1, recorded.

| test | log / reply | video |
|---|---|---|
| `reset` x3, 19:00:45.8 / 19:01:04.5 / 19:01:24.9 | before, after `Reset`, after `EnterState`: same name, pv=512 each time | first: cat unchanged across the reset; second and third: cat behind a chair |
| zoom-outs to the neighbourhood view and back (asked for five), 19:02-19:03:40 | picks pause while far (19:02:12.8-42.5, 19:02:55.5-19:03:31.5), resume with two picks 0.06 / 0.18 s apart | no stretch at the three zoom-ins in the second file (every frame checked); the 19:02:42 zoom-in fell between the two files (4 GB limit) |

## EA socials (2026-12-09)

Same build. Adult Sim on the adult cat Nona Jucha: Pet, Play, Pick up and put down, about 15 s apart, recorded; `PetIdleCheck("pets")`
polled every 0.5 s for every pet (19:07:59-19:12, changes logged).

| | result |
|---|---|
| Nona's postures | `PetSurfacePosture` 19:08:38.7-44.9 and 19:10:16.8-22.6, `BeingCarriedPetPosture` 19:10:47.3-53.5, `PetSurfacePosture` 19:11:00.8-05.9, standing between |
| standing machines, all 8 pets | pet idle names and pv=512 at every read; never the defaults (85DBCB44) or another version |
| detector | no `petidle default` line for any pet |
| video | cat-shaped at the hand-backs 19:08:44.9, 19:10:22.6 and 19:11:05.9; 19:10:53.5 fell between two files (4 GB limit) |

The first file ran past the 4 GB limit: its intact part was indexed back from the end as before, the newest part (written over the
file start) forward from the first frame, assuming no gap (that part's times are approximate).

## The fix on screen (2026-12-09)

Same build. Save `PetIdle-BP.sims3` (made by the 12-08 repro's set-save step; Krótki Ogon Malec on the defaults), loaded twice
through the probe, the reporter's camera low on that cat, recording started before unpausing at speed 1.

| arm | log | video |
|---|---|---|
| `petidlerearm` off, load 19:40:54 | `from=load` (defaults kept); `from=Idle` 19:41:33.387 at unpause | upright and thin 1.6-4.1 s of the clip (recording from 19:41:31.94), then cat-shaped |
| `petidlerearm` on, load 19:42:35 | `from=load ... re-armed` 19:42:35.496 (breathe, 512); no `from=Idle` line | no frame out of shape, 0-15 s |

Two other takes did not show the stretch with the switch off: a cat put on the defaults in play (EA's next pick replaced them before
they played) and a fresh save made with the cat on the defaults while idle (same on load). Videos kept locally.

## `repro.ts run pet-idle-rearm --no-load` (2026-12-09)

**PASS**, Linux/Proton, v0.3.3 set with `[PcCheck] Enabled=0`, this branch's pet switches, started from the reporter's
`PetIdle-BP` save already loaded (`--no-load`; the entry's `Baseline-BP` is not on this machine). Steps as in `repros.json`:
`make_sim` added an adult cat (no crash); off: `broken` seen +1, re-armed +0 (`from=check`); paused `set`, `save_game PetIdle-BP`,
`load_save`: `read` after the reload still on the defaults (`from=load`); on: `fixed` re-armed +1 to breathe (3719A5B9) with 512;
20 s at normal speed: every pet pv=512, errors 0. The run also re-armed a cat met naturally on `ac_idle_stand_perkUpHappy_x` with
version 1 (§3's risk: any version other than EP5 counts as bad). Crashes: none.

## Play with the switches on (2026-12-10)

Build: ts3native v0.3.3 with `[PcCheck] Enabled=0`; ts3fixes from `test/v033-petidle` built with the switches on at load,
`petidletrace` off; no agent. The reporter's usual save and mods, normal play, not filmed.

| switches on at load | play after load | seen by the reporter | pet lines in ts3native.log |
|---|---|---|---|
| `petidlerearm` | ~8 min | a pet stretch (time not noted) | `petidle default: <cat> name=A72E7658 pv=1 from=Idle ..., re-armed` |
| `petidlerearm`, `petidleversion`, `petreactionclips` | ~6 min | no stretch | version: 7 -> EP5; reactions: 5 changes; no `petidle default` line |

Crashes: none.
