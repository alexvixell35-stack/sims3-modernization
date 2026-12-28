# 2984: The plan after a pick-up on a group trip can wait

2026-12-28. Code: `mods/ts3fixes/src/GoHerePause.cs`. Switch `goherepause`, on by default. Test: `goherepause_force`, repro
`goherepause-force`.

## 1. Cause

**[decompiled]** A Sim who goes somewhere with a toddler, a puppy or a kitten picks it up first. These steps run through
`GoHereWithSituation.RunInteraction`. When a step ends, its end callback starts the next one: `ReserveFollowers` calls the others, and
`GoToNextState(MoveToPoint)` plans the leader's route.

`RunInteraction` calls that callback inside a `finally` block. The script engine refuses to pause a script in there (docs/130, the
may-yield test), because a paused script does not keep the state of the block. Every other route plan of the game can wait for its job. This
one cannot, so it runs in one go and all Sims hold still for it.

**[measured]** Icopolis at the highest speed: 30 to 171 ms for one plan, 13 of them in two hours. No A/B run has shown an effect on the
number of picture stutters.

## 2. Fix

A step that ends without an error now calls its end callback right after the `try` block, where the plan can wait. The clean-up of the step
still comes after the callback, once. If the step throws, the callback comes from the `finally` block as before.

While the plan waits, the group can break up: a Sim is deleted, or the trip is called off. The situation has no leader and no owner then, and
the next step is left out.

It works for the played household too: nothing is decided differently.

## 3. Test

Three test steps go through `GoHereWithSituation.RunInteraction`: one succeeds, one fails, one throws. The end callback asks whether it may
sleep, and sleeps one step if so. In game (forced, 2026-12-28, Bridgeport, simler90's core loaded, off then on in one job):

| | off | on |
|---|---|---|
| step that succeeds or fails | the callback may not sleep | it slept and went on |
| step that throws | the callback may not sleep | the same: EA's order stays |
| end callbacks and clean-ups for each step | 1 and 1 | 1 and 1 |
| verdict | BROKEN | FIXED |

Not forced: the group that breaks up while the plan waits.

## 4. Saves

Nothing is written.
