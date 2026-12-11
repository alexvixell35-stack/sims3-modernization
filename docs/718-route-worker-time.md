# 718. Route worker: where its time goes, DrainGap and DoorHoldSlots

Branch `fix/routeworker-1211` (off `fix/asyncstart-1211`, docs/717). Native change, default off, **built from code, not yet
run in game**; ts3native is built only by CI (MSVC), the selftest cases run there.

## 1. Worker time [measured]

Data: the 300 ts3native logs from 12-05 on (current code; 1,302 logs for the rows marked "all"). Sums of each log's last
counter line, plus the per-job lines (`routefail job:`, `route async: long job`, `route candidate split:`, `ufplansplit:`,
`planwait:`). No log has a stack of the worker thread: stallwatch samples only the sim and main threads.

| what | since 12-05 | share of job time |
|---|---|---|
| jobs / job time (= the `+0x918` hold) | 1,351,633 / 22,798 s, mean 16.9 ms | 100% |
| waiting for the sim thread to pick up a door ask (`route task serve` queue; 22.9 M host calls, 17 a job) | 10,212 s | 45% |
| failed or cut jobs (`routefail job:`, 88,680 lines; a floor, the lines are capped per minute) | 1,328 s | 5.8% |
| ... unseen own Plan cut at its deadline (2,568 jobs, 217 ms each; 78% of the retries after a cut succeed) | 557 s | 2.4% |
| ... seen-NPC foreign Plan, no path, 0 world A* nodes (10,273 jobs, 26 ms each) | 269 s | 1.2% |
| ... a repeat of the same Sim + interaction + kind + result in one log | 596 s | 2.6% |
| jobs >= 200 ms (`long job`, 4,909) | 1,277 s | 5.6% |
| ... foreign ReplanFromPosition of unseen routes, not cut (2,104, 247 ms each) | 520 s | 2.3% |
| ... seen-NPC jobs >= 1 s (23; 12 of them cut at the 2 s ceiling) | 38.8 s | 0.2% |

Inside the planner (25,774 worker plans >= 100 ms with a `candidate split` line, all logs, 3,950 s): cell A* 29%, world A*
27%, post pass 14%, host calls 9%, rest 7%, water 4%, lot search 2.5%, lot plan 1.8%, closest waypoints 1.5%.

What the sim thread waits (`route jobs sim waits`, since 12-05): **disc 9,121 waits / 233 s**, rtwait 2,876 / 58.9 s, drop
338 / 8.5 s, runplan 250 / 3.8 s. Only 9 waits were >= 300 ms (10.7 s); the rest are short (mean 25 ms). Over all logs the
>= 300 ms waits sum to 1,679 s, 796 s of them at disc.

Plan latency is not the worker's run time: `planwait:` (12,863 s of play, 85,097 async plans) has a mean async wait of
55 ms in 1.6 polls against a 17 ms mean job, and the 307 unseen plans >= 1 s (`ufplansplit`) spent 36 s of their 1,897 s
waiting for a job. A Sim waits for its poll tick, not for the planner.

## 2. Candidates against that data

