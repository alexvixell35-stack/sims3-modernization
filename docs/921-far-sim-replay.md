# 921. Far-Sim offline replay (DT-1) and in-game hour hash (DT-2), 2026-12-04

Renumbered from docs/920 (taken by LZ-1 on `feature/lz1-lazyprobe-1204`); DT-2 is §8.

Package DT-1 of docs/340 §6.3: replay the far-Sim machine (`FarSimModel.cs`, spec docs/345) offline from recorded
inputs and compare trace hashes over 2 runs in recorded order and 1 in shuffled evaluation order. **Built, self-check
PASS, not run on a game recording yet.**

## 1. What is built

- `mods/ts3fixes/src/FarSimRecord.cs`: `RecMachine` stands in for `FarSimModel.Machine` in the shadow
  (`FarSimShadow.cs`, the same members). With switch `farsimrecord` it writes `farrec` lines over the ts3native text
  channel (docs/188) to `ts3native.log`; without it, it only forwards. Pure like the model (no game types), so the tool
  compiles it too.
- `tools/selftest/farreplay/` (`run.ts`, `Replay.cs`): the replay and its self-check.
- Switch `farsimrecord` (ts3fixes, default off, read when the shadow starts; needs `farsim`, `farsimshadow` and
  ts3native `[UserDiag]`). No counters, no model change.

Why a writer: the shadow wrote no inputs, only its start line and the totals tables (docs/354), and `[Diag] FarTrace`
(docs/345 §13.1) is not built. The `farrec` lines below are the minimal recording; they take the place of that file
for DT-1.

## 2. Usage

```
node tools/selftest/farreplay/run.ts                                              self-check (synthetic records)
node tools/selftest/farreplay/run.ts <ts3native.log> [--shuffle <seed>] [--runs N]
```

Runs 1 and 2 replay in recorded order, runs 3 .. N (N >= 2, default 3) in shuffled Sim order with seeds `seed`,
`seed + 1`, ... (default 1). Per session it prints each Sim's line count and hash (run 1), each run's total hash,
missing and left-over answers, the game trace hash, and the first 10 Sims that differ. Exit 0 pass, 1 fail, 2 usage,
unreadable file or no session.

Pass: every run has run 1's hash and no line is malformed; with the records' model version equal to the compiled one,
also run 1 = the game's own trace (`E` lines) and no answer missing or left over.

## 3. Record format 2 (`FarSimRecord.kFormat`)

One item per line: `farrec <kind> <fields>`, decimal integers separated by spaces; text before `farrec ` (the log
prefix) is ignored. A session runs from `H` to `R`, or to the next `H` or the end of the file.

| Kind | Fields | Written at |
|---|---|---|
| `H` | format, model version, every `Cfg` field as `name=value` | machine created (shadow start) |
| `C` | tick, every `Cfg` field | `Reconfigure` (every Cfg change of the shadow goes through it) |
| `B` | tick, id, excl, dCm, flags (1 parked, 2 trigger, 4 safe), home | `Boundary`, when the Sim had a record before or has one after (otherwise the call changed nothing) |
| `P` | tick, id, home | `PlanChanged`; home = the record's `Home`, which the shadow sets first |
| `L` | tick, id, ok | `GoLiveDone` |
| `G` | id | `Gone`, and `EndPass` as one `G` per record the pass did not see |
| `Q` | id, day | `PlanOf` (it fills the plan cache, so it changes which questions come later) |
| `D` | tick, budget | `Drain` |
| `A` | tick | `Audit` |
| `F` | tick, why | `PromoteAll` |
| `R` | none | `Reset` |
| `X` | tick, id, why | `Forced` (format 2: the FS-8 / FS-9 callers, EA push, flush, no safe point, scope) |
| `S` | tick | `StandDown` (format 2) |
| `a` | id, kind, arguments, answer | an `IInputs` answer the machine asked: `x` Excl; `w` WakeMin; `s` Shift (day; has, start, end, place, school); `n` VenueCount (day); `v` Venue (day, index); `t` TravelMin (from, to); `p` VisitPermille (day); `o` VisitOk (day, minute) |
| `E` | tick, id, ti, from, to, why (ordinals of docs/345 §4.1, §5.2) | each trace line of the game's run |

- Answers belong to the Sim that asked. `n`, `v` and `t` carry no id: they go to the Sim whose `WakeMin` was asked last,
  because `BuildPlan` asks it first. The replay hands out each key's answers in recorded order. A Sim asks its own
  questions in the same order whatever the order of the Sims, so a shuffled run gets the same answers.
