# 958. Loop-logic hunt in hot EA code with CodeQL, Roslyn, ast-grep and the Roslyn walker

2026-12-04. Static pass: no hit survived the hand check as a bug on a hot path (§4). Follow-up the same day (§7): three
default-off switches for the three freeze leads of §5, built from the decompiled code, not yet run in game. Goal: find loop-logic bugs (no exit, O(n²), first-item exits, collection changed while walked, repeated scans,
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

## 7. Freeze-lead fixes (follow-up, 2026-12-04): built from code, not yet run in game

The user has seen unexplained freezes, so the three wait leads of §5 got default-off fixes under the policy "build from the
code and data we have; do not block on the forced repro". Each adds only the missing exit to a wait EA wrote without one and
leaves every wait that EA leaves exactly as EA does. Their pure wait rules sit in `LoopExitCore.cs`; the offline self-check
`tools/selftest/loophunt` (93 checks, ok) proves for every input that (a) where EA's loop leaves, the fix leaves the same
way, (b) the fix sleeps only where EA sleeps, (c) a stuck state EA never leaves ends within the cap, at once on a cancel, and
where EA throws on a missing partner the fix ends the wait. Counters 5780-5794 (docs/registry.md).

| Switch | EA wait [verified, decompiled] | Missing exit added | Normal path | Proof status |
|---|---|---|---|---|
| `hhcreatecap` (`HhCreateCap.cs`; `kHhCreateCapYields` 600) | `Household.Create{Npc,Tourist,Pet,Alien,Mermaid,Servobot,PreviousTraveler}Household`: a second caller sleeps `while (sX == null)`; a `Create()` or `Name` setter that throws leaves `sCreatingX` true and the field null, so every later caller sleeps forever | creator clears the flag in a `finally` (exception still propagates); a waiter that sees the flag cleared without a household, or still set after the cap, creates it itself | field set or no creator: EA's statements | built from code, not yet run in game; forced repro `hhcreatecap-force` queued |
| `cleanpetwait` (`CleanPetWait.cs`; `kCleanPetWaitMinutes` 60) | `Counter+Clean.Run`: after `ShooOff`, `while (pet queue has JumpOffObject) Sleep(5)`, no cancel test, no cap; a player cancel does not end it | a cancel of the cleaner (`ExitReason.CancelExternal`) or the cap ends the clean (false, as EA's later `Target.InUse` test would); a pet still on after its jump-off ends it the same way instead of a second shoo and wait | no pet: EA's body only; pet jumps off: the same shoo, idle and wait, then EA's body | built from code, not yet run in game; forced repro `cleanpetwait-force` queued |
| `babywaitcap` (`BabyWaitCap.cs`; `kBabyWaitCapMinutes` 180) | `Hospital+CreateBabyWith.AfterExitingRabbitHole`: `while (partner.SimInRabbitHolePosture) Sleep(0)`, no cancel, no cap, no null test; runs after every `InRabbitHole`, also its early `return false` exits | a cancel, a missing partner (EA throws) or the cap ends the wait; the rest of EA's body (liking update, `GoHome` with followers, `GoInsideLot`) then runs as EA wrote it | partner out: EA's body unchanged | built from code, not yet run in game; forced repro `babywaitcap-force` queued |

How likely each is [inferred]: in EA's normal flow all three waits end (the creator finishes, the jump-off runs in seconds,
the partner's `BeForcedToMakeBabyWith` ends with its 41-minute stage). Each freeze needs a second failure first: a throw
inside `Household.Create()` (a broken mod or a script error in a household constructor hook), a pet jump-off that stays
queued without running, or a partner held in a rabbit-hole posture by something else. The caps are hard ceilings far above
the normal wait, so they also apply to household Sims: they only trip in a stuck state, where the player could not end the
wait before. `MakeBaby`'s own wait is bounded (it ends when the queue drops the instance) and is not changed.

Forced repros (`tools/harness/repros.json`, save "any world (pure check)", off then on, verdict lines BROKEN / FIXED):
`hhcreatecap-force` sets the exact state a throwing creator leaves (servobot field null, flag set) and calls the real
`CreateServobotHousehold` through the swap. `cleanpetwait-force` and `babywaitcap-force` cannot build a stuck pet or
hospital scene in a pure check, so they run the fix's wait (CpwWait; the PartnerWait rule) on a held stuck input with a
5 sim-minute cap against EA's loop shape: they prove the exit under game timing and that the swap is live, not the scene.
All three are queued as one slot-spool job (`s1452-loophunt`).

### 7.1 Siblings [measured, then hand-checked where noted]

Rule file `tools/static/loophunt-siblings.astgrep.yml` (three ast-grep rules for the three shapes), run over the whole
decompile and over `mods/ts3fixes/src`:

| Rule | EA hits | Ours | Result |
|---|---|---|---|
| `lh-sib-null-wait` (bare `while (X == null) Sleep`) | 7 | 0 | all seven `Household.Create*Household` waiters, all covered by `hhcreatecap` |
| `lh-sib-flag-no-finally` (busy flag set and cleared without `finally`, next to a null-wait) | 8 | 0 | the seven `Create*Household` creators (covered) + `Lifeguard` rescue `Run`: false positive, its wait reads an exit reason and the head interaction [verified] |
| `lh-sib-other-sim-wait` (bare sleep loop on another Sim's queue, posture or current interaction) | 43 | 0 | 31 read an exit reason, end when the queue drops the instance or have a time cap (bounded); 2 are the fixed sites (`Counter+Clean`, `CreateBabyWith.AfterExitingRabbitHole`); 10 are leads below |

Leads (bare waits with no cancel test and no cap; each ends in EA's normal flow, not proven stuck; built as `siblingwaitcap`, §7.2) [inferred]:
`MagicWand` (~2819, wait for a ghost's queue to empty after `CancelAllInteractions`), `SocialWorkerChildAbuseSituation.
ShiftKidsToNewHouseholds` (~597, same after `CancelAllInteractions`), `Phone` (~8593, wait for the actor's current
interaction to end after `CancelAllInteractions`), `PlaypenClassic` (~628, ~677, ~1307, toddler's current interaction),
`OpportunitiesOnCompletionFunctions.SetOffRainbowCloudVFX` (~95, waits for the Sim to leave a rabbit hole; the EP11 utopia
opportunity's win function), `Seesaw` exit (~763, ~771, partner's `Join` after its `Finished` exit reason), `ActivityTable`
(~153, the blocks' knock-down interaction). A non-cancellable current interaction would hold each of the
`CancelAllInteractions` waits. Line numbers are of the ilspycmd decompile.

### 7.2 `siblingwaitcap`: the ten sibling waits (built from code, not yet run in game)

One default-off switch (`SiblingWaits.cs`; `kSiblingWaitCapMinutes` 120, `kSiblingWaitLongMinutes` 1440 for the rabbit-hole
wait). Each hooked method is EA's body with only the wait replaced by `SwWait` (rule `LoopExitCore.SimWait`): it ends as
in EA when EA's condition turns false, and else when the waited Sim is gone (EA throws or waits forever), when the wait runs
on the waited Sim's own task (its queue cannot move while it waits: a deadlock), on a cancel of the waiting Sim
(`ExitReason.CancelExternal`) or at the hard time limit. The self-check (`tools/selftest/loophunt`, now 179 checks) covers
the rule for every input, the same way as §7.

| Site | Hooked method | Wait | After an extra exit |
|---|---|---|---|
| 0 | `MagicWand.CastReanimate.GhostSpawn` | ghost's queue after `CancelAllInteractions` | continues as EA (ghost placed) |
| 1 | `SocialWorkerChildAbuseSituation.RouteToLot.ShiftKidsToNewHouseholds` | unicorn's queue after `CancelAllInteractions` | continues as EA (`UnicornReturnToWild` at MaxDeath priority) |
| 2 | `Phone.SendWooHootyText.GoToLotSuccess` | caller's current interaction after `CancelAllInteractions`, on the visitor's task | no WooHoo push (caller still busy or gone) |
| 3 | `PlaypenClassic.TakeOut.Run` (start) | toddler's current interaction | take-out ends (false), before any change |
| 4 | `PlaypenClassic.TakeOut.Run` (after `StandardEntry`) | `while (queue) { CancelAll; while (current) Sleep }` | continues as EA; EA's outer loop also spins with no yield when the queue stays non-empty with nothing current: the first 100 passes stay as EA, then a yield per pass, counted toward the limit |
| 5 | `PlaypenClassic.PlayWithOutsideSim.Run` | toddler's current interaction after `CancelAllInteractions` | continues as EA (posture test) |
| 6 | `OpportunitiesOnCompletionFunctions.SetOffRainbowCloudVFX` | Sim in a rabbit hole | on the Sim's own task the wait and the chat spawn move to a new task (EA: deadlock); a gone Sim or the long limit: no chat |
| 7 | `Seesaw.Stand.Run` (start) | another Stand's exit (`mIsInExit`) | returns true, as EA does after the wait |
| 8, 9 | `Seesaw.Stand.Run` | partner's `Join` after its `Finished` exit reason | continues as EA (exit animation, postures popped) |
| 10 | `ActivityTable.PlayWithBlocks.Run` (end) | the blocks' knock-down interaction | continues as EA (exit, route away) |

Private EA members are read through reflection with literal names (refs-resolve-check: 0 unresolved); EA's private
handlers are bound with `Fixes.Bind`. Counters 5795-5799 (by the cap, a cancel, a gone Sim, errors, an own-task wait) and
6300-6313 (per site, rainbow moved, playpen yields, forced repro). Forced repro `siblingwaitcap-force` runs the shared
`SwWait` on a held stuck input (5 sim-minute limit) against EA's loop shape, in the same spool job as §7. It proves the
exit and that the swaps are live, not a real scene.

### Forced proof (2026-12-21)

Repros `hhcreatecap-force`, `cleanpetwait-force`, `babywaitcap-force` and `siblingwaitcap-force`; queue
`tools/harness/queues/force-pr896-1221.json` (one job each). Each arm forces the stuck wait and logs
`<switch> result (switch on|off): would N, fixed N, errors N`. The would counters are [5783] and the new [25960-25962]:
a wait that reaches its cap with the switch off goes on as in EA and counts once. Built from code, not yet run in game.
