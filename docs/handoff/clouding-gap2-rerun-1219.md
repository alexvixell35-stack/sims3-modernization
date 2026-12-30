# Clouding gap2 rerun branch (2026-12-19) - WIP, stopped for a laptop restart

Branch `test/clouding-gap2-rerun-1219`, worktree `C:\ts3wt\clouding-gap2-rerun-1219`, cut from `bugfix/clouding-gap2-recloud-1219` @42d926589, merged `bugfix/clouding-gap2-hollow-1219` @24fc3c657 (no conflicts; repros.json text merge). Harness only, no rebuild.

## Done
- `recloud-free.ts`: also handles `a tied Sim uses T: Name (retry)` (the destroy-gate refusal, TrashcanIndoorWithLid / Justine Keaton): cancel the queue, ask again, never for household or unknown Sims. Self-check cases added, `--self-check` OK.
- `clouded-destroy-gate-run-sv`: choose step keeps `{{homeLot}}`; the home re-cloud step is now `recloud_free` (op `recloud:{{homeLot}}`). The other two re-cloud steps of that repro stay one-shot.
- Queues: `tools/harness/queues/clouding-gap2-rerun-1219.json` (epvenue, destroy-gate, festival, festival-vanilla, claims-tied, far-away; regexCases union; gateBranch = this branch); `save-matrix-recloud-slot-rerun1-1219.json` gateBranch repinned. Same EA pins clouding-combined-1219-ea169.
- far-away E3: raw line `ts3fixes: recloud: guard act=flush entry=E3 by=ea phase=D lot=0x6C11001AE960E9F0` -> by=ea, not our bug (EA caller; not named in the line).

## Open (not run)
- Dry runs of both queues (started, killed by the restart): `node tools/harness/queue.ts <q> --dry-run`.
- Unconfirmed: `keep` path `homeId` of the npc_home_recloud choose answer (read from ReproHandlers.cs: key `homeId`).
- Other selftests: `node tools/harness/repro.ts` repro-loop / reprostep / queue-wiring-selftest, fixes-require; repros.json parse check.
- builds.json: no new row added; pinned rows are inherited from combined (commit 095013f7d is an ancestor). If the gate refuses, add a note row for this branch.
- Chain script, autoshare, selftest-all, gate: not written/run.

## Next
1. dry-run both queues, run the focused selftests above.
2. `node tools/harness/gate-check.ts --branch test/clouding-gap2-rerun-1219` (after the slot is free), selftest-all.
3. Write `probe-out/queue/chain-gap2-rerun.sh` like the other chains; start only on Rodney's go.

