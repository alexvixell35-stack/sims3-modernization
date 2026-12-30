# Handoff: do v0.3.5 / v0.3.6 saves load on the third fold? (2026-12-24)

Branch `feature/old-save-load-1224` (from `bugfix/third-fold-selftests-1224` f9f715be6d).
State: research done, **no queue written**, no dry run, no `test-audit.ts`, nothing run in game. Stopped at the context limit.

## Released files on disk (main checkout `game-copy/`) [verified by sha256]

| Release | asi | ini | ts3fixes.package |
|---|---|---|---|
| v0.3.5 Steam | `v035-public-release-1219/unz/ts3native.asi` (3343d54d) | same folder | `v035-public-release-1219/ts3fixes.package` (0140b3c5 = `v035-final4-1215-steam167`) |
| v0.3.5 EA | zip `ts3native-ea169-v0.3.5.zip`: asi 5308923c (= `earc-v035-1213b`), ini 59006bf5, package 78e88cc9 (= `v035-final4-1215-ea169`) | in zip | in zip |
| v0.3.6 EA | zip `v036-public-release-1221/ts3native-ea169-v0.3.6.zip` = `v036final3-1221-ea169` (asi 59f372ae, ini 7907fdb4, package 8b3f0908) | | |
| v0.3.6 Steam | `ts3native.{asi,ini}.v036final3-1221-steam167`, `ts3fixes.package.v036final3-1221-steam167` | | |

v0.3.6 Steam = published Steam files is [inferred] (only the EA zip is on disk).

## Proof that a job is not hollow (reuse, nothing to build) [verified in source]

- Job key `"agentArm": "sim_gone_load"` (`SimGoneLoad.cs`). On the load it reports `sim_gone_load_methods.droppedChecksums`
  (saved frame methods the new build refused, up to 64) and `sim_gone_load_saved_frames` (restored frames per Sim).
- Checksum = FNV-1 of the IL without tokens (`tools/il-checksum.ts`), so a released hook's checksum computed from the released
  DLL, present in `droppedChecksums`, proves the save held that frame and the new build dropped it. Works for v0.3.5 too
  (`savestackdump` is not in the v0.3.5 package; v0.3.6 has it and it names frames at save time).
- `tools/harness/sim-gone-diff.ts` parses the result line. Missing intersection = HOLLOW, never PASS.
- A released frame whose checksum equals another new method is remapped, not dropped (counter 760), and is not in that list:
  v0.3.6 `LsfGhostHook.GhostHook` into `BfxSingedHook.AddHook` (see hookframes-review-1224.md). No reliable way to catch it
  was found (a Sim asleep in `GhostToSim`); not covered.

## Cases

Do not rely on one chosen hook. Use an ordinary busy save: a household Sim at work in a rabbit hole, another walking or in a
two-person social (docs/1016 table: `LoopIdleHook`, `BuRouteHook`, `SfHook`, `SrSetupHook` often hold a sleeping Sim), then judge
"droppedChecksums holds at least one released hook checksum". Career hooks named in the first brief (WorklotHook, GradHook,
ReqHook, SetupHook) are clouding household hooks: whether the released defaults install them was not checked.

