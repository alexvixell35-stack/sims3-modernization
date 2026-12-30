# Clouding gap queues for EA 1.69, Lenovo (2026-12-19): merged, NOT built

Branch `test/clouding-gaps-lenovo-1219`, worktree `C:/ts3wt/clouding-gaps-lenovo-1219` (has the `game-copy` junction). The first agent stopped at its context cap after the merges. The EA 1.69 set is built and registered (see Build); nothing has run in game.

## Taken

| branch | sha |
|---|---|
| `test/clouding-combined-1219` (base) | 0081c42a3 (that branch has moved on since, at least to 303dc24b2) |
| first agent pin, start of all three branches | 0e6bdb849 |
| `test/clouding-gaps-a2-1219` | 976d5aab46 |
| `test/clouding-gaps-b2-1219` | e3aa2b1c37 |
| `test/clouding-gaps-b-pick-1219` | 1e9f3402fd (contains `bugfix/repro-pickers-1219` @4a067f87d, so no separate merge is needed) |

## Conflicts

- `tools/builds.ts`, `tools/harness/queue.ts` (0e6bdb849): the base side kept, with `cycle.ts`. 18c1d73f6 is the reworked version of the same pin fix.
- `tools/harness/repros.json`: merged per entry id against the merge base. 3 entries added from B2 and 3 from B1; no id was changed on both sides.
- `tools/harness/repro.ts`: one condition, both kept: `recloud_free` hollow answers (base) and `tiers` hollow answers (B1). The wiring check in `tools/selftest/reprostep/run.ts` pins the combined line.
- `PLAN.md`: both entries kept.
- No conflict in `mods/`. The diff against the base there only adds lines (0 removed); `native/` is unchanged. The occurrence counts of `RcHand`, `RcBegin`, `RcAnswer`, `GiveBack` and `kRcAnsKept` equal the base, and `situation_clear` is present. `docs/registry.md` and the reservations are unchanged, so the branches reserve no new slot.

## Switch answer (2026-12-19, second agent, code read only)

One package with the shipped defaults is enough; no `--on` variant is needed. Nothing is changed in the repros or queues yet, so as they stand six jobs would still depend on the baked packages.

| Job | Runtime switch today | To do with the default package |
|---|---|---|
| `gapb-farwake` | Yes: step 12 `patches` sets `unloaddesimfarblock` and `unloaddesimfarwake` to true; steps 18 and 21 read back `at-home=True/[1-9]` and `wake-cld=True/[1-9]` | Drop only the logRequire `settings on: ... kUnloadDesimFarBlock`: that line lists the values at start, and `tuningPinMiss` in `queue.ts` refuses it when the package tuning is off. Steps 18 and 21 are the stronger read-back |
| `gapb2-homeskeep` | Yes: `patches` sets `clouddesimkeep`; `state on=1 keep=1` is required twice | Nothing |
| `gapb2-generic-producers`, `-decay`, `-processes` | No | Add the steps below (`kCloudedGenericProducers`, `kCloudedGenericDecay`, `kCloudedGenericProcesses`) |
| `gapb2-recordskip` | No (the ini key `Clouded.RecordSkip` is set by the job) | Add the steps below (`kCloudedRecordSkip`) |
| `gapb2-homesatload` | No | Add the steps below (`kCloudedHomesAtLoad`) |

Steps for the last five repros: after step 2 and before the first `load_world`, `reflect_set` with path `Ts3Fixes.Instantiator.<switch>` and value true; then `reflect_get` of the same path with a `mustMatch` for true, directly after the set and again after the last world load (for `homes-at-load-china` also after the arrival in China, before `markforce`). Replace the logRequire `settings on: ... <switch>` with those read-backs; keep the proving lines as they are.

Why this works [verified in source]: `GcFamilyOn` (GenericCatchUp.cs), `RsOn` (CloudedRecSkip.cs), `HlOn` and the `MarkGate` call (CloudedBorn.cs:748) read the static field at each call, and the HomesAtLoad hooks are applied whatever the switch says. `ReflectSet` writes any field, returns the new value and bumps the switch generation. Not proven: that the value survives a world load and a trip (the second read-back tests that), and the exact text `reflect_get` prints for a bool. Repro `far-gapb-liveness-sv` sets `kFarSimFloorCount` the same way, but after the load, and has not run.

