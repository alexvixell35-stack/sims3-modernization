# Handoff: native-event gate swap + `tools/native-reentry-audit.ts`, 2026-12-10

Branch to start from: `docs/native-reentry-followup-1210` (static audit, docs/405 §6, ledger §782 follow-up). Base: `merge/clouded-cost-1208v`,
which already carries the §5 gate (`kCloudedNativeEventDefer`, `CloudedVenues.cs` 313-350, counters 6176 / 6177). Nothing below is built.
Agent: `ts3-lane-builder` (Sonnet is enough for part A; part B is a script). Own worktree, `bugfix/native-reentry-swap-1210`.

## Why

docs/405 §6: world event 0x13 (`OnObjectPendingDestruction`), route callbacks (world event 0x39) and synchronous SACS events all run
managed code synchronously inside native frames that keep raw state after the call (destroy path `0x939420`, `Locomotion_UpdateAgent
0x957210` + the route listener lock `0x7521B0`, SACS driver loop `0x804580`). The §5 depth counter is raised only around
`LotManager.OnWorldEvent`, one delegate in each multicast; PlumbBob / PaperBoy (0x13), every route callback and every SACS sync
handler run outside it.

## Part A: gate swap (ts3fixes only, no native change)

1. Keep `sCbNativeEv` and `NevDefers` as they are; add swaps that raise the same depth (`Enter` / `try` / `finally Leave`, plain
   static, no `[ThreadStatic]`), one nested class per swap next to `NevWorld`:
   - SimIFace `World` private statics (cover every subscriber, mods included): `OnObjectLotUpdate(ulong, ulong, int, int)` (1831),
     `OnObjectPendingDestruction(ulong, ulong)` (1823), `OnLotAdded(ulong, bool)` (1783), `OnLotRemoved(ulong)` (1791),
     `OnObjectVideoStopped(ulong)` (1839).
   - `LotManager.OnRoutingEventHandler(object, World.OnRoutingEventArgs)` (public static, 768): route callbacks. Hot path (per walking
     Sim per tick): the hook body is the depth increment and the call, nothing else (no log, no counter in the hot path).
   - ScriptCore `EventQueue.OnNativeEvent(uint, uint, uint, string)` (private instance, EventQueue.cs 66): covers the permissive
     (`StateMachineClient.OnSynchronousEvent`) and `OnEvent` synchronous paths. Instance hook signature per the existing instance
     swaps (`SmcSetActor.cs`).
2. Then drop the `LotManager.OnWorldEvent` swap (the World statics cover it), or keep it if the World swaps fail to bind; log which
   set bound once (`cloudedborn: native-gate bound=world13,world11,...`).
3. Record the source in the probe line: a small `string` field set by each hook before `Enter` (`src=world11|world13|lotadd|lotrem|route|sacs`),
   appended to the existing `native-defer` line. Extend the regex case of that line wherever it is matched (`tools/harness` regexCases).
4. Same switch `kCloudedNativeEventDefer` (default ON, crash guard). No new counter needed; if one is wanted, reserve it with
   `ts3-agent-merge` (registry) before building.
5. Household / selected / unknown scope: unchanged rule from §5 (page-in lands at the next `CbStep`, no refusal). The routing and SACS
   hooks never skip or reorder EA work, they only raise the depth.
6. Tests: cloudinggates cases per new source (depth 0 / 1 / nested, exception resets depth), shape pins that every swap target name and
   argument list in Part A exists in `game-copy/decompiled` (pin by grep, not by copied code), mutants: remove one `finally`, drop one
   swap. `node tools/selftest/cloudinggates/run.ts` and `node tools/selftest-all.ts` 0 FAIL.
7. Check before building (static): the native side invokes `World.On*` by method lookup (`0x7896D0`, slot `+0x138`) and the route
   event through a delegate (slot `+0x134`); confirm that a `Patch` swap on such a method is what native reaches (it replaces the
   method's code [inferred, ledger §782 follow-up]). If not, swap the first managed callee instead (`LotManager.OnWorldEvent`, kept).

## Part B: `tools/native-reentry-audit.ts` (promote the scratch scripts of docs/405 §1)

- Input: `game-copy/analysis/callgraph/index.json` (via `tools/managed-callgraph.ts` loaders, reuse its code), `mods/ts3fixes/src`,
  `docs/data/swap-stack-audit.csv`.
- Steps: (1) entry handlers: every `World.On*` static, `LotManager.OnRoutingEventHandler`, `EventQueue.OnNativeEvent`, route and SACS
  callback registrations (`RegisterCallback`, `Add*SynchronousScriptEventHandler`); forward closure, depth 9, overrides expanded for the
  first hops; intersect with the swap rows. (2) From each reached ts3fixes hook, a source call graph to the heavy set (`CbPageIn`,
  `SpiBeforeSync`, `SpiSliceRest`, `PageInSlice`, `ClSlFlush`, `RcSliceFlush*`, `RcOut`, `FpoBegin`, `.Destroy`, `DestroyObject`,
  `CreateObject`). (3) Report each chain with its entry, hook, heavy sink and whether the sink is behind `NevDefers` (a heavy sink not
  behind the gate = FAIL).
- Output: a table on stdout, `--json` for CI; exit 1 on any ungated chain.
- Self-check (`--selftest`, also run by `tools/selftest-all.ts`): a fixture graph with one gated and one ungated chain, one cycle and one
  override; asserts the FAIL and PASS rows and the cycle stop. Regex tests for any source parser (project rule).
- Never print decompiled text; names and file:line only (`tools/check-docs-code.ts` stays green).

## Not in scope / open

- `sOnLotChangedDelegates` subscribers (docs/405 §4); the `[mgr+0x48]` cursor on agent removal and the SACS `[this+0x10]` vector name
  (ledger §782 follow-up, static checks).
- Run (later, by the chain, not by the builder): the docs/405 §5 repro (visitor leaves a lot whose home is clouded) plus one route-heavy
  world job; pass = `native-defer` lines with `src=` present, no crash, `ms/s` of route callbacks within noise of the §5 build.

## Push

`git -c credential.helper= -c credential.helper='!f() { echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f' push dev <branch>`

## Selftest state at handoff

`node tools/selftest-all.ts` on this docs-only branch ran past its 900 s timeout (not finished). It has 1 FAIL that the base already has (this branch changes no code): `tools/selftest/cloudedcensusflags/run.ts` "mutant does not compile: CENSUS tally: cloudable counter". Fix it in the builder lane or rerun the suite with a longer timeout before merging.
