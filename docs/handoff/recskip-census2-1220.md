# recskip-census2-1220 handoff

## 2026-12-20 progress (agent 3, stopped at the context cap)
Done: version 0.36.370-rk1220a (917f160b5); EA asi (portable MSVC ea-build.bat) + Steam asi (portable MSVC, no /DTS3A_TABLE); selftest.exe
ok + `--clouded` PASS (first run: P5b timing assert `adm2 < adm1` flaked under load, rerun ok); ts3fixes EA build (TS3_REF_DIR main
game-copy/assemblies-ea169, TS3_BUILD_DIR <wt>/build-ea169), refs-resolve-check 0; staged in main game-copy as set recskip-census2-1220-ea169
(asi 708e6527..., ts3fixes 480d372d..., map) and ts3native.asi/map.recskip-census2-1220-steam167 (asi 3dfcfeec..., for the Alienware);
builds.ts add x3 (lineage recskip-census-ea169 / recskip-census). repros.json clouded-recskip-sv: mustMatch fail=0 on pagein (14) and
pageout (16), differs=0 on census 13/15/17, outstanding 0 on status 18, regexCases. Queue tools/harness/queues/clouding-recskip-fix2-1220.json
(job recskip-fix2-r1, RecordSkip=1 in job ini only, version regex rk1220a, forbid create-fail live=1 and picked-lot live=0, forbid negative
per-lot page-in rc, require pagein lots=3 created>0 fail=0 x2); dry run exit 0.
PR #3 ask (comment 7877573019) checked: dev feature/recskip-reconcile-1220 (orphan reconcile + save-short refusal, design doc
docs/handoff/clouding-save-root-cause-1220.md not on any dev branch I checked) keeps `if (g_clReq) return -6;` and the old create-fail
log: no overlap with the rc=-6 / step-over fixes; both touch clouded-recskip-ops.inl (merge conflict likely small) and copy the same queue.
Left (in order): docs/370 §57.9 (rc -6 busy / -7 open; 20-line ClCreateFailLog cap, Verbose lifts it; the sliced flush can cost a frame
when a sliced page-in is in flight), fix-ledger, PLAN.md; selftest-all (conditions in the brief), gate-check, push, chain after tail
(TS3_PROPAGATE=0, from this worktree), autoshare, rc4-ea-handoff top line, PR #3 post (include the reconcile overlap note).


## 2026-12-20 progress (agent 2, stopped at the context cap)
Done, committed (NOT built, NOT selftested, NOT pushed):
- Merge of dev bugfix/lotlimit-takeout-1220 @1a0828d4e (6baff7c62; PLAN.md conflict: both lines kept; JSON files parse).
- Native rc=-6 root cause [verified in r1 log l.3551-3713 + source]: the `pageout` step's page-in ran while the sliced born
  page-in of lot 0x0908002170D57180 was in flight (begin l.3551, done l.3713); a sliced page-in keeps g_clReq across frames,
  and RkPageInImpl (clouded-recskip-ops.inl) tested g_clReq alone and returned -6 (open failure was -6 too). Not RecordSkip
  logic; only this one job ran the repro (no other `recskip: pagein ... rc=-6` in C:/ts3wt/*/probe-out/queue).
  Fix: flush the sliced page-in first (`if (!ClSlOnFiber()) ClSlFlush("recskip page-in")`, as ClThunk does), then the shared
  `ClPageInBusy()` (also covers an open page-out), ClOpen failure now -7.
- Native create-fail: new counter g_rkStepN (clouded.cpp) bumped on the RkBefore `== 1` step-over; ClCreateGate and the sliced
  CL_SL_CREATE path (clouded-sliced-ops.inl) no longer log/count step-overs as create-fail. Log-only change.

Left (in order): EA asi build (C:/Users/user/tools/msvc-dl/ea-build.bat <wt>/native/ts3native, never clang-cl) + Steam
build.cmd + `selftest.exe --clouded`; consider a version bump (queue requires `0.36.370-rc1219n`); ts3fixes EA build of the
merged tree (TS3_REF_DIR/TS3_BUILD_DIR absolute, game-copy/assemblies-ea169), refs-resolve-check 0; builds.ts add; the
repros.json match checks below; queue clouding-recskip-fix2-1220.json (gateBranch bugfix/recskip-census2-1220, RecordSkip=1
in the job ini only, require `0.36.370-<new>`; forbid `clouded: create-fail lot=` can stay strict now that step-overs no
longer log, but keep EA's EE60 hospital `live=0 report=0` out via regex + regexCases); docs/370 §57.9 (rc codes, 20-line cap
of ClCreateFailLog hides lines: Verbose lifts it), fix-ledger, PLAN.md, dry run, selftest-all, gate-check, push, chain, PR #3.

# Earlier: triage of clouding-recskip-fix-1220 recskip-fix-r1, build c05cc8b91)

Status: triage done, no code changed yet. Branch bugfix/recskip-census2-1220 (from dev bugfix/recskip-census-1220 c05cc8b91),
worktree C:\ts3wt\recskip-census2-1220 (game-copy junction NOT made yet). RecordSkip stays OFF.
Evidence: C:\ts3wt\recskip-census-1220\probe-out\queue\clouding-recskip-fix-1220-2026-12-20-recskip-fix-r1-0017-ts3native.log.

## Verdict
1. **18x `clouded: create-fail` = harness bug (forbid wrong), not a fix result.**
   - 17 lines `live=1 report=0` (lot 0x7D6F0014C9E07310: 4, lot 0x090800218A79BDF0: 13) come from the recskip subset page-in
     (mode 2). RkBefore (native/ts3native/clouded-recskip.inl) steps over every record that is live and not wanted
     (`act == 1`, sets report=0, returns 1); ClCreateBody returns 0 (`§57: stepped over, never created`) and ClCreateGate
     (clouded.cpp:1353) logs any 0 return during `g_clReq` as create-fail. So these lines are the intended step-overs.
     Proof by count: lot 7310 objects=7 skip=3 -> 4 lines; lot BDF0 objects=18 skip=3 -> 15 expected, 13 logged because
     ClCreateFailLog caps at 20 per session (2 sliced + 1 + 4 + 13 = 20); lot EE50 (25, skip 12) lost its 13 to the cap.
     Native result is complete: `recskip pagein ... created 3 left 15`, `created 3 left 12`, `created 12 left 0`,
     `recskip: pagein lots=3 created=18 fail=0`, census `differs=0` after.
   - 1 line `lot=0x6C1100229223EE60 ... live=0 report=0` is the hospital lot (not a picked lot; diner is EE50) in a normal
     clouded born page-in: EA's clean "no object" (docs/370 R1). Seen 23x for this lot in other worktrees' logs (e.g.
     rc1219*/sweep3 census jobs), with born `census=ok`. Baseline, not RecordSkip.
   - Cap hole: step-over lines eat the 20-line cap, so a real live=0 fail on a picked lot can be hidden.
