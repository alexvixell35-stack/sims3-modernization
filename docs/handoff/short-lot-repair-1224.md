# Short-lot repair, option (c): handoff (2026-12-24)

Branch bugfix/short-lot-repair-1224, base 6827c814b1 (bugfix/save-pagein-first-1224). Design: main checkout game-copy/short-lot-recovery-design-1224.md (its "Bind trap check" wins). WIP, not gated, not registered, not pushed.

## Done (native/ts3native)
- Prevention: ClPageInPrep answers -8 for a deferred lot while a saved id has a script handle and no object (ClHandleLeft); one ERROR line after 5 s. Gate: g_clBesideOn (Steam on, EA 1.69 unchanged), not in load-now.
- False -24: ClLoadNowRc accepts 0 bound of 0 rows when records were skipped (g_clBesideN > 0) and the bind pass ran (g_clBindRan).
- Tests in clouded-test.h; selftest-only.cmd: "selftest ok". EA build of the DLL NOT compiled. selftest-all NOT run.

## Rodney's decisions 2026-12-24 (NOT built)
1. A lot's repair fails: refuse the save once, message names the lot; the next save goes through with the safety copy (existing refuse-once and copy path, no second one). Copy fails: that save is refused (existing rule).
2. Extra object, nothing missing: never refuse; log lot and object id. Extra plus missing counts as missing.
Unchanged: a lot still paged out, and an NPC without a Sim, keep their own refusals.

## To do
1. Step 2: SgLoaded (CloudedSaveGuard.cs) returns kRcShort for a deferred lot with RowLost > 0, only when CloudedIc.Reserve(15) == 1. Same verdict from ids in ClLoadNowImpl before ClDoneImpl. Never ship step 2 without decision 1: a kept row is "out" and SgOutRefuse refuses every save.
2. Decision 1 shape: mirror SgNoScriptRefuse/sSgKeepNoScript for a lot in sSgPartial with objects on it (leave it out of the SaveRefuse count in SgOutRefuse; refuse once; then SgKeepWrite). Also covers page lots (today: refused every time). Check what the save stage writes for a kept partial row and what the reload does with it. Notice must name the lot (today's texts give counts only).
3. Decision 2: SgPageShort's RowExtra branch and SgRefuse; needs the extra object ids (native list compare or census).
4. Repair by id: fix the missing list after the first load; a retry creates only listed ids not live anywhere; CbClearEnsure must not clear the lot's own mailbox on a deferred lot (SgOnPage knows page lots only).
5. CbPageIn: check that -8 is "later" (no failure backoff) for the new wait; load-now path.
6. Switch: no ini switch yet (brief wants one, default ON Steam): reserve via tools/registry.ts.
7. Test queue saveguard-half:<lot> for deferred lots (SgHalve runs only for sRcLots), dry-run, not armed. Managed selftests (missing repaired, second retry, no duplicates, hook not live, the four decision cases).
8. Page-lot retry post-load of skipped objects: another agent's check; do not extend that path.