The repros `clouded-recskip-sv` and `homes-at-load-china` are also used by `clouded-recskip-1205.json` and `ea-homes-at-load-1211.json`. Check those two for an OFF arm before editing the shared repros.

`native/` is identical to 0081c42a3 (`git diff --quiet`), so asi and ini stay `rc1219d-fold-1219-ea169`.

`gapb-occult`: move it out of the runnable job list. B1 handoff: "Not run; needs Rodney OK (Dalexlol area, docs/2020)." and "docs/2020 says switch OFF only because NOT RUN; mask 0x80000605 already ON."

The second agent stopped at its context cap after this reading: no build, repin, registry check, selftest or dry run was done. Continue at step 1 below; step 2 is answered.

## Build (from 36230b48d, set `clouding-gaps-lenovo-1219-ea169`)

| file in `game-copy/` | sha256 |
|---|---|
| `ts3fixes.package.clouding-gaps-lenovo-1219-ea169` | `d774ff20935b32c656abee1fdaffa30ed04d63002a8a93e6de97d68fd9ba0599` |
| `ts3agent.package.clouding-gaps-lenovo-1219-ea169` | `78bbe783b20665ec5266763f8718ba9ca56e54de6775e5baaef7759575f7f027` |

- Built with `TS3_REF_DIR` on `game-copy/assemblies-ea169`, shipped defaults, no `--on`. The tuning values equal those of `clouding-combined-1219-ea169`. The merge caused no compile errors.
- `refs-resolve-check.ts --game game-copy/assemblies-ea169`: ts3fixes 0 unresolved. `Ts3AgentPlugin.dll` lists 5 types of its own loader `Ts3Agent.dll` (`Args`, `Dispatcher`, `Handler`, `Json`, `McpException`) and no game type. The check that `build-fixes.ts` runs itself always reads the Steam assemblies.
- `registry.ts check --root <this worktree>`: 0 problems. Without `--root` it also reads the main checkout, which is on an older branch, and reports 5 problems (4 overlapping reservations, 1 list of unreserved slots). None comes from this branch.
- `catchupplace` (36230b48d) now also refuses the active lot, the selected Sim's lot and unknown scope. Read in the B2 repros: they place on a lot without a household that was clouded earlier in game 2, so no refusal is expected. Not run in game.
- Off in this package: `kUnloadDesimFarBlock`, `kCloudedGenericProducers`, `kCloudedGenericDecay`, `kCloudedGenericProcesses`, `kCloudedRecordSkip`, `kCloudedHomesAtLoad`. The jobs that need them on must switch them at run time or use their own variant.

## Next steps

1. Done: built and registered, see Build.
2. Decide the switch variants first. According to the lane handoffs, B1 `gapb-farwake` pins a package with `kUnloadDesimFarBlock` baked on, and B2 a package with `kCloudedGenericProducers`, `kCloudedGenericDecay`, `kCloudedGenericProcesses`, `kCloudedRecordSkip` and `kCloudedHomesAtLoad` baked on (`build-fixes.ts --on`). One package with the shipped defaults may leave those jobs hollow. Check whether the repros flip the switches at run time; if not, build extra variants of the set with the same `--on` lists. Do not bake them into the package of the other jobs.
3. Repin the three queues to edition `ea`, the new set and `gateBranch` `test/clouding-gaps-lenovo-1219`, with the version read-back and `regexCases`. Jobs with a `pinReason` (for example `gapb-sitkeep`, agent package `pickers-1219-steam167`) are skipped by `repin.ts`: edit those by hand to the new agent package, which has `pick_lot` and `household:N` from this merge. No `gateWaived`, no weaker `mustMatch`, `logRequire` or `logForbid`.
4. Run the focused selftests, then preflight and dry run: `TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/queue.ts <queue> --dry-run`.
5. After `test/clouding-combined-1219` passes its own gate: merge its final head here, rebuild if `mods/` changed, then selftest-all and the gate.

Planned queue order: `clouding-gap-a2-1219.json` (3 jobs), `clouding-gap-b-1219.json` (4), `clouding-gap-b2-1219.json` (6). There is no start command yet: the queues still carry the pins of their lanes and must not be started on this laptop.

## Not proven

