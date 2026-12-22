# 8100: our hooks pass EA's own exception on, not ExecutionEngineException

2026-12-22. Built from code, not run in game. No new switch and no new counter: five guards in our own code replaced EA's exception by one of Mono's when they let it through.

## 1. Cause [verified, docs/data/mint-opcode-spec.csv `leave`]

A guard hook runs EA's method in a `try`, looks at the exception in the `catch`, and either ends the action on EA's own path or lets the exception go on with a bare `throw;`. The game's Mono clears the pending exception on any `leave` instruction inside the running catch handler, also the one at the end of a nested `try` or of a `foreach` that disposes its enumerator. The later `throw;` then has nothing to raise, and Mono raises `ExecutionEngineException: Internal error occurred.` instead.

Seen in a game run on 2026-12-22 in `strayemptypick` (docs/5600, open PR #1619). It is a managed exception, not a process crash: the interaction ends either way, but the script error names the wrong exception, and code that catches EA's type misses it.

| File | Switch | EA method | When the wrong exception came out |
|---|---|---|---|
| `Stab1205.cs` | `whackwatchnull` | `WhackASupernatural.Watch.Run` | switch off, or a null error that is not the case of the fix |
| `PrivateEyeCase.cs` | `privateeyecase` | `SearchThroughGarbage.Run` | the same |
| `NpcPop2.cs` | `instnullguard` | the roommate job (`NpcPopRoommateHook`) | the same |
| `Batch582Logic.cs` | `prankditchempty` | `Door.PrankDoorbellDitch.Run` | the same, for `ArgumentException` |
| `SimbotWater.cs` | `forcedtraitroom` | none, our own `FtrLand` | an exception between removing traits and adding the forced one; the traits were put back first |

The switch-on path of the first four returns before the `throw;` and was never affected.

## 2. Fix

What the catch block looked up now sits in a method of its own: `WwSwallow`, `PeGarbageDone`, `NpDescNull`, `PdSwallow`, `FtrPutBack`. The nested `try` has its own frame there and cannot clear the hook's exception. What each guard decides, and what it counts, is the same.

## 3. Check

`hook-target-check` (branch `fix/hooktargetcheck`) finds this shape as RETHROW: a bare `throw;` that control can reach from the normal end of a `try`, `foreach`, `using` or `lock` in the same catch block. The base has 8 such lines in these five files, this change 0. A `throw;` that comes first, belongs to the inner catch, or follows a branch that always returns is not reported.

The same shape in open PRs was fixed on their branches: `emptypickend` and `emptylistguard` (#950), `resortmgrnull` (#1432), `libmergeurns` (#1385), `strayemptypick` (#1619).

## 4. Looked at, not changed: two Dispose hooks that never go in

[verified, applied log of a 2026-12-22 load] `OldSib1205.cs` (`disposebase2`) asks for hooks on `MosquitoRepellent.Dispose` and `FVShoppingRegister.Dispose`. Both are refused on every load. The reason is not a method that is compiled or bound too early, so installing them earlier does not help: both bodies are empty, the game's IL transform inlines an empty method at its call sites, and a hook there would move saved task frames (docs/293). The base `Dispose` of these two objects is still skipped. A fix needs another method to hook.
