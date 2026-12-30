# Handoff: far-rh L1 completion (feature/far-rh-l1-1210, 2026-12-10)

Branched from dev/feature/far-career-step-1210 (eade06bae) + docs/far-rh-census-1210 merged (24ba28b88; 406 / ledger / index conflicts resolved: §8.8 and §9 both kept, ledger §783, §798, §799 added (§784/§785 renumbered at fold 1208x2)). Stopped at the context cap; WIP commit.

## Done (built, NOT RUN)
- `mods/ts3fixes/src/FarCareerL1Core.cs` (rules) + `FarCareerL1.cs` (game side), switch `farrhl1` (`kFarRhL1`, default OFF). Reuses the far career step: `FcL1Strip` after its work-day strip in `FcTryDetach`, `FcL1Rearm` after its `OnSetupWorkDayAlarms` in `FcReattach` (and `(…, false)` on the job-gone path), `FcL1Reset` in `FcReset`. Four lines in FarCareer.cs.
- Strip (switch on, same gates + must-be-0 belt via `FcPlayer` / active household): ProSports five game-day alarms, demotion alarm (imminent flag kept), carpools via EA `RemoveCarpool`.
- Re-arm (not switch-gated, restores what was stripped): game days as ProSports.SetLevel (only none armed + Sim), demotion via EA `AddDemotionAlarm` while still imminent, carpool via `ScheduleCarpool(false)` under Career.OnStartup condition, go-to-work one-shot via EA's two-hours-before handler when 0 < h < 2 before a work-day start (switch-gated). Each removes a live handle of its kind first.
- Harness op `Ts3Fixes.Fixes.FarRhL1Check` `state|pick|strip|rearm` (pick prefers a ProSports far worker and sets the step's `sFcPick`, so its `golive` / `back` / `household` ops work).
- Counters 6224-6231 reserved (`fixes-6224`), registry row added. Ledger §789 reserved (`ledger-789`), NOT written.
- Selftest `tools/selftest/farrhl1` (47 rules, shape 14/14, mutants 27/27 killed), added to selftest-all. Package built (`build/ts3fixes.package`, refs-resolve-check 0 unresolved) but NOT registered.

## Left
1. Merge the latest dev/feature/far-career-step-1210 tip again (its worktree had uncommitted FarCareer.cs edits).
2. Rebuild, register: `node tools/builds.ts add build/ts3fixes.package --name ts3fixes.far-rh-l1-1210 --commit <c>`.
3. Repro `farrhl1-sv` in repros.json: copy `farcareer-bp` with SunsetValley world, `patches` + `"farrhl1": true`, step 18 -> `FarRhL1Check pick`, add `strip` after it, skip `age`, `rearm` after `back`, `state` at end; regexCases for every regex. Queue file + dry-run (don't start).
4. docs/406 §9.6 (as built, pre-mortem, static review note), ledger §789 ([inferred]: go-to-work window rule; boo broadcaster not restored = vanilla load state; ProSports game-day reattach between 12:00 and 17:00 misses the early warning that day), PLAN line, index line.
5. `selftest-all --changed`, one full locked run, native selftest; commit, push dev with the personal-token helper.

Risks: ProSports game-day push missed if reattach falls after the hour-before alarm on a game day; demotion re-armed with a full 48 h window (plausible).

## Status 12-10 (final, commit after 8c3d99d92)
Done: farrhl1 ON, demotion time left, ProSports push, repro farrhl1-sv, queue far-rh-l1-1210 (dry-run clean), docs 406 §9.6, ledger §789, PLAN, build ts3fixes.far-rh-l1-1210 registered. Career-step dev tip still eade06bae (nothing to merge). `selftest-all --changed` does not exist on this branch (not merged yet): full run only.
Full selftest-all (923 s): 508 PASS, 3 FAIL, 0 TIMEOUT. Native compile gate ok (578 ok); separate native selftest NOT run.
FAIL lines:
- tools/harness/fix-repro-check.ts: `farcareer` and `farrhl1`: ts3fixes switch missing from the agent's names list (PatchHandlers.cs). MINE TO FIX NEXT: add both names to the agent's PatchHandlers.cs, rebuild the agent package, else the `patches` step with farcareer/farrhl1 cannot set them.
- tools/harness/interaction-sweep-report.ts --self-check, tools/swap-stack-audit.ts --self-check: not touched by this lane (likely pre-existing; check on master).

## Status 12-10 (second pass: merge + job op)
- Merged career-step dev tip f39a65d4b (conflicts: PLAN, builds.json, repros.json; both kept). `farrhl1` added to the agent names list; agent registered `ts3agent.package.far-rh-l1-1210`; ts3fixes `ts3fixes.far-rh-l1-1210` rebuilt (job op, `Fixes.Bind` for the game-day alarm callbacks) and re-registered. Both queues (far-rh-l1-1210, far-career-step-1210) repinned to that agent; far-career-step-1210 also to that ts3fixes (it carries the `job` op the repro now uses; it also carries farrhl1, which its repro leaves at its own patches value).
- Test tooling `FarCareerCheck job <ProSports|any|OccupationName>` (run with reflect_call_async) + `job-result`: gives one far (held, no Sim) human teen-or-above NPC with a home and no job the career; refuses household, selectable, unknown-scope (`FcPlayer`). Used in `farcareer-bp` (any) and `farrhl1-sv` (ProSports). The pick step keeps its clear fail line when no eligible far NPC exists. [inferred] AcquireOccupation on a far description works without a Sim (same call as the roommate-job fix); not run.
- selftest FAILs: interaction-sweep-report (farrhl1-sv sat after the sweep-* block) and swap-stack-audit (Delegate.CreateDelegate in FarCareerL1.cs) were MINE, not pre-existing; both fixed. fix-repro-check farcareer/farrhl1 names fixed by the agent names list.
- Native build + selftest ok.

## Status 12-10 (third pass: creation hand-back, docs/406 §9.7, WIP, context cap hit)
Done (NOT built, NOT selftested):
- `FarCareerCore.cs`: `AHanded` ("handback"), `ReattachRule(..., handed)` overload, `Rec.Handed`, `CreationRule` (HNone/HBack/HMust0), `SetupNeeded(endArmed)`, `Runners(ea, recorded, handed)`.
- `FarCareer.cs`: `FcOnCreation` (settle close to the creation hour, mark handed, sFcDue), `ApplyFarCareerCreation` (installs the shared hook with kFarCareer), FcReattach skips settle for handed and skips `OnSetupWorkDayAlarms` when EA's end handle is armed (counts kept); counters 6242-6244 (reserved `fixes-6242`: handbacks, playerNoop, kept; registry row still says "reserved", fill it in); harness modes `create` / `create-result` / `one`.
- `CloudedRhGate.cs`: `RhGateCreateInstall()` shared, `RhGateSimHook.CreateHook` calls `FcOnCreation`. `Fixes.cs`: `ApplyFarCareerCreation()` before `ApplyCloudedRabbitHoleHousehold()`.
- repros.json `farrhl1-sv`: steps job Business, create, create-result, one (until) before household + 3 regexCases; `why=live` regexes now `why=(handback|live)` (FS-16 go-live also passes Sim.OnCreation); farcareer state regexes accept the new tail.
Left (next agent):
1. Selftest: tools/selftest/farcareer FarCareerTest.cs rules for CreationRule / SetupNeeded / Runners / ReattachRule handed, one case per caller class C1-C12 (class a/d: no record -> HNone + playerNoop; b/c: HBack, Runners 1; C12 SafeStore second OnLoadFixup: EA set idempotent, SetupNeeded false); mutants in run.ts; shape pins (the `re-arm` regex at run.ts must change to the SetupNeeded line; add hook + install pins); counters row in docs/registry.md.
2. docs/406 §9.7: pre-mortem + static review of the hand-back; ledger entry (reserve via tools/registry.ts), PLAN.md line.
3. Build ts3fixes, `node tools/builds.ts add build/ts3fixes.package --name ts3fixes.far-rh-l1-1210 --commit <c>`, repin queue, dry-run queue far-rh-l1-1210 (and far-career-step-1210), native selftest, selftest-all (no --changed on this branch), commit, push dev.

## Status 12-10 (fourth pass: pay deferred to the next frame, context cap)
Done: WIP pushed to dev; master merged (selftest `--changed` + lock + hook fix); decision on pre-mortem 8 built (docs/406 §9.8, ledger §794, registry 6242-6244 filled, PLAN, index): creation computes the due only, next frame applies pay / performance / levels / re-arm once the Sim is set up (30-frame bound then anyway + log; Sim gone = no pay, log). Selftest farcareer 85 rules (C1-C12), shape 25/25, mutants 41/41, coverage 27/27; farrhl1 16/16, 39/39. Build `ts3fixes.far-rh-l1-1210c` (sha256 dee5d699...edfa, commit ab870b6a3) registered, staged as game-copy/ts3fixes.package.far-rh-l1-1210c; both queues repinned, dry-run clean (90/89 ok). Agent source unchanged: `ts3agent.package.far-rh-l1-1210` (950a6ac6...) kept.
Left (next agent):
1. Native selftest: from a cmd shell in native/ts3native run `build.cmd <worktree>\build\native-st` (the Git Bash `cmd //c "build.cmd ..."` call did not find build.cmd; use PowerShell with the cwd set or the full path).
2. `node tools/selftest-all.ts --changed`, then one full locked run (a game job was running at 12-10 ~17:00: vanilla.ts fails while it runs; selftest.cpp timing may flake, rerun once).
3. Push dev with the token helper.

## Status 12-10 (fifth pass: docs/409 fixes)
Done: docs/player-options-catchup-1210 and feature/gate-check-1210 merged in; holiday paid day off (docs/406 §9.9) and free-will stand-down (docs/409 Status), docs/407 rule 4, build ts3fixes.far-rh-l1-1210d, both queues repinned and dry-run clean, native selftest ok, selftest-all --changed then full locked run 514 PASS 0 FAIL. Left: game repros (holiday on a work day; free will off for all Sims) not queued; game never run.

## Status 12-10 (sixth pass: two game repros + selftest-lock fix)
Done: FarRhEaCheck.cs, build ts3fixes.far-rh-l1-1210e (staged game-copy/ts3fixes.package.far-rh-l1-1210e), repros farrhl1-holiday-sv / farrhl1-freewill-sv, queue far-rh-l1-1210 now 3 jobs (dry-run ok, 2 runtime-joined-format warns). selftest-lock: a live-pid lock older than 2 h (recycled pid / hung holder) is taken over; the wait line now names the pid. Game never run.

12-10f: holiday pay = EA GetPayForPto, no SalaryMultiplier (Job.PtoPay); build ts3fixes.far-rh-l1-1210f (staged game-copy/ts3fixes.package.far-rh-l1-1210f); both queues repinned and dry-run clean. Game never run.
