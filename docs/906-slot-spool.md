# 906: Slot spool, several small game jobs in one load

Tools only (no game switch). Built from docs/901 §4.6. Agents with short repro jobs drop a job file into a spool instead of
holding `game.lock` for a 25-minute run of their own; one runner packs every compatible job into one game load, runs each
job's firings in turn, and gives each job its own result dir, verdict and `.done` marker. Plain solo runs
(`flock game.lock ./sNNNN-run.sh`) work as before.

Files: `tools/harness/spool.ts` (packer, in-game driver, verdicts, `--self-check`), `tools/harness/spool-run.sh` (runner:
`game.lock`, Bin pair check against `bak-s612-baseline/pair.sha256`, install, phasesoakr load, early quit, Bin pair and Mods
restore, `./bu-run.sh restore`, done markers). Paths below: `$RUNS` = `~/dev/ts3-runs` (env `TS3_RUNS`).

## 1. How to use it (agent side)

```sh
# 1. drop the job (one file per job, name <id>.job.json)
cat > ~/dev/ts3-runs/spool/s1450-foo.job.json <<'EOF'
{"id": "s1450-foo", "repros": ["observatory-stardust-msg"], "minutes": 2,
 "done": "~/dev/ts3-runs/s1450-foo.done"}
EOF
# 2. see the plan (nothing runs)
tools/harness/spool-run.sh --dry-run
# 3. start a runner in the background; it waits for game.lock and packs whatever is in the spool then
SPOOL_RUN=s1450 nohup tools/harness/spool-run.sh > ~/dev/ts3-runs/s1450-spool.out 2>&1 &
# 4. wait for your own marker (never for the runner's)
until [ -e ~/dev/ts3-runs/s1450-foo.done ]; do sleep 30; done; cat ~/dev/ts3-runs/s1450-foo.done
```

Every submitter starts its own runner. A runner that gets the lock after another runner already took its job finds the spool
empty and ends at once, so no job waits for a runner that never comes. Jobs that do not fit the load stay in the spool for
the next runner. `SPOOL_RUN` names the run log `$RUNS/<run>.log` and the marker `$RUNS/<run>.done` (written last, after all
job markers); take the run number from your own range.

## 2. Job file

JSON, `$RUNS/spool/<id>.job.json`. `~` and `$HOME` in paths are expanded.

| key | required | meaning |
|---|---|---|
| `id` | yes | `[A-Za-z0-9_.-]+`, unique; also the default result dir name |
| `repros` | one of | list of `tools/harness/repros.json` ids (from `repo`); each runs as `repro.ts run <id> --no-load [--set ...]`; repros with `loop` or save `menu` are refused (run those solo) |
| `steps` | one of | ts3agent steps `[{cmd, args?, waitS?, optional?}]`, sent in order; a firing passes when every non-optional step answers ok |
| `minutes` | yes | the job's share of the load, all firings together (packing budget; a firing stops at 1.5x) |
| `save` | no | save name without `.sims3`; default: the repros' save, or `any` (pure checks, steps that need only a world) |
| `world` | no | world for an `any` load, default `Sunset Valley.world` |
| `arms` | no | `[{name, set?: {switch: bool}}]`, at most two; default one arm `def`. Two arms A,B fire A,B,B,A (repro-loop.ts ABBA) per cycle; `set` = ts3fixes `patches` switches set before each firing (`--set` of repro.ts). ini / asi arms need a solo run |
| `repeat` | no | cycles, default 1 |
| `earlyfix` | no | ts3fixes switches on from the main menu for the whole load (`sw` or `sw:false`) |
| `verdict` | no | `{rule, must?, mustNot?}`. `rule`: `pass` (default; every firing passes), `fix` (two arms: every firing of the first arm FAILs and every firing of the second PASSes), `report` (PASS when all firings ran; counts only). `must` / `mustNot`: regexes over the job's whole output (repro.ts cuts step answers at 160 characters unless the step has `max`) |
| `resultDir` | no | default `$RUNS/spool-results/<id>` |
| `done` | no | marker path, default `<resultDir>/<id>.done` |
| `repo` | no | worktree whose `repro.ts` / `repros.json` run the repros, default the runner's worktree |
| `fixes` / `agent` / `native` | no | ts3fixes / ts3agent package, native dir with `ts3native.asi` + `.ini`; defaults `SPOOL_FIXES` / `SPOOL_AGENT` / `SPOOL_NATIVE` (see `spool.ts`); jobs pack only with the same three |

