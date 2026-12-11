# 899: doorgen held every lot whole once portalask swapped the Sim handler (`doorgenholdswap`)

2026-12-11, branch `fix/doorgenswap-1211` (off `test/combo-1211`). Default off, **built from code, not yet run in
game**. No rule of the game changes: the door memo, the room holds and the shared door answers were built and reviewed
before (docs/585, docs/674, docs/718, docs/729); this makes them act again.

## 1. Evidence

Two 42-minute Isla Paradiso soaks of 2026-12-11, read from their ts3native logs:

| | combo-1211 all arm | v0.3.4 release (base arm) |
|---|---|---|
| `door hold rooms: held now` | whole lots 120, rooms 0 | no such line (DoorHoldRooms is not in v0.3.4) |
| `door memo x mode 3` hits / miss | 0 / 0 | 0 / 0 |
| asks on lots with a privacy / mod door handler (live, not kept) | 385,137 | 353,874 |
| `door share` door asks / answered | 0 / 0 | no line (DoorShare off) |
| `doorgen notes: vouched` (managed side) | 23 in the first poll, `extra handler` 0 | not read |
| `routecause portal` lines naming `PaPlanHook.OnPortalPathPlan` | 114 | 1 |

So ts3fixes told ts3native to hold all 120 lots out of the memo, while its own per-ask verdict said "vouched". The
memo never answered in either run; `DoorMemoXHh`, `DoorHoldRooms` and `DoorShare` never acted in the combo run
[measured, the log lines above].

## 2. Cause

`DoorGenHold` (DoorGen.cs) walks `Lot.mOnPortalPathPlanHandler` and skips the game's own handler with
`h.Method.DeclaringType == typeof(Sim) && h.Method.Name == "OnPortalPathPlan"`. Any other entry holds the lot (a
privacy situation: its room, with room lists on).

portalask (docs/987 §2, `PortalAsk.cs`) swaps `Sim.OnPortalPathPlan` and ships on since v0.3.4. A header swap moves the
method's class word (docs/576 §1; `NextPlan.cs` and `AutShadow.cs` `L3Ok` already document it), so the delegate every
lot holds now reads as `PaPlanHook.OnPortalPathPlan`: an unknown handler on every lot, every lot held whole
[verified: the routecause lines print exactly that name; `Lot.cs:4031` `PortalPathPlan += Sim.OnPortalPathPlan` is the
only adder besides `PrivacySituation.cs:115`, decompiled 1.67].

DoorShare's own lot test (`DshLotPure` -> `DshOnly`) compares the method handle (the MonoMethod pointer, which a swap
does not move), so the managed verdict stayed "vouched". The two tests of the same list disagreed.

## 3. The fix

Switch `doorgenholdswap` (tuning `kDoorGenHoldSwap`, default off). `DoorGenSwapCore.Entry` decides one entry of the
list; `Fixes.DgHandlerKind` (DoorGen.cs) is the only caller that reads a delegate:

- **EA's Sim handler**: the entry's method is `Sim.OnPortalPathPlan`'s MonoMethod, it has no target, and its body is
  EA's (`L3Ok`) or our own swap's (`OwnSwap`: `Fixes.Patch` recorded it and nobody swapped it again). Holds nothing.
- **EA's privacy handler**: `PrivacySituation.OnPortalPathPlan`'s MonoMethod on a situation object, not swapped by
  anybody. Holds its Sim's room (docs/729), as before.
- **Anything else holds the lot whole**: a mod's handler, either EA method swapped by a mod, EA's Sim method bound to
  an object, a privacy method swapped by us (the room rule of docs/729 was read from EA's body only), a subclass
  override of the privacy handler (another MonoMethod), and any error.

Why our own swap may pass: `PaPlanHook.PlanHook` runs EA's body first and then only turns "unlocked" into "locked" for
`StaircaseSpiral` and `SlidingBookcase`. Both are `PaOwnRule` portals: `DshSpecial` never vouches for them or shares
them and DoorMirror sends no rule-b record for them. Every other answer is EA's.

No swap of its own. `ApplyDoorGenHoldSwap` (from `ApplyTuned`) resolves the two method handles only when the tuning is
True at load; the switch is read once per world in `DoorGenWorldLoad`, like doorgen's own (a flip inside a load would
leave native holds that were sent under the other rule). Switch off: the class-and-name read, byte for byte the old
decisions (`Entry(false, ...)`).

## 4. Siblings (the same list read another way)

Found with `grep` for `Method.DeclaringType` / `Method.Name` compares and `typeof(Sim)` near the portal handler list
over `mods/`; each hit read by hand.

