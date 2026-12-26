# 12533: the best-friend reward keeps what the pair remembers (`bbfreset`)

Built 2026-12-26 from decompiled code, NOT RUN in game. Switch `bbfreset` (`kBbfreset`), default ON.

**Bug.** A Sim with the Charisma reward for many best friends turns a new Good Friend into a Best Friend at once. `LongTermRelationship.ChangeState` does it with `ForceChangeState(BestFriend)`, the tool that sets a pair up from nothing: it keeps only `HasMet` and `Kissed` of the pair's bits and rolls the liking anew. The WooHoo, break-up, divorce, former partners and parents' blessing marks are lost. In EA's code `HaveBeenFriends` goes too, so both Sims count the friend a second time and get "New Friend" again.

**Already covered.** `ltrhistorybits` (docs/589 B11 §8, default on) keeps the three friendship bits for every caller, so with it on the double count does not happen. `bbfreset` adds the other bits and the liking, for the reward only, and also works with `ltrhistorybits` off.

**Fix.** `BestFriendReward.cs` (`BbfHook`), stacked on the two hooks of `ltrhistorybits` (`BLtHook`, unchanged), plus one on `ChangeState` that marks a pair while its step to Good Friend runs. When `ForceChangeState(BestFriend)` runs for a marked pair that is Good Friend, all bits it had are put back and the liking stays at least at its old value, before the step to Best Friend reads them. Create a Sim, cheats and all other callers keep EA's result. Nothing new is saved; old wrong counts stay.

**Counters.** 120456 would (both arms), 120457 fixed, 120458 errors.

**Test.** Repro `bbfreset-force`, `ltrhistorybits` off in both arms so that EA's double count shows. Control: a direct `ForceChangeState` on a second pair still loses its mark. Check: `BestFriendRewardCheck`.
