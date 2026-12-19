# 2173: Grave heartbroken reaction while mourning (`mournreact`)

**Status:** built from code (decompiled + ilspycmd), offline self-check, not run in game. Default off.

## Bug

A grave made by the Grim Reaper (`Urnstone.CreateGrave(..., createHeartBrokenBroadcaster: true, ...)`) carries a
heartbroken reaction broadcaster. Its callback, `Urnstone.UrnstoneHeartBrokenReaction`, gives a Sim who misses the dead
Sim (Heartbroken or Mourning buff with that `MissedSim`) a thought balloon and a heartbroken reaction queued after the
current interaction (`ReactionSpeed.AfterInteraction`).

EA meant to leave out a Sim who is already mourning at the grave: the callback starts with
`if (sim.CurrentInteraction == Mourn.Singleton) return;`. `CurrentInteraction` is an interaction instance and
`Mourn.Singleton` is the interaction definition, so the test is never true. A Sim who walks to the grave to Mourn still
gets the balloon and an extra heartbroken reaction after the mourn, on top of the mourn's own crying animation.

The shape (current, head or running interaction compared with a `Singleton`) occurs nowhere else in the decompiled game
code.

## Fix

`Urnstone.UrnstoneHeartBrokenReaction` (swap, `MournReact.cs`): with the switch on, a Sim whose current interaction's
definition is `Urnstone.Mourn.Singleton` is skipped, as EA wrote; every other case runs EA's body unchanged.

Counters: 11302 reactions skipped, 11303 errors (EA's body then runs). Rule: `MournReactCore.Skip`, checked by
`tools/selftest/mournreact` with EA's instance-versus-definition test as the mutant.

## Repro (not run)

Let a household Sim die and be reaped on the home lot, so mourners get the Mourning or Heartbroken buff for them. Order
a mourner to Mourn at the new grave. Off: the balloon and a heartbroken reaction after the mourn. On: counter 11302, no
extra reaction while the mourn runs.

## Not changed

No EA values, no household or save data. No overlap found in NRaas source.