- Shuffle: per-Sim calls (`B`, `P`, `L`, `G`, `Q`) between two whole-machine calls (`D`, `A`, `F`, `C`, `R`) touch only
  their own record (draws keyed by id, due heap ordered by (due, id), docs/345 §7.2, §8). The Sims of each such batch are
  permuted; each keeps its own order.
- Hash: `FarSimModel.TraceHash` (docs/345 §13.1); a Sim's hash is the same fold over its own lines.
- `kFormat` is the value docs/900 call 15 `TraceFormat` should answer (Q13). The constant is not in a model file; FX-1's
  surface can return it, or own it and this file read it.
- Size: about 2 lines per far Sim per boundary pass (`B` and the audit's `x` answer), so about 3,500 lines per sim hour
  with 150 far Sims. A line costs one native call per 4 characters.

## 4. Model versions

`H` carries the model version. Any build replays any records: the Cfg comes from the records (a v2 default such as
`VenueGoPct` 75 does not leak into a v1 replay), and a Cfg name the model does not have counts as a missing answer. With
the same version run 1 must reproduce the game's trace; with another version (a v2 plan asks other questions) the game
trace is not compared, only the runs with each other. Checked by hand with the v1 model (main) and the v2 model of
`feature/farsim-calib-1204`, each on v1 and v2 records: 4 PASS, the game trace compared for the 2 matching pairs.

## 5. Self-check

Synthetic records only: 60 Sims, 6 sim days of the shadow's frame through `RecMachine` (Cfg switches, a drain and a
boundary pass every 5 sim minutes, go-lives, a home move, a Sim that leaves, a gone poll, audits, hourly plan reads, a
reset), with venue answers that change as the run goes. Checks: every line fits DiagLine's 470 characters; a failing
sink stops the recording; 3 runs = the game trace = a run with the recorder off; the shuffle reorders; an
order-dependent mutant (its `WakeMin` answer depends on the evaluation order) passes runs 1 and 2 and is caught by the
shuffled run; records of another model version; a lost trace line; another format. DT-2 (§8): the hour lines are the same
with and without the recorder, consecutive from hour 0, none late, and each hour's count and hash equal the recorded trace's;
a changed input (one Sim's exclusion from day 3 10:00) shows first in `inputs` at the first close after it, and no hour
with equal inputs has another trace.

## 6. Limits

- The replay uses the recorded `DueBudget`; budget 1 / 8 / unlimited (docs/345 D3) stays in FS-1's selftest.
- Format 2 (DT-2) adds `X` (`Forced`) and `S` (`StandDown`) to `RecMachine`, so FS-8's calls (`FarSimOwn.cs`,
  `FarSimPark.cs` on `feature/fs8-hold-1204`) are recorded once they go through it; format 1 records still replay (format 1
  is format 2 without them). The round-3 merge's forwarding methods give way to these.
- `farsimrecord` is read at shadow start; a change takes effect at the next start.
- Lines the text channel loses make the replay fail (missing answers or another trace). That is the intended reading.

## 7. What DT-2 needs next

DT-2 (docs/340 §6.3, docs/345 D7): one rewind snapshot run twice with recorded inputs replayed, trace hash per sim hour.

1. A way back in: run 1's `farrec` lines must reach run 2 in game. The text channel only writes; a ts3native read op
   or a file the mod can read is needed.
2. `RecMachine` in replay mode: answers and boundary events from the records instead of `FsInputs` and the pass. The
   `Ans` class of `Replay.cs` is that source and can move into `FarSimRecord.cs`.
3. `[Diag] FarTrace` per sim hour: trace lines carry nominal ticks up to one sim day late (catch-up bound, docs/345
   §7.3), so an hour's hash closes a day after the hour. Offline, this tool can compute it from the `E` lines.
4. A harness job pair on one save, with `farsim`, `farsimshadow` and `farsimrecord` on, and the compare step.

## 8. DT-2: hour hash in game and replay mode (2026-12-04, built, self-checks PASS, NOT RUN)

DT-2 of docs/340 §6.3 (docs/345 D7): one rewind snapshot run twice, `[Diag] FarTrace` hash per sim hour, pass = equal.
Built without a read-back: each run writes its own hour lines, and a script compares the two logs.

### 8.1 What is built

- `FarSimRecord.HourHash`, behind `RecMachine` (hour sink): per sim hour of the lines' nominal ticks, the docs/345 §13.1
  trace hash and line count, plus the hash of every input the machine got so far (every farrec line but `E`, from `H`,
  which carries the seed and Cfg, on; 8 characters per mix, then the length). It needs no `farrec` writing: with
  `farsimrecord` off the lines are built and hashed, not written.
