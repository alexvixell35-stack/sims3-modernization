# 731. Route worker after the combo soak: CutCellPoll, FpPark, forced flushes by caller, the asSet cap

Branch `fix/cutpoll-1211` (off `test/combo-1211` 40f28b995). Native change, default off, **built from code, not yet run in
game**; ts3native is built only by CI (MSVC), the selftest cases run there.

## 1. What the soak showed [measured]

combo-1211 on Isla Paradiso, 42 job minutes each: v0.3.4 base and the combo-all arm (StartPark, DrainGap, Kinds=6, door
holds, every ts3fixes combo switch). Sim ticks >= 250 ms: 31 -> 50.

| | base | all |
|---|---|---|
| hitch frames with a `+0x918` wait >= 250 ms | 9 | 23 (holder always the route worker) |
| long jobs "own START, capped (UnseenFallback), unseen" | 26 (max 347 ms) | 63 (max 392 ms) |
| of those >= 250 / >= 300 ms | 9 / 2 | 26 / 7 |
| UnseenFallback overrun p99 past the cut, cell phase | 148 ms | 252 ms |
| cut jobs | 87 | 144 |
| sim waits at `disc` (n / ms) | 159 / 4,466 | 264 / 9,366 |
| `footprint defer 2` forced | 147 | 259 |
| frames with a job wait at `BoatRoutingComponent.EnableDynamicFootprint` | 2 | 5 |
| DrainGap gaps held | - | 213 |
| autshadow `asSet` cap | 953 / 3072, 0 refused | 3072 / 3072, 8,293 refused, all in minute 31 |

The job cut is at 150 ms (220 ms on a doubled backoff), yet cut jobs end at 230-390 ms. Two shapes in the cut jobs' lines:
searches with almost no door asks (`ServingContainerGroup_GrabAServing`: plan 199 ms, 23 asks, host 8 ms) and searches whose
time is asks answered by the sim thread (`FollowerMeetUpAtPoint`: 295 asks, host 221 ms, ~1.3 ms an ask). Both spend the
overrun in one cell search that was already running at the deadline (docs/644 §8: the entry stub cuts only a search that
starts past it; `CandidateCut`, whose loop stub would end it, is off).

The boat frames: `RoutingComponent.UpdateDynamicFootprint -> BoatRoutingComponent.EnableDynamicFootprint ->
DynamicSimFootprint.set_Enabled -> RouteManager_AddPrivateFootprint` -> `PfAddSite` -> `Fp2FlushFor` -> `DiscDrain(force)`
-> `WaitAsyncDone(disc)`: the boat has a deferred record of its own move queued behind the running job, the add flushes it
first, the flush waits for the job.

## 2. CutCellPoll (built)

`[RouteAsync] CutCellPoll=1` (default 0). The loop stub of docs/644 §8, installed on its own (no helper cuts), with a finer
poll.

**The loop** (`QuadTreeCellAStar 0x61E500`, Steam 1.67) [verified, Ghidra disassembly this session]: head `0x61E640`; pop the
best open node into `esi` (reference taken `0x61E65B`, the previous one released), unlink it from its open bucket
(`0x61E689`-`0x61E6C3`), flag it closed (`[esi+30h] = (flags & ~0x100000) | 0x200000`), goal test (vtable `+0x10`) and
best-so-far update into `ebx` (reference taken `0x61E70A`), then the node-cap test `0x61E76E: mov ecx,[esp+18h]; cmp
[edi+24h],ecx; jae 0x61E7D9`, the expansion (`0x61E777`-`0x61E7CA`: vtable `+0x1C`, `+0x10`, `0x72C920`, `0x66BFD0`, vtable
`+0x2C`), back-edge `0x61E7D3 jge 0x61E640` while the open count `[[edi+18h]+18h] >= 0`.

**Abort point: `0x61E76E`**, between a pop and its expansion, by a jump to **`0x61E59C`**, the function's own no-path exit.
Why this leaves the shared A* scratch (docs/18 "thread-private scratch": one search object `Q = P+0xBC` for the whole game,
node table `Q+0x14`, open list `Q+0x18`, generation word `0x11580C4`) consistent:

- At `0x61E76E` no expansion is half done. The popped node is unlinked and flagged closed, exactly as after any completed
  iteration; the three local vectors (`[esp+20h]`, `[esp+30h]`, `[esp+40h]`) hold what the previous expansion left, as they
  do when the loop ends by itself.