## 12-19 save-matrix-recloud-slot triage (agent, stopped at the context cap)
Source: `C:\ts3wt\clouding-combined-1219\probe-out\queue\save-matrix-recloud-slot-1219-ea-2026-12-19*`.
- Job 3 `sv-savecomplete-recloud-slot`, hollow: step 15 was a one-shot `reflect_call recloud` + until; answer `recloud refused lot=0x6C11001BA64BDAF0: a Sim a running situation names routes to the lot: sim=Monika Morris route=near (retry)` for 116 s. `recloud-free.ts` already clears that refusal (ROUTES regex + `desimrefs: kept sim=Monika Morris situation=VisitSituation lot=0x6C11001D738A2AE0` in the same log) — no code change needed. Fixed: step 15 of `clouded-savecomplete-sv` is now `recloud_free` (op `recloud`, accept `recloud out ... objects=[1-9]`, maxS 120, soft). The job's logRequire `save-report: ... carried/pagedin>=1` is the "lot out at the save" check. Job added to `save-matrix-recloud-slot-rerun1-1219.json` (rerunOf set); dry run exit 0.
- Job 3 also FAILED for real: `save-guard: lot=0x0908001FDB5CDC40 doubled=11 beside=2` (Ingredient objects), 3 lines, never-allowed. Not hollow, not triaged yet: needs an Opus triage (our save-guard / carry path until proven).
- Job 1 `sv-savematrix-recloud-slot`, hollow: `run.matrix` has no pre-steps; no `recloud out` line in the whole log, every `save-report: kind=save carried=0 pagedin=0` (17x). Job 2 (bp) passed only because a stone weather re-cloud took one lot out by chance (`save-report ... pagedin=1 ... 0xF5900033BA9E8C60:save`). TODO: give save-matrix.ts an option `--recloud-first <op>` (calls `recloudFree` from recloud-free.ts with save-matrix's `ag`, set_speed normal first, exit 1 on hollow) before the first case; add it to jobs 1 and 2 `run.matrix`, then add both jobs to rerun1. Matrix `ag` is at save-matrix.ts:344, first case setup near :1093 (`scriptOn('at start')`).
- Jobs 4-5 (`clouded-save-during-pageout-sv`, `clouded-travel-during-pageout-sv`): their re-cloud is the quithold drop of a vacated lot (`recloud-quitstate ... hold=1`), not a refusable full re-cloud; their logRequire `recloud: sliced ... flushed-by=save|travel` already proves it was in flight at the save. Left unchanged, not yet added to rerun1 (add as-is). Job 6 epvenue already in rerun1.
- `queue-wiring-selftest.ts --self-check` fails at HEAD too (pre-existing, not this change): `mutation: a grouped job that reloads with a snapshot held runs fresh (not grouped)` (g-clouded-native-defer-sv). recloud-free and save-matrix self-checks OK.

## 12-19 agent: recloud-first, rerun1 queue, wiring selftest (done, not run)
- `save-matrix.ts --recloud-first`: after the autopilot setup, before the first case: set_speed normal, `recloudFirst()` = `recloudFree` (op `recloud`, accept `recloud out ... objects>=1`, maxS 120). Answer `recloud-first: PASS <line>` or `FAIL: hollow repro: recloud-first: <why>` + pause + exit 1 (verdict.ts HOLLOW). Self-check: lot out, objects=0, household refusal, tied household / unknown scope (no cancel). `--self-check` OK, recloud-free OK.
- `save-matrix-recloud-slot-rerun1-1219.json`: 6 jobs: sv/bp-savematrix-recloud-slot (`run.matrix: ["--recloud-first"]`, rerunOf set), sv-savecomplete-recloud-slot, sv-save-in-recloud-slot and sv-travel-in-recloud-slot (as the source queue), sv-save-epvenue-pending-slot. Dry run exit 0. The reload-check restarts of the release-mode matrix do not get --recloud-first (not needed: the lot-out check is the first half).
- queue-wiring-selftest cause: `clouded-native-defer-sv` step 0 gained an until `progress` key, so its prefix key differed from rewind-s1/s2 and it was never grouped (no "not grouped" line). Fix: `queue-rewind.ts` stepKey drops `progress` (read-only stall watch) as it drops `note`. queue-rewind and queue-wiring self-checks OK.
- Not run: selftest-all (slot held by another agent), gate.

## 12-19 agent: save-guard fix merged, set clouding-gap2-rerun-1219-ea169 (built, not run)
- Merged `bugfix/save-guard-doubled-1219` @b1071e9ce (SgDoubled drops the born census's random objects, i.e. plant fruit regrown with new ids at a page-in; log-only check, no Sim or save change). Fix-ledger row added (kind game, scope all).
- Build: `TS3_REF_DIR=<main checkout>/game-copy/assemblies-ea169 node tools/setup/build-fixes.ts --tag clouding-gap2-rerun-1219-ea169` from the merge commit; refs-resolve-check 0 unresolved. Tuning equals the combined row (only the tag differs).

| file in `game-copy` | sha256 |
|---|---|
| `ts3fixes.package.clouding-gap2-rerun-1219-ea169` | `4c907d69815f3df3b5d8aa35227c11419724b0e044f38fe4b02fb2dce9d12e1f` (tuning 6a9fe8ae9720) |
| `ts3agent.package.clouding-gap2-rerun-1219-ea169` | `c5d049a14f8698b3dcdb5077686cc4ac50354437b2250dcd6278729f1d3c2ac9` (same bytes as combined, no agent change) |

asi and ini stay `rc1219d-fold-1219-ea169` (no native change); the read-back `ts3native 0.36.370-rc1219n` is unchanged, so no regex or regexCase change was needed.
- Repinned: `clouding-gap2-rerun-1219.json` and `save-matrix-recloud-slot-rerun1-1219.json` (agentPackage + every fixesPackage, pinReason/note). Dry runs exit 0, 0 fail (warnings: festival 6, claims-tied 3, far-away 1, as on combined).
- Selftests: saveguard 254/254 + shape 27, save-matrix, recloud-free, queue-wiring-selftest, builds: all OK. Not run: selftest-all (slot held), gate.

### Start (after gate-check passes on this head; no game, no other queue running)
```
cd C:/ts3wt/clouding-gap2-rerun-1219
node tools/harness/gate-check.ts --branch test/clouding-gap2-rerun-1219
TS3_PROPAGATE=0 node tools/harness/chain.ts start clouding-gap2-rerun-1219 tools/harness/queues/clouding-gap2-rerun-1219.json tools/harness/queues/save-matrix-recloud-slot-rerun1-1219.json
```
Both queues name `gateBranch` `test/clouding-gap2-rerun-1219`: queue.ts refuses to start without a gate pass covering the pinned files. `TS3_PROPAGATE=0` keeps chain.ts from touching the pins.