| site | read | state |
|---|---|---|
| DoorGen.cs `DoorGenHold`, Sim handler | class and name | **the bug**, fixed (helper) |
| DoorGen.cs `DoorGenHold`, privacy handler | class and name | same read; nothing of ours swaps it today; now by method, and an own swap would hold whole (helper) |
| DoorMirror.cs `ReadLotInfo`, `kOneHandler` | class and name, `list.Length == 1` | **same bug**: with portalask in, no lot gets the flag, so `[DoorFast]` predicts nothing on any lot [from code; the two logs carry no DoorFast counters]. Fixed (helper). portalask already prepared DoorMirror for this (`AddRuleB` skips `PaOwnRule` portals) |
| DoorShare.cs `DshLotPure` -> `DshOnly` | method handle only | acted, but a mod's swap of `Sim.OnPortalPathPlan` passed as "the game's handler alone". With the switch on it goes through the helper (`DgOnlySimHandler`) and such a lot is not pure |
| DoorShare.cs `DshWorldPure` (event 59 callback) | method handle | `LotManager.PortalLockedCallback` is swapped by DoorShare itself; handle compare is right. Left |
| DoorShare.cs `DshCommonRule`, DoorMirror.cs `AllowedOwner` / `ModDoorRule` | class of `IsAllowedThrough` on a door type | no `CommonDoor`-family `IsAllowedThrough` is swapped by us (`ElevatorDoors` is a `GameObject`, elevatorkitten's swap does not touch these reads). A swap would read as "own door rule" / "mod door": live asks, the safe side. Left; the selftest fails if such a swap is added |
| RouteCausePortal.cs:172, HitchCause.cs, AlarmKillLog.cs, LeakCensusHandlers.cs | names for log lines | cosmetic (`PaPlanHook.OnPortalPathPlan` in routecause lines). Left |
| Batch582Logic.cs:583 holiday lights | class of an alarm callback | callback is `TrickleOnHouseLights`; our swap is on `ApplyLightsToWorld`. Not affected |
| RabbitHoleDirect.cs:134, CompositorLeak.cs, CasRowLeak.cs, AlgoSweep665.cs | class of a method we do not swap | not affected |

Rule added to the selftest: no file but DoorGen.cs may compare a delegate's class or name on a line naming
`OnPortalPathPlan`; no `Patch` of `PrivacySituation.OnPortalPathPlan` or of a non-elevator `IsAllowedThrough`.

## 5. Pre-mortem

- **The memo acts for the first time with portalask in.** Its guards are unchanged: only answers doorgen vouched for
  in the same ask, the 1-in-8 live check, the self-disable on a mismatch (`FAIL door memo x`), DoorMemoXMs. A wrong
  shared answer shows as `mismatch` > 0 and fails the soak jobs (`mustNotLog`).
- **A spiral stair or secret bookcase answer reused for another Sim.** Not possible: `DshSpecial` -> "special
  portal", never stored, never shared.
- **A mod swaps `Sim.OnPortalPathPlan` after us.** `OwnSwap` compares the method's class word with our hook's: a later
  swap fails it, the lot is held whole and `[9254]` counts it. A mod that adds its own delegate: `kOther`, whole.
- **`L3Ok` reads the MonoMethod's class word at +8.** In use since 0.36.106 (AutShadow mod guard), same offsets. An
  exception reads as `kOther` (whole) and counts in `[9256]`.
- **DoorFast shadow now predicts.** `[DoorFast]` ships Mode=1 (predict, ask, compare; never answers). A wrong
  prediction logs `door fast mismatch` and switches itself off; no route result can change in Mode=1.
- **Privacy rooms.** With the lots no longer whole, a privacy situation now really sends a room list. The rule and the
  `kRoomChanged` follow-up are docs/729's, not run before either (they could not: the lot was always whole). The room
  arm is judged by the lines of §6.
- **Counter cost.** `DgHandlerKind` adds two dictionary reads per entry on the 10-sim-minute poll and on handler
  changes; DoorShare caches its verdict per list object.

## 6. Static review

- `DoorGenHold`: the loop body is otherwise unchanged; `whole` / room-list logic and the sends are the old lines.
- Switch off: `DgHandlerKind` returns from `Entry(false, ...)` with the two class-and-name booleans; `DgOnlySimHandler`
  returns `DshOnly(list, sDshSimHandler)`; `[9250-9256]` stay 0; no new log line (`sDgSwapReady` is false).
- `tuned-gate-check`: `ApplyDoorGenHoldSwap` is called from `ApplyTuned` only (selftest rule too).
- Log lines use their own prefix `doorgenholdswap:` (ts3native caps lines per prefix at 400; `doorgen:` is shared with
  the household notes): `doorgenholdswap: on (docs/899)...` once per world; after the first privacy handler was read,
  once per world, `doorgenholdswap: room holds ok: N room list(s) sent ...` or `doorgenholdswap: FAIL room holds: ...`.
- Selftest `tools/selftest/doorgenholdswap/run.ts`: 19 scenarios on a model of the list (switch off unchanged, our
  swap free, privacy rooms, every "still whole" case), 5 hand mutants each caught (any swap passes; own privacy swap
  passes; target not read; class-and-name while on; new rule while off), then the source rules of §3 and §4.

## 7. Counters 9250-9259

Above every branch's `kCounterSlots` (9250 on `fix/waitclip-1211`, exitclip 9230-9249); `kCounterSlots` 9260.

| slot | agent key | meaning |
|---|---|---|
| 9250 | `doorgenholdswap_own_swap` | entries read as EA's Sim handler through our own swap (the fixed case) |
| 9251 | `doorgenholdswap_plain` | the same, not swapped |
| 9252 | `doorgenholdswap_privacy` | EA privacy handler entries |
| 9253 | `doorgenholdswap_other` | other entries (the lot is held whole) |
| 9254 | `doorgenholdswap_foreign_swap` | of 9253: an EA method somebody else swapped, or EA's Sim method with a target |
| 9255 | `doorgenholdswap_hold_changes` | lots whose hold state changed at a read and was sent |
| 9256 | `doorgenholdswap_errors` | errors (read as other) |
| 9257-9259 | | spare |

## 8. Proof status and jobs

Built from code; selftest and offline checks only. Held soak jobs `combo1211c-{npc,all}-ip` (packages
`combo-npc-1211c` / `combo-all-1211c` = the 1211b lists + `kDoorGenHoldSwap`; native unchanged, fork CI run
48778323336). The door arms now fail when inert:

- `^door memo x mode 3: armed 1, .* hits [1-9]` (memo hits > 0),
- `^door share: mode 1 .* answered [1-9]` (DoorShare answered > 0),
- `^doorgenholdswap: on ` and agent `doorgenholdswap_own_swap` > 0,
- not `^ts3fixes: doorgenholdswap: FAIL room holds` (a privacy situation was read and no room list went out), not
  `^FAIL door memo x`, not `^FAIL door share`.

## 9. Review fixes (r5-doors, 2026-12-11; static review, built from code, not run)

Each finding was checked in the code before the change. These are not behind `doorgenholdswap` except F5: they only make
doorgen refuse, bump or report more.

- **F3** (`DoorShare.cs` `DshRouteSend`): the class op (40) is sent whenever doorgen is armed, not only with doorshare on.
  ts3native stores it in any DoorShare mode (`DsClassOp`), and `DoorMemoXHh` reads the player-command bit from it; with
  DoorShare off no route was ever marked a command. Pre-mortem: one more op per plan with doorshare off; notes still need
  the doorshare switch (`sDoorShareOn`).
- **F2** (`ApplyDoorGen`, `DoorGenWorldLoad`): 8 must-have swaps (both `SetLockTypeAndOwner`, `SetLockTypeOwnerList`,
  `AddToOwnerList`, `RemoveFromOwnerList`, `Lot.add_/remove_PortalPathPlan`, `HouseholdSimChanged`) are collected; one
  refused = doorgen does not arm and logs `doorgen: NOT armed, hooks refused: ...`. Pre-mortem: if one of them is refused
  today, the memo goes off where it was (unknowingly) unsafe; the soak jobs fail on that line.
- **F1**: `DgRoomsCheck` every sim minute compares each followed Sim's room with the list sent (only lots with a room
  list) and resends + bumps; `DoorGenPoll` puts the `kRoomChanged` listener back (EventTracker drops a listener whose call
  threw; ResetException is still rethrown, the house rule).
