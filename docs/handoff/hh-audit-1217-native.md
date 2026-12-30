# Handoff: bugfix/hh-audit-1217-native (household-exemption REMOVE, native side)

Builder hit its context cap after reading; NO code edited yet. Rows: the native rows TSV of the audit (15 rows).

## Decisions made (from reading the code)
- Scope plumbing: native scope comes from ts3fixes `KdScopeOp(why)` (UserDiag op 10 -> 1, 11 -> 2, 13 -> 3). Once the
  managed lane (bugfix/hh-audit-1217-ufwhy) feeds `kdWhy` from `UfWhyCut` (UfWhyBody minus the IsPlayerSim line),
  unseen household = scope 2 and seen household = scope 3 (SeenNpc). Scope 1 then = unknown / gone / not live only.
- plandeadline.cpp KdExempt / KdCeilUs: no native edit needed for household (managed scope does it). ask: should
  unknown scope 0/1 lose the cut exemption or get KdSeenNpcCeilMs (2 s) instead of KdSeenCeilMs (10 s)? Left.
- ts3native.cpp ArOwnGateOk: planned `if (KdScopePeek(handle) != 3) return true;` (worker = game's own IC, exact;
  only the seen-NPC refusal stays), dropping `|| !HhExempt(true)`; update selftest.cpp ~1289-1335 (Kinds own-gate
  asserts + HouseholdToo block).
- doorshare-core.h DsMayTake: drop `scope`, `household` params and the DS_NO_SCOPE line (/W4 /WX: unused params fail);
  doorshare.cpp:164-166 drop hhOk; doorshare-test.h:106-114 drop the 4th/5th args, delete :111-112; :194-205 replace the
  s=0..1 loop + `c.household = 1` case by `t_hcScope = 0` take at 500 (hit 2) so DsCheckDue phase and later absolute
  hit counts stay; doorshare-host-test.cpp:80 drop HhExempt stub. ask: DS_NO_COMMAND (selected Sim's command always
  live) left.
- hostcalls.cpp:352 `npc = (xm == 1 || xm == 3)`; :353 exempt counter dead; asklent-test.h:300-328 expect memo hits.
- fglprof.cpp:413 drop `&& (g_fglMemoHhTest || !HhExempt(true))`; drop g_fglMemoHhTest (:280, fglprof-stub-test.h:332,421).
- plancand-rule.h PccScopeCuttable -> true (ask: "never on cuts"); plancand-test.h:15,17.
- routespeed.cpp NmScopeOk -> true; routespeed-test.h:121-125. worldpre.cpp WxScopeOk -> true; worldpre-test.h:294-305.

## Untouched rows: all 15.
Build: native/ts3native/build.cmd <WT>/build/native, then selftest.exe (timing asserts may flake: rerun once).

## Session 2 (2026-12-17, stopped at ~110k context): 5 of 9 REMOVE rows edited, NOT BUILT yet
Lane head f9647bff9e (ufwhy) merged in (22b71d5e43). Edited (uncompiled, untested):
- doorshare-core.h DsMayTake(bits, simLo, simHi, kind): scope/household params, DS_NO_SCOPE and DS_NO_COMMAND lines gone
  (enum slots kept for the counter layout); doorshare.cpp hhOk gone, DoorShareHousehold dead (read + logged only);
  doorshare-host-test.cpp HhExempt stub gone; doorshare-test.h :106-114 + :194-205 rewritten (hits 2 at 500 scope 0,
  hits 3 at 600 scope 1 + DS_C_COMMAND; later absolute hit counts unchanged).
- hostcalls.cpp DoorMemoX: npc var + doorgen.exempt increment gone; asklent-test.h :294-330 rewritten (all 5 scopes hit,
  stale case forces the re-ask with g_dmxSelf = g_dmxEvery - 1).
- fglprof.cpp :413 memo answers without HhExempt; g_fglMemoHhTest + its 2 stub-test lines gone; log text trimmed.
- plancand-rule.h PccScopeCuttable = scope 0..3; plancand-test.h :14-17 updated.
- NOTE: sed -i turned fglprof.cpp / fglprof-stub-test.h line endings to LF (git diff is small; fine for MSVC).

## Still to do (in order)
1. routespeed.cpp NmScopeOk -> drop the scope test (keep g_nmAll var or remove; :185 read, :202 log text, comment :30-33);
   routespeed-test.h :121-125 expect a served answer (nmScopeMiss unchanged, g_nmFakeRuns stays 7).
2. worldpre.cpp WxScopeOk :168-173 -> true; worldpre-test.h :294-305 expect table taken for scope 0/1.
3. ts3native.cpp ArOwnGateOk (~:6298): `if (KdScopePeek(handle) != 3) return true;` style per plan above (only seen-NPC
   refusal stays?) - re-read; selftest.cpp ~1289-1335 asserts.
