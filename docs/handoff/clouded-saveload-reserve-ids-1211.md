# Handoff: clouded save-load reserve ids (2026-12-11)

Branch `bugfix/clouded-saveload-reserve-ids-1211` off dev `feature/far-clouding-1208z-1211` @92fdc5a17, worktree
`.claude/worktrees/clouded-reserve-ids-1211`. Design source: docs/418 §9.1 (dev branch `docs/save-without-pagein-1211` @a15655fe4).
Stopped at the context cap after the code; the gate is open.

## Done (WIP commit, native only)
- Id source [verified in code]: held reader objects have no ids (`ScriptObject.ObjectId` comes from its proxy, which held objects
  lack), and a deferred lot's stream is skipped, so no bind rows exist at the hold. So the ids come from the save instead:
  `ClDeferWrite` writes one `i <lot> <count> <id>...` line per staged lot (its object vector `ClLotObjectsInto`, right after the
  save). Older builds ignore these lines (`ClParseList` cannot read `i` as hex).
- Load: `ClReadDefer` parses them (`ClParseDeferIds`; a cut line, a zero id, an unlisted or repeated lot = no ids for that row).
- Defer decision (`ClWhy`, save-load branch): `ClDeferReserveLot` reserves the lot's ids, all or nothing. A row with no complete
  id line gives why 15, and hooks not in or a full set give why 16; in both cases the lot loads whole (vanilla). The log line is
  `clouded: saveload reserve-refused no-ids= full=`.
- Op 0 (ts3fixes clears the set at world start) re-adds the ids of lots still deferred (`ClDeferReserveAll`). `ClDoneImpl` drops
  them at the page-in (`ClDeferUnreserve`).
- Bind: `ClRemapBindRows` runs before `ClBindRows` and rewrites each row's saved id through the remap pairs. A failed remap
  sets the id to 0 (no bind). An unrecorded failure (more than 256) returns -1, so the bind is skipped. The fail list is cleared
  at each page-in start (`ClPageInImpl`, `ClSlBeginImpl`).
- `CL_RES_CAP` is now 65536. The reserve hooks are on whenever Born is live: the `[Clouded] ReserveIds` ini read is removed.
- Selftest block "clouded saveload reserve" in clouded-test.h covers format/parse, a forced collision redraw, op 0 re-add,
  over-capacity refusal, row rewrite, a bind consistent against a colliding live object, and the fail overflow.

## Left (gate)
1. Native build `out-rsv1211` was running at handoff. Check `native/ts3native/build-rsv1211.log` for `clouded saveload reserve:
   PASS`. Fix any compile errors (the earlier run failed only on C4456 shadowing, since renamed).
2. Mutants: drop the `ClDeferReserveAll()` call from op 0, flip `ClResFits` `<=` to `<`, remove the fail-to-0 rewrite. Record
   them with `gate-check.ts --record-mutation native/ts3native/clouded.cpp --killed N`.
3. Register `native.clouded-reserve-ids-1211` with its sha256 in builds.json (reserve the name through tools/registry.ts).
4. Correctness queue `clouded-saveload-reserve-1211`. The harness cannot force a collision (no op draws a chosen id), so this
   is a load-check queue: save-load on SV with `Clouded.SaveLoad=1 Born=1`, save, reload. Require `defer list .* ids=[1-9]`,
   `reserve-refused no-ids=0 full=0` (or absent), no `remap-fail`, `scriptErrorsMax: 0`, household-untouched check, BP 10 min,
   `gateBranch` set. Add regexCases. Dry-run it; do NOT arm.
5. Docs: docs/370 §10.2 note, docs/418 §9.1 "built" plus a static review and a pre-mortem, docs/51 rows below, PLAN, fix-ledger.
   Run `selftest-all --changed`, then gate-check, then push with the personal-token command from the brief.

## docs/51 inferences to add
- Inventory items may be missing from the lot object vector, so they would get no reservation. The backstop is remap plus the
  bind rewrite.
- Without managed identity (`CiResOn` false), nobody drains the remap pairs. After 256 collisions in a session, remaps fail and
  those objects stay out (logged).

## Household
Deferral is community or vacant-listed only: never the active lot or a household lot (`ClDeferDecide`, `CloudedCore.Decide`). The
reserve changes only which random id a script create draws. The result is equal to vanilla for household Sims (random-equal).
