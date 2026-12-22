# 3607: singagrampick / singagramrefund, the phone sing-a-gram list and the money paid up front

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repros written, not yet run in game.

Two switches, both **default ON** (EA bug fixes), counters 35270-35276:
- `singagrampick` (`kSingAGramPick`) applies SingAGram's own Test rules in the phone picker.
- `singagramrefund` (`kSingAGramRefund`) refunds EA's price when a gram is never performed.

## The bugs [verified, decompiled]
- **Order:** Phone > Services > Sing-a-gram (`Phone.CallForSingAGram`):
  - `Definition.PopulatePieMenuPicker` lists the Sim of every relationship the caller has. Pets are left out, and the Romantic gram lists teens and up only.
  - `OnCallConnected` makes the NPC singer, sends the car to the target's `LotCurrent` at order time, queues `SingerCareer.SingAGram` (with `OrderingSim` set) and charges `kPriceOf...`.
- **Pick:** `SingAGram.Definition.Test` refuses a toddler or younger target, a child for the Romantic gram, and a target with `ShowSocialsOnSim` off. But it starts with `if (a.IsNPC && !isAutonomous) return true`, so for the NPC singer these rules never run, and the phone picker does not run them either. A Sim in a rabbit hole is listed too, and the car goes to the rabbit hole's lot.
- **Money:** `SingAGram.Run` returns false before `StandardEntry`, with no notice and no refund, in two cases:
  - `FindGoodLocationNearby` finds no spot near the target;
  - the singer has an exit reason or `DoRoute` to the jig fails (the target moved on, is hidden or cannot be reached).

  A queued gram that is cancelled, or whose singer is reset or deleted, never runs at all. Both end in `InteractionQueue.CleanupInteraction` -> `SingAGram.Cleanup`, and nothing refunds the money paid up front.

## The fix
- **singagrampick:** a hook on the picker, after EA's list is built, removes the rows `SingAGram.Definition.Test` would refuse (toddler or younger; child for Romantic; `ShowSocialsOnSim` off) and Sims in a rabbit-hole posture. Both picker tabs are filtered.
- **singagramrefund:** a hook on `SingAGram.Cleanup`. A gram with `OrderingSim` set (only the phone sets it) that reaches cleanup without `StandardEntry` refunds EA's own price for that gram to the ordering Sim's household. `OrderingSim` is cleared after the refund, so it is paid once.
  - A performed gram is never refunded. This includes one that fails its performance roll, which is EA's design.

No Sim is moved and no tuning is changed. The player still picks the target; only targets EA's own Test rejects are hidden.

## Counters
| Slot | Meaning |
|---|---|
| 35270 | pick would: rows EA lists that its Test refuses (runtime switch off) |
| 35271 | picker rows left out |
| 35272 | pick errors |
| 35273 | refund would (runtime switch off) |
| 35274 | grams refunded |
| 35275 | simoleons refunded |
| 35276 | refund errors |

## Proof status
Not run in game yet. Queue `tools/harness/queues/force-singagramphone-1222.json`.
- **`singagrampick-force`:** a related instantiated Sim gets `ShowSocialsOnSim` off (restored afterwards), then EA's picker runs for the Celebration gram. Off: the Sim is listed, would 35270 up (BROKEN). On: left out, 35271 up (FIXED).
- **`singagramrefund-force`:** EA's `SingAGram` is built as the phone builds it (`OrderingSim` = active Sim; nothing is charged by the step), queued and removed before it starts. Off: no refund, would 35273 up (BROKEN). On: EA's price refunded once, 35274 up (FIXED).
- Errors 0 in both.

## Overlap
No other hook on these methods. No NRaas, zoezoe or simler90 code read.
