# 1029 rc1219 A2: re-cloud census differences (OL / France / ip houseboat)

Branch `bugfix/rc1219-recloud-census`. Cause chain, fixes, build and queues: `docs/handoff/rc1219-recloud-census.md` (passes 2-4). Built, selftests `modguard` and `recloud` green, NOT RUN in game.

Fixes: (1) `ModGuard.MgDestroy` lets an owner's `Dispose` cascade destroy its census kids (seed, soil) with vanilla result and no tombstone (`ModGuardCore.OwnCascade`), so a paged-in plant keeps its Seed. (2) `RecloudCore.TokenSource` plus `sRcTokPruned`: the paged lot's own ids stay resolvable in the token map (ip `unresolved=280|448`).

## Pre-mortem
1. The cascade rule hides a real EA destroy: it needs the id noted as a kid in the drop census AND an owner Dispose on the stack, else the tombstone path is unchanged.
2. A pruned token resolves to a wrong object: ids are read-only lookups of census-named objects, a miss still counts unresolved.
3. Merge: A2, C2 and U1 all edit `RecloudCore.cs`; three-way merge, never take a side.
4. Household and selected Sims: no Sim is teleported, faked or saved differently; only object destroy bookkeeping.

## Static review
Destroy queue drains at the next script tick, after the slice leaves `sMgOwn` (docs/51 I-631-16), so the guard keys on the census, not the slice. Mutants: ModGuardCore.cs 67 killed 0 survived, RecloudCore.cs 187 killed 0 survived.

## rc1219 fold2 hollow triage (2026-12-18, bugfix/rc1219-fold2-hollow-1218)
Pre-mortem: `RcRankNpc` (recloud-npc pick) skipping a lot because `UdKeepers` says a Sim stays there could leave no pick on a world where every lot has a keeper; then the step reports N/A as before (hollow, not a wrong result). The skip only narrows a test pick and never teleports, fakes or saves; household and selected Sims are not touched.
Static review: the new line sits after `RcWouldRefuse` in the same try block, same `UdOn()` gate as the ClearArea path it mirrors; the pick refused 3x on "a household lives here (desim kept: keep ...)" before. Repro-side changes (clouded-born-bp retryOn "(retry)", save-mbx-npchome-sv held>=6 then listed>=1, sameMaxS guard) are harness only. Not run in game: rerun queues rc1219-{U1-lotlimit,B-bp,B-bpfar}-rerun1-1218.
