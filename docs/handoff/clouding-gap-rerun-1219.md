# Clouding gap chain, Lenovo EA 1.69: triage and rerun (2026-12-19)

Chain `clouding-gap-lenovo-1219` @77911fae3, kit rc1219d. All six jobs loaded the game and ran; none was refused. The chain took about 40 min against 315 min of limits because five jobs stopped at a failed step (4.8 to 8.4 min each) and gap2-epvenue ended after its fixed 90 s wait. Limits are ceilings, not expected times.

Read back: triage-pack `readback: ok` in all six (asi rc1219d-fold-1219-ea169, ts3native 0.36.370-rc1219n); the chain log names agent 0d3dd597e5da before every job.

| job | verdict | deciding line |
|---|---|---|
| gap2-destroy-gate | HOLLOW (harness) | `setup_sims: pass near or x/z`; no `src=ourdestroy` line |
| gap2-epvenue | FAIL, our bug | `ep-venue recloud lot=0x7D6F001A00D62480 stays in: answer lost to recloud:0x6C11001D738A2AE0` |
| gap2-festival | HOLLOW | `recloud refused lot=0x7D6F001A00D62480: a Sim a running situation names routes to the lot: sim=Xander Clavell`, unchanged 97 s |
| gap2-claims-tied | HOLLOW | `lots kept +0 (pregnant:2,... romance:0 ...)` for Erin Kennedy |
| gap2-owned-hold | FAIL, harness; the checked behaviour was right | `before=ok after=object 6C110021167D45C0: owned by a household lot (TrashcanOutside) restored=ok` |
| gap2-far-away | HOLLOW | `liveaway: state on=0 ... away takes=0 claims=0` at `away expect broken` |

A grep of the six ts3native logs for `household-touched`, `clouded: native fault` and `ScriptError` gave 0. Every job reached its last or failed step in a live game. ScriptError files on disk, unknown new errors and the selected-Sim scope were not checked separately.

## Causes

- destroy-gate: step 13 passes only `lot: home`; the agent handler (ReproHandlers.cs) needs `near` or x/z. Fixed with `near: Mailbox` in the three repros that share the step. The queue also forbade `none in world`, which docs/370 calls normal for Sunset Valley; now only `unknown` is forbidden.
- owned-hold: the step regex lacked the type name in brackets that the code prints. Fixed.
- epvenue: `EvrStep` (CloudedBorn.cs) lets its lot go after its answer was lost twice to another job in the single `sRcJob` slot. The first tries were refused for routes (Stiles McGraw, Justine Keaton). The log then shows born-second-pass re-clouding other lots. Inferred: second-pass took the slot between two polls. Proposed fix, not built: born-second-pass waits while `sEvrRunning != 0` or `sEvrQueue` is not empty, and a lost answer requeues the lot until the existing retry limit. The queue's `none in world` forbid is wrong here as well.
- festival: the re-cloud refusal is the guard working. Not checked why that Sim's situation never ends. Forced repro: move NPCs off the festival lot and end their situations (NPCs only) before `recloud-kind:festival`, then poll. No vanilla comparison was possible: the job stopped at its first re-cloud, so there is no festival-state sequence to compare.
- claims-tied: no romance claim existed at the check, so the tied path was not reached. Not checked which setup step failed to make it. Forced repro: set the romance with a household Sim, read it back, then unload.
- far-away: the control arm (switch off) saw no Sim taken away, so there was nothing to bring back. Not checked why. Forced repro: require `away takes>=3` before the `away expect broken` check.

## Rerun

`tools/harness/queues/clouding-gap-lenovo-rerun1-1219.json`: gap2-destroy-gate and gap2-owned-hold. The other four would fail the same way until the items above are done, so they are left out.

Gate: no `gateWaived` (the waiver covered one run). It needs `node tools/selftest-all.ts` with 0 FAIL on this branch and the mutation records the first run had waived, or a new waiver from Rodney.

## Open

- selftest-all has not finished on this branch.
- `bugfix/agent-package-pin-1219` @f255df74c is merged here.
- Searching PR #3 and other branches for existing fixes was not completed.
- clouded-native-defer-sv and clouded-destroy-gate-sv got the same step fix and have not run either.
