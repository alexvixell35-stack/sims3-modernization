# Red checks of the other-Sims join (2026-12-29)

Input: dev PR #3 comment 8160469106. Branch `feature/clouded-sims-join-1228`. Product code unchanged.

Green on rerun: cloudedcensus, savebarrier, savekept, unloaddesim, check-docs-code,
realism --self-check, proven-fixes --self-check, interaction-sweep-report --self-check.

Open:

1. `fix-repro-check --self-check`, `clouddesimopp` and `cloudedossituations`: now in the agent names
   list, no repro turns them on. Write a repro, or add a dated `EXEMPT` row in `fix-repro-check.ts`.
2. Same check, `clouded-other-r-return-sv`, `-save-sv`, `othersims-join-role-sv`: the `log_match` step needs
   `regexCases` `match` and `noMatch` sample lines (format: `CloudedOtherSims.cs:294`).
3. Same check, `clouded-other-r-off-sv`, `-birthday-sv`: a `log_match` with mustMatch `^log_match: none`
   cannot have valid samples (`fixes-require.ts:244-253`). Candidate: match
   `(?<![\s\S])(?![\s\S]*<line regex>)`, mustMatch `^log_match: $`; check `logMatch` in `repro.ts` first.
4. `fixes-require.ts`: red on rerun (deepStrictEqual); recheck after 2 and 3, cause not isolated.
5. `swap-stack-audit --self-check`: not rerun; Redemptor saw 13 new swaps missing from the table (docs/242).
6. `selftest/ageupabort`: source comes with `1273f6120`, not in this branch (confirmed by ancestry only).
7. `tools/selftest/itemid/run.ts PURE` in `selftest-pure.txt`: not checked here; Redemptor's branch
   `redemptor/clouded-sims-join-f983-tests-1228` (`6a9dce51f`) has it.

Removed 85 `regexCases` entries from 11 repros: no step ever ran those regexes (same back to `65c3670f3`).
Looser step checks exist for some (`^recloud: begun`, `recloud: in asked`); `recloud-status` steps only
show the answer. Tightening them is open.

The `ts3agent` package needs a rebuild (names list in `PatchHandlers.cs`).


## Second pass (2026-12-29)

- Items 2, 3, 4 done: sample lines added; the two "expects none" steps are now lookaheads. `fixes-require --self-check` passes.
- Item 5: 13 rows added. Still red: `CloudedOtherSimsRoleHours.cs:126` binds through `Delegate.CreateDelegate` (the audit
  wants `Fixes.Bind`). Product code, not changed.
- Item 7 done (`itemid` is PURE). Orphan removal rechecked: none of the 85 was a string of its entry's steps.
- Item 1 open: no existing agent command can read an opportunity's target or start an event that names an NPC, so a repro
  from them could not fail. No `EXEMPT` row added. Needs either those commands or an owner-approved exemption.

## Third pass (2026-12-29, stopped at context cap)

- Done: `CloudedOtherSimsRoleHours.cs` binds through `Fixes.Bind` (override resolved with `BodyOn`); `swap-stack-audit
  --self-check` green (e60e15493).
- WIP, NOT COMPILED, NOT CHECKED: agent commands `opp_target` (BelongingsHandlers.cs, read only) and `npc_visit`
  (StoryHandlers.cs, `VisitSituation.Create`), with their preconditions rows. Compile may reject `VisitSituation.Create`'s
  signature or `Household.sHouseholdList`.
- Missing: both repros (above the first `sweep-` entry in `repros.json`), one commit each.
  1. `clouddesimopp`: new game SV (boot steps of `clouded-belongings-opp-sv`), `reflect_set kCloudedOtherSims`, `patches
     clouddesimopp:true`, `belong_opp`, poll `belong_opp_state` to `accepted`, poll `opp_target` until `may_leave` true
     (`hot` lasts 3 sim hours). Fix off: `hooks`/`may_leave` stays false, step times out.
  2. `cloudedossituations`: same boot, `reflect_set kCloudedOtherSims`, `patches cloudedossituations:true`, `npc_visit`,
     require `may_go` true (check in `repro.ts` how a step asserts a result field). Fix off: `may_go` false.
  Both read the product's hold predicates; neither removes a body.
- Then: compile ts3fixes and ts3agent (1.67, 1.69), fix-repro-check, fixes-require, realism, swap-stack-audit,
  interaction-sweep-report, pure suites of touched files.

## Fourth pass (2026-12-29)

- ts3agent and ts3fixes compile for 1.67 and EA 1.69; refs-resolve-check 0 on both [verified].
- Repros `clouddesimopp-hold-sv`, `cloudedossituations-visit-sv`: not run. They read the hold decision only; no agent command
  gives the lot id needed to cloud that lot (`recloud:<id>`).
- `opp_target` precondition row corrected to Live/live (realism self-check).
- Green: fix-repro-check, fixes-require, realism, swap-stack-audit, interaction-sweep-report.
- `othersims-rolehours` selftest still expected the old `Delegate.CreateDelegate` line; updated to the `Fixes.Bind` line.
- Not run: selftest-all, gate-check, mutants, game.

## Fifth pass (2026-12-29)

- `opp_target` answers the NPC home `lot`; `npc_visit` answers the guest `home` and `guestId`, and `guest=id` only reads that visit.
- `clouddesimopp-hold-sv`, `cloudedossituations-visit-sv`: wait for `recloud-would` to accept, re-cloud that home, require
  `recloud out`, `clouded=1`, page it back, require `clouded=0` and census equal; the opportunity / visit is read again twice.
  A refusal or no re-cloud fails the job. Not run in game.
- Green: agent build 1.67 and EA 1.69, fix-repro-check, fixes-require, realism, swap-stack-audit (`tools/`), interaction-sweep-report,
  repro, walk-target.
- `ageupabort` stays red: `1273f6120` does not apply (the files it moves are not on this branch).
- Left before the game queue: the two repros are not in `othersims-kinds-ea169-1228.json`; its `agentPackage`
  (`...1228r2-ea169`) predates these commands, so stage and pin `build/s169/ts3agent.package`; then gate.

## Save matrix (2026-12-29)

- Gate `test-audit` V save-matrix: queue `tools/harness/queues/othersims-savematrix-ea169-1229.json` (EA 1.69, ~35 min, not run).
  Run it first, then `othersims-kinds-ea169-1228`, then `-kinds2-`.
- `save-matrix.ts --set kCloudedOtherSims` turns the master switch on in the run (default off). The matrix places no role Sim;
  role save/load is in the kinds queue.
- Left: selftest on the new tree (base `955fc05bd`), rule review of the new head, gate.
- Gate WARNs not handled: household (`CloudedOtherSimsTied.cs:53`), side (3 merge commits), also-changed.
