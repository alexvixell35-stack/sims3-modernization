# Handoff 1224b: save-trip-hold

Branch `bugfix/save-trip-hold-1222`, worktree `.claude/worktrees/save-audit-1222`. No push, no merge, no game run.

## Done
- Decisions Q1-Q3 (all answered, Rodney 2026-12-24): docs/370 §241 "241 decisions", with the evidence for the kept urn.
- saveaudit selftest: 150 PASS, 0 FAIL (household kept, former/travel/moveable/unclear, switch off, IC 20, write delegate, visa days
  on a throw, left-out ids logged). Two mutants dropped as equivalent (BuStaysBroken catches the NRE as "own").
- `bornurn: left out urn= sim= home=` log line. Test header comments op 19.

## Left
1. (done) Native build and native selftest OK with op 19 (`build.cmd build\\trip1224.asi`, "selftest ok"); not registered.
2. Queue regexes (:65, :107 `not attached N$`) to `not attached N to destroy \d+ kept \d+$`; `hhurn*` ops are off under
   `releaseDefaults` (set kCloudedUrnTestOps in the queue or build); repros.json ~396025 sits after the sweep block.
3. householdexempt sites.json:595 pins a removed line; docs/handoff/travel-save-hold-1213.md:88,103 stale.
4. Version string in ts3native.cpp, build + register native and ts3fixes (lineage save-audit-1222), repoint queue, dry-run.
5. Ledger, docs/51, PLAN.md; docs/370 §241 older text still says op 18. selftest-all, gate-check.
6. Minor findings (repeated refusal, try/finally, fare window): not looked at.

## Follow-up task: repair a kept household urn
Find the `bornurn: left out` ids, take urn and Sim record from the `<name>.sims3.keep-<time>` folder (or, for a Sim who died after
the last disk save, rebuild the urn from the record still held by genealogy, if any), restore it in the home world. Not built.
Also open: no copy under Save As / unknown name / disk full (warning only).

## Expected conflicts with the fold (710c00c560)
clouded-carry.inl (ops 18/19 and the mutant comments), clouded.cpp:130 (IC version, 20 from recskip), clouded-test.h op block,
CloudedSaveBarrier.cs (RedoWrite / write delegate), CloudedCarryCore.cs, Instantiator.cs + build-fixes.ts tunables,
docs/registry.md, PLAN.md, builds.json.

No runs left alive.
