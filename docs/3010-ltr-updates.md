# 3010: Lost-friend origin and the haunted B side (lostfriendorigin, hauntedbothsides)

2026-12-22. Built from the decompiled code, offline checks pass, NOT RUN in game. Branch `fix/ltrupdates`, `mods/ts3fixes/src/LtrUpdates.cs`.

Both are slips in `Sims3.Gameplay.Socializing.LongTermRelationship`. Both switches are ON by default because they restore what EA's code evidently means; each hook goes in only when its switch is on at load, and the runtime switch can turn the change off again (it is then counted only).

## lostfriendorigin (31680 would, 31681 fixed, 31682 errors)

`FriendlyAndNonRomanticLtrUpdates` runs on every state change. When a friendship is lost (the new state is neither friendly nor romantic, `HaveBeenFriends` is set and `HaveLostFriendship` is not), both Sims get "Lost a Friend", and Brooding Sims also get "Misunderstood". The origin starts as `FromSocialization` and is switched to `FromNeglect` only inside `if (simA != null)`, when A's conversation does not hold B. When A has no Sim object (a resident or townie who is not instantiated, which is the usual case when liking decays) and B has one, B's moodlets keep "from socializing", even though no conversation with A can be going on.

Fix: only in that case, EA's body runs with B's buff manager held back. It still sets `HaveLostFriendship` and skips A's side, which has no Sim. B then gets EA's own three steps (Lost a Friend, New Friend removed, the Brooding steps) with `FromNeglect`. Every other call runs EA's code unchanged.

Gameplay change: the moodlet text says the friendship faded through neglect. Its strength, timeout and mood effect do not change.

## hauntedbothsides (31684 would, 31685 fixed, 31686 errors)

After a liking change, `UpdateHauntedSimGhostRelationship(A, B)` removes Haunted from a Sim whose haunting ghost is the other Sim and who has just become friends with it (`AreHauntedNewlyFriends`). B's side, however, sits in an `else if` of "A has any Haunted buff". When A is haunted by some other ghost, B's case "haunted by A, now friends" is never tested, so B keeps the buff.

Fix: after EA's body, when A had Haunted, B's side is tested the same way, with EA's own `AreHauntedNewlyFriends`, and B's buff is removed as EA removes A's. With the switch off, the would-counter uses a copy of that test with no side effect.

Gameplay change: B stops being haunted as soon as B befriends the ghost, as A already does.

## Proof

- Check: `Ts3Fixes.Fixes.LtrUpdatesCheck("run")` checks the rule rows; `("result")` writes one line with the counters, which also goes to ts3native.log.
- Forced repros (agent step `ltrupdates_force`, `ForceLtrUpdatesHandlers.cs`), queue `tools/harness/queues/force-ltrupdates-1222.json`:
  - `lostfriendorigin-force`: A is a human description with no Sim object and B is an instantiated NPC, in a new relationship with A first. Setting liking to 60 makes them friends; setting it to 0 makes them lose the friendship. Off: the buff origin is FromSocialization (verdict BROKEN). On: it is FromNeglect (verdict FIXED).
  - `hauntedbothsides-force`: EA's Haunted buff is put on A and B, tied to stand-in Urnstone objects (EA reads only `DeadSimsDescription.CreatedSim`). A's ghost is a third NPC; B's ghost is A. A and B are friends. The step calls EA's method once and then cancels A's queue, because EA's removal queues "return to grave" on the ghost, which here is a live Sim. Off: B is still haunted (verdict BROKEN). On: B's buff is removed (verdict FIXED). It needs Supernatural.

## Overlap

No other ts3fixes switch patches these two methods. `ltrhistorybits` (docs/589b) patches `ForceChangeState` and `ChangeBitsForState`, which are different methods.

The nightly fade itself: when a friend falls below 40, EA's `Relationship.DecayAll` works out the state before it sets the bit
"distant friends". The first change gives "Lost a Friend", the second takes it away again in the same moment, and the friendship
counts as lost, so nothing comes when the pair really falls apart below 20. Until that is repaired (`lostfriendreal`, docs/12000)
`lostfriendorigin` corrects a moodlet that the fade removes at once; it is seen only when a friendship is lost by something else.
With `lostfriendreal` the moodlet comes below 20 and stays, and this fix gives it the right origin. The two hook different
methods and work alone, together and in any order. The repro sets the liking by hand, so it does not depend on that fix.
