# 12531. Saving while a Sim walks into a rabbit hole (2026-12-26)

Status: built from code and the decompiled game, NOT RUN in game.

## What was wrong

`RheEnterHook.EnterHook` wraps the game's whole rabbit hole entry: the walk to the door, the retries, the wait for the door.
With `rhentryrelax` on (default) it held a compiler closure during all of that, also when the caller gave no callback. The game
cannot write such an object, so a Sim saved on its way in lost its action (work, school, a class, the theatre) at load.
The closure only answered one question after a failed entry: did the game already ask `beforeEntering`? If so, no relaxed entry.

## What the game holds itself

The one caller with a callback is the base rabbit hole interaction. It passes a delegate whose target is the interaction and whose
method is the game's. A delegate is saved as target and method (docs/576 §1), so this one can be written, and it now goes through
unchanged. Subway, eating outside, the caravan, the resort tower, city hall and "go here with" pass none; nothing is noted for them.

## How the hook knows now

In the game's method `beforeEntering` is asked exactly when `RouteOutside` (cancellable, not forced onto the lot) succeeded
[verified, decompiled]; only a success counter lies between them. `OutsideHook`, already installed on `RouteOutside`, notes that
success in `sRheEntry` (Sim object id -> building object id, or "asked"), only for an entry under way at that building.
`rabbitholedirect` asks the callback itself; when it reports a failed entry, it has asked.

The frames hold game types and numbers only. The note is taken out in a `finally`, and the table is emptied at world quit and load.

## After a load

The walk goes on in the game's method with the game's callback, so the interaction still learns that its Sim goes in. The table has
no entry for the Sim: a failed entry then keeps the game's result, without the relaxed entry. Nothing throws.

## Kept as it was

`rabbitholedirect` allows a door in view when the callback is the base no-op. With `rhentryrelax` on it only ever saw our wrapper, so
it refused. Passing the game's delegate would have opened that path; `NoOpBefore` keeps the refusal while the entry is noted.
Whether to open it is a separate decision.

The v0.3.7 bodies stay as `EnterHook_v037` and `OutsideHook_v037` (docs/1021); one allow line, for the closure in the first.
