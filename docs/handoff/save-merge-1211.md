# Handoff: in-process save merge (docs/1005 §8-§9)

Branch `feature/save-merge-1211`, worktree `.claude/worktrees/save-merge-1211` (its `game-copy` is a junction), from
`feature/clouded-carry-save-1211` 5430d451d plus docs/1005 from 68ed18f02.

## Done
- Stage 0b code: `mods/ts3fixes/src/CloudedSaveMergeMeasure.cs`, tuning `kCloudedSaveMergeMeasure` (False in code and package).
  Compiles (`build-fixes.ts --on kCloudedSaveMergeMeasure=True --tag ts3fixes.save-merge-1211`), refs-resolve clean. **Never run in the game.**
  - `savemerge scan lot=` at a page-out (links into the page, alarms, scan ms): called right before the native page-out cycle opens.
  - `savemerge lot=` one per clouded lot at a save, before any page-in: state (page / never-loaded / deferred), kind, residents, sims,
    link yes/no/unknown, links per holder class and field.
  - `savemerge save=` totals. Kill criterion: linked / page over one half. `unknown` is reported apart, never as free.
  - `savemerge cost lot=` per lot the save paged in: ms and Mono heap KB, up to the next lot's start (checks in between included).
- docs/1005 §8.1 (`0xAB1363` is our own `[SaveWrite]` call site) and §9 (stubs, all inferred, not built).

## Known limits
- Links are one field deep (or one list / dictionary entry), so a **lower bound**. A lot over the line is certain; just under is not.
- Statics and event listeners are not walked. "Alarms" are Global's and the lot's own timers.
- The scan is slow reflection over every live object, per page-out: never use its run for timing.
- Page bytes are not in the lines: take the page files' sizes (`g_clOut.page`, clouded.cpp:1940) after the run.
- Address space per save comes from `[UserDiag] SaveMemPeakMs` (carry-save branch, default 0), not per lot.
- A first save after a load sees mostly never-loaded lots: the queue must save, wait for the re-cloud, then save again.

## Left
1. Register the build in `docs/data/builds.json`; park it in game-copy as `ts3fixes.package.save-merge-1211`.
2. Queue `save-merge-measure-1211` (Bridgeport + Sunset Valley, throwaway worlds, kCloudedSaveComplete at its default, two saves with
   the re-cloud between, `SaveMemPeakMs=250`, scriptErrorsMax 0, logRequire `savemerge save=2 `, logForbid `savemerge .* threw`, plus
   `kind=household` forbidden), regexCases, gateBranch this branch. Model: `tools/harness/queues/clouded-carrysave-a-1211.json`
   (its asi has CarrySaveArmed=1: set 0). Dry-run. Backlog `probe-out/queue/backlog/27-save-merge-measure.sh` (Write tool only; model:
   `35-cloud-venues-rerun.sh`; hold it if a build pin is missing).
3. Merge core `SaveMergeRun(jobPath, &cancel)` (docs/1005 §8): plain C++, x86 + x64, command-line test tool, no hook. **Not started.** Order:
   DBPF index streaming copy; OBJS reader (docs/26 §4 and `ScriptCore.PersistReader`; `tools/dbpf.ts` and `tools/harness/save-diff.ts`
   have the container side, no OBJS record parser exists yet in tools); the class table coverage count (stage 2's own stop rule: over 1 in 5
   lots unparsable = drop); then append + relocate; then a separately written verifier; then truncated, duplicate id, disk full,
   killed writer tests and mutants. Only on copies of harness saves.
4. PLAN.md, docs/index.md, fix ledger, docs/51 entries for §9; gate-check. None done, no selftests run.

No background runs alive from this agent.
