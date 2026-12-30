# integration-1212c: handoff (2026-12-12, merges done, nothing compiled)

Branch `merge/integration-1212c` from `merge/integration-1212` bd5323e43, worktree `.claude/worktrees/merge-integration-1212c`. Version line `0.36.348-int1212c` (free in builds.json and in the 120 newest branches).

## In
| Commit | What |
|---|---|
| b84eb0b36 | bugfix/ea-idkeep-france-1211 @273833a81: world-builder data snapshot (docs/370 §219.7), twin line (§219.8), door twin drop (§219.9) |
| 4fac595d0 | bugfix/keepset-recloud-drop-1212 @d5b4e85ec (b1d3ba166 + control repro + handoff), docs/370 §223 |
| bdb5cd58d, 6fa1cd406, 7101ea084 | MovieSetPiece slot diag, cherry-picked from feature/keepset-recloud-drop-1212 without its tpgate merge (f5134468c); it compiled in its own lane |
| 12b0f8bc8 | feature/clouded-reentry-cpark-1211 @4acafc9c2: `kCloudedDestroyGate`, `kCloudedEpVenueRecloud` (docs/405 §9, §10) |

## Snapshot decision: in
docs/413 §4 retired it because the live-id rule was expected to bring a dead data object back with its data. The France r1 and China r1 runs refuted that (`made=0`); France r2 with the snapshot read 741 objects, `made=67`. No other path here restores the data. `identitykeep` now asserts the snapshot, with four mutants. docs/413 carries the correction. There is no switch that turns only the snapshot off.

## Checked by reading only
- Household: `RcOut` keeps its refusals for the EP-venue lots. The destroy gate delays a page-in by one step and decides nothing per Sim. `CbDropKeepTwins` returns on a lot with a household or an unknown lot.
- The two kill switches are separate `[Tunable]` fields in the ts3fixes tuning XML (build-fixes.ts). They are NOT keys of ts3native.ini: an off arm needs a package variant, `build-fixes.ts --on kCloudedDestroyGate=false` (check that `--on` takes false).
- `CbDropKeepTwins` and `CiDropCollisionTwins` destroy without the §9 gate (doors only today); consider `CbDestroyGated`, the identitykeep check names the plain call.

## KeepPinsCovered (feature/unpin-vehicles-1211), report only
`kCloudedKeepVehicles` here already covers the vehicle part. `KeepPinsCovered` guards something else: `CbKeepCloud` reads per object only `CldHookPin` and the vehicle hold, while `CldFacts` also pins by `CbSpecialHold` (§70) and `BuMarkHold` (urns, §71.4). A lot with a kept rabbit hole or role giver and such a hold can get a keep row, because the caller then clears `PinnedObject` [code read, not proven in game]. The guard looks needed; its vehicle code does not. Its kept-vehicle skip in the §50 replay (`IsKept`, counter 6250) is also absent in CloudedReplay.cs here; not checked whether another line covers it.

## Left (wait until `track.ts status` shows no hold)
1. `game-copy` junction in this worktree (missing), then compile native, ts3fixes and ts3agent at low priority. ReproHandlers.cs changed: the agent must be rebuilt.
2. Targeted: identitykeep, cloudedcensus, cloudinggates, cloudedspawngate, recloud, frozenpageout, keepkinds, householdexempt, native selftest; mutants of identitykeep (the theirs-side text replaces run on merged code now).
3. Set `integration-1212c`: asi, ini, ts3fixes, `-on` (`--on kCloudedHbSailLive=true`), agent; `-ctl` = this source with `CloudedRecloud.cs` without the §223 fix, seed ops kept, no lineage. Register with `register integration-1212c --lineage integration --no-repin`; without `--no-repin` it rewrites live queues.
4. Smoke queue, not armed, rewind off: (a) tombs: the EA queues `ea-idkeep-france-rerun3-1211` / `ea-idkeep-china-rerun2-1211` are the pattern, with Steam pins; the control arm needs a package without the snapshot; (b) `keepset-recloud-drop-1212.json` jobs; (c) page-out, page-in, save and reload on one normal world. regexCases and version read-backs to 0.36.348, dry-run.
5. Keep mark line gained ` wbd=N` after `census-count=N`: check queue regexes that end at `census-count`.
6. Gate: full `--timing` selftest, mutants, `gate-check.ts --branch merge/integration-1212c --base master --full-timing`.

