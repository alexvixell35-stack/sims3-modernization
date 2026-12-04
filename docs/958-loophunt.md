# 958. Loop-logic hunt in hot EA code with CodeQL, Roslyn, ast-grep and the Roslyn walker

2026-12-04. Static only: no switch built and no game run, because no hit survived the hand check as a bug on a hot path
(§4). Goal: find loop-logic bugs (no exit, O(n²), first-item exits, collection changed while walked, repeated scans,
per-tick spins) in EA gameplay code that runs often and that docs/604 (hot list), docs/905 (sibling rules) and the
`Patch(...)` set do not cover yet, with different tools than the last pass (semgrep on five fix shapes).

Marks: [verified] = read in the ilspycmd decompile (`game-copy/decompiled`) in this session where a tool pointed;
[measured] = tool counts of this session; [inferred] = concluded from that code, not seen in game.

## 1. Tools (committed under `tools/static/`, our own rules, no EA code)

| Tool | What it adds | Files |
|---|---|---|
| CodeQL 2.27, C# `--build-mode=none` on Systems + Objects + StoreObjects + SimIFace + ScriptCore (3 min to build, about 1 min per run) | typed checks: the receiver is a `List`/array/`IEnumerable` (not a dictionary or set), loop-invariant receivers and arguments, same field of the same object | `codeql-loophunt/` (`LinearOpInLoop`, `InvariantScanInLoop`, `SleepLoopNoExit`, `ModifyWhileIterating`, shared `LoopCommon.qll`) |
| Roslyn walker (`hot-logic-walker`, 3 new classes) | `LINEAROP` (linear search/removal inside a loop, `SAME` when on the walked list), `WAITNOCAP` (sleep/yield loop with no counter, clock, cancel test or exit), `DEEPNEST` (3+ nested collection loops). `--all` now scans all 117,728 methods in 14 s | `hot-logic-walker/Program.cs` |
| ast-grep 0.51 | pairwise walk of one collection, collection copied every pass, remove from the walked collection, `while (true)` that sleeps with no exit | `loophunt.astgrep.yml` |
| .NET analyzers + Roslynator 5.0.1 | CA1851 (multiple enumeration of an `IEnumerable`), CA1827/1829/1860/1868/1854/1841, RCS1077/1080/1235/1246 only | `loophunt-analyzers.globalconfig` |
| join and rank | maps every hit to its EA method, marks hotness and coverage, ranks; decodes the CodeQL bqrs itself | `loophunt-rank.py` |

- CodeQL drops every alert outside the source root when it interprets results, and the decompile is symlinked into the
  source root, so `database analyze` writes an empty CSV. `loophunt-rank.py --decode <db>` reads the `.bqrs` instead.
- First CodeQL run: the invariance predicate was unbound and joined every constant with every loop; the disk cache
  reached 45 GB before it was stopped. `invariantIn` is now `bindingset[e, l]` and non-recursive; pass
  `--max-disk-cache` anyway.
- Hotness (0..4): depth in the managed call graph (`game-copy/analysis/callgraph`) from per-tick roots (SimUpdate,
  Sim/Lot/Autonomy/AlarmManager/BuffManager simulate and update methods, `ReactionBroadcaster.PulseSims`,
  `InteractionQueue` run methods, every `+Definition::Test`), the top 100 types of `docs/data/usage-rank-1115.csv`,
  repeating alarm callbacks of `docs/data/alarm-callback-census.csv`, and the managed frames of all 553 hitch reports in
  the runs folder (`--reports`, weighted by stall seconds).
- Coverage: `604` (in the docs/604 hot list, already walked), `patched` (a `Patch(...)` target in
  `docs/data/swap-stack-audit.csv`), `905` (a docs/905 sibling hit), else `new`.

## 2. Hit counts [measured, upstream main `c72e8c62`]

| Tool | Hits | Notes |
|---|---|---|
| CodeQL `LinearOpInLoop` | 821 (3 SAME) | 870 and 34 SAME before find-and-remove-then-break was excluded |
| CodeQL `InvariantScanInLoop` | 46 | |
| CodeQL `SleepLoopNoExit` | 177 | 226 before a `HasExitReason` test in the condition counted as an exit |
| CodeQL `ModifyWhileIterating` | 1 | 21 before "same object" and "break/return later in the block" (all 20 dropped were FPs) |
| walker LINEAROP / WAITNOCAP / DEEPNEST | 1,015 / 233 / 84 | plus the docs/604 classes over all methods: NULLAFTERDEREF 222, EVENTNOREMOVE 28, NESTEDSCAN 25, REPEATCALL 17, INFLOOP 5, FIRSTEXIT 3, WRONGVAR 2, OFFBYONE 1, MODENUM 1, FWDREMOVE 1 |
| ast-grep | 213 | copy-in-loop 146, remove-from-walked 32, nested-same-collection 25, true-loop-sleeps 10 |
| analyzers | CA1851 40 (20 inside a method body), CA1854 338, RCS1235 59, CA1841 2 | only CA1851 joined; the rest are micro-optimisations |

Joined: 1,177 EA methods with a hit; 112 hot; 85 hot and `new`. Of all methods with a hit, 75 are already patched and
30 are in the docs/604 hot list.

