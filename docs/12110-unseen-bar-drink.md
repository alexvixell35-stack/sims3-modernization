# 12110: Unseen bar drinks are served (`unseenservice`)

2026-12-22. Built from code and logs, not yet run in game. No new switch: `unseenservice` and `unseenservice_offscreen`
(docs/628) keep their defaults, scope and counters.

## Problem

`unseenservice_errors` rose from 0 to 1 in a play session. The applied log says what threw:
`drink failed at RunBehavior: NotSupportedException at sim_chkyld in StateMachineClient:RequestState`. The same line stands
in every kept run in which an unseen drink was ordered. Drinks were never served by this fix (docs/651 section 2: 0 in 15
runs); conversations and food were.

## Cause

- `SvcServe` called the order's `RunBehavior` with `MethodInfo.Invoke`. A frame started that way cannot yield (docs/119).
- `OrderDrink.RunBehavior` pays, credits the bartender and then picks the glass up with a state machine, which yields. So
  it threw half way: the tip and the skill credit were given, and the glass stayed on the bar.
- EA's hand-off then ran the order again: a second tip and credit.
- `OrderConversation.RunBehavior` does not yield. `OrderFood.RunBehavior` yields only when the customer cannot pay.
- A delegate in the same place was tried on 2026-11-29 and taken back (docs/51 section 646): nothing was served in that run,
  and what threw was not kept. It ran inside `SvcServe`'s try/finally and, on a throw, still led to the second hand-off.

## Fix

- `SvcServe` ends when the glass or plate is in its slot. It notes the order and keeps the link to the server's instance.
- The hook on `BarInteraction.Run` then runs the order's own `RunBehavior` as its last step, in the customer's own frame and
  with no try block around it. That is where EA's `Run` calls it.
- The call goes through a delegate bound to the override on the order's class.
- A throw in `RunBehavior` is no longer followed by a second service. It ends the interaction as it does in EA's `Run`, and
  the game reports it as a script error; 3610 does not count it.
- The served counters 3600-3605 rise after `RunBehavior` returned.

## Proof status

Open: whether the delegate carries the yield in the game. Pass: a play session in Bridgeport at night with
`unseenservice_drinks_unseen` or `_offscreen` above 0, `unseenservice_errors` 0 and no script error that names
`OrderDrink.RunBehavior`. `unseenservice-check` covers only the scope rules.
