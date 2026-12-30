# Handoff: merge/clouded-cost-1208u (2026-12-10)

Worktree `.claude/worktrees/merge-clouded-cost-1208u` (game-copy junction), base dev `merge/clouded-cost-1208t` @6093e0c40. Pushed to dev after every merge.
Merges, in order:
1. `bugfix/clouded-urnstone-rhhh-1210` @95de591ad. Its docs/370 section 198 clashed with the rims 198: renumbered **199** (comments, selftest names, PLAN). Ledger 769 clashed with rims 769: renumbered **956** (agent-merge; V/I rows follow).
2. `feature/harness-vacate-rhgate-1210` @c02f66a6c (docs/401). `bp-saveload` already had `needs: ["deferrableHomes"]` (checked after the vacate_home step), no edit needed.
3. `feature/harness-edittown-op-1210` @0d7b81fa9 (docs/399 sec. 17).
4. `feature/clouded-frozen-pageout-s7-1210` @67a53ed74: its docs/399 sec. 17 (S7 design) renumbered **18** (18.1-18.5, ledger 770, PLAN, index, CloudedRecloud.cs comment). Per-job pin ignored.
5. `design/catchup-plausible-1210` @6d79a8434 (docs/370 54.7, ledger 776).
6. `feature/clouded-uncloud-catchup-1210` @7b3d8624e (docs/403, ledger 773): fishing spots: input 5's final-state set wins (CxFish, `Allowed=false`; `kCloudedCatchUpFishingSpots` gates it); fish tank dirt is an end-state item (`a.Steps`). Census line carries `tanks= dirt= fires=`.
7. `bugfix/ea-m18-late-1210` @793afd5e9 (newest; lotTypePair + softGate). 56 EA commits, 23 conflict files: master's M18/M4/season code kept, SmLateRun added; repros.json merged per id (lottype gate repros from the branch); queues keep the rims pkglock forbid. docs/370 197 (M18 late) -> **200**; docs/51 743 -> **958** (master's 743 stays), 731 -> **957**; slots 6090-6092 share the season-mutation registry row.
8. `bugfix/harness-1209f-hollow-1210` @fd8ad0cad (RcWouldRefuse, sv-saveload poll).
Note: finish for the m18 branch needed a local branch (`git branch bugfix/ea-m18-late-1210 <sha>`), it only existed on dev.

Set `clouded-cost-1208u`: asi 0.36.334-cc1208u (version string only, native selftest ok), ini = 1208t ini, agent, ts3fixes main + arrive / pc / tpq / rhqoff arms + 7 main-tuning copies. Debug OFF: kCloudedPageInCost, kCloudedPinUnderRe, kCloudedRecordSkip (ini: Verbose, TreeDropDiag, SlicedGcStress, PageInCost, RecordSkip, HouseholdToo = 0). New ON: kCloudedCatchUpPlausible, FireDamp, FishTankDirt, FishingSpots.
Chains (NOT started, main checkout probe-out/queue): `chain-clouded-worlds-1208u.sh` (SV/BP, waits on clouded-worlds-1208t), `chain-steam-confirm-1208u.sh` (waits on clouded-worlds-1208u). Catch-up queues are repinned and dry-run but in no chain (exact page-in first).
Skip-fixed deferred jobs of clouded-worlds-1208t: none at merge time; re-run `node tools/harness/skip-fixed.ts deferred clouded-worlds-1208t` before starting.
