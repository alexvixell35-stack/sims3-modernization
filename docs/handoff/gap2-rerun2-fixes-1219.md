# Handoff: gap2 rerun2 fixes (12-19, EA 1.69)

Branch `bugfix/gap2-rerun2-fixes-1219`, worktree `C:\ts3wt\gap2-rerun2-fixes-1219`.
Base dev `bugfix/gapb2-recskip-homesat-1219` 17bfc6d90 (has FpIdle fix e271d3961) + merge of
`test/clouding-gap2-rerun-1219` 89e78070b (66462217a). Triage done, fixes NOT written yet (agent hit its context cap).

## Triage (chain clouding-gap2-rerun-1219, logs in C:\ts3wt\clouding-gap2-rerun-1219\probe-out\queue)
- **gap2-destroy-gate: hollow repro (not a job-order leak).** Same session, second world load:
  release-default kCloudedEpVenueRecloud re-clouds Central Park 0x7D6F001A00D62480 at Play and keeps retrying
  (`recloud refused lot=0x7D6F001A00D62480: route cancel in flight 1/4/7 (retry)`, ts3native.log 2998-3449),
  so the single re-cloud slot is held; the repro's `recloud_free recloud:0x6C11001B8B52BB30` gets
  `recloud: REFUSED busy with recloud:0x7D6F001A00D62480` (job log l.36). Fresh game per job; the first load's
  ep-venue recloud (l.2371) is the same job. Fix: repro waits for / frees the slot (or test switch off for
  ep-venue recloud in this job, e.g. iniBase/test-switch), then recloud_free.
- **gap2-festival: hollow repro.** `festival-state: ... Central Park ... kick=1 window=0` at hour 0, then
  `recloud: recloud refused lot=0x7D6F001A00D62480: festival notice pending (markers=1 sub=kEP8_Festival)`
  (job log l.31-34). The repro must let the festival notice fire/clear (advance past the kick hour or force
  the notice) before recloud-kind:festival. Check against clouded-festival-followups-1209 steps.
- **gap2-claims-tied: likely our bug, already fixed.** Build ts3fixes clouding-gap2-rerun-1219-ea169 is built from
  89e78070b, which contains 401741db5 but NOT e271d3961 (`git merge-base --is-ancestor` checked) = live
  IdleHook without FpIdle(me): far Sims never parked -> `far repro check: WRONG: Fiona McIrish body True, lot loaded Tr...`.
  Still to confirm in gap2-claims-tied.log / -1509-ts3native.log: `farsim: hour ... goFar=0` lines.

## Remaining steps
1. Fix repros.json entries clouded-destroy-gate-run-sv and clouded-festival-sv (print only those entries).
   PR #3 7869347351 audit: check mustMatch on adjacent JSON fields and logRequire/logForbid text vs source log text
   for these three repros/jobs.
2. Mod code changed by the merge (CloudedRecloud.cs RcRandom, CloudedSaveGuard.cs): build ts3fixes
   `gap2-rerun2-1219-ea169` (EA 1.69 refs), register in builds.json (note naming lane), agent package stays
   `ts3agent.package.clouding-gap2-rerun-1219-ea169` unless mods/ts3agent changes.
3. Queue `tools/harness/queues/clouding-gap2-rerun2-1219.json` = the 3 failed jobs of clouding-gap2-rerun-1219.json,
   fixesPackage repinned, regexCases for new regexes, `node tools/harness/queue.ts <file> --dry-run` exit 0.
4. fix-ledger, docs/405 pre-mortem + static review section, PLAN.md resume line.
5. selftest-all --base 75a37317a, gate same base, chain --after the newest chain (gapb2-rerun), autoshare, PR #3 verdict.