- The merged C# compiles but has not run in game.
- The new test ops (`gapa2-*`, `farnpc-visit`, `farview`) were not reviewed line by line for the household, selected-Sim and unknown-scope exemptions. The merge removed no existing exemption (no removed line in `mods/`).
- Passed here: `tiers.ts --self-check` and the `reprostep` selftest. No other selftest was run.
- The lane handoffs (`clouding-gaps-a2-1219.md`, `clouding-gaps-b-1219.md`, `clouding-gaps-b2-1219.md`) list the open questions per job. None of the jobs has run. B1 says `gapb-occult` needs Rodney's OK.

## Run-time switches done (2026-12-19, third agent)

Replaces the "To do" column of the switch table. Not run in game, not repinned.

- The five B2 repros set their switch with `reflect_set` before the first `load_world` and read it back with `reflect_get` (`^true$`, HOLLOW when off) after the set and after the last load; `homes-at-load-china` also in China on both visits. The matching `settings on` logRequires are gone, also the one of `gapb-farwake`.
- `reflect_get` returns a JSON bool, matched as `true` / `false` [verified in source]. No ts3fixes or ts3agent code writes these fields back at a world load [verified by grep]. EA tunes them in the start-up initializers, before the menu (docs/339); that EA does not tune again on a load or trip is [inferred], the later read-backs test it.
- `clouded-recskip-1205.json` and `ea-homes-at-load-1211.json` have no OFF arm on the shared repros: both jobs require the switch on.
- `clouded-gapa2-statue-ol`: both `gapa2-portal` steps are hard, accept only before=1 or spawned=1, and ask again every 15 s (25 min at most), else HOLLOW. That repeated `TrySpawnTimePortal` calls are harmless is [inferred].

### gapb-occult, taken out of clouding-gap-b-1219.json

Waits for Rodney's OK. To put it back, add this to `jobs`:

```json
{
 "id": "gapb-occult",
 "note": "[forced repro, queued only: needs Rodney OK, docs/2020 NOT RUN] kFarSimOccult ON (patch) + default type mask 0x80000605: occult NPC far round trip (census, arm, held, wake, compare), Baseline-BP. HOLLOW (N/A) when no occult NPC is far-eligible. Proof: compare \"round trip whole\".",
 "asi": "game-copy/ts3native.asi.rc1219d-fold-1219-steam167",
 "iniBase": "game-copy/ts3native.ini.rc1219d-fold-1219-steam167",
 "fixesPackage": "game-copy/ts3fixes.package.rc1219d-fold-1219-steam167",
 "pinReason": "rc1219d release candidate, untouched builds",
 "releaseDefaults": true,
 "save": "Baseline-BP",
 "gameArgs": [
  "-disablestoryprogression"
 ],
 "clearUserDirs": [
  "ts3native/lw/clouded/skip"
 ],
 "noiseCheck": false,
 "ini": {
  "Clouded.Verbose": 0,
  "UserDiag.LinesPerPrefix": 8000
 },
 "run": {
  "repro": "farsim-occult-roundtrip"
 },
 "timeoutMin": 60,
 "scriptErrorsMax": 0,
 "logRequire": {
  "^ts3native 0\\.36\\.370-rc1219n ": 1
 },
 "logForbid": {
  "^FAIL\\b": 0,
  "clouded: native fault": 0,
  "clouded: fault in": 0,
  "cloudedborn: .* threw": 0,
  "clouded: born manifest-fail": 0,
  "clouded: born mark-fail": 0,
  "[/]Users[/][^<]": 0,
  "clouded: born mark-refused": 0,
  "^ts3fixes: cloudedborn: differs lot=": 0,
  "^ts3fixes: cloudedborn: pagein lot=0x[0-9A-F]{16} why=.* census=differs": 0,
  "^ts3fixes: cloudedborn: foreign lot=": 0,
  "clouded: born manifest-read .* world file changed": 0,
  "cloudedborn: pagein lot=0x[0-9A-F]{16} why=must-load: tomb room or apartment shell": 0,
  "^ts3fixes: cloudedborn: kept-settle lot=0x[0-9A-F]{16} .* twins=[1-9]": 0,
  "^ts3fixes: cloudedborn: arch-twins lot=0x[0-9A-F]{16} .* busy=[1-9]": 0,
  "^ts3fixes: cloudedborn: household-born lot=0x": 0,
  "^ts3fixes: settings on: (.*, )?kCloudedRecordSkip(, |$)": 0,
  "cloudedborn: holder [^ ]+ FAIL": 0,
  "cloudedborn: (weather stone|penthouse check) threw": 0,
  "cloudedborn: time portal replay missing": 0,
  "cloudedborn: travel arrival threw": 0,
  "^ts3fixes: bornscript: .*threw": 0,
  "\\bFAIL\\b.*liveness": 0,
  "^ts3fixes: liveness hour: .* (errors|player) [1-9]": 0
 }
}
```

