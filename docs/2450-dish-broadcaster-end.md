# 2450: destroyed dirty dishes leave their reaction broadcasters on the lot (dishbcastend)

Status: built from code, default ON since 2026-12-21, **not yet run in game**. Switch `dishbcastend`, tuning `kDishBcastEnd`. All households: it acts on a dish object, not on a Sim. Counters 13020-13022, in the log-mining set J block 13020-13079 reserved by hand (`kCounterSlots` 13080). Found by the 2026-12-21 log-mining sweep (ErrorTrap-style dead-reference finds).

## 1. Log evidence

Destroyed plates and large bowls were still referenced from `CookingProcess.Owner` and from `ReactionBroadcaster+BroadcastCallback` in 9-10 harness runs (12-19 and 12-20). They were made live during play, not carried in the test save.

## 2. EA code [verified, decompiled]

- `ServingContainer.CreateDirtyReactionBroadcaster` starts two broadcasters on a dirty dish: `mDirtyBroadcaster` ("Complain About Dirty Dishes") and `mDirtyPetBroadcaster`. Each one adds itself to its lot's `mReactions`.
- Only `RemoveDirtyReactionBroadcaster` disposes them, and only `PreparedFood.Unspoil` calls it.
- `ServingContainer.Dispose` removes the dirty alarm and the food prop, but not these broadcasters. Its base, `PreparedFood.Dispose`, does dispose its own `mDisgustedBroadcaster`.
- Washing a dish or throwing it away destroys it, so both broadcasters stay on the lot. `Lot.UpdateReactions` drops a broadcaster whose object is destroyed only on a full-lot update. On other lots they stay, holding the destroyed dish.

EA's evident intent: a destroyed object ends its broadcasters, as `PreparedFood.Dispose` does and as `Unspoil` does for these two.

## 3. Fix

A hook wraps `ServingContainer.Dispose`. Before EA's body, a dish that still has either broadcaster gets EA's own `RemoveDirtyReactionBroadcaster`. The broadcaster's `Dispose` takes itself off the lot while the dish still has its lot. Nothing else in `Dispose` changes.

Counters:

- 13020 broadcasters ended at Dispose;
- 13021 left running (switch off);
- 13022 errors.

Check: `DishBcastEndCheck run|result` gives the decision rows, the dishes in the world with a dirty broadcaster, and the lot reactions whose dish has been destroyed. It is exempt from a forced repro in `fix-repro-check`.

## 4. Where results differ from EA

None that a player sees. Sims stop getting the dirty-dish topic from a dish that no longer exists.

## 5. Siblings (leads, not fixed here)

The same shape (a long-lived `ReactionBroadcaster` field that the class's `Dispose` never ends) also matches `Sink.mDisgustedEffectBroadcast`, `Urnstone.mHeartBrokenBroadcaster` and `MoodLamp`'s two broadcasters. Most other matches start their broadcaster only for the length of one interaction. They are leads only.

## 6. Overlap

No NRaas, zoezoe or other third-party code was used. No known mod changes this method.

**Default ON (2026-12-21).** `dishbcastend` now default to ON (`kDishBcastEnd` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