Running processes of this agent: none.

## Second agent (2026-12-12, stopped at the context cap; the harness-landing hold was on the whole time)
**Nothing compiled, no selftest, mutant or dry run started, no build, no queue.**

- `KeepPinsCovered`: needed, taken over (docs/370 §224). Confirmed in this branch's code: `CldFacts` also pins by `CbSpecialHold`, `BuMarkHold` and (future world) `CwtPin`; `CbKeepCloud` checked hook pins and vehicle holds only, then both marks clear `PinnedObject`. The guard compares `f.Pins` with the keys checked per object. Files: CloudedBorn.cs, CloudedSecondMark.cs, CloudedRecloudKeep.cs (passes null), CloudedCore.cs. The branch's vehicle code and `IsKept` replay skip are not taken over.
- Checks written, NOT RUN: cloudedcensus cases + 2 mutants; identitykeep 2 wiring checks + 3 mutants (the handoff's four §219.7 mutants were there already).
- `game-copy` junction made in this worktree (node `symlinkSync` junction).
- Read: `1212b-on` differs from `1212b` only by `kCloudedHbSailLive=true`. The new `kCloudedDestroyGate` / `kCloudedEpVenueRecloud` are already True in the tuning XML, so `-on` needs only `--on kCloudedHbSailLive=true --tag integration-1212c-on`. `builds.ts` is `tools/builds.ts` (`add` takes asi / ts3fixes; ini and agent rows by hand).

Next, after the hold:
1. Compile native (`native/ts3native/build.cmd <out>`), `tools/setup/build-fixes.ts` (`TS3_BUILD_DIR`, `--tag`), ts3agent. Low priority while a game job runs.
2. Selftests of "Left" point 2 plus the new mutants.
3. Set `integration-1212c`: standard, `-on`; `-ctl` (CloudedRecloud.cs without the §223 fix, test ops kept); `-nowbd` = this source without the `CbWbdSnapTake();` call before `WbCompleteOrig()` (control for the identity test, source restored after the build). Controls without lineage. `register integration-1212c --lineage integration --no-repin`, then read back version and hashes.
4. Smoke queue, not armed, `"rewind": false`: (a) `clouded-integ-france` with the standard set and `-nowbd` (same repro in merge/repro-fixes-1212); pass = a `tomb treasure replay` line with `made=[1-9]`, control = `made=0` only; (b) `clouded-keepset-drop-sv` and `clouded-keepset-drop-sv-ctl` (not in merge/repro-fixes-1212, they live here; that merge must keep them); (c) `clouded-saveload-sv` (page-in, save, reload; it has no re-cloud step, so check that (b) covers the page-out). Patterns: queues `ea-idkeep-france-rerun3-1211`, `keepset-recloud-drop-1212`. regexCases, version read-backs to 0.36.348, `gateBranch`, dry-run.
5. `clouded-saveload-sv` differs in merge/repro-fixes-1212: use it by name only, the fixed version comes with that merge.
6. PLAN.md, docs/index.md, fix ledger: §224 not entered yet.

Files for the Lenovo EA build (shared source, no EA addresses touched by §224): CloudedBorn.cs, CloudedCore.cs, CloudedSecondMark.cs, CloudedRecloudKeep.cs, CloudedRecloud.cs, CloudedReentryCore.cs, CloudedSpawnGate.cs, CloudedSpawnGateCheck.cs, CloudedVenues.cs, Instantiator.cs, tools/setup/build-fixes.ts, native clouded.cpp, clouded-sliced.inl, clouded-sliced-ops.inl, clouded-test.h, ts3native.cpp (version line), ReproHandlers.cs. Do not build from this commit for release: it has not been compiled.

Running processes of this agent: none.

## Third agent (2026-12-12): repro-fixes and master merged, nothing compiled or run
| Commit | What |
|---|---|
| 63f6bfcc5 | merge/repro-fixes-1212 @0ffa3269b. repros.json: 1654 repros, 21351 steps, no repro changed on both sides; `clouded-keepset-drop-sv` and `-ctl` kept, `clouded-saveload-sv` is the fixed version now. builds.json 2101 rows. `CloudedRabbitHoleLive.cs` = e04c0a331 (`rhdiff`) |
| 68f08eb41 | `recloud-rabbithole-sv`: before the second `go_to_work` (index 22 before, 26 now): `rhdiff`, clock to 0:00 and 10:00, `rhsnap` |
| the merge after it | master @58bc891e3 (harness batch), 5 conflicts, listed in its message |

This replaces "Left" and "Next" above where they say that repro-fixes is not merged. Their builds, targets and smoke list still hold.

Why `rhdiff` runs twice: the skipped shift can promote an NPC, and `rhdiff` compares level and pay [inferred, not seen in a run]. The clock jump
can also let the workers walk out and page the lot in before the household commute, so that commute may meet a live lot. The step never required a
clouded one. Tuesday as a work day for Nick Alto is inferred.

Static checks done: JSON and JSONL parse, no conflict markers, TypeScript syntax of the 18 .ts files the master merge touched, and the find text of
their `// mutant:` lines occurs as often as before the merge.

### Build agent, in this order (first `node tools/harness/track.ts status`: no job, no hold of another agent)
1. Compile at low priority: native `native/ts3native/build.cmd <out>`, `tools/setup/build-fixes.ts` (`TS3_BUILD_DIR`, `--tag`), ts3agent
   (`node tools/harness/build-agent.ts`). Version line `0.36.348-int1212c`: check again that it is free in builds.json.
2. Targeted selftests: "Left" point 2, plus queue-wiring-selftest, repro-wiring-selftest, machine-load, test-audit, repin, merge-driver, publish-public.
   Then the mutants of identitykeep, cloudedcensus, queue-wiring-selftest and test-audit.
3. Build set `integration-1212c` with `-on`, `-ctl` and `-nowbd` (second agent, point 3). Register with `--lineage integration --no-repin`.
4. Smoke queue, not armed (second agent, point 4): version read-backs 0.36.348, regexCases, `gateBranch merge/integration-1212c`, dry run.
5. The six rerun queues of docs/handoff/repro-fixes-1212.md: pin them to `integration-1212c` (`repin.ts`, not the live queues), dry run and
   `test-audit.ts <queue> --at start` each. `clouded-rabbithole-1211-rerun1-1212` pins `rabbithole-repro-1212`, which lacks the fixes of this branch.
6. PLAN.md, docs/index.md, fix ledger: docs/370 §224 and the repro fix 68f08eb41 are not entered yet. Do it before the full run.
7. On the final tip: `node tools/selftest-all.ts --timing`, then
   `node tools/harness/gate-check.ts --branch merge/integration-1212c --base master --full-timing`. This one gate covers the clouding fixes, the
   progress guards and the repro fixes; merge/repro-fixes-1212 needs none of its own. Any later commit needs a new gate.

Running processes of this agent: none.

## Fourth agent (2026-12-12): compiled, registered, queues written. Replaces the "Build agent" list above
| Step | State |
|---|---|
| Compile | Native, ts3fixes, ts3agent compile. One merge error fixed (fd5bb4d4a): `EvrStep` in CloudedBorn.cs read `sRcSaving` / `sCbSaving`, retired by the save barrier; now `sSaveBarrier` |
| Targeted selftests | identitykeep, cloudedcensus, cloudinggates, cloudedspawngate, recloud, frozenpageout, keepkinds, householdexempt, rhlive, rhcloud, savebarrier, cloudedidentity, native, queue-wiring, repro-wiring, machine-load, test-audit, repin, merge-driver, publish-public, builds, queue: ok. Four selftest faults fixed in af0acb55b |
| Mutants (inside the selftests) | identitykeep 25/25, cloudedcensus 192/192, cloudinggates 159/159 + 20/20 (destroy gate, Central Park), cloudedidentity 71/71, householdexempt 87/87, rhlive 11/11, savebarrier 7/7. Keep-set ones are in cloudedspawngate (rc 0, count not read) |
| Build set | `integration-1212c`, source af0acb55b, 0.36.348-int1212c: standard, `-on`; controls `-ctl`, `-nowbd` with lineage `integration-1212c-control` |
| `dropped` check of queue-wiring | not lost: the reload queue asserts the same "not grouped" rule |
| Queues | `integration-1212c-smoke` (5 jobs) and the six rerun queues pinned to 1212c, gateBranch merge/integration-1212c. Nothing armed |

The ini and agent rows of 1212c carry local time like those of 1212b: with UTC the audit took 1212b for the newer set.

Left:
0. FIRST: fold `bugfix/keepset-drop-repro-1212` (e6aaef27d on dev, cut from d9d69cb6d), NOT merged yet. Both keepset jobs of the proof block were
   hollow: a household Sim came within 250 m of the seed lot and the feed refused it. Only the two repros change, no rebuild. Then dry-run
   the smoke queue again: its green dry run was made with the old repros. Do not arm the keep-set pair before this.
1. Dry run: the smoke queue is green. Of the six rerun queues the dry runs ran under a 60 s limit and some were cut off (rc 124): run each again
   without a limit, then `test-audit.ts <queue> --at start`. Known: regexCases missing in the careers jobs of queue 1.
2. The last audit of the smoke queue ended with rc 2, cause not read. Its lot ids (0xB128..) come from the EA queue; same world file is inferred.
   The France control leaves out the identity checks; a FAIL in its round trip step can be the defect itself.
3. `gate-check.ts --run-mutants <file>` for the changed harness files without a record: audit/env, audit/pins, audit/queue-lint, chain, cleanup,
   machine-load, night-plan, queue-wiring-selftest, queue, reap-watchers, repro, snapshot-worlds, test-audit, track, verdict, publish-public, selftest-all.
   carry-diff, npc-ledger, csldeferredcatchup and directsave have hand-entered records, which a full gate refuses.
4. PLAN.md, docs/index.md, fix ledger: docs/370 §224 and 68f08eb41. Then the full `--timing` selftest and the gate on the final tip.

Job `keepset-recloud-drop-1212` ran in the proof-block worktree today: its result is hollow (point 0), so it proves nothing for the keep-set pair here.

## Fifth agent (2026-12-12, stopped at the context cap). Replaces "Left" above. NOT ready for the gate
Done:
- `bugfix/keepset-drop-repro-1212` merged (3e253dfa3), no rebuild. Smoke dry run repeated with the new repros: rc 0, 1.8 min.
- Smoke start audit, rc 2: the only two V lines are `launcher-cmdline` for live processes (pids 40420, 41872) of the running proof-block chain. They are
  not findings on this queue and go away when that launcher ends. Audit again after that; no waiver.
- `clouded-repro-fixes-rerun1-1212`: the 11 missing regexCases patterns added (copied from other queues' reviewed entries, pattern tested against each line). Dry run NOT repeated.
- France ids 0xB128002996900480, 0xB128002B8215A170, 0xB128002B8215A110: each is a lot record (type 0x4D1A5589) in the Steam `France.world` [verified on file].
  That the lots cloud the same way on Steam is not shown by this.
- Hand-entered mutation records: `carry-diff.ts` 3a13ebe150, `npc-ledger.ts` d3ec14b5b4, `csldeferredcatchup/run.ts` 9959562bea, `directsave/run.ts` 4b6bc48b6f, all
  removed from the store. The 22 gate passes on record: only `feature/keepset-recloud-drop-1212` (base merge/integration-1212) has these versions in
  its tree, and none of the four is in its diff, so its mutation row did not read them. Gates whose record was overwritten cannot be checked.
- Replaced by runs: directsave 3 killed, csldeferredcatchup 3 killed, 0 survived (inline markers; their own product mutants run in the selftest).
  carry-diff (9 markers) and npc-ledger (10 markers): markers added, see the last line of this section for the run.

Left, in order:
1. **Mutation row, the large gap.** Against `master` the row reads every changed `*Core.cs` and tools `.ts`: 112 files had no record and 14 a hand-entered one
   (counted before the mutant runs in progress, with the rule of `checkMutation`). About 75 of them are C# cores without inline markers: their mutants run inside
   `tools/selftest/*/run.ts`, which writes no record. The earlier file list in this handoff covers only part. Against `merge/integration-1212` (bd5323e43) it is 13 without
   and 1 by hand (`CloudedReentryCore.cs`), but merge/integration-1212 has no gate record of its own, so that base would hide the rest. Decision for the main agent.
   The other 12 hand-entered ones: CloudedFestivalCore, CloudedHouseboatsCore, CloudedIdentityCore, CloudedRhCloudCore, HbSailCore, LiveCensusCore, LivenessCore,
   NraasCompatCore, RecloudCore, carry-records.ts, tuning-defaults.ts, plus carry-diff and npc-ledger above. Some DID go into lane gates in the diff: RecloudCore,
   HbSailCore, CloudedHouseboatsCore (hbsail-live, 12-11), CloudedHouseboatsCore (houseboat-live), CloudedRhCloudCore, tuning-defaults.ts (rabbithole). A lane gate accepts them.
2. Agent a9ef929d597287544 runs queue-wiring-selftest, queue, selftest-all (its worktree bugfix-mutants-1212c). Records are keyed by blob in the main checkout: nothing
   to merge. Done there: audit/queue-lint, audit/env, audit/pins, test-audit, snapshot-worlds, repro, machine-load. Still open: chain, cleanup, night-plan,
   reap-watchers, track, verdict, publish-public. Audit files need `--check "node tools/harness/test-audit.ts --self-check"`.
3. Dry run and start audit: repeat `clouded-repro-fixes-rerun1-1212` (two P lines also: `rewindGroupBySave` missing, wait-progress; violations from 2026-12-15T04:00Z).
   `desimsave-fix-rerun1-1212`: rc 0 / rc 0. The results of far-gate, rabbithole, hbdock and hbsail were not read.
   `clouded-integ-france` (smoke) has four waits without a progress guard: same date.
4. PLAN.md, docs/index.md and the fix ledger for docs/370 §224 and 68f08eb41: not done (only the §224 heading is updated).
5. Backlog scripts (smoke, repro-fixes-rerun1, desimsave, far gate, rabbit holes, hbdock, hbsail, all `.hold`): not written. Old 23, 24, 26 not moved.
6. At a job boundary: `node tools/selftest-all.ts --timing`, then
   `node tools/harness/gate-check.ts --branch merge/integration-1212c --base master --full-timing`, both in this worktree on the final tip. Times not measured here.
- Run on 2026-12-12: carry-diff 9 killed, 0 survived. npc-ledger first 9 killed, 1 survived ("household Sim counted as held": no test for it); a self-check case was
  added and the run repeated: 10 killed, 0 survived. The dry-run batch was stopped during the far-gate queue: far gate, rabbithole, hbdock and hbsail have no result.
  No process of this agent is left running.

## Sixth agent (2026-12-12, stopped at the context cap). Replaces "Left" of the fifth. NOT ready for stage A yet
**Two gate stages (main agent's decision).**
- Stage A, for game test runs only: `gate-check.ts --branch merge/integration-1212c --base merge/integration-1212 --full-timing`. Covers what is new since 1212b.
- Stage B, before any merge to master and before the release: the same with `--base master`, every missing or hand-entered mutation record replaced by a real run.
  Open for B at the start of this session: 112 files without a record, 12 hand-entered; some of those counted in the lane gates hbsail-live, houseboat-live and rabbithole.
- **Stage A never counts as stage B.** The stamp file is the same one (`probe-out/gate/merge__integration-1212c.json`); only its `base` field tells them apart. `queue.ts`
  compares only the sha, so it accepts a stage A stamp, and no AGENTS.md rule refuses it. Anybody merging to master must read `base`: not checked that a tool does.
- merge/integration-1212 has no gate record of its own, so stage A says nothing about its content.

Records for stage A (52 core files; 11 without, 1 by hand, queue.ts with 5 survivors when counted):
- Written by runs here, 0 survived: CloudedReentryCore.cs 9, CloudedCore.cs 6, build-fixes.ts 2 (markers are new, comment lines only; the CloudedCore markers cover the two new functions only).
- Started, results NOT read: repro-wiring-selftest, publish-public, verdict, night-plan, cleanup, chain, reap-watchers, track (in this order), in worktree bugfix-mutants2-1212c
  (branch bugfix/mutants2-1212c = a3c216d4c, local only, nothing to merge). Log `<scratchpad>/m.log`, last line `ALL DONE`; the file had not appeared when this was written.
  Records go to the main checkout's probe-out/mutation. Remove that worktree afterwards.
- Agent a9ef929d597287544: selftest-all running, then queue.ts again with the wiring selftest as second check.

Dry run and start audit:
- Smoke audit rc 0 with no chain running: the two launcher-cmdline lines came from the proof-block chain. Progress guards added to clouded-integ-france (4 waits, caps unchanged), audit clean.
- clouded-repro-fixes-rerun1: rewindGroupBySave added (queue stays `rewind: off`, so it can at most reorder; order not checked). Audit rc 0, no proposals left.
- Started, results NOT read: dry run + audit of rerun1, far gate, rabbithole, hbdock, hbsail, smoke, desimsave (in this order): `<scratchpad>/dry.out` (written at the end), details `dry-<queue>.txt`, `aud-<queue>.txt`.
  The worktree was committed (8e400b7b2) while the first ones ran; repros.json did not change after their start.

Backlog (all `.sh.hold`, sort between 25 and 28): 26-int1212c-1-smoke, -2-repro-fixes-rerun1, -3-desimsave, -4-far-gate, -5-rabbithole, -6-hbdock, -7-hbsail. `bash -n` ok, never run.
2 to 7 need a PASS verdict of the smoke on every job, 7 also of hbdock; else they put themselves back on hold. Old 23, 24, 26 are in superseded-1212. 28, 30, 30, 35 not changed.

Left: 1. read both results above, rerun what failed. 2. PLAN.md, docs/index.md, fix ledger (docs/370 §224, KeepPinsCovered): NOT done, the docs row of the gate needs them.
3. At a job boundary `node tools/selftest-all.ts --timing`, then the stage A gate on the final tip. 4. Release the holds. 5. Stage B later.
The proof-block chain ended 11:22Z. At 11:25Z the watchdog saw "busy: queue.ts ?" (a queue.ts self-check or dry run), so such runs delay 28 and the rest.
`keepset-recloud-drop-1212` / sv-keepset-drop-fixed there is HOLLOW (old repro, expected).

## Seventh agent (2026-12-12, stopped at the context cap). Replaces "Left" of the sixth. Stage A gate NOT run yet
Done:
- All seven queues: dry run rc 0, start audit rc 0. New eighth queue `clouded-movieset-slot-1212-rerun1-1212c` (backlog 26-int1212c-1b-movieset, needs smoke PASS), also clean.
- Rerun1 WARNs read: the born version regex ended at `KeepObjects=<n>:`, but the asi logs `KeepObjects=%d RabbitHoleCloud=%d:` since 2394385ef. Fixed here (37d117497) and, for the
  two backlog-30 queues, on `merge/integration-1212` (33e33156e, queue json only). `ApexTest-Town.sims3 missing` is only the guard list of queue.ts; no job loads that save.
- docs/index.md line and fix ledger row for docs/370 §224 are in (757bf09f3). Nothing open there unless the gate's docs row names something.
- Mutation records for stage A by real runs, 0 survived: see the final report of this agent for chain.ts and reap-watchers.ts; all others are written.
- Trial gate without stamp (`gate-check ... --no-stamp`, log `<scratchpad>/gateA-pre2.txt`): started on 757bf09f3; it warms the dry-run memo (slow queues take 60 to 250 s each).

State of the backlog: 28-direct-sim-save, 30-careers-settle-rerun2, 30-x3rest-alienware, 35-cloud-venues-rerun were renamed to `.sh.hold` for the gate only. No hold.ts hold is set.
**If the gate is put off, rename these four back, or the game stays idle.**

Commands, in order (Git Bash):
```
M=<repo>
W=$M/.claude/worktrees/merge-integration-1212c
B=$M/probe-out/queue/backlog
# 1. quiet machine: track.ts status shows no job; no compiler, mutants or other selftest; `git -C $W status --short` empty
(cd $M && node tools/harness/hold.ts on "gate 1212c")
# 2. full run on the final tip (background, no short timeout)
(cd $W && node tools/selftest-all.ts --timing --max-hours 3 > <scratchpad>/full-1212c.log 2>&1)
#    flakes: node tools/selftest-all.ts --failed gives a partial stamp only; the gate needs the one full stamp
# 3. stage A gate (background; the first trial took over 25 min with a busy machine)
(cd $W && node tools/harness/gate-check.ts --branch merge/integration-1212c --base merge/integration-1212 --full-timing --max-hours 2 > <scratchpad>/gateA.txt 2>&1)
# 4. GATE PASS: smoke first, then the rest (the scripts check smoke / hbdock PASS themselves and go back on .hold without it)
mv $B/26-int1212c-1-smoke.sh.hold $B/26-int1212c-1-smoke.sh
(cd $M && node tools/harness/hold.ts off)
#    when the first job runs on 0.36.348-int1212c (version read back), in this order:
for n in 26-int1212c-1b-movieset 26-int1212c-2-repro-fixes-rerun1 26-int1212c-3-desimsave 26-int1212c-4-far-gate 26-int1212c-5-rabbithole 26-int1212c-6-hbdock 26-int1212c-7-hbsail \
  28-direct-sim-save 30-careers-settle-rerun2 30-x3rest-alienware 35-cloud-venues-rerun; do mv "$B/$n.sh.hold" "$B/$n.sh"; done
```
- The base moved: `merge/integration-1212` is 33e33156e now. The diff is against the merge base, so the changed files stay the same.
- Any commit after step 2 changes the tree and voids the selftest stamp.
- No mutant or dry run of queue.ts while a queue script starts: it makes the start refuse ("another queue is running", this cost the first MovieSet run).
- 1212d (a3c216d4c base) still has to take over 1212c's tip; tell main when compiles may go on.
- Cleanup afterwards: worktrees bugfix-mutants-1212c, bugfix-mutants-1212c-tests, bugfix-mutants2-1212c (nothing to merge). `cleanup.ts worktrees --apply` skipped the first two, cause not looked at.
- Not fixed: preflight.ts reports such a regex only as WARN "not checkable", although the whole format was in the asi and could not match.

## Eighth agent (2026-12-12): gate run
- The first full selftest on 9f71a579b failed `idle-watchdog.ts --self-check` ("next day: state now older than 18 h") on every run after 20:04 PHT: the resume scenario has a fixed clock, but the tick writes `chain-dead.json` at the real time. Test fault, fixed by setting the file time to the scenario clock. **Master has the same fault and needs the same line.**
- The gate dry-runs 270 queues (new builds.json rows and changed repros select them), which is nearly all of its time; the other rows take about 4 min and PASS without the dry runs on 9f71a579b. A `--no-stamp` run beside the selftest fills `probe-out/gate-memo`, so the real gate is shorter.
- The gate result and the backlog state are in the agent's final report: no commit may follow the gate stamp, because queue.ts compares the stamp sha with the branch tip.
- Full selftest on b8a48ca05: 619 PASS, 2 FAIL, 21 min. `cloudinggates`: a mutant marker from a3c216d4c quotes the text of a test anchor, so the anchor matched twice; the anchor is unique now. `householdexempt`: two sites not in `sites.json`; rows taken over from da5bd595e, where they were reviewed. Both pass alone.
- Gate row build+queues: 181 of the 270 dry runs fail; 176 are older queues this branch did not change, none is a 1212c queue. The gate rule stays; `bugfix/queue-archive-1212` archives dead queues and repairs live ones. Merge it here, then one full `--timing` run and the gate.

## Ninth agent: remaining steps (written 2026-12-12 by the eighth, which stopped at the context cap). Replaces the command block of "Seventh agent"
State: no gate result, no stamp, game idle. Hold "gate 1212c" is on. All 26-int1212c scripts and 28, 30, 30, 35 are on `.sh.hold`. The eighth agent has no process running.
```
M=<repo>; W=$M/.claude/worktrees/merge-integration-1212c; B=$M/probe-out/queue/backlog; S=<your scratchpad>
# 1. merge the archive branch (sha from agent a2523dcea19617c45, branch bugfix/queue-archive-1212, based on b8a48ca05)
cd $W && git status --short                       # must be empty
git merge --no-ff <sha>                           # 3-way, never take a side; message: "🔀 Merge ...", last line "Assisted with AI"
#    push: personal token, never printed
git -c credential.helper= -c credential.helper='!f() { echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f' push dev merge/integration-1212c
# 2. all gate rows before the long run: fills the dry-run memo, writes no stamp (19 min for 270 queues with --jobs 3)
node tools/harness/gate-check.ts --branch merge/integration-1212c --base merge/integration-1212 --full-timing --no-stamp --jobs 3 --max-hours 3 > $S/warm.txt 2>&1
#    only the selftest row may FAIL. Any other FAIL: fix, commit, push, repeat BEFORE step 4
# 3. main sends "stop now" to the other agents. Start only when no process of their worktrees is alive (check command lines; never end them yourself)
# 4. full run on the final tip, background (21 min on b8a48ca05)
node tools/selftest-all.ts --timing --max-hours 3 > $S/full.log 2>&1
# 5. stage A gate, background (about 4 min plus the dry runs, which read the memo)
node tools/harness/gate-check.ts --branch merge/integration-1212c --base merge/integration-1212 --full-timing --max-hours 2 > $S/gateA.txt 2>&1
# 6. GATE PASS and stamp sha = tip ($M/probe-out/gate/merge__integration-1212c.json): smoke first
mv $B/26-int1212c-1-smoke.sh.hold $B/26-int1212c-1-smoke.sh
cd $M && node tools/harness/hold.ts off
node tools/harness/status.ts                      # the first job must really run in the game on 0.36.348-int1212c
# 7. then the rest, in this order
for n in 1b-movieset 2-repro-fixes-rerun1 3-desimsave 4-far-gate 5-rabbithole 6-hbdock 7-hbsail; do mv "$B/26-int1212c-$n.sh.hold" "$B/26-int1212c-$n.sh"; done
```
- Before step 6, read in the scripts that their conditions are still there (1b and later: smoke PASS; 7-hbsail: hbdock PASS). The eighth agent did NOT check this.
- Do NOT release 28-direct-sim-save, 30-careers-settle-rerun2, 30-x3rest-alienware or 35-cloud-venues-rerun. Main gave them to the repin agent (`docs/handoff/backlog-repin-1212c.md` on `bugfix/backlog-repin-1212c`); it needs the final sha after the gate.
- After the gate stamp nobody commits on merge/integration-1212c, not even a handoff or a queue: queue.ts compares the stamp sha with the tip.

Traps:
- Any edit of a tracked file while the full run is going voids its stamp ("tree changed mid-run"). The run goes on after a FAIL, so let it end and read all faults. `--failed` gives only a partial stamp, which the gate refuses.
- A changed `.ts` outside `tools/selftest` needs a real mutation run: `gate-check.ts --run-mutants <file>`. Do it before the full run. No hand-entered records.
- A mutant marker that quotes the exact text of a selftest anchor makes that anchor match twice (cloudinggates). Check this first when a selftest reports "anchor not unique or missing".
- A change in repros.json or a new builds.json row makes the gate dry-run every queue that names it.
- Foreground commands move to the background after about 3 min, and sleep or poll loops are refused: start long commands in the background, or use one `waitfor.ts log <file> <re> --timeout <t> --label <x>`.
- Keep `.sh` paths under probe-out/queue out of long-running command lines, except for the backlog start itself.
- No dry run, mutant run or self-check of queue.ts while a backlog script starts: the start refuses with "another queue is running".
- If the gate is put off for long, tell main: the hold keeps the game idle.

Open for main: master has the idle-watchdog test fault too (fix = the `utimesSync` line of b8a48ca05). Cleanup afterwards: worktrees bugfix-mutants-1212c, bugfix-mutants-1212c-tests, bugfix-mutants2-1212c (all clean, nothing to merge) with cleanup.ts.