2. **lot-limit `queued-take-out lot=0x7D6F001A00D62480 ms=86209 ... end=refused` = same bug as bugfix/lotlimit-takeout-1220
   (dev @1a0828d4e).** The job DID quit and reload: `main_menu` 00:20:51, `load_world` 00:20:58; first world had
   `recloud: frozen cancel lot=0x7D6F001A00D62480 ... why=quit` (log l.2813), then load #2 the EP-venue recloud of the same
   Central Park lot got refused (route cancel in flight) and the take-out wait ran 86 s (l.3242). Merge that branch.
3. **New hollow spot (found in the PASSing repro steps):** the `pageout` step's page-in was refused:
   `recskip: pagein lot=0x7D6F0014C9E07310 rc=-6` / `pagein lots=3 created=0 fail=1`; status after `outstanding 1`.
   -6 = `g_clReq` busy (a clouded born page-in of another lot in flight, clouded-recskip-ops.inl:141) or ClOpen failed.
   The record came back only in RkSavePre at save (`recskip pagein ... created 1 left 0`, l.3992). The census after
   pageout said `equal` only because its expectation subtracts outstanding records. So "census differs 0 after
   pageout+pagein" is not proven. The repro steps have no mustMatch on pagein/census/status.

## Planned fix (not done)
- tools/harness/repros.json `clouded-recskip-sv` (line ~196590): first `pagein` step mustMatch `created=[1-9][0-9]* fail=0`;
  after `pageout`, a new step `reflect_call CloudedRecSkip pagein` with until (same call) matches `fail=0`, everyS 3,
  maxS 60, hollow "recskip page-in stayed refused (busy)"; then 5 s settle; census steps mustMatch `differs=0`; final status
  mustMatch `outstanding 0`. regexCases from the lines above (match + noMatch, e.g. `created=0 fail=1`).
- queue clouding-recskip-fix2-1220.json (copy of clouding-recskip-fix-1220.json): forbid `clouded: create-fail lot=0x(7D6F0014C9E07310|090800218A79BDF0|6C1100229223EE50) object=\S+ live=0`
  (picked lots, real fails only) with regexCases: match the r2 line `clouded: create-fail lot=0x090800218A79BDF0 object=0x09080021A3070F10 live=0 report=0`,
  noMatch `... object=0x09080021A3070F10 live=1 report=0` and the EE60 hospital line. Plus require
  `recskip: pagein lots=3 created=18 fail=0`. Shortcut: lot ids are the pick of Sunset Valley; a different pick makes the
  forbid blind (the required pagein line still covers it).
- Optional native (needs EA+Steam ts3native build): in ClCreateGate do not log a record RkBefore stepped over (flag set in
  ClCreateBody on the `== 1` return) so step-overs stop eating the 20-line cap. Log-only change.
- Merge dev bugfix/lotlimit-takeout-1220 (lot-limit fix), then EA build per brief, builds.ts add, fix-ledger, docs/370 §57 note,
  dry run, selftest-all, gate-check, push, chain after tail (see brief), PR #3 post.