- **F7**: `DoorGenPoll` bumps the lot when a hold changed, like the other callers.
- **F8**: `DgHold.lot` is set on every read.
- **F5**: `Patch` records "clean at swap" (the method read as its own class when our first swap went in); `DgHandlerKind`
  accepts our swap only when the method was clean then and the hook is `PaPlanHook`. A mod's earlier swap, or another
  hook of ours, holds the lot whole. Static review: `Patch` finds the method with `DeclaredOnly` on `target`, so an
  unswapped method's `DeclaringType` is `target`.
- **Not done**: F4 (native two-word vouch note; needs a CI asi) and F6 (counters that overstate: the `[925x]` slots and
  "vouched (room not held)" count reads, see the review note).

## 10. Upstream port (post/doorgenholdswap-1211, off upstream/main v0.3.4)

The fix was built on `test/combo-1211`, which also carries docs/729 (door asks: `[RouteSnap] DoorHoldRooms` room lists,
`DoorMemoXHh`). Those are not on upstream, so the port is the method-identity read alone:

- `DgHandlerKind` / `DgOnlySimHandler` / `ApplyDoorGenHoldSwap` and their three readers (`DoorGenHold`, DoorShare's
  `DshLotPure`, DoorMirror's one-handler flag), counters 9250-9256, F5 (our swap counts only as `PaPlanHook` on a method
  clean at the swap) and F2 (doorgen does not arm when one of its 8 must-have swaps was refused).
- Without room lists a privacy situation still holds its lot whole (as in v0.3.4); `DoorGenHold` stays `void`, so the
  room-list parts (the `room holds ok / FAIL` line, `DgRoomsCheck`, F1, F7, F8) and F3 (only `DoorMemoXHh` reads the
  class op's command bit) are not part of this port.

Proof (combo-1211 soaks, Isla Paradiso, with docs/729 on): `combo1211c-all-ip` memo x hits 32,564 with 0 mismatches,
DoorShare answered 206,832 of 369,404 asks with 0 mismatches, doorgenholdswap errors 0 (before the fix: hits 0, answered 0
in the combo-1211 and v0.3.4 runs). Host calls per route plan in the 1211f / 1211g Isla Paradiso arms 7.3 / 7.2 against
18.5 without it.
