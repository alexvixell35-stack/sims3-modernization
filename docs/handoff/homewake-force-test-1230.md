# Forced test for `unloaddesimhomewake` (2026-12-30, bugfix/homewake-force-test-1230, WIP: design only)

Base 8fd2097f6b (bugfix/cvl-make-body-1230): newest visited-lots branch with gate PASS; contains cvl-make-pick-r2 and the r15 wake fix (`HomeNotIn`). No code, build or queue yet. No chain started.

## Existing work (no forced off/on test found)
- `far-claims-tied-sv` runs with the switch on, but only incidentally: no OFF arm, no 310 m rule.
- rerun24 PASS (ea-laptop, fc7c8c2356) but no wake was asked during page-in; rerun25 FAIL (check read a demoted woken Sim); rerun26 job lost a Sim at a rebuild (docs/405 s39 on dev/bugfix/far-claim-gone-log-1226).
- proven-fixes.txt: HOLLOW, unproven. Later wait-log commits (cc66b8047c, `far-wake-wait`) are not in this base or master.

## Plan (test-only; needs a ts3fixes build)
Add ops to `FarReproCheck` (mods/ts3fixes/src/FarReproChecks.cs, pattern of `tied-recloud-arm`):
- `homewake-arm`: lowest held placeholder (`sFt4.Ids()`, not `IsPlayerDesc`, `Ft4AgeOk`) with `FsDistCm(position) >= 31000`; store id and home lot; answer name, lot, dist. FarSimCore `FsDistCm` = nearest viewer (camera, household [inferred]; verify `sFsViewers`).
- `homewake-recloud`: `RcHarness("recloud:0x<lot>")`, driven by the `recloud_free` step (accept `^recloud: recloud out`).
- `homewake-taken`: `sUhNoPh` has id, `sUhWhy[id] == "placeholder-take"`, `RcIsOut(lot)`, dist >= 310 m.
- `homewake-pagein`: `RcHarness("recloud-in:0x<lot>")` (camera untouched); `sUhWokeFrom.Remove(id)` first.
- `homewake-on`: `sUhWokeFrom` has id (set only on the far-wake-home path), `FnrBodies(id)==1`, dist >= 310 m. Then `log_match` on the golive line for her with kind=3 (`Ft4GoLog`, FarSimT4.cs:161) within 30 s.
- `homewake-stay` (polled 120 s): body still there, no second wake (kUhWakeHome unchanged), lot in, dist >= 310 m.
- `homewake-off`: no body for 120 s. Any other wake (`sFt4.Woke[KAlarm|KStory|KFlush|KScope]` or KNear moved) answers "hollow", never PASS/FAIL.
- Every dist under 310 m answers "harness" failure.

## Repro steps (two repros, ON and OFF, differ only in the switch; read each back with `patches`)
1. Copy `far-claims-tied-sv` steps 0-14 (patches, load, play, household autonomy off, shadow start, farstate), clock Saturday 01:00 so residents sleep (only parked Sims demote).
2. `FarSimCorrectCheck force-arm 4`, wait 90 s, `FarSimT4Check demote-arm 4`, `held expect fixed` (see `farsim-fs16-placeholder` steps 3-8).
3. homewake-arm, homewake-recloud, homewake-taken (log `farsimt4: placeholder to take`), wait for `recloud out` slicing to end (~30 s), pagein, then on/stay or off.

## Second arm (visitor lot goes out)
Left out: needs her moved to another lot and demoted there; `demote` only takes Sims on the home lot (FnrPick comment). New repro, not built.

## Remaining
Reserve nothing (no counter needed). Ops + pure-core checks/mutants, ts3fixes + ts3agent build pins, repros.json entries with regexCases, queue (gateBranch, scriptErrorsMax 0, household check), dry-run, test-audit, selftest-all, rule review, gate-check, then
`TS3_PROPAGATE=0 node tools/harness/chain.ts start <name> <abs queue> --after clouded-cvl-census-rerun9`.

## Risks
- Forced demote may give no eligible placeholder >= 310 m (hollow).
- Switch may have no visible effect in OFF if an approach wake fires: the 310 m and KNear checks cover it.

## Progress (agent 2, stopped at the context cap)
Written, NOT compiled, NOT tested: `homewake-arm/recloud/pagein/state/taken/on/stay/off` in FarReproChecks.cs (`FnrHomeWake`), verdicts `HomeWakeOn/Stay/Off` in FarReproCore.cs.

Verified in code [verified]:
- (a) `FsDistCm` = nearest of camera target, camera eye and every non-destroyed Sim of the active household (FarSimShadow.cs:400-409, 595-603); sampled once per boundary pass.
- (b) yes. T4 demote needs distance > FarCm + 50 m gap (FarSimT4Core.cs `Eligible`; FarCm = 300 m in Sunset Valley, 450 m elsewhere), so >= 350 m. `Ft4UnloadLot` turns any non-player placeholder on the lot into a take with no placeholder (`sUhWhy` = `placeholder-take`). Wake radius for it is 250 or 300 m in SV, so 310 m holds.

Left to do:
1. Compile; tests in tools/selftest/farrepro (truth table for the three verdicts, mutants).
2. tools/harness/repro.ts `walkHollow`: also treat `/far repro check: WRONG: HOLLOW: /` as hollow (`FAIL: hollow repro: ...`; keep the mutant text above it in step). Without it a hollow step reads FAIL.
3. Repros `far-homewake-on-sv` / `-off-sv` in repros.json with regexCases: far-claims-tied-sv steps 0-14 (step 3 patches plus `recloudrefusalrelease:false` in both, default is True; `unloaddesimhomewake` true/false; farstate mustMatch `wake-home=True/` or `False/`), clock Saturday hour 1; `FarSimCorrectCheck force-arm 4` waitS 90; `parked expect fixed`; speed normal; `FarSimT4Check demote-arm 4`. No `held expect fixed` (earlier takes without placeholder make it WRONG).
4. Then: until `homewake-arm` matches `^armed` (maxS 300, hollow); `recloud_free` {path Ts3Fixes.Fixes.FarReproCheck, op homewake-recloud, accept `^recloud: recloud out lot=0x[0-9A-F]{16}`, maxS 180, clearKept true}; poll `homewake-state` for ` in=0 noph=1` (ON: also `seenout=1`); `homewake-taken`; `homewake-pagein`; poll ` in=1 ` (maxS 120); ON: poll `woke=1 ` + `bodies=1` maxS 30 soft "ok", `homewake-on expect fixed`, waitS 120, `homewake-stay expect fixed`; OFF: waitS 120, `homewake-off expect fixed`.
5. ts3fixes build via `builds.ts add --lineage`, queue (gateBranch, scriptErrorsMax 0, household check), dry-run, test-audit, commit, selftest-all, mutants, ts3-rule-reviewer, gate-check, chain start `--after clouded-cvl-census-rerun9`.

