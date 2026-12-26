# 3609: textdedupe, repeated identical texts no longer stack Receive Text entries

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repro written, not yet run in game.

Switch `textdedupe` (`kTextDedupe`), **default ON** (queue smoothing), counters 35300-35302.

## The behaviour [verified, decompiled]
- **Every text queues a view:** `Phone.SendTextBase.OnCallFinished` runs for every sent text (chat, insult, picture, secret admirer and the rest call it as `base.OnCallFinished`). It finds the recipient's `PhoneSmart`, builds a new UserDirected `ViewText` with `Init(sender, ViewReaction, ViewBalloonIcon, ViewOtherIcon, null, ViewBuff)` and calls `InteractionQueue.Add`. Nothing checks whether a view from the same sender is already waiting.
- **Effect:** autonomous texting, or several texts to the same Sim, stack identical "Receive Text from X" entries. Each one plays the same phone animation and balloon and refreshes the same buff.

## The fix
After EA's method runs, the hook looks at the `ViewText` it just queued. It removes that new view only if both of these hold:
- the view is an exact copy of one from the same sender that is still waiting (not running) in the same queue;
- the copy matches in every field: sender, animation state, balloon and other icon, TNS text and buff, and neither view has an NPC-party callback.

The waiting view still plays. A text that differs in any of these, carries a callback, or has nothing waiting is left as EA queued it. The sender's side (LTR bump, `kSentText` event) is untouched, and no tuning changes.

The hook holds no enumerator or closure across a game call (`waitinglocals`): the game cannot save one that is asleep at that moment.

## Counters
| Slot | Meaning |
|---|---|
| 35300 | would: an identical copy was queued (runtime switch off) |
| 35301 | copies removed |
| 35302 | errors |

## Proof status
Not run in game yet. Queue `tools/harness/queues/force-textdedupe-1222.json`, repro `textdedupe-force`.
- **Setup:** EA's `SendChatText.OnCallFinished` runs twice from another instantiated Sim to the active Sim, who must have a smart phone. The step counts the waiting views from that sender, then removes them.
- **Off:** two views, would 35300 (BROKEN).
- **On:** one view, fixed 35301 (FIXED).
- Errors 0.

## Overlap
`npcpartytext` (docs/3605) hooks `Phone.PushReceiveTextInteraction` and `ViewText.OnCallConnected`, not this method. Views with a callback are never removed here. No NRaas, zoezoe or simler90 code read.
