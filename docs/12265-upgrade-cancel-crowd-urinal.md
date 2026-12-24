# 12265: a cancelled upgrade never shocks, the crowd reacts to "Rile the Crowd", men prefer urinals

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/UpgradeCancel.cs`, checks `UpgradeCancelChecks.cs`,
repros `ForceUpgradeCancelHandlers.cs`. No tuning value changes. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `upgradecancel` | on | 115583 / 115584 / 115585 | an upgrade that ends before its failure was due never shocks the Sim |
| `rilecrowd` | on | 115586 / 115587 / 115588 | the crowd at a protest gets EA's own reaction to "Rile the Crowd" |
| `urinalprefer` | off | 115589 / 115590 / 115591 | men choose between urinal and toilet by EA's own scoring function |

115592-115612 are spare.

## upgradecancel

- Cause: `UpgradableComponent.StartUpgrade` rolls the outcome at the start; a failure is due after a part of the time. Seven orders keep
  that roll and, whatever ended the order, set the result to Shocked when it was a bad failure: the stereo (better speakers, wire the
  house), the wall speaker, the TV (more channels), the stove (better cooking), the microwave (faster cooking) and the food replicator
  (better memory). `GetUpgradeResult` turns an early end into "Cancelled" for Success, Failure and BadFailure, but not for Shocked.
- What the player sees: he cancels, and the Sim is shocked and singed at once and the progress is lost. For a Sim who is singed already
  or has the Unlucky trait, the same branch is EA's death by electrocution.
- The measure is EA's own code beside it: "Unbreakable" on the stereo and the upgrades of the dance sphere ask for the result of
  `StopUpgrade` first. There a cancel is a cancel: no shock, no broken object, the progress stays.
- How often: rare. By the shipped tuning at most 25 % of the upgrades fail and 15 to 30 % of those are bad; the microwave was not looked up.
- Fix: before EA's `GetUpgradeResult`, a Shocked result with less time gone than the failure needed goes back to BadFailure. EA's body
  then does what it does for a cancelled bad failure. All seven orders go through this method.
- What stays: a bad failure that is not cancelled still shocks (its time is over by then; the orders also play their exit animation
  before the result is asked for). A shock from a puddle stays even when it is cancelled at once: it is decided in `StartUpgrade`, which
  sets the time to one minute times the share still to do, and that is how it is told apart.
- Together with `upgradefailalarm` (docs/567 §1): that fix is on main and hooks the same method. The new step is one call in its hook,
  before EA's body, with its own switch. Either works without the other.
- Any early end counts, also a need or an order with higher priority, as in EA's rule.
- The teleporter sets Shocked after `StopUpgrade`, so nothing comes of it there. Left alone.

## rilecrowd

- Cause: the speaker's order sends the same call into the crowd as a speech and a chant (`Podium.ReactLoopingToPodiumInteractions`), but
  that method looks only for speeches and chants. EA's method for riling, `ReactToPodiumBeRiledUp`, has no caller.
- Checked in the shipped data before building: the state `BeRiledUp` is in the animation graph `ReactToPodium`, with a way in, three loops
  and a way out, and all five clips are in the University package; the text for the order is there ("Be Riled Up"); the tuning
  `Podium+BeRiledUp` is there (teens to elders, free will allowed). The chance to react is 0.7 at every Charisma level.
- Fix: after EA's body the hook calls `ReactToPodiumBeRiledUp` when somebody else at the podium has the order "Rile the Crowd".
  Chance, order and priority are EA's. The reaction ends when the speaker stops.
- A played Sim who has any order of the player in his queue gets no reaction: EA adds it in front with priority High, which would cancel
  the running order. EA's reactions to speeches and chants are not changed.
- A Sim who has the reaction already is not given a second one.

## urinalprefer

- `Urinal.GetUrinalScore` is marked as a scoring function, with shipped values: factor 2 for a man, 0.5 when his bladder is at -85 or
  lower (then he rather takes a toilet), 0 for women. Scoring functions are chosen by name in the tuning of an order; for `Urinal+UseUrinal` the
  name is empty, so it never runs. Nothing tells whether that is on purpose, hence off.
- Fix: while the switch is on, the empty place in that tuning is filled with EA's function (at world load and at every switch change),
  and emptied again when it goes off. A function that somebody else has put there stays.
- How strong this is in play was not measured.

## Overlap

simler90's core mod has no change in `UpgradableComponent`, `Podium` or `Urinal`.

## Repros

`<switch>-force`, queues `force-<switch>-1223`, all with the switch off and then on.

- `upgradecancel-force`: SIMULATED, one command, nobody gets an order. A stereo's upgrade gets the values EA's order leaves when it is
  cancelled after a quarter of its time (a bad failure due at the end, Shocked written over it), then `GetUpgradeResult` is asked. Off: Shocked,
  100 % still to do. On: Cancelled, 75 % still to do. Controls in both arms: a bad failure ended as early is Cancelled, a shock that was
  due stays. Not shown: the order itself and the animation. The version with the real order never got as far as the upgrade.
- `rilecrowd-force`: two listeners at a podium, the speaker's order only in his queue, chance set to 1. Off 0, on 2 reactions. It does not
  show the reaction at a real protest.
  The listeners are put on the speaker's lot and greeted there; EA refuses a reaction in a room the Sim may not enter.
- `urinalprefer-force`: the factor for a man at -40 and -90. Off 1 and 1, on 2 and 0.5.
