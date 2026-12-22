# 368. Benchmark from the Apex launcher: tools manifest and runner protocol

2026-12-01, branch `feature/bench-launcher-contract-1201`. Builds on docs/315 (runner), docs/317 (result files). Apex only calls the tool; it never
embeds benchmark logic.

## 1. Install (Modernization release)
The release zip (`tools/mts-zip.ts`, Game\Bin layout) adds, next to `ts3native.asi`:
`Game\Bin\ts3modernization\bench\TS3Bench.ps1`, `TS3Bench.cs`, `ts3agent.package` (bench test agent with `session_lock`, builds.json
`ts3agent.package.m1121b` or newer, default input `build/ts3agent.package`, `--agent` to override) and the manifest `Game\Bin\ts3native.tools.json`.
The launcher treats "Modernization installed" = `Bin\ts3native.asi` + `Bin\ts3native.tools.json`. The flat CI / experimental `ts3native-<tag>.zip`
(asi + ini only) is unchanged; the bench payload ships in the Game\Bin-layout zip only [the agent package cannot be built in CI: it compiles against EA files].

## 2. Manifest (generic, one entry per tool)
`{schema:1, version, tools:[{id:"benchmark", title, description, minutes, runner:"ts3modernization/bench/TS3Bench.ps1", args:["-Launcher"],
options:[{id:"quick",label,args:["-Arms","on"]},{id:"compare",label,args:["-Arms","ab"]}], result:"bench-v1", needsGameClosed:true}]}`.
Adding a tool = one manifest entry (`toolsManifest()` in tools/mts-zip.ts) + a runner that honours the same protocol. Extension: `minutes` on options.

## 3. Run protocol
`powershell.exe -NoProfile -ExecutionPolicy Bypass -File <Bin>\<runner> <args> -ResultJson <path>` (5.1 and 7 both pass the selftest).
- stdout: `progress: <0-100> <text>` lines, final line `result: <path>`. Exit 0 pass, 1 fail, 2 cancelled.
- `-Launcher`: no prompts; game folder derived from the runner location (`<install>\Game\Bin\ts3modernization\bench`), newest non-bench save copied
  to `TS3Kit-Bench` (original hashed before / after, `original_save_untouched`), `-Arms on` = one run as installed, `ab` = `on` then `off`
  (`ts3native.asi` moved to `.bench-off` for the arm; one run per arm, no ABBA reversal). Agent package: `bench\ts3agent.package` next to the runner.
- Cancel: kill the tree (exit 2 cannot be written), or create `<ResultJson>.cancel` for a clean `cancelled` result. Self-heal: `bench-state.json`
  (user folder `TS3Kit-Bench`) is written before the first change; the next start (and `-Cleanup`) removes the save copy, the agent package and puts
  `ts3native.asi` back from `.bench-off`.
- Result JSON `bench-v1`: schema 1, status, reason, version (from the manifest), started, minutes, arms[name,fps_avg,fps_p1,hitch_p99_ms,hitch_max_ms,
  over_250,over_1000], report_zip (empty), log. fps_avg = mean of the 1 s frame-counter samples of live/buy/cas/lots, fps_p1 = 1st percentile of them,
  hitch_p99_ms = worst phase p99 tick, hitch_max_ms = longest tick. Extensions: `original_save_untouched`, `bin_restored`, `asi_sha256`, `noise`.
- Send logs: log, summary, `adaptdiag-bench.txt` and `bench-<stamp>-launcher.jsonl` (the same JSON) land in `Game\Bin\adaptdiag-bench*` (docs/317 §3).

## 4. Tests
`node tools/selftest/kitbench/run.ts` (arm row maths, JSON shape, exit codes) and `node tools/mts-zip.ts --self-check` (entries, manifest, vet refusals).

## 5. Collectors (Apex and others add their own measuring)
Result JSON extensions: `metrics` = `[{source:"modernization|apex|...", name, value:number, unit:"ms|fps|MB|%|count", arm}]` (`arm` is an extension) and `warnings` (strings).
The runner's own rows (source `modernization`, per arm): `script_errors`, `load_s`, `save_s` (seconds, unit `count`); no new measuring was added.
A collector is `Game\Bin\<name>.benchcollector.json` = `{schema:1, source:"apex", kind:"ps1|exe", start:{runner,args:[]}, stop:{runner,args:[]}, timeoutSec:30}`.
- Paths: `runner` relative to Bin, inside it, no absolute path, no `..`, must exist; `args` is a list; source `[A-Za-z0-9_-]{1,24}`; timeout 1..300 s.
- At the start of the measured phase (world loaded, before live play) the runner runs `start`, after lot streaming (before the save) `stop`. ps1: `powershell -NoProfile -ExecutionPolicy Bypass -File <runner> <args> -OutDir <dir>`; exe: `<runner> <args> --out-dir <dir>` (cwd Bin; same dir for both calls; one dir per collector and arm under `Game\Bin\adaptdiag-bench\collect-*`). Exit 0 = ok.
- `stop` must leave `<dir>\metrics.json` = `{metrics:[{name,value,unit}]}`; rows with a non-numeric value are dropped, an unknown unit becomes `count`, `source` is forced to the collector's, `arm` is added.
- A bad file, refused path, timeout (process tree killed), non-zero exit or missing metrics.json never fails the benchmark: a log line, a string in `warnings`, and a row `{source, name:"collector_error", value:1, unit:"count"}`.
- Apex can ship e.g. `ApexRadiance.benchcollector.json` for renderer GPU frame times. Selftest: fake collector (start / stop writing metrics.json), a timing-out one, a refused path.

## 6. Shared tool lock
`Game\Bin\ts3tools.lock` = `{pid, tool, started}`, created exclusively once the run is about to change anything (after the dry-run exit), removed in the final cleanup. A live pid holding it: exit 1, reason `another tool is running`; a dead pid: stale, healed and taken. Manifest entry `drivesGame: true`. Selftest: free, live, stale, release.
Follow-up: the TS3Kit menu modes do not start the game themselves, so nothing to guard there; a future game-driving tool calls the same two helpers (`Enter-ToolLock` / `Exit-ToolLock`).

## 7. Smoke
2026-12-01 on this machine (Steam 1.67, Bin state apex, newest save copied, `-Launcher -Arms on`, harness agent package moved out for the run) [verified: measured]:
- Run 1 (before collectors / lock were added): pass, 12.3 min, fps_avg 53, fps_p1 20.1, hitch_p99 696 ms, hitch_max 7529 ms, over_250 191, over_1000 5, noise quiet.
- Run 2 (final runner, with a fake apex collector in Bin): pass, 15.2 min, fps_avg 47.5, p1 14.3, p99 1211 ms, max 9987, over_250 286, over_1000 11, noise "noisy (rerun)" (not a measurement); metrics merged `apex fake_gpu_ms 3.5 ms`, `script_errors 0`.
- Both: original save hash unchanged, `TS3Kit-Bench` copy + agent package removed, `ts3native.asi` sha256 before = after, Bin state restored by turbo-compat. Not run in game: `-Arms ab` (off arm), cancel / self-heal after a kill, version read from a real manifest (no manifest installed here, `version` was empty).
