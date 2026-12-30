# Handoff: in-game test for npcstallend household 12 h (2026-12-19)

Covers item 4 of `npcstallend-household-12h-1219.md`. Status: superseded. Repro, queue and EA run exist: EA 1.69 test PASS 2026-12-19 (test branch `test/npcstallend-stall-hold-1219` @379cb0b76, result commit 7beafb061, PR #3 comment 7857681528): holds forced; NPC ended at 3.2 sim-h (limit 3); household autonomous ended at 12.2 (limit 12); household player-ordered kept, last seen held at 12.79 sim-h. Not tested: Steam in game, natural stalls, ordered holds beyond 12.79 h. The queue gate was waived for `mutant-left` only. The author stopped at the context limit.

## Found (read in the source on 9368a3754)
- Log lines (`NpcStallEnd.cs`): end = `npcstallend: <name> <def> stuck H sim-h, ended...; household|NPC, priority <level>[ autonomous], limit 12|3 h`; kept = `npcstallend: <name> <def> still H sim-h, kept (ordered); household, ...`.
- `leak_census` fix_counters: 4100 `npcstallend_ended`, 4101 `npcstallend_exempt` (the agent's key name is unchanged; since 5d672d420 it counts ordered household interactions kept past 12 h, not exempt Sims), 4102 `npcstallend_skipped`, 4103 `npcstallend_errors`, 4104 `npcstallend_not_taken`.
- The kept line and 4101 only come after 12 h. A household Sim between 3 h and 12 h writes nothing, so that check needs proof from the agent.
- The pass runs every 10 sim-minutes over the head instance; a new instance or a move over 1 m restarts the clock. Allowed kinds are matched by substring of the definition's full type name (Sleep, Read, Watch, Fish, Stage, Service...): a test definition name must hold none of them.
- `do_interaction` takes `autonomous: true`. `contemplate` queues either kind, but whether it lasts 12 h is not checked. `set_motive` and `autonomy` exist.
- No existing step found that holds a Sim in one instance for hours. Real painting alone is a weak test: it can finish, or EA's own 3 h fun exit can end it.

## Proposed design: one job, one world, three Sims, one timeline of about 13 sim-hours
New ts3agent command `stall_hold` (test only, agent is not in player builds): queues an agent-defined looping interaction on a Sim, `user: true|false`, that ends on a cancel (an exit mask with CanceledByScript). `stall_hold {check: true}` returns per Sim: same instance still the head, sim-hours held, metres moved, autonomous flag, priority.
Forced: the endless loop, the chosen priority and flag, motives kept full. Not forced: start time, deadline, the cancel.
AGENTS.md "Test tooling autonomy" (3) says test tooling refuses household Sims; this test needs two of them. Settle that with the orchestrator before building.

1. Household Sim A, autonomous loop; household Sim B, ordered loop; NPC C, autonomous loop.
2. At 3.5 to 4 sim-h: C has the `ended` line with `NPC` and `limit 3 h` (d). A and B: check says same instance, held > 3 h, no ended line (a, b).
3. At 12.5 to 13 sim-h: A has the `ended` line with `household` and `limit 12 h` (c). B: same instance, held > 12 h, `kept (ordered)` line, 4101 >= 1 (b).
4. Fail on: an ended line for A before 12 h, any for B, `npcstallend_errors` > 0, `npcstallend_not_taken` > 0, a missing check reply. Other NPCs may also be ended, so match by Sim name, not only by counter.
5. Optional, informational: a real autonomous painting Sim with `do_interaction`; HOLLOW if it stops before 3 h.

## Next, in order
1. Agent command plus selftest, then build ts3agent. Not registered in builds.json by this task: ask the agent that owns it.
2. Entry in `tools/harness/repros.json`, queue `tools/harness/queues/npcstallend-household-12h-1219-ea.json` with `regexCases` for both log lines (match and noMatch from the format strings above), `"edition": "ea"`.
3. Pins: asi and ini `rc1219b-fold-1218-ea169`; ts3fixes = **PIN OPEN**, the new EA package, not in builds.json when this was written; ts3agent = the new agent build (the rc1219b one lacks the command).
4. `test-audit.ts`, `preflight.ts`, `queue.ts` dry run, all clean. Measure sim-hours per real minute in the smoke before fixing `minutes`.
