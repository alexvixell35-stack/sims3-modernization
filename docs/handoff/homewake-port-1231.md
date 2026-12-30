# homewake-port-1231 handoff

- Done: re-cloud placeholder retry merged (f2f1b3336a), unloaddesim pin updated for RtStay.
- Step 1 done (02ec298385, foldable alone): Ft4UnloadLot registers a placeholder turned take with sUhRelease.Taken for the lot being cleared; pinned in unloaddesim (failed without the fix). Other sUhNoPh sites (DirectSave load-direct, FarScene take, FarTake load hold, orphan placeholder) are not takes of a lot being cleared; FarTake confirm already registered at the take.
- Step 2 done: homewake-arm / homewake-recloud ops, verdicts, repros far-homewake-on-sv / far-homewake-off-sv and queue homewake-force-1231-ea169.json brought from bugfix/homewake-force-test-1230. The repro already had both steps. rerun24 port dropped. That branch has no gameplay-preconditions row for them.
- Open for the merger: build set and pins in the queue (every OPEN, pinReason, the version line in logRequire); the queue dry-run refuses until then. No fix-ledger or PLAN row yet. NOT RUN.
- householdexempt fails on three CloudedBornUrn.cs lines, fixed elsewhere by 7871d151b8.

## Audit fixes (stopped at the context cap)

- Point 1 done (20e357d054): FpoFDrive's kRunCancel branch now calls UhRefused; pinned in unloaddesim. Lot is pre-write and loaded there, a second call finds no takes, RtAfter only cools the lot down. unloaddesim and frozenpageout pass, ts3fixes package builds.
- Points 2, 3, 4 NOT done.
- Point 2 findings: job answer is "recloud: ... placeholder taken (retry)" (CloudedRecloud.cs:1842); "desim in flight (retry)" sits before it and RcStep retries that itself, which can cloud the lot out (must read HOLLOW). The release line uses CbLogBoth, the wake line (FarSimT4.cs:310) uses UdLog, capped at 200 lines, so log_match can miss it. log_match takes `[^]*` across lines and answers with the LAST line of the match only. Open: whether the morning wake (T4 kinds, FarSimT4.cs:298) falls inside the 300 s; without line 454 a morning wake inside the 360 s poll would read HOLLOW instead of FAIL, so check the game hour after force-arm first.
- Point 4: FarReproCore.cs, HomeWakeOn; `bodies == 0` with woke and wakes == 1 should be kHwHollow, with a farrepro selftest case.

## Point 2 done: forced final refusal job

- Repro far-homewake-refuse-sv, job homewake-refuse-1231-ea169 (third job of homewake-force-1231-ea169.json). NOT RUN.
- Forced: take (re-cloud ends "placeholder taken (retry)"), then recloud-guard:move:F cancels the second ask in its frozen phase. Verdict op homewake-release: PASS = every take known to the release and woken by it; FAIL = a take unknown to the release, lost or twinned; HOLLOW = no take, no forced refusal, or a body by another wake.
- Passed: farrepro, reprostep, unloaddesim, frozenpageout, repro-order-check, fixes-require --self-check, test-audit --at write (only unregistered-pin), ts3fixes build. preflight and queue dry-run fail on the OPEN pins only as far as shown (output was capped).
- Not checked: game run, the FAIL reading on a build without 02ec298385, whether the guard cancel fires on the home lot, mutants. Points 3 and 4 still open.

2026-12-31 test fixes: `HomeWakeOn` woken-then-parked reads HOLLOW (cf695d3903); the three jobs arm `dialog_expect` again before repros steps picker_play, secondpass, shadow start and `homewake-state` (8c83d53093). Open: the secondpass step alone can take 1500 s, longer than one 900 s window.

## Audit fixes on the refusal job (12-31, after eed1aab95a)
- Job reads `recloud-poll` (not `recloud-status`); takes still held at the first refusal = FAIL; a take released before the guard ask = HOLLOW; `UhReset` clears `sHw*`.
- `far-homewake-refuse-sv`: `secondpass` wait split 750 + 750 s with a dialog re-arm, `demote-arm 0` before the refusal step, timeoutMin 80.
- Not run in game. test-audit: unregistered-pin lines only (OPEN package set), as expected.

## Auditor's three fixes (12-31, after 320c43ddab)
- `homewake-release` judges `refused || sHwStuck >= 0` (a later re-cloud job can replace the poll answer) and prints it as `refused=`.
- All three jobs `timeoutMin` 90; jobs 1 and 2 split the second-pass wait 750 + 750 s with a dialog re-arm (first half soft).
- A take released before the guard ask reads `WRONG:` (FAIL); the refusal step's `hollow` text is removed, so its timeout reads FAIL too.
- Offline checks only, not run in game.