- `0x61E59C` is reached by the game in this very state: the loop falls out of its back-edge with `ebx = 0`, or hits the node
  cap with no best node (`0x61E7D9: test ebx,ebx; jz 0x61E59C`), with `esi` = the last popped node and the open list still
  holding nodes. The exit writes `[edi+1Ch] = -1`, clears `[esp+30h]` (`0x61BAB0`), frees `[esp+40h]`, destroys and frees
  `[esp+20h]` (`0x61BCE0`), releases `ebx` and `esi` (each null tested; the release sequence is the one the success exit
  runs at `0x61E848` / `0x61E86C`), AL 0, `ret 0x18`. The only state the game never has there is a non-null `ebx`; its
  release is the same counted release.
- The open list and node table are not unwound by any exit; the success exit leaves them filled too. The next search resets
  them: `0x61E500` calls `0x61E360` right after its start-set test (`0x61E54D`), which bumps the generation word, sets the
  open list's two indices to -1 and releases the node table (`0x61B0B0`, end = begin) [verified, decompile].
- Callers [verified, decompile of `0x632630` and `0x632E40`, the only two]: both branch on AL; `0x632E40` reads `Q+0x1C`
  only after AL 1; neither reads `Q+0x24` after the call. AL 0 becomes their code 5, the answer the entry stub's cut
  already produces for every later search of the same plan.

**The poll.** CandidateCut reads the clock every 32nd expansion. With asks at ~1.3 ms each that is up to ~40 ms late.
CutCellPoll polls every 4th expansion, and at the first expansion after a managed call of the job (`t_jobHostUs` moved: the
sim thread ran a door ask). At most 16,000 clock reads in a search at the game's node cap (0xFA00). With CutCellPoll off
and CandidateCut on, the cadence is the old one.

**The rule** is CandidateCut's (`PccCutNow`): the session's or job's own deadline, `KdCamHold`, scope unseen (2) or seen NPC
(3) only; household, selected and unknown scope never (counted `exempt`). The job is marked cut where the other exits mark
it (`t_fbCapHit`, `t_jobCapAt`), so KindDeadlines' backoff, routefail and the UnseenFallback recovery see an ordinary cut
job. Log: `route candidate cut: cell after N ms ...` (first cut per plan, 20 a minute); minute line `route candidate: ...
cut cell poll mode M cuts N`.

Expected: a cut job ends within a few ms of its deadline instead of 80-250 ms after it; the plan's result is the same
failed plan it gets today, sooner.

## 3. Forced footprint flushes by caller (log only)

The `footprint defer 2:` minute line ends with `forced by site: remove IC a (job ran b, c ms), add IC ..., full FromTool
..., full UpdateObjectLot ...`: the four places that count `fp2Forced`, how many of those drains met a running job, and
their time. No behaviour change, every mode.

## 4. FpPark (built)

`[RouteAsync] FpPark=1` (default 0).

