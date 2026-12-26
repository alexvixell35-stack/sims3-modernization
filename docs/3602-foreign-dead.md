# 3602: foreigndead, dead foreign Sims are offered for phone calls

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repro written, not yet run in game.

Switch `foreigndead` (tuning `kForeignDead`), **default ON**: an EA bug fix that restores EA's own rule. Counters 35220-35222.

## The bug [verified, decompiled]
- `Phone.Call.CanCallSim` (local Sims) starts with `(receiver.IsDead && !receiver.IsPlayableGhost) || (actor.IsDead && !actor.IsPlayableGhost) -> false`.
- Its foreign twin `Phone.Call.CanCallForeignSim(SimDescription, MiniSimDescription)` has all other tests (contactable, toddler or younger, future world, pet) but not this one.
- Dying does not clear a mini's `Contactable` flag: the only writers are service, tomb and time-machine code. `MiniSimDescription.IsDead` is `mDeathStyle != None`.
- Reached from `GetAllValidForeignCallees`, used by `CallChatForeign` and `CallInviteOverForeignVisitors`; the latter then builds a `ForeignVisitorsSituation` for the dead Sim. The graduation list is already handled by `gradvisitors` (docs/573 §6).
- [inferred] A dead foreign Sim keeps its mini-relationship, so it passes the liking test too.

## The fix
`CanCallForeignSim` also applies `CanCallSim`'s dead rule, word for word: a playable ghost stays callable. Picker lists only. No Sim is moved, no tuning is changed, no player order is overridden (a dead Sim is simply not offered, as for local Sims).

## Counters
| Slot | Meaning |
|---|---|
| 35220 | would: a dead foreign Sim passed (runtime switch off) |
| 35221 | dead foreign Sims refused |
| 35222 | errors |

## Proof status
Not run in game yet. Forced repro `foreigndead-force`, queue `tools/harness/queues/force-foreigndead-1222.json`: a stand-alone dead, contactable adult `MiniSimDescription` (built without its constructor, so no genealogy or relationship changes and it is not in the world's list), then EA's `CanCallForeignSim` with the active Sim. Off: callable, would 35220 up (BROKEN). On: refused, 35221 up (FIXED). Errors 0.

## Overlap
`gradvisitors` (docs/573 §6) filters the graduation list with `CanCallSim`'s rules; this fix covers the foreign list. No method is hooked twice. No NRaas, zoezoe or simler90 code read.
