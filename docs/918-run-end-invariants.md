# 918. Run-end invariant rider: every run reports stuck, orphaned and dead-held state

Brief B2 of docs/901 (§4.4). Status: built (agent step, harness hook, offline scan); game proof PENDING (§5). No ts3fixes or
ts3native change, no switch, no counter slot.

## 0. Summary

- **Agent step `invariants`** (ts3agent `InvariantsHandlers.cs`, read-only, one pass): the seven checks of docs/901 §4.4 as
  one row per violation (stuck head, object used by a gone or absent Sim, line / reservation list holding a gone or absent
  Sim, hidden room / outside the world, routing without moving, alarm / broadcaster / listener counts against the run start,
  destroyed objects still held). Reuses `sim_health`'s head watcher, `leak_census`'s alarm, broadcaster, listener and
  statics sections, and asks the etderef walk's question of mod statics. Plus `state_digest` (per Sim: lot, head
  interaction, queue length; object counts per class) and the test-only `seed_stale_line`.
- **`tools/harness/invariants.ts`**: decides which rows are by design (stuck-rule.ts plus a short list, §3), dedupes, adds a
  draft repro (stuck-scan's) to stuck rows, writes `invariants.jsonl` and `state-digest.json` into the run dir. Also
  `scan`: the same rules over finished runs (their last `sim_health` sample, first and last `leak_census`).
- **Hooks**: `queue.ts` takes the baseline at job start and writes `<job>-invariants.jsonl` at job end (a `note:` verdict
  line, never a FAIL). The slot spool (docs/906, branch post/spool-1204, a separate PR) gets the same at its load start and
  close: `docs/data/918-spool-invariants.patch` (apply after that PR is in).
- **lead-queue.ts** reads the rows as kind `invariant`: `docs/data/918-leadq-invariants.patch`. lead-queue.ts is not on
  upstream/main yet (it is on post/leadq-1203), so the patch is kept here instead of in the branch.
- **Found in finished runs** (§6): 1,105 of 1,218 phase runs since 2026-11-01 carry data; 130 violation keys. New leads:
  TraitListener and other listeners whose delegate target holds a destroyed object (6 TraitListener handlers, 25-64 runs
  each), listener count growth in 67 soaks, `Go Home` / `Go to Lot` heads stuck on the off-world lot (23 + 10 runs).

## 1. The checks

| §4.4 check | row `check` | how | reuses |
|---|---|---|---|
| head interaction older than its limit, not in `stuck-rule.ts` | `stuck` | head age >= `stuck_min` (120 sim-min) | `sim_health` head watcher (`ShTrackOf`, started if it does not run, no counter reset) |
| object in use by a Sim that is gone or elsewhere | `in_use` | `ActorsUsingMe` entry: Sim destroyed, not its description's instantiated Sim, or no queued interaction on the object, not its posture container, not parent / child, and >= `far_m` (10 m) away | - |
| line or reservation list holding a destroyed or absent Sim | `line`, `reserved` | every `SimQueue` field of every object (Fridge.Line, Bar.Line, ServingContainerGroup.mSimsInLine, TrainSet.mDoorLine ...; field list cached per class): gone Sim, or a Sim with no queued interaction on the object (stale entry). `ReferenceList` / `RoutingReferenceList`: gone Sim | - |
| Sim in a hidden room or outside the world | `hidden` | hidden room it cannot leave (ts3fixes `HrReachesOutside`, as `sim_health`'s `trapped`); in the world at a point with no lot; NaN position | `sim_health` `ShTrapped` |
| routing Sim that has not moved | `route_still`, `boxed` | routing and still >= `still_min` (3 sim-min); standing, still >= `still_min` and a probe plan to a point 6-8 m away fails (`box_in`'s own probe; at most 6 plans a call, the stillest first) | `sim_health` position tracking |
| alarm, broadcaster and listener counts against the run start | `dead_alarm`, `dead_broadcaster`, `dead_listener`, `dead_listener_target`, `growth` | per type, rows only where the count of entries with a gone owner / object / delegate target grew since the baseline; `growth` = a total grew >= 25 % and >= 200 | `leak_census` `LcAlarms`, `LcBroadcasters`, `LcEvents` |
| destroyed objects still held (the etderef walk) | `dead_held`, `etderef` | static fields of mod assemblies whose value holds destroyed GameObjects (three levels into lists, arrays, dictionaries); EA registries from `leak_census`'s curated statics list (gone keys); `etderef` = ts3fixes counter 2415 (ErrorTrap's load scan found some, details in ts3native.log) | `leak_census` `LcStatics`, `LcGone` |

Static fields: reading one runs the type's static constructor if it has not run yet. The pass therefore reads only types
without a type initializer, except in Ts3Agent / Ts3Fixes (their initializers ran at load). A mod's cache filled lazily
(`if (sCache == null) sCache = ...`) is read; one created by a field initializer in a third-party mod is not. EA's own
registries come from `leak_census`'s list, not from a reflection sweep over Sims3Gameplay*.

Row fields: `check`, `sim`, `oid`, `scope` (selected / household / npc / gone), `object`, `object_id`, `lot`, `x`, `z`,
`interaction`, `definition`, `interaction_min`, `still_min`, `routing`, `posture`, `uf_hold`, `queue`, `what`, `n`, `n0`,
`detail`; the harness adds `run`, `at`, `design` (null = violation) and for stuck rows `repro` (a draft repros.json entry:
`place_sim` at the spot plus the trigger, `stuck-rule.ts draftRepro`, moved there from stuck-scan.ts).

## 2. Where it runs

- `queue.ts`: after the job's `memory` read at start, `invariants {baseline: true}` (world jobs only: not `menu`, not
  `menuMemory`); after the run, before the closing numbers, `invariants` + `state_digest` into
  `probe-out/queue/<queue>-<date>-<job>-invariants.jsonl` and `-state-digest.json`. Skipped when the game is gone.
  The verdict gets `note: invariants: N violation(s) (...), M by design, X ms in game, Y ms with the digest`.
- Slot spool (`docs/data/918-spool-invariants.patch` on post/spool-1204's `spool.ts`): baseline after the save load in
  `drive`, rows after the last job into `spool/taken/<run>/invariants.jsonl`; `finish` adds the count to `summary.txt`.
- By hand: `node tools/harness/invariants.ts live --baseline`, then `live --out <dir>`.
- Finished runs: `node tools/harness/invariants.ts scan [--since 20261101] [--write] [--json f]`; `--write` puts
  `invariants.jsonl` with `"source":"offline"` into phase dirs that have none (live files are never overwritten).

## 3. By design

| check | rule | why |
|---|---|---|
| `stuck` | `stuck-rule.ts mayBeStuck` false | the shared rule: role jobs that loop, sleep, frozen, shifts, shows ... |
| `stuck` | not routing and `Attend School/Class/Show`, `Work out until fatigued`, `Go to School` | EA's own end conditions run for hours |
| `route_still`, `boxed` | ts3fixes walk-time hold (`uf_hold`) | stands still on purpose until the hold ends |
| `route_still` | `mayBeStuck(interaction, routing)` false (Watch Door) | bouncers re-route to their slot by design |
| `in_use` (elsewhere only) | rabbit holes, cars, taxis, boats, elevators | the use list lags the hand-off |
| `dead_held` | `NRaas.ErrorTrapSpace.*` | ErrorTrap's own report list until its next scan |
| `etderef` | always | lead-queue.ts reads those log lines as kind `etderef` already |

`stuck-rule.ts` fix found on the way: EA names timed sleeps "Sleep (7:00 AM)" and "Sleep Until Fully Rested (6:30 AM)"; the
exact-name list missed them (60 offline rows). The rule now takes an optional `(h:mm AM/PM)` suffix and the long name;
watchdog.ts, stuck-scan.ts and lead-queue.ts share it.

## 4. lead-queue.ts

`docs/data/918-leadq-invariants.patch` (on post/leadq-1203): `invariantLeads` reads `phase-*/invariants.jsonl` and
`spool/taken/*/invariants.jsonl` (rows with `design` null), kind `invariant`, key `<check>: <interaction | object type |
field>` (`invariants.ts leadKey`). Families: a family's `key` now filters its kinds for `invariant` as for `exception`;
`dead-ref` takes `dead_*`, `growth`, `etderef` keys, `stuck` takes `stuck`, `route_still`, `boxed`, `hidden`, `in_use`,
`line`, `reserved` keys after the interaction families had their turn (so `line: Fridge` files under facility). Self-check
extended; checked on post/leadq-1203 with this branch's invariants.ts: self-check ok, 746 invariant rows from 1,105 runs in
the stuck family list. queue.ts rows (in `probe-out/queue`, outside the runs folder) are not read yet.

## 5. Proof

PENDING: built from code + run data, not yet proven in game. Offline proof done: `invariants.ts --self-check` (dedupe:
a seeded duplicate row is reported once; by-design rules; draft repro; lead key), `stuck-rule.ts` self-check, the
lead-queue patch's self-check on post/leadq-1203, `spool.ts --self-check` with the patch, queue.ts self-check, agent
builds with Roslyn.

Queued runs (patched spool runner, private spool dir, agent package from this branch):
- s1560 `s1560-invidle`: Sunset Valley new game, speed normal, 10 min idle; expect only by-design rows in
  `spool/taken/s1560/invariants.jsonl`.
- s1561 `s1561-invseed`: unstuck-force's set-up (Bo boxed in by eight fridges, `box_in`), `spawn_sims 1` + `hold_sims` +
  `remove_sims` (a held destroyed Sim), `seed_stale_line` for Cy (a stale line entry on the nearest fridge); expect exactly
  one `boxed` (Bo), one `line` (Cy, Fridge) and one `dead_held` (`Ts3Agent.Handlers.sHeldSims`) row.
- Cost: `elapsed_ms` of the close call (target < 1 s). Known risk: leak_census's events section costs 600-2000 ms in soaks;
  the rider uses a lean pass (totals and gone tables only), not yet timed in game.

## 6. Finished runs: real violations, new leads

`invariants.ts scan --since 20261101` over `~/dev/ts3-runs`: 1,218 phase runs, 1,105 with data (76 with `sim_health`
samples, the rest `leak_census` only; the newest `health.jsonl` is from 2026-11-19, so stuck rows are as of that code).
130 violation keys after the by-design list. Ranked by runs:

| lead | runs | rows | what | known? |
|---|---|---|---|---|
| `growth: listeners` | 67 | 67 | event listeners +25 % and +200 in one soak (e.g. 5,159 -> 7,174) | partly: docs/579 wish listeners; the rest not split |
| `dead_listener_target: TraitListener.*` (OnTVBrokeForAntiTV, OnObjectDeletedForAntiTV, OnComputerBroke, OnEvilRespondingToMisfortune, OnTVBrokeForCouchPotato, OnComputerImproved) | 25-64 each | 312 | a trait's listener whose delegate target holds a destroyed Sim or object: trait listeners outlive their Sim | new (traitlistenerremove covers a lost trait, not a destroyed Sim) |
| `stuck: Go Home`, `stuck: Go to Lot`, `stuck: Visit <venue>` | 23, 10, 2-4 | 35, 12, ~15 | head older than 120 sim-min while on the off-world lot (lot id 2^64-1): unseen Sims that never arrive | family of docs/601 / unseenfb; on-only (health phases ran fixes-on) |
| `dead_listener_target: SteadyGigHook.OnJobMissed`, `PerformanceCareer.OnJobMissed` | 23, 3 | 26 | career hook listeners holding a gone Sim | partly (steadygigmiss is about the miss, not the listener) |
| `route_still: Go Home`, `Meet Up`, `Eat Out`, `View`, `Get Bills`, `Go Here With`, `Clean Up` | 3-17 | ~60 | routing for >= 3 sim-min without moving | Meet Up / Get Bills in docs/601 / docs/649 |
| `dead_listener: kEventObjectDisposed` | 15 | 15 | a disposed-object listener whose owner is gone | docs/73 / docs/651 area |
| `dead_listener_target: Medical.OnNewLot`, `OccultFairy/OccultWerewolf.OnMoonRiseEvent`, `Occupation.OnSimCompletedOccupationTask`, `Motives.OnSeasonTransition`, `PlumbotFaceHook.OnConversationLeft`, `SnowAngel.OnSnowLevelChanged` | 3-12 | ~40 | the same shape: listener target holds a gone object | Motives.OnSeasonTransition known (DeadSimHolders.cs); the rest new |
| `growth: alarms` | 8 | 8 | alarms +25 % and +200 in one soak | not split |
| `dead_alarm: Combo*` | 2 | 10 | alarms owned by destroyed combo rabbit-hole parts | docs/551 combo rabbit holes |

The six TraitListener rows and the other `dead_listener_target` rows are one shape (listeners not removed when their
target's Sim or object is destroyed); one fix at the listener owner would likely close the family (inferred: EventTracker.RemoveSimReferences does not
reach them; not checked in the decompiled code). The etderef lines (ErrorTrap's load scan of the save, e.g. Door portal components, combo rabbit-hole
proxies, WelcomeWagon front doors in 303 runs) are left to lead-queue's `etderef` kind.

## 7. What this does not claim

- `boxed` asks one plan per still standing Sim (at most 6 a call); a Sim boxed while sitting is not probed.
- "Outside the world" is "no lot at its position"; a Sim on the world lot's edge counts as inside.
- Use-list "elsewhere" is distance plus queue: a Sim that holds an object for a later step of a chain without a queued
  interaction on it would be reported; the by-design list grows from the runs.
- Offline rows have no use-list, line, boxed or static data (the old runs did not record them).
