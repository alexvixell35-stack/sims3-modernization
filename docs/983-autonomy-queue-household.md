# 983: Autonomy manager queue: household Sims first (`autqueuehh`)

**ON by default since 2026-12-30 (docs/12617).**

2026-12-04, branch `post/autq-1204`. Goal (user): household Sims wait too long for their next autonomous pick.
docs/935 §8 (run s1610, 8-Sim Sunset Valley house, ultra speed) measured 97 sim-seconds per Sim-hour with an empty queue
inside `AutonomyManager`'s queue (165 with `repickhh`): the largest single wait after animations.

Proof status: **built from code + the s1610 measurement, not yet run in game.** Offline self-check passes
(`tools/selftest/autqueue`). The in-game A/B (spool job `s2140-autq`, §6) is queued, not waited for. Managed code only;
no native change.

## 1. The queue [verified, decompiled `AutonomyManager`, `Sim.DoInteraction`]

- The queue is managed. `AutonomyManager` is one threaded script task with two `LinkedList<Autonomy>`
  (`mAutonomyQueueHighLOD`, `mAutonomyQueueLowLOD`) and a reaction queue (`mReactions`).
- Each pass of `Simulate`: `GetNextAutonomyQueue()` (alternates high / low; the other list when its turn's list is empty),
  the list's `First` is removed and searched (`Autonomy.TryFindBestAction`), then at most one reaction, then
  `Simulator.Sleep(0)`. `kNumSimsCanRunAutonomy = 1`: one search a pass for every Sim in town.
- `AutonomyManager.Add` appends at the tail. Its callers are the idle branch of `Sim.DoInteraction` (at once when
  `CanRunAutonomyImmediately`, else after EA's delay) and our `repickhh` (docs/935 §5). While queued the Sim's loop sleeps
  10 ticks a turn (`kSimLoopSleepTicksWhenInAutonomyQueue`).
- So an idle household Sim waits for every NPC entry queued before it, in a town of 80-150 Sims.

## 2. Fix: `autqueuehh` (AutQueue.cs, AutQueueCore.cs)

Hook on `AutonomyManager.GetNextAutonomyQueue` (private, never yields, so no hook frame sits on a saved stack). EA's
method runs first. Then, only when a household entry and an NPC entry both wait:

- the first household entry (EA's list first, else the other list) is moved to the front of its own list and that list is
  returned, so EA's `Simulate` searches it this pass;
- after `kAutQueueHhRun` (default 2, 1-16) household picks in a row while an NPC waits, the first NPC entry in EA's order
  is taken instead. NPCs keep at least 1 of every 3 passes while both kinds wait; they cannot starve.

"Household" = household, selected, or unknown scope (`IsPlayerSim`). When only one kind waits, nothing moves.

What does not change: the search itself and its result, scores, EA's delays before a Sim joins the queue, the one search a
pass, the LOD alternation (EA's method still toggles every pass), the reaction queue. No entry is added or dropped; one
entry changes place inside its own list. Player orders never pass through this queue. No teleport, no tuning.

The hook is installed only when the package has `kAutQueueHh` or `kAutQueueLog` True, so the default build carries no
extra frame. Cost per pass: three field reads, a walk over the entries appended since the last pass, and, only while a
household entry is stamped, a scan up to the first household entry.

## 3. Census (`autqueuelog`, or `autqueuehh` off with the hook in; counters 7120-7137)

An entry is stamped (Sim id -> tick, kind) on the first pass it is seen at a list's tail; the manager runs once a frame, so
the stamp is at most one pass late. At its pick: wait = now - stamp. `AutQueueCheck("result")` gives, per kind: picks, mean
and max wait (ticks and sim-minutes), the household wait in sim-seconds per Sim-hour (the docs/935 unit), entries moved
ahead, NPC turns after the run cap, "would move" in compare mode, queue depth, and the reaction queue depth (§5).
`AutQueueCheck("reset")` zeroes them; `("run")` checks the rules on lists of its own with controls. The NPC wait is the
cost side of the A/B: the reorder is zero-sum in passes (self-check: total wait equal, pick count equal).

Stamps hold ids only (no Sim kept alive, issue #40 shape). Entries that leave without a pick (`RemoveActor`) are purged.

## 4. Works with

| Other fix | Relation |
|---|---|
| ts3native `[AutShadow]` / AutLive (`AutQueueHook` on `AutonomyManager.Add`, exact consumer, workers) | untouched: no third swap on `Add`; the search path is the same, only which entry starts. AutLive's own Add-to-search wait (counters 785-798, household 867-868) is an independent read of the same wait in Mode 3 |
| `unseenpark` (`UnseenParkHook` on `Add`) | keeps unseen NPCs out of the queue; fewer NPC entries, same rule |
| `repickhh` (docs/935 §5, not on main yet) | its early `AutonomyManager.Add` lands in this queue; s1610 showed it moves the wait into the queue (97 -> 165). With `autqueuehh` that entry gets the household turn. To be measured together once both are on one branch |
| `nextplan` / `nextplanhh`, `queuewake` | before / after the queue; unchanged |
| `autmgrguard` (docs/938, other branch) | guards the search inside `Simulate`; different method |

## 5. Siblings (rule `tools/static/autqueue-siblings.semgrep.yml`)

Shape: an endless task loop that takes the head of a shared list or queue and yields, so every entry waits for all entries
before it. Run over the decompiled gameplay code (Systems, Objects, Store) and `mods/`: 8 hits, 0 in `mods/`.

| Hit | Verdict |
|---|---|
| `AutonomyManager.Simulate`, autonomy lists | the seed, fixed here |
| `AutonomyManager.Simulate`, `mReactions` | same shape: one broadcaster reaction a pass for the whole town. **Lead, not built**: no depth data yet. The census now counts passes with a reaction waiting, mean and max depth (7135-7137); build a household turn only if s2140 shows a real queue |
| `LifeEventManagerTask.Simulate` | drains its queue without a sleep between events: no wait |
| `RoleManagerTask` foreign roles | one NPC role per 5 sim-minutes, NPC only, EA pacing: left |
| `PartCache`, `SlippySlide.SliderQueuePeek`, `AlarmManager.InternalFixLoadAlarms` | not a per-pass service (CAS loader, stale-head trim, load fix-up) |

## 6. Run plan (queued: spool job `s2140-autq`, not waited for)

One Sunset Valley new-game load, package built `--on kAutQueueLog` (hook in), the 8-Sim s664 household made and switched
to as in s1610, ultra speed, 90 s settle. Then four 4-minute windows off / on / on / off (`autqueuehh` set at run time),
counters reset before each, `AutQueueCheck("result")` after each. `repickhh` is not in the arms (not on main).
Read: household wait (mean, sim-s per Sim-hour) and NPC wait per window, moved / NPC-turn counts, errors, reaction depth.
Pass: household wait falls, NPC mean wait rises by no more than the household's gain, 0 errors, check verdict FIXED.
One load is noise for needs and action counts; a second pair, and an idlegap census arm with `repickhh`, before any
default-on proposal.
