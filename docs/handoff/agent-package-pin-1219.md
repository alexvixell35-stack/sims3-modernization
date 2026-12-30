# Handoff: agent-package-pin-1219 (2026-12-19)

Branch `bugfix/agent-package-pin-1219`, base `merge/rc1219d-prep-1219` @bc42f52eb, reviewed head f255df74c.
State: code, docs and static review done (docs/TESTING.md "Agent pin"). Not gated yet: `selftest-all.ts`, then `gate-check.ts`. No game start; the queue.ts wiring is only text-checked and never ran in a live queue.

## Done

1. `pinWhy` (queue.ts) is anchored on `^Error: ` and exported; tested on the real stderr of an uncaught `agentRebuild` and on another uncaught error.
2. The refusal says "(refused before touching the game)". `harnessSetupError` accepts a pin refusal also after a launch (reload), so the row is VOID and the queue stops (`stopWhy`). Only `harnessSetupError` is tested. The `NEVER_RAN` case is tested in verdict.ts.
6. `vanillaRefusals` lists `agentPackage` (tested). `cycle.ts --restart` throws on a vanilla start with `TS3_AGENT_PIN` (tested, item 4).
8. An unregistered pin refuses a gate or release queue (`isGateQueue` in builds.ts: `gateBranch`, or "release" in the file name), in `preflight.ts` and `installAgent`. Other queues still only warn. The v0.3.5 gate queues that name the agent `ts3agent.package` (release-onswitch-v035-rc1-ea, release-verify-v035-rc1-ea, save-matrix-v035-saves-1214, v035-final3-smoke-1214-ea and others) refuse now and need a registered name before a rerun.
9. queue.ts `--self-check` no longer depends on `TS3_LAUNCH` (`launchRefusals`).
3. `queue.ts --agent-package <path>` pins every job without its own `agentPackage` (`pinJobs` in the new `tools/harness/agent-pin.ts`, skipped in vanilla mode, exit 2 on a missing file or another file name). Passed to the smoke child, agent sha in `smokeKey`. night-plan.ts passes it in `runq`, the chain dry run and the plan check, only when the worktree's queue.ts knows the option (`agentopt`), so older branches still run. Consequence: in a queue with `gateBranch` the chain's agent is now one of the pins `queueGate` checks at the start (a dry run skips that check).
7. `agentSlot` in `tools/harness/agent-pin.ts` (install, release): an unpinned job after a pinned one gets the agent from before the pin back, with or without `--agent-package`; also at the queue end. Tested in its self-check, the queue.ts wiring as text.
4. `restartPinned` (agent-pin.ts) sets `TS3_AGENT_PIN` at every `cycle.ts --restart` of queue.ts (`restartCycle`). `agent-pin.ts --self-check` runs the real cycle.ts in a temp root (stub builds, own Bin and user folder, a game name that does not exist): pin kept without `.built`, no pin rebuilt, other bytes in build/, pin file gone, installed file differs, vanilla start with a pin. These replace the text matches in the builds.ts self-check.
   Mutants run in a scratch copy, all killed: installed-file check off (whole block, and only the check), another env name in cycle.ts, pin cleared before `start()`, `pinWhy` returning nothing (queue.ts self-check; its later queue-file checks had no files in the scratch copy), plus vanilla refusal off, `release()` without the copy, strict dropped.

Known limit: a queue.ts that is killed leaves the pinned package in build/, and the next queue takes it as the starting agent (as before this branch).

## For the agent after that

selftest-all on 2b31186b3 (2026-12-19) ran no check: `UNCLASSIFIED tools/harness/agent-pin.ts`. Fixed: the file is listed SLOW in `tools/selftest-pure.txt`. PURE does not fit (a 60 s cap on the child cycle.ts). The tool suggested TIMING only because of `Date.now()` in the hot plugin name of build-agent.ts, which the check replaces with a stub; that line now carries a `selftest-slow-ok` mark. A lane run defers TIMING checks, so SLOW keeps this check in lane runs.

Item 5 is done. Left: `node tools/selftest-all.ts` and `node tools/harness/gate-check.ts --branch bugfix/agent-package-pin-1219 --base dev/merge/rc1219d-prep-1219`.
`bugfix/clouding-gap-rerun-1219` and `test/clouding-gap-forced-1219` contain f255df74c and need this follow-up. Repeat `git merge-tree --write-tree <branch> HEAD` on the final head.
