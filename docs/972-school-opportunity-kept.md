# 972. schooloppkeep: leaving the part-time job cancels the school's opportunity

2026-12-04, branch post/cevent-1204. Status: **built from code + shipped opportunity data, not yet run in game.** Default
off. Offline proof: `node tools/selftest/cevent/run.ts`, `SchoolOppKeepCheck run` and `census` (repro
`schooloppkeep-check`). Source: `mods/ts3fixes/src/SchoolOppKeep.cs`, rule in `CareerEventCore.cs`
(`SchoolOppKeepCore`). Counters 7050-7052.

## 1. The bug [verified, decompiled 1.67 + the shipped `Opportunities_*` and `CareerEvents` tables]

- A Sim has one opportunity slot per `OpportunityCategory`. The default row of `Opportunities_BaseGame` sets
  `OpportunityType` to `Career`, so the school opportunities (`SchoolGrade_*`, offered by the `SchoolElementary` and
  `SchoolHigh` event tables: 9 and 11 rows) sit in the same `Career` slot as job opportunities.
- A teen can hold a school and a part-time job. `Career.LeaveJobNow` ends with
  `createdSim.OpportunityManager.CancelOpportunityByCategory(OpportunityCategory.Career)`, whichever career the running
  opportunity came from.
- Part-time careers have no event table (the 20 `CareerEvents` tables are the full-time careers and the two schools), so
  when a teen quits, is fired from or otherwise leaves the part-time job, the opportunity that is cancelled is always
  the school's. `CancelOpportunityByCategory` runs `OnCanceled` and the opportunity is gone with no reason given.
- EA's two age-up cancels (`AgingState`, to teen and to young adult) are explicit and are not changed.

## 2. Evidence

Code and data only: no run log names a cancelled opportunity. `SchoolOppKeepCheck census` counts, in a loaded world,
the Sims with a school and a job and the school opportunities a job leave would cancel; not yet run in game.

## 3. The fix

Hook on `OpportunityManager.CancelOpportunityByCategory`. For the `Career` category, when the Sim holds a school and a
`Career` job and exactly one of them is still assigned with `CareerLoc == null` (the state between `LeaveJobNow`'s
`CareerLoc = null` and its `AssignOccupation(null)`, which is where the cancel sits), the running opportunity is kept if
the remaining career's event table offers it (directly, through `mParentOpportunity`, or as a
`mCompletionTriggerOpportunity` follow-up) and the leaving career's does not. Every other call runs EA's body: other
categories, one career only, the age-up cancels (both careers still have their place of work), the leaving career's own
opportunity, an opportunity of unknown origin. No reward, chance or timeout changes. The hook is installed only when the
package has `kSchoolOppKeep` True.

| slot | meaning |
|---|---|
| 7050 | opportunities kept |
| 7051 | would have kept (switch off at run time) |
| 7052 | errors |

## 4. Forced repro (2026-12-21)

Repro `schooloppkeep-force`, queue `tools/harness/queues/force-pr933-1221.json` (job `force-schooloppkeep`). The repro makes a
household with a teen and makes it active. Agent step `schooloppkeep_force` gives the teen a part-time job, starts one of
the school's event opportunities and runs EA's `LeaveJob` (quit). Off: the school opportunity is cancelled (`verdict:
BROKEN`, `schooloppkeep_would` 7051). On: it keeps running (`verdict: FIXED`, `schooloppkeep_fixed` 7050).
`SchoolOppKeepCheck result` logs `schooloppkeep result (switch on|off): would 7051=n, fixed 7050=n, errors 7052=n`. Built
from code, not yet run in game.

## 5. Siblings

Rule `opp-category-cancel-no-owner-test` (`tools/static/career-event-siblings.semgrep.yml`): a category slot cancelled
with no test of the active opportunity. Same file set as docs/969: 4 hits, plus 1 by grep in the part of `Sim.cs`
semgrep cannot parse.

| Site | Verdict |
|---|---|
| `Career.LeaveJobNow` | this bug, fixed |
| `AgingState` x2 (to teen, to young adult) | EA's explicit age-up cancel, kept |
| `HudModel` 6884, `Sim` 30538 (time almanac) | the player confirms a dialog that names the opportunity |
| `AfterschoolActivity.CancelAllAfterschoolActivityOpportunities`, `OpportunityManager.TearDownLocationBasedOpportunity` | already test the Guid (not hits) |