## Redemptor review merged (2026-12-19, fourth agent): repin NOT done

Nothing has run in game. Continued in the last section. The three queues still carry their Steam lane pins.

Done:

- Merged `redemptor/clouding-hollow-review-b2-1219` @5e93daf46e (8e409d186). Repros and queue only, no `mods/` change, so the packages of the Build section stay valid for now. The three generic family repros read HOLLOW when nothing was placed and armed, when the re-cloud was refused, or when the alarm never reached the catch-up. `gapb2-homeskeep` also requires `homes-kept=[1-9]`, the keep switch's own counter (`DesimReturn.cs`, counted only where the keep applies).
- `fixes-require.ts --self-check` failed on three stale `regexCases` in `clouded-gapb-sitkeep-sv` and `clouded-gapb-farwake-bp`. They came with the B1 merge: the steps' `mustMatch` had changed, the cases had not. The check passes with the files of 0081c42a3. The cases now follow the current regexes; no `mustMatch` changed.
- `fix-repro-check.ts`: the exemptions of `desimsitkeep` and `unloaddesimfarwake` are gone, the two B1 repros cover them.

Open, in this order:

1. Producer cap, NOT fixed (Redemptor only reported it). `gapb2-generic-producers` still passes on `SpawnSun:1`: `CpPlace` (`mods/ts3fixes/src/CloudedCatchUpCoop.cs`, lines 191-192) arms a one-shot alarm for every item except `terrariumdirt`, and a one-shot fires once. Arm `sunflower` (5 h in EA) and `junkpile` (daily) as repeating alarms. The caps in `CloudedCore.kProducerItems` are sunflower 3, junkpile 4, tiberium 1 (EA one-shot, stays 1). Then let the job's logRequire accept only `PvZSunFlower.SpawnSun:[2-9]` or `JunkPile.RollForFillUp:[2-9]`, with `:1` as a `noMatch` case. Take Tiberium out of that line and out of the repro's hollow gates, or a run where only tiberium was placed reads FAIL instead of HOLLOW. Two days away gives junkpile at most 2 calls: check the interval.
2. That changes C#: rebuild `clouding-gaps-lenovo-1219-ea169` with `TS3_REF_DIR` on `game-copy/assemblies-ea169`, update both shas in `docs/data/builds.json` and the Build section. Register with `--no-repin`.
3. Repin A2, B1 and B2 (Next steps 3; `pinReason` jobs by hand; asi and ini `rc1219d-fold-1219-ea169`; version read-back plus `regexCases`), then focused selftests, preflight and `queue.ts --dry-run`, one queue at a time.
4. Redemptor's other B2 findings, not changed: `gapb2-recordskip` steps 4, 5 and 9-13 have no `mustMatch`; `needs: homesBornAtArrival>=1` of `gapb2-homesatload` cannot fire, so `candidates=0` at the arrival reads as a plain FAIL.
5. `gapb-occult` stays out. A PR #3 comment of 2026-12-19 09:01 UTC, posted by the Alienware agent, says it is approved for the test only. That is an agent's statement, so Rodney has to confirm it.

## Producer cap: design settled, code NOT changed (2026-12-19, fifth agent)

Newest section, start here. This agent stopped at its context limit after the static read. Only this file changed: no C#, repro, queue or package edit, no selftest run. The package shas in the Build section are still the old ones.

What EA arms, read in the IL of `game-copy/assemblies-ea169` [verified]:

| Object | Where | Alarm |
|---|---|---|
| `PvZSunFlower` (Sims3StoreObjects) | `OnCreation`, and `AddToWorld` when `mSpawnSunAlarm` is invalid | `AddAlarmRepeating(kHoursBetweenSunSpawning, TimeUnit 2, SpawnSun, ToString(), AlarmType 0)`, one time argument, so the overload without a separate repeat time |
| `JunkPile` (Sims3GameplayObjects) | `OnCreation` | `AddAlarmDay(0.0, DaysOfTheWeek -1, RollForFillUp, "Junk Pile Scrap Alarm", AlarmType 0)`, so every day at 00:00; it also calls `RollForFillUp` once directly |
| `Tiberium` (Sims3GameplayObjects) | `ScheduleNextGrowthAttempt` | one-shot `AddAlarm`, random time from `kRegularToLargeGrowthTime` |

