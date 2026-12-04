# 920. Far-Sim offline replay (DT-1, 2026-12-04)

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

## 3. Record format 1 (`FarSimRecord.kFormat`)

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
shuffled run; records of another model version; a lost trace line; another format.

## 6. Limits

- The replay uses the recorded `DueBudget`; budget 1 / 8 / unlimited (docs/345 D3) stays in FS-1's selftest.
- The writer covers the calls the shadow makes. A later caller of `Forced` or `StandDown` (FS-8, FS-9) needs a new line
  kind and format 2.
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