| candidate | verdict | why |
|---|---|---|
| a. job order (seen first, short first) | rejected | PlayerFirst already orders the queue (3,675 jumps). The sim waits behind the *running* job, so order moves no wait (docs/673 §5) |
| a. a gap for the sim between jobs | **built: DrainGap** (§3) | `discourage.cpp` says it: "the worker takes the next job at once and nothing drains between two jobs". disc is 77% of the sim's job-wait time |
| a. preemption inside a job | rejected | docs/673 §4: frames hold lot-table, quadtree and portal pointers across every candidate boundary; ceiling under 1.4% |
| b. memo of repeated plans | rejected | built already: `ReplanDedupe` (failed replans, 500 ms, same world version), `FailMemo`, the ts3fixes route-fail memos. What is left is 2.6% of job time, with moved starts |
| c. early NoPath | rejected | failing plans are 4.4% of plans. The costly ones are deadline cuts whose retry succeeds 78% of the time: an early "no path" would be wrong for them. Natural failures already end with 0 world A* nodes in 26 ms. `[RouteEarlyOut]` exists for the flood case |
| d. search resets, cache clears | rejected | docs/150 §8.1: the Q reset is once a plan and the nodes come from a pool; no allocator time to save |
| e. a second worker | rejected | docs/18 (Ghidra, verified): the lot planner has one A* scratch object Q (`P+0xBC`), reset from six sites; the in-room pre-pass `0x632460` writes per-Sim locked bits into the shared lot quadtree (docs/159 §3); the goal step builds lot graphs lazily in place. The planner state is not per job and the routing world is not read-only during a plan |
| door asks: the memo's held-lot table | **built: DoorHoldSlots** (§4) | the 45% row. In Bridgeport the table overflows and DoorMemoX answers nothing |
| search budget, node cap | not built | exists: KindDeadlines, UnseenFallback, FbJobCapMs, the seen ceilings |
| seen-NPC ceiling below 2 s | **A/B arm, ini only** (§5) | 94 seen-NPC jobs >= 1 s in all logs (147 s of hold) |
| approximate goal sets for NPCs | not built, lead | goal work is small in the mean: lot search 2.5%, closest waypoints 1.5%, choose and gather ~0. The cost of many candidates is the cell / world A* run per candidate in a *failing* plan (docs/673 §1: 0.4-1.4% of the hold). Needs the candidate loop of `0x65E0D0` cut by scope: a planner hook with its own RE and game runs |

## 3. DrainGap (built)

`[RouteAsync] DrainGap=1` (default 0), `DrainGapHh=1` (default 0, needs DrainGap).

`DiscPoll` applies D's deferred footprint records at our START / READY polls, and only when no job runs. In a burst of
queued jobs no poll finds a gap, the oldest record reaches 250 ms and the poll waits on the sim thread for the running job.
With the switch on, the worker checks before each job (`DgArm`, `draingap.cpp`; rule in `draingap-core.h`): if a record is
at least 125 ms old, it holds the job's start until the sim thread's next drain or job wait, at most 50 ms. The hold is
StartPark's kind (`WkHeld` = either hold): advisory, lapses on its own, dropped by `WaitAsyncDone` / `WaitJobDone`.

- Held: jobs of routes known unseen or seen-NPC (`kdScope` 2 / 3, or the UnseenFallback mark). With `DrainGapHh=1` every job.
- One gap a job, so a sim thread that never polls costs each job 50 ms at most.
- **Where the result differs from EA:** it moves towards EA. The job plans with the records applied, which is what EA's
  synchronous plan sees (EA defers nothing). Today the same job plans before them. No path rule changes; the plan starts up
  to 50 ms later, less than two poll ticks.
- Expected: some part of the 233 s at disc. How much is not in the logs: the per-site counters (`dsUs`) are only in the
  native json, which no run kept. The A/B reads `route jobs sim waits ... disc n/ms` and the new `route drain gap:` line.

## 4. DoorHoldSlots (built)

`[RouteSnap] DoorHoldSlots=N` (32-256, default 32 = as before).

DoorMemoX=3 keeps no answer for a "held" lot: one with a privacy or mod door handler, or a non-residential lot with a gender
door (`DoorGen.cs`). The native table had 32 slots; one more held lot and every lot is held until the next world. Bridgeport
has more: 12 of the 300 logs (all Bridgeport) show `dmxHold 32/32` full, **0 memo hits in 3,908,862 door asks**, 1,369 s of
their 2,833 s job time waiting on door asks. The other 288 logs answered 5.47 M of 24.5 M asks from the memo (22%).

- Correction (docs/729 §1.1): the 12 overflow logs are 4 Bridgeport, 3 Isla Paradiso and 5 Sunset Valley logs of 12-05 to 12-07 in
  which every lot was held at the arm; more slots do not help those. The switch still removes the 32-lot ceiling.
- Result: identical to DoorMemoX as shipped; only the overflow goes. Locks, owner lists and the household rule are untouched.
- Expected in Bridgeport: about a fifth of the door asks answered without a host call, so about a tenth off job time there.
  No change in worlds with under 33 held lots (Isla Paradiso: 12-18).

## 5. Seen-NPC ceiling (ini arm, not a new switch)

`KdSeenNpcCeilMs` now accepts 250-60000 (was 1000-60000); the default stays 2000. Household, selected, pets, vehicles and
unknown scope keep `KdSeenCeilMs`.