Recall (shapes our earlier fixes repaired, found again without being told): `RoutingComponent.PushSimsStatic`
(FWDREMOVE: the wait pass steps twice when it keeps a Sim; fixed by pushwaitskip, docs/604 §2),
`ResortManager.RefreshVIPRooms` (MODENUM, all three tools; already patched), and wait loops in eight patched methods
(`StairsPortalComponent.OnPortalStart`, `JamController.RemoveJammer`, `BarAdvanced+PutDownCarriedObjectHelper.Wait`,
`BoxOfDanger+DoTrick` poses, ...).

## 3. Hand check of the top 25 (hot, `new`, scheduler `Simulate` loops left out) [verified]

| Verdict | Methods |
|---|---|
| real shape, cold path (load, eviction, menu) | `MetaAutonomyManager.Initialize` (walks `LotManager.Actors` once per venue, load only), `Autonomy.OnLoadFixup` (`while (Contains(null)) Remove(null)`, load only), `Lot.MoveOrEvictHouse` (lots x household x household relationship lookups, eviction only), `Tablet.GetBooksOnMyLot` (every book in the world, `Exists` over the lot's books, tablet menu only) |
| real shape, collections of 1-20 items (no measurable cost) | `InteractionQueue.HasInteractionOfType` (`Contains` on the running stack), `Sim.HasReasonToGoToVenue`, `ResortTower.CanAutonomouslyUseTower` |
| false positive | 18: small tuning lists in `Definition.Test` (2), random pick-and-remove that runs daily (3), output-sized autonomy scoring loops flagged by DEEPNEST (3), `LinkedList.Remove(node)` is O(1) (`AutonomyManager.DequeueActorFromQueue`), remove then return (`BestScores.AddInteractionOnlyIfBest`), one walk over all households flagged as nested (`SimDescription.PurgeDistantGenealogyRelations`), small lists (6) |

Precision: real shape 7/25 (28%); real **and** worth fixing on a hot path 0/25. By tool: CodeQL 7/20, walker 6/24,
ast-grep 0/2 (a hit counts for every tool that reported its method).

Checked on the way, also not fixable bugs: `SocialInteractionA.Run`'s wait for the loop state tests
`HasExitReason(ExitReason.SocializingFailed)`, and `SocializingFailed` is a mask of almost every exit reason, so a
cancel ends it (the rule was changed after this); `VenueFlowUtility.RemindVenue*GuestsToLeave` walks every Sim once in
total (lots x Sims on that lot) and its alarms are removed; `Shower.WaitToLeaveShower` is ShowerShare's territory
(docs/686); `AlarmManager.MoveAlarms` removes from a dictionary.

## 4. Why nothing was built

The hot paths these tools reach are already patched or walked (docs/604 hot list, 1,169 `Patch` targets), and the
O(n²) shapes that remain run over lists of a handful of items or on cold paths (load, eviction, menus, daily alarms).
The brief builds only bugs that are confirmed on a hot path, so there is nothing to prove off/on in game.

## 5. Leads (not hot, real shape; each needs a forced repro first)

| EA method | Shape | When it runs |
|---|---|---|
| `Household.CreateNpcHousehold` and its six siblings (`Alien`, `Mermaid`, `Pet`, `Servobot`, `Tourist`; `PreviousTraveler` is patched for indexing, not for this) | a second caller sleeps `while (sXHousehold == null)` with no cap; if the first caller throws inside `Create()`, `sCreatingXHousehold` stays true and every later caller spins forever [inferred] | first NPC/tourist/pet of a session |
| `Counter+Clean.Run` | waits `while (pet has JumpOffObject queued)` with no cancel test: a pet whose queued jump never runs keeps the cleaner idle [inferred] | pets on counters |
| `Hospital+CreateBabyWith.MakeBaby` / `AfterExitingRabbitHole` | sleep loops on the partner's interaction with no cancel test | adoption/baby at the hospital |
| `Tablet.GetBooksOnMyLot` | world `GetObjects<Book>()` + `Exists` per book: a lot scan does | tablet book menu |

## 6. Rerun

```
codeql database create <db> --language=csharp --build-mode=none --source-root=<dir with symlinks to the decompile>
codeql query run --database=<db> --output=<db>/results/s3m/loophunt/<Query>.bqrs tools/static/codeql-loophunt/<Query>.ql
dotnet run --project tools/static/hot-logic-walker -c Release -- <decompiled> /dev/null <an>/loophunt/walker-all.tsv --all
ast-grep scan -r tools/static/loophunt.astgrep.yml --json=stream <decompiled>/{Sims3GameplaySystems,Sims3GameplayObjects,Sims3StoreObjects} > <an>/loophunt/astgrep.jsonl
python3 -I tools/static/loophunt-rank.py --an <an> --repo . --decode <db> --reports <runs> --sibling <sibling-hits.tsv> --out <an>/loophunt/ranked.tsv
```
`<an>` is `game-copy/analysis`; all outputs stay there (they quote EA names and lines). The analyzers run with the
docs/550 project layout and `loophunt-analyzers.globalconfig`.