The created object therefore already has EA's own alarm before `CpPlace` adds one by hand.

Why `:[2-9]` (step 1 of the section above) is not enough: the `mechanisms=` count is summed per callback name over all alarms (`CloudedCatchUp.cs`, `fired[a.Name]`). EA's own alarm plus the hand-armed one, each fired once, also reads `:2`. The cap is per owner (`prodCalls`), so the exact cap is the proof: two alarms that fire once each reach neither 3 nor 4.

Open, in this order:

1. `CpPlace`: arm `sunflower` with EA's `AddAlarmRepeating` overload and the value of `kHoursBetweenSunSpawning`, `junkpile` with `AddAlarmDay(0f, all days)`, both `AlwaysPersisted`. Keep the household / active-lot / selected-Sim guard. Check first: the value of `kHoursBetweenSunSpawning` (docs/403 says 5 h), what `AlarmType` 0 and `TimeUnit` 2 are, and which alarm manager `GameObject.AddAlarm*` uses for an object that is out of the world. If EA's own alarm is already on the lot's manager after `AddToWorld`, arm nothing by hand and read that one.
2. Repro `clouded-catchup-generic-producers-sv`: the four `test_env` jumps (4, 12, 4, 12) pass only two midnights, so `junkpile` gets at most 2 calls and cannot reach its cap of 4. Add jumps until more than 4 midnights have passed, and check that no limit on `dt` cuts them.
3. Queue `logRequire` of `gapb2-generic-producers`: accept only the exact caps, `PvZSunFlower.SpawnSun:3` or `JunkPile.RollForFillUp:4`, each followed by a comma or a space. `noMatch` cases: `:1`, `:2`, `once:`, and Tiberium alone. Take Tiberium out of the repro's place step and hollow gates. A second junk pile already on the lot would add to the count and read FAIL, not a false PASS.
4. `gapb2-recordskip` steps 4, 5 and 9-13 and `gapb2-homesatload`: not assessed beyond Redemptor's text in 5e93daf46. By that text `homesatload` with `candidates=0` is a false FAIL, not a false PASS. For `recordskip`, check whether the job's `logRequire` (census `equal=3 differs=0`, `skips=[1-9]`, `index-written rows=[1-9]`) already covers the steps without `mustMatch`. Both repros are shared with older queues, see above.
5. Then steps 2, 3 and 5 of the section above: rebuild, shas, focused selftests; repin and dry runs; `gapb-occult` stays out.

## B2 producers job removed, queues repinned (2026-12-19, sixth agent)

Newest section, start here.

- `gapb2-generic-producers` is out of `clouding-gap-b2-1219.json`: it could pass on one shot of EA's own alarm. Branch `test/clouding-b2-producers-1219` fixes the producer cap (points 1 to 3 of the section above) and gives the job its own queue. The repro entry `clouded-catchup-generic-producers-sv` is unchanged here.
- `clouding-gap-a2-1219.json` (3 jobs), `clouding-gap-b-1219.json` (3) and `clouding-gap-b2-1219.json` (5) are pinned: edition `ea`, `gateBranch` `test/clouding-gaps-lenovo-1219`, ts3fixes and ts3agent `clouding-gaps-lenovo-1219-ea169`, asi and ini `rc1219d-fold-1219-ea169`. The native version is the same as in the Steam pins (`0.36.370-rc1219n`), so the read-back and its `regexCases` did not change. `repin.ts` refused B1 (its old package had `kUnloadDesimFarBlock` baked on), so B1 was pinned by hand; the repro switches `unloaddesimfarblock` on in its `patches` step. `gapb-occult` stays out.
- Focused selftests pass (`fixes-require`, `fix-repro-check`, `lint-repro`, `queue-wiring`, each with `--self-check` where it has one). Preflight and `queue.ts --dry-run` exit 0 for all three queues with 0 fail. The dry run does not print a gate refusal; the gate is checked at the real start (`queue.ts`, "refusing to start: no gate pass"). Expect that refusal until the branch has its gate pass.
- `gapb2-recordskip` cannot PASS with a switch that does nothing: `logRequire` wants `index-written rows=[1-9]`, `open rows=.. skipped=[1-9]`, `pick lots=3 skips=[1-9]`, four `census lots=3 equal=3 differs=0`, the `pageout` with rc=1, two `pagein` with `created [1-9]`, and `outstanding 0`. No require added.
- Open, expected false FAIL in `gapb2-recordskip` [read in source, not run]: it requires `record skip (create 0x939B60 at 0xC71067 gated): 1 call sites`. `clouded.cpp` logs that line only when the keep gate is off (`g_rkOn = g_clKeepOn || PatchCalls(...)`), and the pinned ini has `KeepObjects=1`, where the same patch logs `born keep objects (create 0x939B60 at 0xC71067 gated)`. Let the job accept either line, with a `regexCases` entry for both, before it runs.
- Preflight warnings left: `gapb-liveness` (4) and `gapb2-recordskip` (2), `gapa2-protestpage` (1) have log patterns that preflight cannot match to a whole format string. Nothing has run in game.

