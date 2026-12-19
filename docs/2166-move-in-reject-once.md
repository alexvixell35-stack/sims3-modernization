# 2166: one "no" to an NPC's Ask to Move In costs the relationship hit twice

2026-12-19. Static: decompiled game code, confirmed with ilspycmd (`Sims3.Gameplay.Moving.NPCAskToMoveIn`,
`Sims3.Gameplay.Socializing.SocialComponent`). Built from code, default off, not yet run in game.

Switches: `moveinrejectonce` (`kMoveInRejectOnce`) and `moveinrejectoncehh` (`kMoveInRejectOnceHousehold`), both off.
Code: `mods/ts3fixes/src/MoveInRejectOnce.cs`, rule in `MoveInRejectOnceCore.cs`. Self-check
`tools/selftest/moveinrejectonce`. Counters 11200-11202 (reservation `fixes-11200`, block 11200-11249; `kCounterSlots`
raised from 9552 to 11250). Nothing saved, no save format change.

## 1. The bug [verified]

An NPC with liking of 50 or more for the active Sim may pick the autonomous "Ask to Move In" (`NPCAskToMoveIn`, chance
`kChanceToAskPlayerSimToMoveIn` per day, more in a romantic context). Its `Run`:

- shows the "move in?" prompt; on **no** it plays the neutral reaction and calls
  `Actor.SocialComponent.OnMoveInRequestRejected()`;
- then, in both branches, `if (Actor.Household != Target.Household) OnMoveInRequestRejected()` again.

`OnMoveInRequestRejected` stamps the day (the NPC waits `kNumDaysToWaitForMoveInRequest` before asking again) and
adds `MovingSituation.kRelationshipHitForRejectedMoveIn` (-10, "Relationship hit when the active sim rejects a move in
request") to the NPC's liking for the active Sim. So one "no" costs -20. The second test is EA's catch for a "yes" that
moved nobody (a move already in progress, or the player cancelled the Move dialog: `MovingDialog.Show` runs the move
before it returns, so after a real move the two Sims share a household and the test is false). There is no yield
between the two calls in the "no" branch.

Player: after saying no once, the NPC's relationship bar drops twice the tuned amount; a friend at liking 55 falls to
35, below the 50 needed for the NPC (and for the player's own "Ask to Move In") to ask again.

## 2. Fix

`SocialComponent.OnMoveInRequestRejected` is swapped (only when `kMoveInRejectOnce` is True at load, from
ApplyTuned). The hook keeps the last component and `SimClock.CurrentTicks` it saw. A call for the same Sim in the same
sim tick as the call before it is EA's repeat and is skipped (the day stamp it would write is the same). Every other
call runs EA's body: the first "no", the accepted-but-not-moved case, the same NPC asking again on a later day, another
NPC. It acts only with both switches on, because it changes the active Sim's relationship (household data); with one
off it counts the case (11201). Any exception in the hook falls back to EA (11202).

Counters: 11200 repeat hits skipped, 11201 repeats seen with the switches off, 11202 errors (11203-11209 spare).

## 3. Limits and overlap

- NRaas Mover replaces `NPCAskToMoveIn` with its own `NPCAskToMoveInEx`, which keeps EA's two calls. The hook sits on
  `OnMoveInRequestRejected`, so it also removes the repeat there. Nothing of NRaas was copied. No simler90 overlap found.
- Only the relationship hit is changed. EA's tuning (-10) is untouched.

## 4. Checks

- `node tools/selftest/moveinrejectonce/run.ts`: rule rows, wiring by source text, 5 hand mutants.
- A forced repro needs an NPC to pick the autonomous Ask to Move In and the player to answer no; the harness does
  not drive it (fix-repro-check EXEMPT). In game: with both switches on, liking drops by 10 per "no"; counter 11200
  goes up by one per "no"; with them off it drops by 20 and 11201 goes up.