All logs: 94 seen-NPC jobs ran >= 1 s (147 s of hold); 55 of them failed anyway, 39 succeeded. At 1000 ms those 39 plans
become EA's ordinary no-path route fail (the Sim's interaction fails and autonomy picks again; no teleport, no clip), and
53 s of hold goes, with the longest wait behind one such job halved. At 500 ms: 246 jobs, 134 s saved, 140 plans lost.
**Differs from EA:** an on-screen NPC whose plan needs more than the ceiling gives up where EA would have walked. Held arm
`routeworker1211npc1000`; nothing lower is queued.

## 6. Pre-mortem and static review

| # | how it could go wrong | answer |
|---|---|---|
| P1 | the gap never ends | it lapses after 50 ms (`StpHoldLive`); selftest |
| P2 | the sim waits for a job the gap holds | `WaitAsyncDone` / `WaitJobDone` call `StpRelease`, which drops both holds |
| P3 | the worker reads `g_discCount` / `g_discHead` without a lock | a stale read asks for a gap nobody needs or misses one; the index is reduced modulo the ring, so the read stays inside `g_disc` |
| P4 | no task polls (every Sim's plan is a sync one) | each job then starts 50 ms late while a record is old; the forced drain at 250 ms is as before |
| P5 | throughput in a storm | one gap a job and only with a record >= 125 ms old; a drain empties the queue, so the next gap is at least 125 ms away when polls come |
| P6 | a household Sim's plan is late | not held without `DrainGapHh` |
| P7 | the tripwire stubs stay armed 50 ms longer before a job | as under StartPark's hold and the `g_rgOffSimOpen` back-off |
| P8 | DoorHoldSlots: the larger table is scanned per ask | 256 dword compares at most, against a host call of ~0.5 ms |
| P9 | DoorHoldSlots: world quit leaves holds past slot 32 | both clears (`DmxScriptOp` arm, LaneA world quit) and the count walk all 256 |
| P10 | a lower NPC ceiling makes NPCs fail visible routes | true by design (§5); read `KD NPC CEILING CUT` and routefail counts in the arm |

Static review of the diff: with `DrainGap=0` `DgArm` returns at once and `DgHolds` is false, so `WkHeld` is `StpHolds`;
with `DoorHoldSlots=32` every loop bound is the old one. `StpRelease` still wakes the worker when either hold was set.
CI (fork run 48768645943, commit 6681863c4) builds with `/W4 /WX` and `selftest.exe` passes: `TestStartPark` case 7 (the
rule; off = no gap; on = one gap before an unseen route's job, a poll in it drains and ends it; a household job starts at
once; the hold lapses and a sim wait drops it; real worker) and the DoorHoldSlots case (33 held lots fit in 64 slots, the
65th overflows, the arm clears). The first run (48768330885) failed on a race in the test itself, not in the code: it read
the counters when the job was claimed, before the worker reached `DgArm`. `ts3native.asi` sha256 `9131dae5...a6357f`,
0.36.338-routeworker1211.

## 7. Test (held, not run)

Isla Paradiso 38-min natural soak, one load per arm, same packages, native dirs differ only in the ini:
`routeworker1211off` (all 0), `routeworker1211on` (DrainGap=1, DoorHoldSlots=256), `routeworker1211npc1000` (as on, plus
KdSeenNpcCeilMs=1000). Read: `route drain gap:` (gaps held >= 1), `route jobs sim waits` disc n / ms, hitches with
`at disc`, `route async:` job ms and jobs, routefail and stuck counts, `KD NPC CEILING CUT` (npc1000). DoorHoldSlots needs a
Bridgeport load to show: `door memo x mode 3:` hits > 0 where they were 0.

## 8. Leads

- Per-site drain waits (`dsN` / `dsUs`) into the minute log line, so the next ranking can split disc by site.
- Door asks on held lots in Isla Paradiso: 5.67 M of 19.0 M host calls. A gender-door lot is held because the answer flips
  with opening hours; a generation bump at the flip would free those lots (ts3fixes `DoorGen.cs`).
- Lot updates applied at START on the sim thread (docs/717 §1 B, 25 s since 12-05): untouched here.