## Combined branch merged, queue fixes (2026-12-19, seventh agent)

Newest section, start here. Nothing has run in game. **Do not start A2 yet** (first open point).

- `test/clouding-combined-1219` @2b1feb34cb is merged. `mods/` and `native/` are identical to 36230b48d, so the pinned packages stay valid: no rebuild.
- `gapb2-recordskip` accepts the create-site line of either owner (`record skip` or, with `KeepObjects=1`, `born keep objects`). Both log `SKIP` when the site is not patched, and that still fails.
- farwake, generic-decay, generic-processes and recordskip poll an in-world status after each Play (60 s, HOLLOW on a timeout).
- The merge broke `queue-wiring-selftest`: `clouded-native-defer-sv` got a menu progress guard and no longer shared a rewind prefix with the two rewind smoke repros. They now have the same guard. `test/clouding-combined-1219` has the same failure by the same cause (not run there).
- Duet's review (PR #3 comment 7864765372), taken: `gapa2-timestatue` required only `replay lot=`, which failed replays also log. It now needs `built=1` and forbids `threw`.

Open from Duet's review, read in the comment only. Both branches conflict with this one in the queue and `repros.json`:

1. **Blocks A2:** 13 lines in `repros.json` match `^cloudedborn: gapa2:`, but the op is said to answer `gapa2: ...`, so lights and protest would fail falsely. Also there: tighter timed lights and protest checks (6163 delta 0 = HOLLOW). `duet/clouding-gaps-hollow-a2-1219` @da1a58236a.
2. B1: missing preconditions should read HOLLOW, not FAIL; liveness takes wakeT4 or wakeT3. `duet/clouding-gaps-hollow-b-1219` @5ed3c6eef0.

Also open: `gapa2-holidaylights` and `gapa2-protestpage` still check right after Play. In `gapb2-recordskip` the required `outstanding 0` line can already come from the first status read in game 1; the four census lines carry the proof.

Start, only after selftest-all and the gate pass for this branch, with no game, chain or hold active (`node tools/harness/track.ts status`). Leave out the A2 queue until point 1 is solved:

```
cd C:/ts3wt/clouding-gaps-lenovo-1219
TS3_PROPAGATE=0 node tools/harness/chain.ts start clouding-gaps-lenovo-1219 C:/ts3wt/clouding-gaps-lenovo-1219/tools/harness/queues/clouding-gap-a2-1219.json C:/ts3wt/clouding-gaps-lenovo-1219/tools/harness/queues/clouding-gap-b-1219.json C:/ts3wt/clouding-gaps-lenovo-1219/tools/harness/queues/clouding-gap-b2-1219.json
```

