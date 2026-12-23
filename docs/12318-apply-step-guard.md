# 12318: one start-up step that throws no longer switches off the fixes after it

Built, checked offline, **not run in game**. No switch, no counters, no tuning value.

## The problem

`Fixes.Apply()` and `Fixes.ApplyTuned()` install the hooks in one long row of `ApplyX();` calls. `Instantiator` had one catch around the whole row (it must not take the game down). So the first step that threw ended the row: every fix after it was missing for the session, and the player saw nothing. For `Apply` one line `Fixes.Apply stopped: ...` was written to the log; for `ApplyTuned` nothing at all.

## What it does now

Each step has its own try/catch. A step that throws loses its own fix (or the part after the throw), the next one runs, and `AppliedLog()` gets a line:

`Fixes.ApplyX: step failed (Fixes.cs line N, the later steps ran): ArgumentException: <message> at <first frame> <- <inner exception>`

- `tools/setup/step-guard.ts` writes the try/catch into the copy of `Fixes.cs` that `build-fixes.ts` compiles (`build/Fixes.guarded.cs`). The source is unchanged.
- `mods/ts3fixes/src/StepGuard.cs` writes the line. It cannot throw. A `ResetException` is rethrown, as everywhere else in this mod; it then ends the row as before.
- The outer catch in `Instantiator` stays.

## Why the compiled copy

| Way | For | Against |
|---|---|---|
| (a) build-fixes.ts wraps each step in the compiled copy (chosen) | No line of `Apply` changes, so no conflict with the open PRs that add one; a new plain line is covered by itself; order and arguments are the source's | the compiled text is not the source text (it is in `build/` to look at) |
| (b) after a throw, carry on at run time with the steps that have not run | no build step | needs a list of the steps and a sign which one threw: either a second list to keep in step with the first, or reading the stack text and calling by name through reflection; direct `Patch(...)` lines have no name to call; a step called from two places could run twice, and a hook must never go in twice |
| (c) a try/catch, or a list of delegates, in the source | plain to read | rewrites 660 lines that about 1000 open PRs sit next to |

## Rules of the copy

- **Order** never changes; text is only added inside a line.
- **Guarded:** a statement that is one call, and an `if`, loop or block without `return`. A block is one step: what stands inside it runs together or stops together.
- **Left as written:** all lines up to the one that creates the log, declarations and assignments (a later line may need the value), returns, a statement that has its own try. The build prints a line for each one of these that calls an `Apply*` or `Patch`; today there is none (661 steps, all guarded).
- **Steps that build on another one** (`jiltbreakup` on `ApplyWeddingCancel`'s hook, for example) are separate lines and stay so: before, the later one did not run at all; now it runs and its part inside the missing hook is never reached. Two calls that must not run without each other belong in one `ApplyX` or one block.
- **Compiler messages:** the copy starts with `#line 1 "<source>"` and has no line more, so file and line are the source's. The column is not.
- **Checks that read `mods/ts3fixes/src`** (hookbodies, realism, swap-stack-audit, probe-swap-order) see the source as before.

## Cost

661 try blocks without a throw run no extra code. The two methods get larger: `Apply` is 22 KB of IL with 566 try blocks and one local variable for each (4 bytes of stack each, so 2-3 KB; about 1600 after all open PRs), `ApplyTuned` 3 KB with 95. The game compiles each of the two once, at start. How long its Mono takes for a method with this many try blocks, and how much stack the frame needs, is **not measured**; there is no such Mono here to ask. A normal start with the package is the test.

## For testers

- `repro.ts` prints `ts3fixes step failed: ...` before the first step of a repro. When the failed step can hold a switch that the repro sets, the run ends with `FAIL: hollow repro: the fix under test is not (fully) installed`, which queue and loop already read as "no result". `Fixes.Apply stopped` counts for every switch, and so does a step whose file is not found.
- Which step holds a switch is read from the sources (`tools/harness/step-fails.ts`): the step's line in `Fixes.cs`, or the file with its body, names the switch. A switch that works through another fix's hook without being named there is not seen; the printed line is still there.
- Queue rows show the lines by themselves (`fixesApplied` in `queue.ts` takes every `X.Y: ...` line that is not `ok`).

## Check

`node tools/selftest/stepguard/run.ts`: a small `Fixes.cs` with throwing steps in the middle, compiled with the real `StepGuard.cs` and run. The steps before and after ran, in order; the failures are in the log with name, line and inner exception; a reset goes on; the same source without the guard stops at the first throw. A compiler error in the copy names the source line. For the real `Fixes.cs`: every step line is guarded, and the copy without the guards is the source byte for byte.

In game (to do): a normal start must show no `step failed` line in `patches` `.applied`.
