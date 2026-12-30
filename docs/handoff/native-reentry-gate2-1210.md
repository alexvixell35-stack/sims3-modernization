# Handoff: native re-entry gate at the shared dispatchers (docs/405 §6), 2026-12-10, WIP at the 200k context cap

Branch `feature/native-reentry-gate2-1210` (worktree `.claude/worktrees/native-reentry-gate2-1210`, game-copy junction inside), base
`merge/clouded-cost-1208v` 9c37a9972 + 8eda67722 (brief `docs/handoff/native-reentry-followup-1210.md`). NOT run in game.

## Open question answered (static, verified)

The swap does reach native callers. `World_RegisterCallbackMethodImpl` stores type + method name strings (SimIFace World.cs
`RegisterCallbackMethod(worldEvent, "Sims3.SimIFace.World, SimIFace", worldEvent.ToString())`); `World_FireEvent 0x78F2B0`
calls host slot `+0x138` (`0x78F363`) = `0xD7D2F0`, which resolves the name to a MonoMethod (`0xD7C660` at `0xD7D53A`) and calls
`mono_runtime_invoke 0xEA1090` (`0xD7D5AC`) with it [verified disassembly, capstone]. `Patch` / `SwapMethod` rewrites that same
MonoMethod in place and keeps its name (offset 0x18 skipped), so the name lookup finds the swapped method and the hook body runs.
Route handlers and `EventQueue.OnNativeEvent` are reached through managed delegates on the MonoMethod: same mechanism (every
existing delegate-target swap). Condition: the target is not compiled at tuning time (Patch refuses and logs; fallbacks bind).

## Done (uncommitted parts committed as WIP with this file)

- `CloudedVenues.cs`: swaps on World `OnObjectLotUpdate` / `OnObjectPendingDestruction` / `OnLotAdded` / `OnLotRemoved` /
  `OnObjectVideoStopped`, LotManager `OnRoutingEventHandler` + `OnRoutingEvent_ObstaclesEncountered_Handler`,
  `ScriptCore.EventQueue.OnNativeEvent` (instance, `NevSacs`); fallbacks `LotManager.OnWorldEvent` (only if 0x11 or 0x13 failed) and
  `StateMachineClient.OnSynchronousEvent`. Hooks = Enter(src) / try / finally Leave(prev), nothing else (hot path).
  Line `cloudedborn: native-gate bound=...`; probe lines get ` src=`; counter [6206] (reserved `fixes-6206`) = defers from
  the extended sources. Harness op `CloudedBornCheck("nevforce:world13|video")` (reflection fire, id 0, one-shot subscriber).
- `CloudedVenuesCore.cs`: `NativeEvDepth.Enter(string)/Leave(string)/Src/Run(src, body)`, `ExtendedSrc`.
- `tools/selftest/cloudinggates`: 10 sources x depth/nesting/exception cases; 7 new core mutants (120/120 killed), 3 shape checks
  (finally per Enter, every target swapped, hot-path hooks depth+call only; 16/16), decompile signature pins (10/10).
- `tools/native-reentry-audit.ts` + `--self-check` (fixture: gated/ungated, cycle, override, reviewed pair; 6 mutants killed).
  Real run: 44 chains, 0 FAIL, 2 REVIEWED (all from `OnRoutingEvent_ObstaclesEncountered_Handler` via overrides: evidence the 0x3A
  swap was needed).
- `tools/selftest/cloudedcensusflags`: green on this base (117/117), no fix needed.
- Build `build/ts3fixes.package`, staged `game-copy/ts3fixes.package.native-reentry-gate2-1210`, sha256
  `3f33f0b9b857916921271c51aa9c320023c74bb98e0f772353319e30380c27fd` (NOT yet in builds.json).
- Repro `clouded-nevgate-bp` (tools/harness/repros.json) + queue `tools/harness/queues/clouded-nevgate-1210.json` (correctness,
  NOT started, dry-run NOT yet run).

## Left (next agent, ~30-45 min)

1. `node tools/harness/queue.ts tools/harness/queues/clouded-nevgate-1210.json --dry-run` (fix regexCases / keys if it complains).
2. `node tools/builds.ts add game-copy/ts3fixes.package.native-reentry-gate2-1210 --name ts3fixes.native-reentry-gate2-1210 --kind ts3fixes --sha256 <h> --commit <c> --note "docs/405 §7"`.
3. docs/405 new §7 (above: answer, swaps, src, counter 6206, audit result, EA 1.69: managed only, no address), docs/index.md
   line for the tool, docs/51 ledger row (inferred: 0xD7C660 caches or not, irrelevant to the swap), registry.md row 6206 (copy from
   main checkout), PLAN.md line, docs/registry; `tools/check-docs-code.ts`.
4. `node tools/selftest-all.ts` 0 FAIL (a game job ran during this lane: vanilla.ts may fail; say so), native selftest unchanged
   (no native change). Pre-mortem: Patch refused on a compiled target (EventQueue.OnNativeEvent if a queue fired before tuning)
   -> bound line lacks `sacs`, fallback `sacs-smc`; queue bound regex then FAILs on purpose.
5. Commit (`✨ ...`, last line `Assisted with AI`), push to dev with the personal-token helper (brief "Push").
6. Remove the game-copy junction only via `node tools/harness/cleanup.ts worktrees --apply --branch feature/native-reentry-gate2-1210` when done.