Autoshare, detached, with the PID that `chain.ts start` prints (the script lives in an older session's scratchpad; not tried for this chain):

```
node <scratchpad of session 768537757138>/autoshare.ts <pid> clouding-gaps-lenovo-1219 C:/ts3wt/clouding-gaps-lenovo-1219 "test/clouding-gaps-lenovo-1219 @$(git rev-parse --short HEAD)"
```

## Duet's hollow fixes merged, gapb-occult back (2026-12-19, eighth agent)

Newest section, start here. It replaces "Do not start A2 yet" and both open review points above. Nothing has run in game. `mods/` and `native/` did not change: no rebuild.

- `duet/clouding-gaps-hollow-a2-1219` @da1a58236a is merged. The 13 lines were wrong [verified in source]: `GapsA2Check` (`CloudedGapsA2.cs`) returns `gapa2: ...`, only its log line has the `cloudedborn: ` prefix. The time portal steps keep our hard retry, with the right prefix and a sim-clock progress guard instead of `sameMaxS`, which dropped the hollow text.
- `duet/clouding-gaps-hollow-b-pick-1219` @787ce91bf is merged (not the older 5ed3c6eef0). `gapb-farwake` still does not require the `kUnloadDesimFarBlock` settings line: the repro switches it on at run time.
- `clouded-timed-lights` and `clouded-gapa2-protest-bp` poll the born status after each Play (60 s, HOLLOW on a timeout).
- `gapb-occult` is back in `clouding-gap-b-1219.json` with the EA pins and 75 min. The coordinating agent reports that Rodney confirmed it for a test only: no release switch, no merge to master from it. Its arm waits read HOLLOW when no occult NPC can be armed; the proof is the `compare` step ("round trip whole", not N/A).
- `fixes-require`, `fix-repro-check`, `queue-wiring-selftest`, `repro-wiring-selftest` (`--self-check`) and the dry runs of A2, B1 and B2 were run on this state.

Next: selftest-all and the gate for this branch, then the start command above with all three queues.

## Selftest FAILs fixed, gate down to stale selftest (2026-12-19, ninth agent)

Newest section, start here. Nothing has run in game; `mods/` and `native/` unchanged (no rebuild).

- `realism.ts --self-check`: `pick_lot` had no row in docs/data/gameplay-preconditions.csv (739d952e3).
- `interaction-sweep-report.ts --self-check`: the 8 gap repros sat after the generated `sweep-*` block; moved in front of it, byte for byte (26856ac95).
- Gate build+queues: 7 old queues (cfo-1214a/b, clouded-catchup-timed-1210*, clouded-recskip-1205, ea-homes-at-load-1211) were picked through the changed repros and pin packages that no longer exist; each repro runs in a gap queue, so they are archived with reasons (37a51d84d).
- Gate docs: docs/403 s5 (pre-mortem, static review) and a fix-ledger entry (5f39a63c5).
- Duet's A2 (da1a58236a) and B1 port (787ce91bf, PR #3 comment 7865112251) were already in d319864de. Duet's note: 2 sitkeep items stay open for the Alienware.
- `queue-wiring-selftest --self-check` ok; selftest-all `--base test/clouding-combined-1219` on 26856ac95: 127 PASS, 0 FAIL.
- Gate on 5f39a63c5: only `selftest` FAIL (stale tree). docs PASS, build+queues no longer failing.

Next: `node tools/selftest-all.ts --base test/clouding-combined-1219` (no external timeout) on this head, then the gate, then `git push dev test/clouding-gaps-lenovo-1219:test/clouding-gaps-lenovo-1219` (the dev remote needs the PERSONAL_GITHUB_TOKEN credential helper: a plain fetch answered "repository not found"), then the chain start command above with `--after` the running chain.

## Liveness wake require rewritten (2026-12-19, chain preflight)

`chain.ts start` exited 2: preflight FAILed `gapb-liveness` on `^ts3fixes: liveness hour: .* wakeT4 (?:[1-9][0-9]* wakeT3 [0-9]+|[0-9]+ wakeT3 [1-9][0-9]*) `. Not a stale build: `LivenessCore.Line` (`mods/ts3fixes/src/LivenessCore.cs`) has written `wakeT4 <n> wakeT3 <n> push` unchanged since before the pinned build [verified in source]. The line is joined from pieces at run time and `hour` is a value, so preflight finds it only through `%s/{n}` values; the alternation pushed the share of such letters past the FAIL limit (21 of 23). Same meaning without alternation: `^ts3fixes: liveness hour: .* wakeT[34] [1-9][0-9]* ` (only the fields `wakeT4` and `wakeT3` start with lower-case `wakeT`). Preflight now WARNs on it like the three other liveness requires; `regexCases` gained `wakeT4 10` (match) and a zero-wake line with `vWakes 2` (noMatch). Dry runs of A2, B and B2 exit 0, preflight ok.