A job whose steps, `until` polls or repro cleanup send a command the job's agent build does not have is refused at
normalize (moved to `spool/bad/` with the reason). The command table is read from the agent package itself (the ts3agent
DLL keeps each `Dispatcher.Register` name as a .NET user string; exact match), else from `repo`'s `mods/ts3agent/src`;
harness-run commands (`delete_scratch`) are skipped. (2026-12-10: `ungreeted-frontdoor` called `native_set`, which only
the loop runners handle, and spent a load on `unknown command`.)

Results per job in its result dir: `firing-<n>-<arm>.txt` (full output), `fired.json`, `verdict.json`
(`{id, run, verdict, reason, loadJobs, loadOverheadMin, loadSavedMin}`). The `.done` marker holds one line:
`PASS|FAIL|VOID <id> (<run>): <reason>`. VOID = the job did not run in full (load failed, game died, Bin pair differed);
resubmit it.

## 2b. A repro that hangs the game

After each repro that failed, `drive` pings the agent until it answers, for up to 90 s (`SPOOL_HUNG_S`). Most steps without a reply are only slow: the
agent's task waits inside EA's code while the game runs on, and until it is back every command fails at once. In r22-w1 (2026-12-22) that cost 18 repros in
10 s, in r22-q7 four in 4 s. When the agent answers, the job goes on.

No answer in that time, or no game: the repro is noted as `HUNG` and is never repeated, the place is kept in `taken/<run>/drive-state.json`, and `drive` ends
with exit code 5. `spool-run.sh` ends the game, loads again (same packages, same world or save) and goes on with the repros that are left, at most twice per run
(`SPOOL_RESTARTS`, 0 = never). What no restart is left for is noted as `NOT RUN`. The verdict line names both; a `fix` job with a hung repro is VOID.
`taken/<run>/phase-dirs.txt` lists the logs of all loads (`mustLog` / `mustNotLog` read them all), `phase-dir.txt` the last one.

## 2c. A native that does not match the package

ts3fixes asks ts3native through `Route.GetOption2` with values no option has. A ts3native that does not know a question hands it to the game, and the game may
answer true. From 2026-12-19 to 12-22 the loads ran v0.3.5 and later packages with an older native: `readyowndone` asked JOBBUSY question 3, the native knew 0 to 2,
and route plans waited out their cap of 1000 frames, 35 to 60 s each (docs/2237).

- Before a load `spool-run.sh` runs `spool.ts check-native <package> <asi>`. It reads the channels out of the package's IL and looks for each in the `.asi`; questions
  added to a channel later are in its table `ASKS`, and the highest one the native knows is read from its code. A pair that does not match makes the jobs VOID
  before the game is touched. `SPOOL_NATIVE_OK=1` runs it anyway.
- After a load every verdict carries `ROUTES STUCK` when at least 5, and a fifth, of the slow route plans in the log took 30 s or more, whatever the cause.

A new question in an old channel needs a row in `ASKS`; without one only the second check sees it.

## 3. Packing rules

Oldest job first seeds the load; each later job joins when it clashes with none of the jobs already in and the minutes still
fit (`SPOOL_MAX_MIN`, default 25). Clash: different saves (a job on `any` joins any save), different worlds on an `any` load,
different packages, an `earlyfix` switch on in one and `:false` in the other, an arm switch of one job set by another job's
arms or `earlyfix`, repros less than 150 m apart (numeric `area`, the `repro.ts run-many` rule) or in the same named area
(e.g. `"services"`), or a Sim shared between repros. `--dry-run` prints why a job waits. Jobs run one after another inside the
load (the agent mailbox takes one command at a time); a save load is paid once for the whole pack (`cycle.ts --save`).

## 4. Gain

Per packed job past the first, one game start + world load (+ save load) and one quit are saved. `summary.txt` in
`$RUNS/spool/taken/<run>/` and every `verdict.json` carry the measured overhead and the minutes saved against solo runs.
Smoke s1440 (2026-12-04; `observatory-stardust-msg` + `bowling-lane-wait`, pure checks, one Sunset Valley load, CI asi
ci-47036744316): both PASS with their own verdict and marker; game start to live idle 2.2 min, both jobs 13 s, quit 11 s,
so the pack saved one 2.4-minute start + load + quit against two solo runs, and one lock wait for the second agent. Bin pair
back at the s612 baseline after the run. Saves grow with the world (a Bridgeport or save load costs more) and with the
number of jobs per load; a solo `sNNNN-run.sh` also sits out its whole phase length unless its DRIVE quits early.

## 5. Checks

`node tools/harness/spool.ts --self-check` (packing rules, ABBA order, verdict rules, bad jobs refused); runs in
`selftest-all`.
