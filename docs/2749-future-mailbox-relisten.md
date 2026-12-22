# 2749. Future-world home mailbox: listens for the trip end again after a load (futuremail, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `futuremail` (tuning `kFutureMail`), default ON because it restores EA's intended behavior and adds a crash guard. Source: `mods/ts3fixes/src/FutureMail.cs`. Counters 28736-28743.

## Cause

[verified, decompiled `Mailbox`, `GameStates`, `TravelUtil`]

1. On arrival in a travel world EA subscribes the travellers' home-lot mailbox to the static event `GameStates.PreReturnHome` (`TravelUtil.ProcessDeedsAndMoveInHousehold` for World Adventures and the Future world, the University move-in for University). `Mailbox.PreReturnHome` is the handler that moves the mailbox's contents (mail-order items, gifts, consignment returns) into the active Sim's inventory when the trip ends and sets the flag for the "items were added" notice.
2. A static event is not saved, and `GameStates.ClearTravelStatics` nulls it. EA therefore subscribes again on every load in `Mailbox.OnPostWorldLoad`, but only when the world type is `Vacation` or `University`. `Future` is missing.
3. So: save in the Future world, quit, load, travel home. The mailbox is no longer subscribed and its contents stay behind.
4. Same handler, second defect: it reads `Sim.ActiveActor` with no null test. Its caller `GameStates.ReturnFromVacationWorld` does handle a missing active household (`Household.ActiveHousehold ?? sOldActiveHousehold`). With no active Sim and anything in the mailbox the handler throws out of `ReturnFromVacationWorld`, which has `try / finally` but no `catch`, after the loading screen is up; the other `PreReturnHome` listeners never run.

## Fix

- After EA's `Mailbox.OnPostWorldLoad`, in the Future world, the active Sim's home-lot mailbox is subscribed with EA's own pair `StopListenToReturnFromWorld` + `ListenToReturnFromWorld`, exactly what EA does for the other two travel worlds. A mailbox that is already subscribed is left alone.
- `Mailbox.PreReturnHome` with no active Sim: the contents go to the first Sim of the travelling household (EA's own fallback order), by the same rules as EA's handler (love letters stay out, an attraction gift gets its removal callback, the rest goes to the inventory). With no such Sim the mailbox only unsubscribes and keeps its contents. Nothing is thrown out of the return.
- With an active Sim the handler is EA's, unchanged.

Scope: the travelling (active) household's own mailbox. No teleport, no fake, no save change. Both hooks go in only when the switch is on at load.

## Counters

| Slot | Meaning |
|---|---|
| 28736 | would: switch off, and a home mailbox was left unsubscribed after a Future-world load, or a trip ended with no active Sim |
| 28737 | fixed: mailbox subscribed again, or a trip end handled without an active Sim |
| 28738 | errors |
| 28739-28743 | spare |

## Proof status

Not run in game yet. Forced repro `futuremail-force` (queue `tools/harness/queues/force-futuremail-1222.json`) is built but not yet run.

The harness cannot travel, so the repro builds the post-load state in the loaded world: it takes the active Sim's home-lot mailbox off `GameStates.PreReturnHome`, runs the per-load step on it and reads the event's invocation list. Off: stays unsubscribed (would 28736). On: subscribed again (fixed 28737). The subscription is put back afterwards. The world-type test and the no-active-Sim guard are covered by rule rows in the same step, not by a live trip.

## Siblings checked

Other `PreReturnHome` listeners: `UniqueObject`, `PostBoxJobBoard`, `TreasureComponent` and the consignment / bot shop / potion shop registers subscribe from their own per-load start-up code; the role listeners (tourist, explorer, future hobo, time traveller) do not and are fixed in docs/2750 (`rolekillrelisten`).

## Overlap

None found in this repo's fixes or open PRs (#1127 hooks `TravelUtil.ProcessDeedsAndMoveInHousehold` for another reason and does not touch the mailbox).