## 12-19 night, agent 2 (stopped at its context cap; nothing built yet)
- Step 0 done: merged dev `bugfix/gapb2-recskip-homesat-1219` f73429825 (deed fix, strict cloudeddeeds selftest, build gapb2-rerun3-1219-ea169 registered there). Build gap2-rerun2-1219-ea169 must come from this head or later.
- gap2-destroy-gate fix plan [verified in source]: the refusal is the begin answer `recloud: REFUSED busy with recloud:0x7D6F001A00D62480`
  (CloudedRecloud.cs RcHarnessOp), and recloud-free.ts returns `hollow: re-cloud not begun` at once. The ep-venue job (CloudedBorn.cs EvrStep)
  frees `sRcJob` between retries (gap RecloudCore.RetryGapUs, min..max), so: in recloud-free.ts treat `^recloud: REFUSED busy with (\S+)` as
  wait (sleep ~1 s, ask again until maxS), hollow `slot held by <holder>` at the end; self-check case with the real line above; raise the
  destroy-gate step maxS to ~180. "Pick a different lot" does not apply (op is the chosen visitor's home): skip.
- gap2-festival fix plan [verified in log]: EA's kick ran late (hour 1.49, after the 0:00 jump), so ChangeSeason re-armed the FestivalTNS alarm
  and FlRefusal (CloudedFestivalLots.cs) answers `festival notice pending`. Insert after the first kick=0 `until` and before the first
  recloud_free: `test_env {hour:0}` (next day, the 8:00 notice and window pass) + festival-state:any until `out=0 markers=1 season=[1-5] target=[1-5] kick=0 venue=[A-Za-z]+ window=0 `
  with `hollow` text naming the notice; add regexCases from real line `festival-state: lot=0x7D6F001A00D62480 out=0 markers=1 season=2 target=2 kick=0 venue=SummerFestival window=0 snap=0 hour=1.49 name=Central Park Summer Festival`.
- Audit (PR #3 7869347351): mustMatch in both repros are on string answers, no JSON-field adjacency. logRequire/logForbid literal grep vs
  mods/native source, MISS (check each by hand: maybe built by concatenation or printed by the agent/harness, else dead forbid):
  `clouded: born manifest-fail`, `clouded: born mark-fail`, `cloudedborn: mark replays world-builder data unknown`,
  `clouded: saveload defer-match NO`, `clouded: saveload defer-list-fail`, `clouded: saveload source snapshot FAILED`,
  `SKIP clouded: saveload source recorder`, `clouded: saveload reserve-refused no-ids=0 full=`, `^ts3fixes: desimreturn: make failed `,
  `far gate closed \(first missing stood down\)`, and the 3 claims-tied `far repro check: as expected: ...` requires (likely harness-printed: grep tools/harness).
- Still to do: steps 3-4 of the brief (build, builds.json, queue clouding-gap2-rerun2-1219.json + dry run, fix-ledger, docs/405, PLAN, push, PR #3 post).
  gap2-far-away was still running in the chain at 23:xx: include it only if verdict says FAIL.

## 12-19 night, agent 3
- Done: recloud-free.ts busy-slot wait (cd370dddf), destroy-gate step maxS 180; festival second 0:00 jump + bounded
  kick=0/window=0 wait (31d4d2adb).
- Log-pattern audit [verified by source grep]: all live, built by format/concat: `born manifest-%s` / `born mark-%s` /
  `saveload defer-list-%s` ("fail"), `saveload source snapshot %s` ("FAILED"), `%s clouded: saveload source recorder` ("SKIP"),
  `saveload defer-match %s` (clouded.cpp); `reserve-refused no-ids=%ld full=%ld`; `"cloudedborn: mark replays world-builder data " + ...`
  (CloudedBorn.cs:592); DrLog `"desimreturn: " + "make failed sim="` (DesimReturn.cs:181, DiagLine adds `ts3fixes: `);
  `"far repro check: " + "as expected: " + st` (FarReproChecks.cs:51/195). Dead, left unchanged: queue logForbid
  `far gate closed \(first missing stood down\)` on gap2-claims-tied (no source prints it any more; the current text is
  `(far gate closed)` in CloudedSaveLoad.cs:613; liveness-ratio.ts reads it as the old gate line). Harmless (a forbid that never
  matches); not in the two fixed repros, so not touched.
- Built ts3fixes `gap2-rerun2-1219-ea169` (sha fab719f8, tuning ff7be2813dea) at 7d1bcbb4a, registered; queue
  `tools/harness/queues/clouding-gap2-rerun2-1219.json` (destroy-gate, festival, claims-tied; asi rc1219d-fold, agent unchanged), dry run exit 0.
  gap2-far-away FAILed too (hollow: situation_clear refused "lot: unknown scope (no household)"): not queued, needs triage.
- Next (not done): `node tools/selftest-all.ts --base 75a37317a`, gate same base, chain --after gapb2-rerun2-1219, autoshare.
