# Handoff: merge/fold-next-1213 (2026-12-13)

Base d55816192 (`merge/fold-int1212e-1213`). **Code sha: ceacc43848927362fce5d23e0bf7e72ba093dd5f**, compiled for EA 1.69 and Steam 1.67. Later commits here are docs only. NOT RUN in the game.

## In
| branch | sha |
|---|---|
| bugfix/triage-bigpark-alarm-1213 | 6acd363b2 |
| bugfix/far-belongings-1213 | 37c48cbde |
| bugfix/rcauto-error-1213 | fe8dd74fd |
| bugfix/save-step-1213 (product fix only) | e61bd2efb |
| bugfix/stuck-loading-1213 (`kPlayWaitGuard` OFF, wait lines on) | e5acb871d |
| bugfix/named-warp-hold-1213 | 6cf0675bb |

`kDesimRefs`, `kDesimSitKeep`, `kEventCrowd`, `kCloudedDesimReturn` are ON. Conflict: docs/registry.md only (counters 9370-9373 and 9374-9376 both kept, next free 9377).
Fixed here: `BelongingsHandlers.cs` usings (ts3agent did not compile, from far-belongings); `playwaitguard` in the agent's switch list (from stuck-loading); pins of desimrefs and householdexempt (from far-belongings).
Commit 6d6d5288c (the named-warp merge) has a wrong message by mistake (text of the worktree's `.git` file, no trailer); it is pushed and was not rewritten.

## Not in
born-double-mailbox-1213, dive-lots-cloud-1213, save-rescue-1213; the later harness commits of save-step-1213; later commits of fold-int1212e-1213 (none at 23:37 PHT).

## Proven (offline)
- ts3fixes (with the far-on.json switches) and ts3agent compile for both editions at the code sha; refs-resolve-check on Ts3Fixes.dll and Ts3Agent.dll 0 / 0 / 0 / 0 for both. Ts3AgentPlugin.dll shows 5 unresolved names, all types of our own loader (Ts3Agent.Args and so on).
- Native asi compiled for both editions; `selftest.exe --clouded` passes.
- Pass: modguard, belongings (21/21), recloudtrigger, desimrefs, errortrapcloud, playwait, householdexempt (87/87), cloudinggates, namedwarphold, epcensus, frozenpageout, rhcloud, unloaddesim, directsave, keepkinds, cloudedcarry, faron, hook-sites, swap-stack-audit, registry, fix-repro-check.

## Not proven
- The full native selftest passed on the fourth run at ceacc4384 ("selftest ok"). The three earlier runs (idle priority beside the game) stopped at different timing checks (`cen[2] < 250.0`, `g0wHoldMaxUs < 250000`, `rwTimeouts > 0`), one at its 900 s limit: timing limits, probably machine load [inferred]. The `native/` tree is byte-identical to 46d8d82f4 (tree 21ec865f), where it passed on both.
- selftest-all, gate, mutation records: not run.

## Left
1. Set `fold-next-1213-ea169`: built, NOT parked and NOT registered. Files in this worktree: `build/foldnext-ea169/ts3fixes-on.package` (far-on.json), `build/foldnext-ea169/ts3agent.package`, `native/ts3native/out-ea169/ts3native-ea169.asi`, ini `ts3native-ea169-rc.ini` in the same folder. The ini still needs [Far] Surface=1, [Clouded] KeepObjects=1, RecloudKeep=1. Copy to game-copy under the set name, then `node tools/builds.ts add` and `check` (recipe: cand-1212e-ea-1213.md, steps 4 and 6).
2. Night queue `tools/harness/queues/night-fold-next-1213-ea.json`: NOT written. Sources: far-smoke-1212-far-sim-1213-ea169 (smoke), far-belongings-1213-ea169 (check first: no save, no travel), clouded-guard-tombstone-1213, integration-1212e-recloud-auto, integration-1212e-sweep, far-liveness-f2-1213, desim-return and event-crowds -far-sim-1213-ea169. No queue for the named-warp hold or the BigPark census was found by name. No save and no travel (the double mailbox fix is not in); window = step waits plus 2 minutes; no stopQueueOnFail; regex cases, dry run, estimate; ai-pause-pct 101 in this worktree's probe-out/queue.
3. `agent-merge.cjs finish` per branch: not run, the worktrees may still be in use.
