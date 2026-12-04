# Handoff: Atlas P1 route-aware page-out, s3 queue (2026-12-04)

Context limit reached; the Atlas side is done and merged, the s3 queue is not written yet.

## Done (boundless-atlas, merged to main)
- PR #48 (merge 42ebd03): `[PagedLots] RouteAware=0` (needs `[Rings] CrossGate=1`), `mods/atlas/src/RouteAware.cs` +
  `RouteAwareCore.cs`, native switch + internal call `Atlas.Native::RouteAware` (P1 group, 26 calls now). Design and
  claims: boundless-atlas docs/020 §13. Self-test `node tools/selftest/routeaware/run.ts` 40/40.
- PR #51 (merge 952b8d5): harness `Atlas.RouteAware.Drive(role, kind)` (role `npc` | `household`, kind `through` |
  `target` | `cancel`; on P1's current lot, else the auto lot, pinned so `out same` pages it) and counters
  `aroundNpc` / `aroundHousehold`. `Atlas.RouteAware.Status()` gives every counter.
- Build staged: `game-copy/atlas-routeaware2-1204` (from 952b8d5): atlas.asi sha256
  11106272448b29f6a8901f04c92059a4de359a8fe1aff3ffd290edd4657f4f20, atlas.package 6f76dfea3ac86f084a92f542670878b0641c898b6b725325d52f869496c856ee
  (pkg=28df90b4). ASI self-checks: rebase 897, p1 32, rings 48 PASS.

## To do: queue `tools/harness/queues/atlas-p1-routeaware-1204.json` on this branch
Template: `.claude/worktrees/p1-page-out-destroy-1204` queue `atlas-p1destroy-rerun4-1204.json` (job `atlas-main-smoke-on-sv`;
its repro steps wait for `Atlas.AtlasNative.Groups` and `Atlas.PagedLots.State` native+task before any P1 Start).
extraAsi ini: `PagedLots.Probe=1, FarM=250, LoaderA=1, RouteAware=1`, `Rings.CrossGate=1` (check the Rings enable key the
rings queues use), mod set with atlas.package above. Logs to require: `paged lots: RouteAware=1`, `p1 routeaware routeaware-1 on`,
`atlas:fog gate fog-1 hooks sim in`. Forbid: `a Sim is routing within`, `p1 routeaware FAULT`, `REFUSED by the route manager`,
`still routes through a marked lot`, `no way around ... household=1` with replan FAILED, `scriptErrorsMax: 0`.
Jobs (Sunset Valley, Baseline-SV), each via `reflect_call` of `Atlas.RouteAware.Drive` + `Atlas.PagedLots.Start/State`:
1. npc-through running: Drive(npc, through); wait 3 s; `out same`; `drop`; expect `marked unroutable`, Status `replansNpc>=1`,
   then Drive(npc, through) again: `aroundNpc>=1`; `in`, `verify`; `routable again (paged in`.
2. target defer then complete: Drive(npc, target); `out same` (Start, poll State); expect `page-out deferred: a route targets
   the lot`; Drive(npc, cancel) after ~5 s; out PASS; Status `deferrals>=1`, `deferGiveUps 0`; `drop`, `in`.
3. target of a paged-out lot: `out auto`, `drop`; Drive(npc, target); expect `mark ignored for this route` or `only way`, then
   `route-aware priority page-in` with `p1: RESULT PASS loadA`; Status `priorityIn>=1`.
4. household target: Drive(household, target); `out same` -> deferred, then refused only by `nearer than 250 m to a household
   Sim` or still deferring; the lot is never dropped (allow that one REFUSED regex, regexCases for it).
5. household through: `out auto`, `drop`; Drive(household, through); Status `aroundHousehold>=1`, `noWayHousehold 0`;
   the Sim's Go Here completes (sim_where near the target); `in`.
Dry-run must give 0 WARN; do not start. Commit `🔧`/`✅` with `Assisted with AI` + the Claude-Session line, PLAN.md row.

## Unproven (the queue decides)
docs/020 §13 claims 13.3 (routes plan around the footprint), 13.4 (lot id as discourage key), 13.5 (ignore-for-route covers
the discourage footprint), 13.6 (blocker id is our handle), 13.8 (not saved). Household edge wait is the crossing gate's
(top priority at 10 s, vanilla route at 30 s): Rodney asked for at most 10 s; not changed here (decision).