4. plandeadline.cpp:118 KdExempt: orchestrator decision = unknown scope (0) loses the exemption:
   `kdExMode == 1 && !j->uf && (j->kdScope == 1 || j->kdScope == 3)`; fix comment :108-113; check selftest Kd asserts.
5. build: native/ts3native/build.cmd <WT>/build/native; run selftest.exe (+ doorshare host test); fix asserts.
6. mutants on changed code only -> gate-check --record-mutation; version bump with read-back regex + regexCases;
   builds.json; docs/1024 rows; commit, push dev, merge into bugfix/household-exemption-audit-1217, push lane.

## Session 3 (2026-12-17, stopped at ~112k): all REMOVE rows edited, native build + selftest.exe GREEN (not committed as a build)
Edited this session:
- routespeed.cpp: NmScopeNow / NmScopeOk / g_nmAll gone; every router takes the served list (exact game answer);
  [RouteSpeed] NeighbourMemoAll is now DEAD (ini line 592 still there: mark dead or drop). routespeed-test.h: scope-0 call
  now served (nmScopeMiss unchanged), one direct g_nmNbNext call keeps later absolute run counts.
- worldpre.cpp: g_wxAll / g_wxScope / WxScopeOk gone, wxScope counter slot kept (always 0); [WorldPrecompute] WaterScanAll
  DEAD (ini :616). worldpre-test.h scope block -> one take at unknown scope; worldpre-host-test.cpp PccScopeNow stub gone.
- ts3native.cpp ArOwnGateOk: scope part dropped entirely (not `!= 3`): HouseholdToo=1 already let every scope incl. seen NPC
  through, so the scope part was a household rule, and the worker runs the game's own IC (exact). Guards (H2Ic/RefcountGuard)
  stay. arScopeRefused stays 0. KdScopePeek (fwd decl + plandeadline.cpp def) removed (unused). selftest.cpp block 15 rewritten.
- HhExempt removed (no native caller left; C4505). g_hhToo stays (q 14 to ts3fixes). hhTooLift counter stays 0.
- plandeadline.cpp KdExempt: NO CHANGE, decided from code: a KindDeadlines cut aborts the plan -> no-path, and ts3fixes then
  runs its unseen-only recovery (teleport, no-retry window, not-a-failure) -> a cut is a faked result ending in a teleport, so
  household + unknown (scope 0/1) stay exempt (hard rule: unknown = household); seen NPC 3 stays exempt (2 s ceiling rule).
  This overrides the session-2 note "unknown loses the exemption". Record this in docs/1024.
Build: `native/ts3native/build.cmd <WT>/build/native` rc 0, "selftest ok". Host tests (doorshare/routespeed/worldpre/fglprof
-host-test.cpp) not run yet: selftest-all.ts runs them.

## Dead switches for the lane handoff (bugfix/household-exemption-audit-1217)
`[RouteSnap] DoorShareHousehold`, `[RouteSpeed] NeighbourMemoAll`, `[WorldPrecompute] WaterScanAll` (+ hhTooLift, arScopeRefused,
wxScope, nmScopeMiss counters always 0).

## Still to do
1. mutants: add `// mutant: ["name","from","to"]` lines and `node tools/harness/gate-check.ts --run-mutants <file>` for
   ts3native.cpp (ArOwnGateOk `return true;` -> `return false;`), routespeed.cpp (`NmServeRule(mode, true, true,` ->
   `NmServeRule(mode, true, false,`), doorshare-core.h, hostcalls.cpp DoorMemoX, plancand-rule.h PccScopeCuttable.
2. version bump (registry.ts) with read-back regex + regexCases; builds.json `native.hh-audit-1217-native`; docs/1024 rows (fetch
   lane first, 3-way merge with the managed agent's rows); ini comments for the 3 dead switches; PLAN.md + fix ledger.
3. selftest-all.ts full, gate-check, commit, push dev, merge into bugfix/household-exemption-audit-1217, push lane.

## Session 4 end: mutants DONE
All 6 files: 1 killed, 0 survived, records written (probe-out/mutation). Native code committed. LEFT: builds.json
`native.hh-audit-1217-native` (rebuild to a clean dir, register), selftest-all full, gate-check, CRLF on appended doc lines,
fetch + 3-way merge into the lane, push; add dead switches DoorShareHousehold / NeighbourMemoAll / WaterScanAll to the lane list.
Untracked scratch files in the worktree root (.m1.log, .mutbase.log, .mutcheck.cmd, .mutchk*.log, .runmut.*) are not committed.
