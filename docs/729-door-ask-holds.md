# 729. Door asks: who asks, why the memo misses, room-scoped holds and the household memo

Branch `fix/doorask-1211` (off `fix/routeworker-1211`, docs/718). Native + ts3fixes change, default off, **built from code,
not yet run in game**; ts3native is built only by CI (MSVC), the native selftest cases run there.

Tags: [measured] = summed from the named logs, [verified] = read in the source or the decompiled C#, [inferred] = argued.

## 1. The asks [measured]

Data: the 300 `ts3native-full.log` files from 12-05 on, last counter line of each log, `tools/doorask-agg.py`. Every host call
the worker makes in these runs is the door ask (event 59 at `0x64F4D3` -> `LotManager.PortalLockedCallback` ->
`Lot.OnPortalPathPlan` -> `Sim.OnPortalPathPlan`, then any `PrivacySituation` handler; docs/674 §1). The logs ran
`DoorMemoX=3` + `doorgen`, `DoorShare=0`, `[DoorFast] Mode=1` (shadow: it answers nothing).

| | all 300 | Isla Paradiso (80) | Sunset Valley (176) | Bridgeport (37) |
|---|---|---|---|---|
| jobs / job time | 1,351,633 / 22,798 s | 627,430 / 12,453 s | 401,943 / 5,962 s | 267,887 / 3,684 s |
| door asks at the stub | 28.39 M | 14.90 M | 8.16 M | 4.70 M |
| answered by DoorMemoX (no host call) | 5.47 M (19%) | 2.77 M | 2.27 M | 0.41 M |
| **host calls** | 22.95 M | 12.13 M | 5.92 M | 4.28 M |
| ... wait for the sim thread to pick them up | 10,212 s (0.445 ms each) | 4,962 s | 3,438 s | 1,529 s |

Host calls by why the memo did not answer (the three groups add up to the host calls within 0.1%):

| reason | all | IP | SV | BP | share of host calls |
|---|---|---|---|---|---|
| **the lot is held** (live, nothing kept) | 9.58 M | 5.26 M | 1.45 M | 2.73 M | 42% |
| ... in the 12 logs where every lot was held (below) | 3.91 M | 0.86 M | 1.26 M | 1.78 M | 17% |
| ... in the other 288 logs | 5.67 M | 4.40 M | 0.19 M | 0.95 M | 25% |
| **no row for the key** (first ask of this Sim about this portal and direction in 250 ms) | 8.40 M | 4.03 M | 3.00 M | 1.18 M | 37% |
| a row of another generation (a door input changed anywhere in the world) | 1.49 M | 0.78 M | 0.51 M | 0.13 M | 6.5% |
| a row older than 250 ms | 0.41 M | 0.27 M | 0.08 M | 0.04 M | 1.8% |
| a valid row, asked anyway | 3.05 M | 1.78 M | 0.85 M | 0.21 M | 13% |
| ... the 1-in-8 self-check (hits / 7) | 0.78 M | | | | 3.4% |
| ... a household / selected / unknown-scope job (always live) | 2.27 M | | | | 9.9% |

