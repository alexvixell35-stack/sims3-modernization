# claims-tied r15 (2026-12-23)
## Verified (native log order + code)
Thornton Wolff, home 0x6C11001ADE9027C0: `sliced-pagein: begin` / `done` (born row gone) -> `far-wake-home` -> golive -> `clouded-arrive: loading ... action=far-next-tick` -> `far-take reason=6` (CloudedArrive kCaFarReason: arrival on a not-yet-loaded lot) -> `sliced-pagein: activated` -> `recloud in` (census equal) -> `far-held`. No later `recloud out`. Home was IN at the check: mod fault.
Cause: unloaddesimhomewake (FarSimT4.cs) tested only CbIndex, which reads "in" while the sliced page-in still runs. Retaken from own home: no sUhFrom, home never goes out again, held for good.
## Fix
FarSimT4.cs: home wake and refusal-release wake use `UnloadDesimCore.HomeNotIn(CbIndex >= 0, SpiLoading)`. Offline cases in UnloadDesimTest.cs. Same switches. No new counter.
## Not done
- Ledger diff line (home out / no placeholder / hold reason / age): needs a mod read-back + npc-ledger.ts. No acceptance change wanted (home was in).
- Rerun queue: copy far-claims-tied-rerun16-1222.json as rerun17, new fixesPackage build of this branch + its version pins, dry-run, test-audit.
- Audit only partial. Record makers: UhHoldAtLoad, UhTick held, DirectSave kHoldFar, FarSimT4 placeholder-to-take and orphan-placeholder. Inferred gaps, not proven: (a) DirectSave kHoldFar or placeholder takes where the home stays in, or a visitor's home stays in (no sUhFrom): only an approach wakes them; (b) any other arrival take from a paging-in own home that is loaded before the take confirms (sUhHomeOut never set; a take-time flag is forbidden by the rerun12 source-shape check). Destroy sites (FadeOut/Destroy) not walked one by one.
- Mod not built. In-game unproven.

## Follow-up 1 (review + gap)
- Wait review [verified in code]: queued-only requests are not SpiLoading; cancel and a failed page-in leave the born row (home out, next page-in retries); save / travel / mode flush activates all (SpiFlushAll); CbFinish activates on every check end; quit resets all. The wake is level-triggered each frame, so it is retried.
- Gap real [verified in code], closed: load holds (UhHoldAtLoad, DirectSave kHoldFar), orphan placeholders and takes made while the home was not in are marked "was out" (UhHomeOutAtHold); a placeholder take off its home is a visitor take; no wake while a re-cloud job clears the home. Log: far-wake-home gets " at-hold". Counter: the existing kUhWakeHome. Own-home unload takes keep the loop guard.
- Selftest tools/selftest/unloaddesim/run.ts ok.
- NOT done: mod build + builds.json pin, destroy-site list, ledger diff line, mods/ts3fixes/README or docs line, propagate.ts add, rerun17 queue + dry-run + test-audit, check of other lanes for the faulty wake code.

## Follow-up 2 (build + queue)
- WIP did not compile (duplicate UhHomeOutAtHold, UD alias): fixed. Pins: ts3fixes + ts3agent `claims-tied-fix-1223b-ea169`; queue far-claims-tied-rerun17-1223 (gateBranch this branch, gateWaived removed). Dry run 0 fail / 3 warn, test-audit no J lines. No slot, no chain.
- Ledger diff line: `[no placeholder, held why=.. age-min=.. home-out=0/1 noph=0/1]`, read by FarHoldState. Text only.
- Pacing [verified in code]: home wakes use the KNear gate (T4.NearMay, kNearGapUs 1 s): at most 1 Sim starts per real second, shared with approach wakes; N load holds drain in about N s. Scope/age/invalid wakes are not gated.
- Destroy sites [grep, not walked for hold state]: FarSimT4.cs:113 (Forget placeholder), :362 (demote s.Destroy, records at Held), :371 (placeholder rematerialize/destroy), :409 (placeholder to take, record kept, why=placeholder-take); FarTake.cs:196 and UnloadDesim.cs:198 (FadeOut of taken Sim); UnloadDesim.cs:315 is an inventory item.
- Open: gate (selftest-all, gate-check) by merger; in-game unproven; other lanes not checked for the old wake code.

## Gate slot claimstied1 STOPPED (12-23)
Fixed: docs (docs/405 §33, PLAN, ledger), save-matrix queue save-matrix-claims-tied-1223 (dry run ran, audit NOT confirmed). Not done: csc retry 5d4ef2b8c (cherry-pick conflicts in tools/selftest/csc-shim.ts, aborted), interaction-sweep-report self-check, gate audit (`test-audit.ts --at gate`), slot claimstied2 (copy claimstied1-all.cjs: new SHA, predecessors all live slots incl. routesavefix2, rerun17 before the matrix in QS), read-only check of the other lanes.