Checksums gone on the new side: 102 hook methods for v0.3.5, 77 for v0.3.6 [verified by script, against
`thirdfold1223s-steam167`, which is OLDER than f9f715be: rerun against the merger's build]. Not filtered by "can sleep"
(`tools/old-frames.ts` on `bugfix/old-frame-check-1224` does that).

```js
// node tools/extract-assemblies.ts <dir>/{head,v035s,v036s} <package>, then:
import { methodSums } from './tools/il-checksum.ts';
const d = n => methodSums(`<dir>/${n}/Ts3Fixes.dll`, 'Ts3Fixes');
const head = new Set(d('head').map(m => m.sum));
for (const r of ['v035s', 'v036s']) console.log(r, d(r).filter(m => !head.has(m.sum) && /Hook/.test(m.type)).map(m => m.type + '.' + m.method + ' ' + m.sum.toString(16)));
```

## Next

1. Queue, per release: make job (released asi + ini + package, `releaseDefaults`, steps of repro `save-stackmap-make-off`
   without its `savestackmap` steps, `save_game`), load job (new build placeholder, `agentArm: sim_gone_load`, `save_census`,
   run on, `sims_activity`, save again), reload job. Template: `queues/save-stackmap-1214-ea.json`, `scriptErrorsMax: 0`.
2. A small verdict (or `logRequire` on the result line) for the checksum intersection.
3. `test-audit.ts`, queue dry run. Estimate [inferred from the template's limits]: about 15 min per release, 30 min total.

## Update (second agent, stopped at the context limit): verdict tool done, queue NOT written

Done: `tools/harness/oldsave-verdict.ts` (self-check OK, never run on real logs). It builds the gone list from the packages the
queue's make and load jobs pin, so a repin needs nothing regenerated. `--gone <old.package> <new.package>` prints the list.
`sim-gone-diff.ts` no longer runs its main on import.

### Changes the plan above [verified by `--gone` against thirdfold1223s-steam167, older than f9f715be]
- Gone hook lines: 93 (v0.3.5), 69 (v0.3.6).
- `BuRouteHook`, `LoopIdleHook`, `SfHook`, `SrSetupHook` are NOT gone. The walk / social / garden situation of
  `save-stackmap-make-off` drops nothing of ours: that queue would be HOLLOW.
- Gone for both releases and likely to hold a sleeping Sim [inferred, check in source before writing steps]:
  `RabbitHoleHook.EnterPre` (also `RhDirect`, `RhOutside`). So make the save with household Sims entering or inside a
  rabbit hole (work hours or a rabbit hole interaction). Check it is installed with released defaults and sleeps.
  v0.3.5 only: `PrHook.RouteHook`, `PaPlanHook.PlanHook`, `WrmHook.PlanHook`, `ScChairHook.RouteHook`.
- Career hooks (`CloudedRabbitHoleHousehold.cs:970`) install only with `kCloudedRabbitHoleHousehold` / `..Hold`
  (line 336), clouding switches. Add logForbid `^ts3fixes: settings on: .*kClouded` to the make jobs to prove they are off
  [off in released defaults: inferred from the v0.3.6 smoke's same rule].

### Queue to write: `tools/harness/queues/oldsave-third-1224.json` (the verdict reads this name)
- Jobs `oldsave-{make,load,reload}-{035,036}`, edition steam, `independentJobs` off, `scriptErrorsMax: 0`, est 6+5+4 min each
  release (30 min total).
- make: released asi / iniBase / package, `releaseDefaults`, save `Baseline-BP`, new repros `oldsave-make-{035,036}`:
  setup of `save-stackmap-make-off` without its `patches` steps (that switch is not in the releases), then `sims_activity`,
  `list_sims {scope: world}` at pause, `save_game oldsave-035` / `-036`.
  035: `game-copy/v035-public-release-1219/unz/ts3native.asi|ini`, `game-copy/v035-public-release-1219/ts3fixes.package`,
  version `0.36.350-v035rc1`. 036: `game-copy/ts3native.{asi,ini}.v036final3-1221-steam167`,
  `game-copy/ts3fixes.package.v036final3-1221-steam167`, version `0.36.372-v036rc4`.
- load: new build placeholder `game-copy/ts3native.asi.REPIN-third-fold-steam167` (same suffix ini, package, agent),
  `agentArm: sim_gone_load`, repro: autopilot, pause, `sims_activity`, `list_sims`, `autonomy household enabled true`
  (the make setup turns it off and it is in the save), `set_speed normal` waitS 60, `sim_gone_load {}` max 400000,
  `sims_activity`, `list_sims`, `save_game oldsave-035-2`.
- reload: same new build, save `oldsave-035-2`, pause, `sims_activity`, `list_sims`, run 60 s.
- Then `test-audit.ts`, queue dry run (stand-in `thirdfold1223s-steam167`), index line in docs/index.md.

## Queue written (third agent)

`tools/harness/queues/oldsave-third-1224.json`: oldsave-{make,load,reload}-035, 3 jobs, est 6+5+4 min (~15 min). Never run.
v0.3.6 is out of the queue: its cover is the static check `tools/selftest/oldframes/run.ts`, no game proof.
Dry run with a `thirdfold1223s-steam167` copy: preflight ok; only pin-age WARNs (expected, gone after repin).
`test-audit.ts --at gate` on the copy: one V `save-matrix` line, about the branch diff's save-path files, not this queue: needs a saveMatrix job elsewhere or a waiver.

- v0.3.5: the household Sim walks to a bought dining chair; `ScChairHook.RouteHook` (seatclash + seatclashhh default ON, gone in new build). Installed: verified in source. Walk sleeping under it: inferred. Chair placement by `buy_object` and the "sit" interaction name: never run.
- v0.3.6: the only gone hook that sleeps is `RabbitHoleHook.RhDirect` (rabbitholedirect ON), which returns before any sleep for household Sims [verified in source at 09baaeb69c; scan of gone methods for sleep/route calls]. `EnterPre` returns before EA's entry for them. The verdict tool requires a refused household stack, so **v0.3.6 will read HOLLOW**. Its three jobs were dropped.

Start (from a checkout holding this branch's queue, repros and game-copy; after repin):
`node tools/harness/queue.ts tools/harness/queues/oldsave-third-1224.json`
Verdict: `node tools/harness/oldsave-verdict.ts`
Repin (replace `REPIN-third-fold-steam167`): `game-copy/ts3native.asi.*`, `game-copy/ts3native.ini.*`, `game-copy/ts3fixes.package.*` (load and reload jobs), `game-copy/ts3agent.package.*` (queue `agentPackage`).