By asker. The counters split only household against the rest, and only outside held lots: 4.58 M asks of household,
selected or unknown-scope jobs (24% of the 18.8 M asks outside held lots; half of them had a valid row). Unseen against
seen NPC is not in any counter. The per-job text of the failed jobs is the only sample: unseen 741,607 asks in 29,430
jobs (82% live), seen NPC 1,209,808 in 45,833 (41% live: a failing job's replans repeat its keys inside 250 ms), household
743,345 in 37,516 jobs (all live). The new `door asks by asker:` line counts all four scopes with their live asks.

By answer, of the live asks outside held lots (13.3 M): 0.55 M (4.1%) were not "unlocked" (a locked or discouraged door is
never kept: `LockedDoorsDuringPlan`), 1.05 M (7.9%) were "unlocked" but not vouched for by doorgen, the rest were vouched.

By door kind and lock type: **not in these logs.** No log line carries the portal type of an ask. What exists:
(a) doorgen's first-40 `memo skips <Type> (<why>)` lines per log: the refused "unlocked" answers are asks of a Sim outside
the ordinary class (stairs and plain doors, 203 / 195 logs), of a router that is no Sim (pools, doors), single-gender doors
("own door rule", 120 logs: every Isla Paradiso and Bridgeport log, no other world), resort-lot doors (80 logs) and ladders;
(b) the DoorFast shadow runs of 11-13 (docs/269 §8): 77% (IP), 51% (BP), 78% (SV) of all asks were a plain door with lock
type Anybody for a human, or a portal no rule names (stairs, pools, fountains). The new `doorgen notes:` line counts every
live "unlocked" answer by doorgen's verdict from now on.

### 1.1 Correction to docs/718 §4

docs/718 read the 12 logs with `dmxHold 32/32` as Bridgeport's lot count. They are 4 Bridgeport, 3 Isla Paradiso and 5 Sunset
Valley logs, all from 12-05 to 12-07, and each overflowed in its **first minute** with 51 / 88 / 61 refused holds: every lot
of the world was sent as held at the arm (83 to 120 lots). Sunset Valley has no single-gender door. Their packages had
`kPortalAsk` and `kPrivacyRoom` on; the later logs do not. Why every lot reads as held under that package is a lead (§9).
`DoorHoldSlots=256` does not help those runs: with room for every lot, every lot is still held.

What the held asks are in the other 288 logs follows from the worlds: Sunset Valley, Twinbrook, Moonlight Falls, Appaloosa
Plains and Starlight Shores have no single-gender door and hold 0.32 M asks of 5.2 M host calls (4-6%): privacy situations.
Isla Paradiso holds 4.40 M of 11.3 M (39%) and Bridgeport 0.95 M of 2.5 M (38%): the non-residential lots with a
single-gender door (12-18 lots held at once in Isla Paradiso).

## 2. Candidates against that data

| candidate | verdict | why |
|---|---|---|
| a. a per-door generation instead of a global one | exists, not rebuilt | DoorShare v2 (docs/674 §9) has stamps per portal owner and per lot. For DoorMemoX the generation is 6.5% of the host calls; its misses are "no row" |
| a'. holds scoped to what the extra handler can change | **built: DoorHoldRooms** (§3) | the 25% row. A held lot is held whole for one room (privacy) or one door (single gender) |
| b. answers on the worker from a snapshot | exists: `[DoorFast]` (docs/269) | Mode 1 (shadow) since its first Mode 2 mismatch on EA 1.69 (docs/269 §10, cause open). Not touched here |
| b'. answers shared between Sims | exists: `[RouteSnap] DoorShare` (docs/674), never run as v2 | the 37% row is its target (the key holds the Sim). The held A/B has an arm with it on (§8); held lots were outside it too, so DoorHoldRooms widens it |
| household jobs take the memo | **built: DoorMemoXHh** (§4) | the 9.9% row, and the jobs the player waits for |
| c. one host call per job for all doors | rejected | docs/674 §5: the key set is produced by the lot search itself; asking every portal of every touched lot is 20-100 dispatches a plan against 17, and each "locked" answer adds a door to `LockedDoorsDuringPlan` the plan never met |
| d. prefetch at queue time | rejected | docs/674 §5: the same side effect for a predicted key that is not asked, and the dispatch cost moves to the sim thread for every predicted key |

## 3. DoorHoldRooms (built)

`[RouteSnap] DoorHoldRooms=1` (default 0; needs `DoorMemoX=3` and ts3fixes `doorgen`). No new ts3fixes switch: `DoorGen.cs`
asks ts3native at the arm (op 36 sub 8) and changes nothing unless the answer is yes.

[verified, decompiled C#] `PrivacySituation.OnPortalPathPlan` starts with
`if (args.RoomTo != SyncTarget.RoomId || args.Lot != SyncTarget.LotCurrent) return;`. No class overrides it
(`GenericPrivacySituation` does not). So on a lot with a privacy situation only the asks **into the room its Sim stands in**
read the asking Sim's interaction; every other ask is answered by `Sim.OnPortalPathPlan` alone, exactly as on a lot without
the situation. `GameObject.mRoomId` has one writer (`InternalOnSetRoomAndLevel`), and `Sim.RoomChanged` sends
`kRoomChanged` after it. `Lot.IsOpenVenue` (the clock) is read by `DoorSingleGender.IsAllowedThrough` and by no other code of
the door path; a single-gender door's own answer is never vouched for (docs/585 §9, "own door rule"), so it is never kept.

With the switch on:

- **ts3fixes** (`DoorGenHold`): a lot whose extra handlers are all EA's `PrivacySituation.OnPortalPathPlan` sends the rooms
  of their Sims (op 36 sub 9 = start, 10 = a room, 11 = commit; at most 8, low words as the ask's key has them) instead of
  "hold the lot". A handler of any other type, a situation without a Sim or a ninth room: the whole lot, as before. A
  `kRoomChanged` listener resends the list when one of those Sims changes rooms, with the lot's DoorShare stamp. A
  non-residential lot with a single-gender door is no longer held.
- **ts3fixes** (`DoorGenMemoNote`, `DshNote`): an answer on such a lot is vouched for only when the ask's RoomTo is none of
  the lot's rooms, checked against the Sims' rooms **at that ask** (a list found stale is resent and the ask refused).
- **ts3native** (`hostcalls.cpp`): a hold entry is (lot, room) or (lot, whole). An ask is held when its lot is held whole or
  its RoomTo is a held room; DoorMemoX and DoorShare skip it as before (live, nothing kept, no compare). A changed list is
  another generation, so a row kept for a room before it became a privacy room is dead. A reader that meets a list being
  written answers "held".

**Where the result differs from EA: nowhere by the argument above.** The kept answers are the ones EA's code gives for the
same key in the same generation; asks into a room with a privacy situation's Sim in it are always sent to the game, for every
asker; no lock input is touched. What could differ if the argument has a hole:

- a Sim's room changes with no `kRoomChanged` (an exception inside `Sim.RoomChanged` before the send). Then an NPC's ask
  into that room can take a row at most 250 ms old (`DoorMemoXMs`) and plan through a door the privacy handler would have
  locked for it; EA's own `ClearRoom` child situation shoos it out. The next live ask on the lot finds the list stale and
  resends it, and the 1-in-8 re-ask turns the memo off for the session on the first difference (`FAIL door memo x`);
- the usual window of every doorgen input (docs/674 §4): a job that started before the change keeps its answer until it ends.

Expected [inferred from §1]: the freed asks meet the memo at the rate of the asks outside held lots (29% answered), so about
1.6 M of the 5.67 M (7% of the host calls, 700 s of the 10,212 s; in Isla Paradiso 1.3 M of 11.3 M, 11%), less the asks into
held rooms and the resort-lot doors doorgen never vouches for. With DoorShare on the freed asks are shareable too.

## 4. DoorMemoXHh (built)

`[RouteSnap] DoorMemoXHh=1` (default 0; needs `DoorMemoX=3`). A job ts3fixes marked household or selected (scope 1) takes a
valid row's answer like a seen NPC's job. Unknown scope (no mark) stays live; so does a route DoorShare's class op marked as
the selected Sim's own command (only known with ts3fixes `doorshare` on). The 1-in-8 re-ask covers these answers too.
`[Experimental] HouseholdToo` did this for every household exemption at once; this switch is the memo alone.

**Where the result differs from EA:** not in the answer. A row is another job's live "unlocked" for the same Sim, portal and
direction, at most 250 ms old, in a generation that every lock setter moves (`SetLockTypeAndOwner`, the owner lists: a
player's lock change ends every row before the next ask), vouched for by doorgen in that very ask, and never for an ask into
a held room. A household Sim whose plan took a row plans as EA would have 250 ms earlier. If an input nobody hooks changed
in those 250 ms, the Sim walks to a door that is now locked for it and stops there, as after any lock change during a walk.
No player lock is bypassed: the door itself still refuses.

Expected [inferred from §1]: 2.27 M household asks had a valid row; 7 in 8 are answered: 2.0 M host calls (8.6%, 880 s).
Household jobs are the ones a player sees wait.

## 5. Counters

Minute log, no `Ts3nCounters` field:

```
door hold rooms: mode M hh H; held now: whole lots A, rooms B; room lists set C (rooms D), whole-lot holds set E; asks into a
  held room (live) F, asks on a lot with held rooms that passed to the memo G, read during a change (live) R; household memo answers J
door asks by asker: unknown scope N (live L), household / selected N (live L), unseen N (live L), seen NPC N (live L)
```

ts3fixes, every 10 sim minutes: `doorgen notes: vouched N, no lot or portal N, extra handler N, router is no Sim N, Sim not
ordinary N, special portal N, own door rule N, resort lot N, error N; room holds on: lists sent N, Sim room changes followed
N, lots with rooms now N, asks on such a lot vouched (room not held) N, refused (held room) N, lists found stale at an ask
and resent N`. "lists found stale" must stay 0: each one is a room change the listener did not see.

## 6. Pre-mortem and static review

| # | how it could go wrong | answer |
|---|---|---|
| P1 | an ask into the privacy room is answered from a row | native holds (lot, room) before the generation moves; a row kept earlier for that room is another generation; selftest "the Sim walks into room 0x14" |
| P2 | the room list and the handler disagree (the Sim moved, no event) | the vouch reads the Sims' rooms at the ask, resends a stale list and refuses; the row life is 250 ms; the 1-in-8 re-ask; `lists found stale` counts it |
| P3 | the worker reads a list while the sim thread writes it | a sequence counter brackets every write; odd or changed = held (`read during a change`); selftest |
| P4 | a slot that held a room is reused for a whole lot and keeps the room | the room word is written before the lot word and cleared with it; selftest (910 / 911) |
| P5 | room entries fill the table | one more entry holds every lot until the next arm, as the lot overflow did; selftest (4 x 8 + 1). The on arm runs `DoorHoldSlots=256` |
| P6 | a mod's handler, or a subclass that overrides the privacy handler | `Method.DeclaringType` must be `PrivacySituation` and the name `OnPortalPathPlan`; anything else holds the lot whole |
| P7 | a package with room lists on a ts3native without them | sub 8 answers "no" there (an old ts3native answers 1 to every op 36 call, and 1 means no); the package then holds lots whole |
| P8 | ts3native with the switch on, a package without the code | no list is ever sent; lots are held whole by sub 1 as before, single-gender lots included |
| P9 | a single-gender door's answer is kept after all | its type overrides `IsAllowedThrough`: doorgen sends sub 4, the row is not kept (docs/585 §9, selftest there); DoorShare notes only `CommonDoor`'s own rule |
| P10 | a household Sim walks into a door a player just locked | the lock setters move the generation before the next ask is served; the door refuses at the walk in any case (§4) |
| P11 | the listener costs time | one list walk per Sim room change, only while a lot has a room list (a handful of lots) |
| P12 | more generation bumps (a list per room change) end more rows | counted (`room lists set`); a privacy Sim changes rooms when its situation ends, which bumped already |

Static review of the diff: with `DoorHoldRooms=0` sub 8 answers 1, `DoorGen.cs` takes the old branches (the lot test, the
single-gender hold, sub 1 / 2) and `DgLotRoomFree` returns false, so every note is the old one; the native table has only
whole-lot entries and `DmxHeld(lot, room)` is the old `DmxHeld(lot)`. With `DoorMemoXHh=0` `hhMemo` is false. The new
counters are the only code that runs with both off. clang-cl `/Zs /W4` on `ts3native.cpp` and `selftest.cpp`: no new
warning; ts3fixes builds with 0 unresolved references; `tools/selftest/doorshare` (the room rule) passes.

## 7. Selftests

Native (`asklent-test.h`, run by CI): room lists off (sub 8 = no, a list sent anyway holds the lot), on (one room held, the
same room twice is one entry; asks into it live and not kept, a "locked" answer is no mismatch; another room of the lot is
kept and hit; the Sim's move kills the row of its new room and frees the old one; a write in progress reads as held; an
empty list frees; nine rooms or a commit for another lot hold the lot; slot reuse; sub 1 over a list; the table full; the arm
clears). DoorMemoXHh: off = live and counted exempt, on = answered and counted, a player command and unknown scope live.
Managed (`tools/selftest/doorshare`): `RoomHeld`, `RoomsSame`.

CI (fork run 48772391426, commit 76d1b9832) builds the three targets with `/W4 /WX` and `selftest.exe` passes.
`ts3native.asi` sha256 `cb09ad1f...dd32ac`, 0.36.338-doorask1211.

## 8. Test (held, not run)

Isla Paradiso 38-min natural soak, one load per arm, the same packages on every arm (ts3fixes of this branch with
`kDoorShare` on, which sends nothing while native DoorShare is 0); the native dirs differ only in the ini:

| arm | ini |
|---|---|
| `doorask1211off` | all 0, `DoorHoldSlots=32` |
| `doorask1211on` | `DoorHoldRooms=1`, `DoorHoldSlots=256` |
| `doorask1211hh` | on + `DoorMemoXHh=1` |
| `doorask1211share` | hh + `DoorShare=1` (docs/674 v2, its first run) |

Read: `route plans: ... hostCalls` per job and per plan, `route task serve: ... queue ms`, `door memo x mode 3:` hits and
`door memo x misses:` (held falls, no row rises), `door hold rooms:` (lists set >= 1, passed >= 1), `door asks by asker:`,
`doorgen notes:` (stale 0), `route async:` job ms, and `FAIL door memo x` / `FAIL door share` absent. One load per arm is a
smoke-level read; a timing claim needs the ABBA repeat.

## 9. Leads

- Why every lot was held at the arm in the 12 logs of 12-05 to 12-07 (`kPortalAsk`, `kPrivacyRoom` in the package).
- Doors on resort lots are never vouched for; only the VIPRoom lock type reads resort data. A vouch for lock type Anybody
  there would free part of Isla Paradiso's asks. Needs its own read of the resort code.
- DoorShare v2 as the default once the `share` arm shows `mismatch 0`: the 37% row.
- `[DoorFast]` Mode 2 after the EA 1.69 mismatch (docs/269 §10): a privacy handler added between the lot push and the ask
  would give exactly that line (rule a, predicted 2, real 1, a visitor on a home lot).
