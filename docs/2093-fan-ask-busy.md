# 2093: a fan's autograph does not cancel an order of the player

Switch `fanaskbusy` (`kFanAskBusy`, default on). File `FanAskBusy.cs`.

A player's celebrity stood at an eating contest that was about to start, and left it because a stranger wanted an autograph.

## Cause (EA, decompiled)

`Celebrity.OnEntered` lets a Sim who comes near a celebrity react. One of the four reactions of Late Night is the social "Ask for Autograph" (celebrity level 4
and 5). `Celebrity.DoPositiveReaction` gives it to the fan with priority `High`. That is above `UserDirected`, the priority of an order of the player.

A social has two halves. `SocialInteraction.CreateSocialB` gives the celebrity's half the priority of the fan's half.
`InteractionQueue.RemoveLowerPriorityInteractions` then cancels every order in the celebrity's queue with a lower priority: the running one and those that wait.
A contest that is left with one contestant is off for that one too.

The other three reactions do not do this: two have no second half, and the photo of both is pushed at `UserDirected`, so it waits behind the player's order.

EA pushes about 30 other socials at `High`. They answer something the Sim did (a punishment, a booby trap, a robbed laundry machine) or belong to an order already running. Only the
autograph comes from a stranger for no reason of the player's, so only it is changed.

## Fix

While a played celebrity does, or waits to do, something the player ordered (not autonomous, `UserDirected`, not the other half of a social),
`CelebrityManager.ReactionToCelebrityTypeTest` answers no for the autograph. EA asks this method twice: when it picks the fan's reaction, and in the test of the
social itself.

- A new fan is star-struck or takes a photo instead.
- A fan who is already on the way when the player gives an order finds the test false and gives up.
- A celebrity who is free, or who acts on their own, is asked as before. Celebrities the player does not play are not changed.

Counters: 56058 asks held back, 56059 seen with the switch off. No save data.

The method is EA's own in simler90's core too, so the fix does the same with and without it.

## Test

`fanaskbusy-force`: the active Sim is a five-star celebrity, the player has sent them to a pie eating contest at home, and EA's own
`DoPositiveReaction` runs for a stranger next to them. The weights are set so that the autograph is the only reaction.

In game, 2026-12-27, without a core package, both arms from one game start:

| switch | the fan asks | the celebrity is still at the contest |
|---|---|---|
| off | yes | no (order cancelled) |
| on | no | yes |
| on, the celebrity has no order | yes | (no contest) |

The first two rows came out the same with a core package based on simler90's loaded (UPDATE242 with extra fixes, 3 runs). That package has its own pause between two asks of
the same fan, so the third row can only be seen without it.