- Switch `farsimtrace` (ts3fixes, default off, read at shadow start; the `[Diag] FarTrace` of docs/345 §13.1 as a ts3fixes
  switch, so DT-2 needs no native change): the hour lines through the text channel, and a fixed seed
  `M(0x5D72 xor world)` in place of the clock one, so both runs of one save have the same seed even when the shadow starts
  after the snapshot.
  Merged with RX-5 (far stack 4): the seed is RX-5's save-derived one (docs/345 §14), equal for both runs of one save,
  so `farsimtrace` there only turns on the hour lines.
- Line: `fartrace hour=<H> lines=<n> trace=<x16> inputs=<x16> late=<n>`; `H` = tick / ticks per sim hour.
- `tools/harness/fartrace-pair.ts <run 1 log> <run 2 log>`: the compare (below). `--self-check` has a mutation case (one
  hour's trace changed with the same inputs must FAIL) and the late, gap, count, two-session and short-run cases.
- Queue `tools/harness/queues/dt2-replay-1204.json`: 2 identical BP jobs (`"rewind": "auto"`, run 2 from run 1's
  snapshot), profile 50 min at ultra with repro `farsim-trace-pair`, build set `game-copy/dt2-1204/` (asi + ini of
  `fs5-1204`, 0.36.308-m395; ts3fixes + ts3agent of this branch). Dry-run only.
- No counters (4804-4819 unused).

### 8.2 Closing an hour a day late

A trace line carries its nominal tick and comes at most one sim day after it: an older due time is evaluated at now
(catch-up, docs/345 §7.3, `FarSimModel.Drain`). So hour H closes at the first timed call (`Drain`, `Boundary`, ...) at
or after (H + 1) x hour + 1 day; the shadow drains every frame. Every hour from the first call on gets a line, also an
empty one, so a missing hour is visible. A line for an hour already closed counts in `late` (the bound broken) and is
not hashed. Hours still open at a reset are dropped. Cost: the lines of about 25 hours are held.

A run must therefore pass more than one sim day before any line comes: about 30 real minutes at ultra in the FS-4
shadow jobs (~0.8 sim h per minute), so the jobs run 50 minutes for about 10-14 lines.

### 8.3 The compare and what it can say

Per hour present in both runs (each log's last shadow session):

- equal `inputs`: the machine got the same inputs in the same order, so `trace` and `lines` must be equal. Otherwise
  FAIL: the machine is not replayable (find the input, RX-5 list, docs/340 §9).
- other `inputs`: not compared. The inputs hash is a chain, so once it differs it differs for good.
- FAIL also on any `late` > 0 or a gap in a run's hours; HOLLOW (exit 3) when no hour was compared; PASS otherwise.

[inferred] The inputs will likely differ from the first hour: EA's own run after a rewind is timing dependent
(docs/341 §0: Sim positions, and so `dCm` and the exclusion answers, differ by frame timing), and the shadow starts at
a repro step a few seconds after the snapshot. A HOLLOW pair is then the expected first result and says that the
check needs §8.4; without the inputs hash the same pair would read as a FAIL of the machine.

### 8.4 Replay mode (2026-12-04, branch `feature/dt2-replaymode-1204`, built, self-checks PASS, NOT RUN)

D7 asks for "recorded inputs replayed": EA's world after a rewind is timing dependent (§8.3), so without it the pair reads
HOLLOW. Run 2 now gets run 1's inputs; equal inputs must then give an equal trace, so the pair must PASS, never HOLLOW.
What it adds over DT-1: the same records through TS3's own Mono (uninitialised locals, collection order), not .NET's.

**Record (run 1, `farsimrecord`).** `FarSimShadow.FrecSink` sends `far: rec open <save key> <world>`; ts3native
(`farsidecar.cpp`, FO-5 transport merged in, `[Far] Sidecar=1`, `[UserDiag] Enabled=1`) creates
`<Documents>\Electronic Arts\The Sims 3\ts3native\far\<key>.rec` (key = the sidecar's `PlayedSaveKey`), first line
`#far-rec 1 <key> <world>`, and answers op 52 lo 3. Then every farrec line goes as `far: rec <line>` (without `farrec `) and
is written at once, so a killed game loses nothing written. `R` (the shadow's reset) or world quit ends the file with
`#end <lines>`. Cap 16 MB (`g_frecMax`): the line that would pass it ends the file with `#truncated <lines>` and the
channel's end op answers 0, so `RecMachine` drops the sink (recording stops, counted). A write failure deletes the file; a
line over 468 characters stops the recording. Without op 52 lo 3 (older ts3native, switch off, unsaved game) the old log
lines of §1. The file has the E lines, so `node tools/selftest/farreplay/run.ts <key>.rec` replays it offline (DT-1).

**Read-back (run 2, `farsimreplay`, ts3fixes, default off, read at shadow start).** `FrecSource` sends
`far: rec read <key> <world> <ticks per sim hour>`; ts3native loads the file (whole, at most 16 MB; read with share write,
because after a rewind run 1's writer handle may still be open while its memory is reset), checks the first line (key,
world, format) and that every byte is ASCII text, and serves the record lines but E and `#` lines. Complete = the last
line is `#end <n>` with n = the record lines. An incomplete file (cap, killed game, no end) is cut before the first timed
line (B P L X S D A F C) whose tick is in the hour of the file's last timed tick, so run 2 replays only the hours it fully
covers. Op 52 (new; checked free on main, the 124 open PRs' userdiag.cpp diffs, 774 local branches, and FX-1's 56): lo 0
loaded, lo 1 complete, lo 2 the next bit of the served text, 7 bits per character, low bit first, character 0 = the end,
lo 3 writer open. One bit per call (the 0x87 channel answers a bool), so the reader is lazy: `RecMachine` reads one call
ahead and only as the sim clock reaches it, about 7 x 25 calls per line, ~8,000 calls a real second at ultra with 150
far Sims. No bulk icall: `g_asAddIc` (`mono_add_internal_call`) would give whole buffers per call but ties the reader to
`autshadow-run.cpp`; worth it only if the per-bit cost shows in the A/B.

**Replay (`FarSimRecord.RecMachine` with a `Source`).** The first line must be `H` and equal the line this build writes
for the record's Cfg (format, model version, every Cfg field, seed); else the machine runs live (fail closed,
`ReplayState`, log `farsim: replay off, the machine runs live: ...`). In replay mode the machine has its own Cfg (the
record's), nothing is recorded, every live call (`Boundary`, `Drain`, `Reconfigure`, ...) is ignored and a live `PlanOf`
answers an empty plan, and the shadow's frame only calls `Pump(now)`: every recorded call with tick <= now (an untimed
one with the call before it) goes through the machine's own methods, so the input hash, the trace and the hour closes are
run 1's. The machine still runs live in TS3; only its inputs come from the file. Answers queue per key as in `Replay.cs`
(`Rep`); a call is applied once the next call line is read (a B line follows its answers, every other call precedes
them). An answer the record lacks gets the fail-closed default (`XUnknownScope` for an exclusion) and stops the replay of
that Sim: its later calls are skipped (counted). The replay ends at the record's end, R or a next H, a malformed line
(counted), or when the first timed call is over a sim day older than now (`Stale`: a record of another start). After the
end the machine stays idle; the shadow does not fall back to live.

**Check.** After replay every hour's `inputs` equals run 1's, so `fartrace-pair.ts` must PASS with every common hour
compared. Self-checks: `farreplay/run.ts` (synthetic record of §5: the replay on another clock with live calls in between
writes all 119 hour lines of run 1; two pumps give the same; mutant with one answer dropped: missing >= 1, a Sim stopped,
calls skipped, lines equal up to the first close after the drop, then the inputs differ, no hour with equal inputs and
another trace; a record cut like ts3native cuts replays the hours it covers; another format, no record and a stale record
stay live; then `fartrace-pair.ts` on the logs: run 2 PASS 119 of 119 compared, mutant fewer). Native selftest
(`TestFarRec`): round trip over op 52 with E dropped, another world refused, a killed game with the handle still open and
the cap both cut before the last hour, unsaved key, switch off, world quit.

**Counters** [4804-4817] (`FarSimShadow.cs`, docs/registry.md): record lines written, files opened, recordings stopped,
replays started, replays not used, records incomplete; of the running replay calls applied, answers served, answers
missing, Sims stopped, calls skipped, malformed lines, stale (1), finished (1). No native counters (the v925 block has no
spare slot; ts3native logs every open, end, cut and load as `far: rec` lines).

**Queue** `tools/harness/queues/dt2-replaymode-1204.json` (dry-run only): run 1 repro `farsim-trace-record`, run 2 repro
`farsim-trace-replay` (rewind from run 1's snapshot), build set `game-copy/dt2rm-1204/` (asi, ini, ts3fixes, ts3agent of
this branch), ini `[Far] Sidecar=1`. Then `node tools/harness/fartrace-pair.ts <run 1 log> <run 2 log>`.

Not done: the per-bit read cost is not measured in game; a shadow restart inside run 1 replaces the record (the last
session wins).