A StartPark START can sleep: its task sits at its root. The private-footprint ICs are called from the middle of a script
(`DynamicSimFootprint.set_Enabled`), so the caller cannot be parked. What can be left for later is the call itself, and
that code exists: `[Discourage] DeferPrivateFp` / `DeferPrivateFpAdd` (docs/89 §14, docs/670 §16) turn the remove / add
into a record of D's FIFO, applied in call order at the next drain point. They are off because they change the timing for
every object, household boats included (run once, s167 / s168 on 2026-11-20: flush waits before an add 36 / 2.7 s -> 2 /
0.2 s, the object's lot had moved at the apply in 4 of 81).

FpPark is that deferral for an object the player cannot see, and nothing else:

- asked only on the sim thread while a route job runs (with no job the flush is free and the exact call runs);
- the object (the boat: `DynamicSimFootprint` passes its owner) must be off screen and beyond the camera reach
  (`UnObjClass` = 1, not the map view), and no household Sim within 80 m in a fresh viewer table (`UtViewerWhy`, the rule
  `[AutShadow] TierMs` and `[UnseenThrottle]` use). A household Sim driving the boat is a viewer at distance 0. No camera,
  no class, no fresh table = seen;
- then `PfAddDefer` / `PfRemoveDefer` with their own rules unchanged: pass-through inside a gate frame or a job callback,
  another world, closing; an add with flag 0 (not a boat) is never deferred; queue full = today's call.

Everything else flushes and calls the game as before, including a later call for the same object once it is visible: the
flush applies the parked record first, so the order holds. FromTool / UpdateObjectLot / UpdateSimFootprint calls of an
object with a queued record already queue behind it (phase 2's order rule, on in the release ini).

Safe to build: yes, with the limits in §6 (P5-P8). Minute line `route fp park:` (parked, kept by the record rules, and
every reason for not parking).

## 5. The asSet cap

`CAP_ASSET` is one counter for all 26 `AsSet`s of the autonomy shadow (3,072 ids each) and the log has nothing per set, so
the run itself cannot name the set. From the code:

- The 953 high water of both runs is the `dirty` set before the first cut (it equals the object map's count then: 909 /
  909 in minute 1). `dirty` is the only set fed by an unbounded input, the object events between two cuts (added, destroy,
  scene, transform, child, visual, parent); every other set is bounded by Sims, lots, or the 4,096-entry touch list.
- Cuts kept their pace through minute 31 (`@5120` -> `@5376` -> `@5632`, ~256 a minute), so it was one burst of object
  events on more than 3,072 objects inside one cut window (~250 ms), not a stalled cut.
- At that cut `work` (dirty + the batch's Sims + learned Sims + their children) starts with the 3,072 dirty ids and
  refuses everything else. The child loop then set `added = 1` for a refused add, so it ran all 64 passes over the same
  refused children: 64 x ~129 children + the refused Sims accounts for 8,293 refusals from one cut [inferred: the count
  fits, the log cannot confirm it]. That loop was a bug of its own (no progress, 64 passes).
- So no single fix "feeds" the cap in the sense of a leak; a mass object event did, once. Which event (a lot streamed in or
  out, a houseboat's objects, a weather or lighting pass) and whether a combo fix causes more of them is not in the log.
  The all arm differs from npc by the household variants and `DoorMemoXHh`; none of them writes to an `AsSet`.

What an overflow did: `dirty` full -> `dirtyOverflow`, epoch bump, the cut refreshes everything (correct, one slow cut).
`work` full without a `dirty` overflow (dirty near 3,072 plus the batch's Sims) had no such net: a refused owner counted
as unchanged and kept its old rows for that cut.

Built:

- `AsSetAdd`'s refusal names its set: minute line `autshadow asSet full: N adds refused by set: dirty a (c cuts), work b
  (c cuts) ...; work-set overflows promoted to a full cut W; dirty overflow events 0xE, last object 0x...` (only when the
  count moved). The event bits say which object events overflowed it.
- The child loop counts a refused add as no progress (ends after the pass).
- A cut whose `work` set refused an add refreshes everything (`full`), as the epoch path does. No switch: it acts only
  where the old code silently dropped owners.

Proposed, not built: if the next soak shows `dirty` refusals from an ordinary event (not one burst), give `dirty` and
`work` a larger set type (the other 24 sets stay at 3,072; an `AsSet` is 38 KB) or note lot-wide scene events per lot
instead of per object.

## 5c. Dirty-set overflow: attribution and DirtyOverFull (2026-12-11, built from code, CI build + selftest only, not run in game)

combo1211f-all-ip (CutKeepBest=1 ini) logged `dirty 1740 (1 cuts)` near sim 16:00 and `dirty 75894 (2 cuts), work 134 (2
cuts)` by sim midnight; other 1211 loads 0. What the line can and cannot say [verified, autshadow.cpp `AsDirtyObj` /
`AsSetAdd`]:

- `dirty overflow events 0x1FF` is an OR over the whole session (`g_asDirtyFullEv`), so it cannot name the event of one
  window; 0x1FF only says every one of the nine object events was refused at some time.
- A refusal is counted per event, not per object: once the set holds 3,072 ids, every later event on any object not in it
  is refused again until the cut drains the set. 75,894 refusals in two windows are events on a few thousand objects, or a
  window that ran long (the cut runs only for a posted autonomy request with the worker idle, `AsSimLeave`).
- The last refused objects (0x14BC00F637BD7050, 0x14BC00F637BF0590) are ids created late in the session (the first boats of
  the load are 0x14BC00F637ACxxxx), so the bursts touched new objects; which subsystem made them is not in the log.
- Already safe: an overflow bumps the epoch, so the next cut refreshes everything. The cost is that cut, plus what the
  epoch does beyond it: lot-name rows dropped, the object-lot map re-resolved, the worker's job in flight stopped.

Built:

- Minute line `autshadow asSet dirty: DirtyOverFull d (cuts made full c); overflowing windows w, most refusals in one m,
  longest L frames; refusals by event 4 a, 5 b, 6 c, 0B d, 0C e, 0E f, 12 g, 18 h, 21 i` (always, after the `asSet full:`
  line, only when that line prints). The next soak names the flooding event and tells a burst (short window, many
  refusals) from a stalled cut (long window).
- `[AutShadow] DirtyOverFull=1` (default 0): a dirty overflow marks the window (under the dirty lock) and the next cut is
  `full`, as a work-set overflow is (§5), instead of bumping the epoch. Lot names move only with lot events, which bump the
  epoch themselves; the object-lot map takes every event through `AsObjNote` whether the set took it or not; a job in
  flight already reads rows older than this window's events. Selftest `TestAsDirtyOver` (cutpoll-test.h) covers the
  counting; the flag path is three lines in `AsDirtyObj` / `AsCut`.

Not built: a larger `dirty` set (an `AsSet` is a fixed 4,096-slot type shared by 26 sets; worth it only if the new line
shows ordinary windows of 3,000-10,000 objects) and per-lot coalescing of scene events (only if the new line names 0B/0C).

## 6. Pre-mortem and static review

| # | how it could go wrong | answer |
|---|---|---|
| P1 | the cut leaves the A* object in a state the next search trips on | §2: the exit is the game's own, reached by the game with the open list filled; the next search resets through `0x61E360`. The stub is CandidateCut's (docs/644 §8), which has had no in-game A/B either: the first run of this job is its first |
| P2 | a household or selected Sim's search is cut | `PccRule`: scope 2 / 3 only, unknown = household; selftest step 5. A household job has no 150 ms deadline at all (KdExemptSeen), only the long ceiling, and the stub would count it exempt there too |
| P3 | more failed plans: a search that would have found its path at 160 ms is now cut at 150 | true by design of the deadline; such a job was already marked for a cut at its next search entry and mostly failed anyway (cut jobs: result 16). Counted: `cut cell poll cuts`, `route candidate cut` lines, routefail per plan in the A/B |
| P4 | the poll costs time in every search | one TLS increment and compare per expansion, a QPC read every 4th; a thread with no deadline returns after the thread compare inside `PccPast` |
| P5 | FpPark: the boat's turn-helper footprint is missing while its record waits; another route plans through the boat | true for up to the running job's rest (plus the 250 ms rule), for unseen boats only, and already true for the deferred FromTool / discourage records of the same script call. A route planned in that window can clip an unseen boat |
| P6 | FpPark: the object becomes visible while its record is queued | the record lands at the next drain point (job end or 250 ms). Any later add / remove of it flushes first (exact order). The camera class is read at the call, as StartPark reads its scope at START |
| P7 | FpPark: the parked record makes a later poll wait (`DiscPoll` forces at 250 ms) | yes, as every deferred record does; StartPark leaves that drain for unseen STARTs, DrainGap makes the gap, CutCellPoll shortens the job. If the A/B shows `disc` waits moving from "fp2 reader" to START polls, FpPark is not worth it |
| P8 | FpPark: a household Sim's boat is classed unseen | needs a fresh viewer table that does not list the Sim; the table is pushed by ts3fixes for every active-household Sim, and no fresh table = not parked. A household boat with nobody aboard, far from every household Sim and off screen, can be parked: the player cannot see it and no household Sim is near it |
| P9 | FpPark with flag 0 adds (horses, large animals) | never deferred (`PfAddDefer`'s rule): the flush and the wait stay |
| P10 | the `full` promotion makes cuts slow | only at a cut where `work` refused an add; before, that cut used stale rows. Counted (`work-set overflows promoted`) |
| P11 | log lines grow | one more clause on two minute lines, one new minute line per switch that is on, `asSet full` only when it moves |

Static review: `PccCutNow` takes the mode from its caller, so CutCellPoll does not turn the helper cuts on. The stub's bytes
and both exits are checked at install (`PccInstallCellLoop`), a mismatch logs SKIP and nothing is patched. FpPark adds no
patch site: it uses the two IC call sites phase 2 already patches. No `Ts3nCounters` field is added (layout reserved).

## 7. Selftest (CI)

`cutpoll-test.h`, `TestCutPoll`: the poll rule (cadence, managed call, 16,000 polls at the node cap); `PccCellLoopCut` on a
fake worker job (both switches off, before the deadline, the 4th-expansion cut and its job marks, the cut right after a
managed call, household / unknown exempt, seen NPC cut, not the worker slot, no deadline, CandidateCut's own cadence);
`FpkWhy` (every reason), `FpkPark` off the job path; the forced-flush line; `AsSet` refusals by set and cut window.
Not covered offline: the stub's jump into the game's exit (needs the game), the classifier (needs the game's camera).

CI: fork run 48799735824 at db5fa02ca (draft PR fork#43, CI build only): native (MSVC build + selftest.exe, `cut poll: OK`),
native-retail167, native-ea169 and node all green. Artifact `ts3native`, asi sha256 fc01fdb5561d..., `ts3native 0.36.340-cutpoll1211`.

## 8. Test (held, not run)

`spool-hold/cutpoll1211-{a,b,c}-ip`, Isla Paradiso, the combo-all package and ini as combo1211-all-ip, on this build:
A = as before; B = A + `CutCellPoll=1` + `FpPark=1`; C = B with `DrainGap=0`. Read: long jobs "capped (UnseenFallback)"
>= 250 ms and the overrun p99 (B against A), hitch frames with a lock918 wait, `disc` waits and `forced by site`, `route fp
park:`, routefail per plan, `autshadow asSet full:`. One load per arm is a smoke-level read.

## 9. Leads

- If C is no worse than B, DrainGap's gaps (213 held) buy nothing once jobs end on time.
- The cut cadence for CandidateCut could take the same poll; left alone until CutCellPoll has run.
- `FollowerMeetUpAtPoint` plans with ~300 door asks and 16 locked doors are the largest cut jobs: a plan-level look at why
  that search visits so many portals belongs to docs/729.

## 10. Review follow-up (2026-12-11, built from code, CI build + selftest only, not run in game)

- **§2b `[RouteAsync] CutKeepBest=1` (default 0).** A cut at the loop (CutCellPoll or CandidateCut) with a best-so-far node
  (ebx) leaves by the game's node-cap exit 0x61E7D9 instead of the no-path exit 0x61E59C, so it answers the partial path the
  game's own early stop answers. State check [verified, Ghidra listing 0x61E500-0x61E7FF]: the stub is entered from 0x61E76E
  with nothing pushed; the game's own `jnc 0x61E7D9` is at 0x61E775, two instructions on, with only ecx written between.
  0x61E7D9 reads ebx, `[ebp+1Ch]`, `[ebp+8]` and edi and writes ecx / edx / eax before any read; esp is unchanged after the
  stub's balanced cdecl call, ebx / esi / edi are callee-saved, the frame is ebp-based. The stub's own `cap:` label has
  jumped there since docs/644 §8. With no best node 0x61E7D9 falls to 0x61E59C by itself; the C part repeats the test
  (`CcpCutExit`) so "kept" is exact. Open: what the callers do with a partial path of a cut job (the job is still marked
  capped: `t_fbCapHit`), to be read in a game run.
- **§5b `[AutShadow] WorkOverFullEvery=N` (default 1 = as before).** With 2-64 a work-set overflow promotes at most one cut
  in N to a full refresh; on the cuts between, the refused owners are carried into the next cut's dirty set (first into the
  work set there). Owners that do not fit the dirty set either wait for the next full cut. Cost: their rows are up to N - 1
  cuts old, which is the staleness §5 removed, now bounded; so it stays opt-in.
- **Vouch note** (hostcalls.cpp `g_dmxNote`): verdict and hash in one word (`DsNoteWord`, bit 0 = vouched, 31 hash bits), so
  a worker can no longer read one ask's verdict with another ask's hash.
- **Counters.** FpPark without the private-footprint call sites logs `SKIP FpPark` and is switched off. "parked" counts only
  records FpPark itself caused; calls its own deferral switch or the order rule queue anyway, and duplicate removes answered
  with no record, have their own numbers. CutCellPoll alone no longer writes CandidateCut's `cutPlans` / `cutCalls` /
  `cutExempt` (own "alone" numbers on the minute line); exempt is counted once per plan at the loop; the install line names
  the switch that owns the stub.
