# 12699. Upgrades that stay upgrades after a move (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2417a). Source `mods/ts3fixes/src/UpgradeStay.cs` (checks: `UpgradeStayChecks.cs`). No tuning file changes, nothing new in a save.
Two switches, one cause, a bug of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `upgradestay` | on | 122950-122952: TVs and machines behind their upgrade (off) / brought up to it (on) / errors |
| `sprinklerdawn` | on | 122960-122962: self-watering sprinklers without a morning alarm (off) / alarms set (on) / errors |

An upgrade a Sim finishes with the upgrade action is counted too: the value is set first, and the game does the same step itself a moment later.

## What happens

An upgrade is one value in `UpgradableComponent`. Only the upgrade action itself does what the upgrade is for. Everything else just writes the value: `ImportContent` (a move with the furniture, a copy, the library, another town), a handy Sim who tinkers with a TV or a sprinkler and rolls an upgrade (`TinkerBaseInteraction.StopTinkering`), the Upgrade spell (`MagicWand.MagicallyUpgrade`) and the science experiment (`ScienceComponent.SuccessRandomUpgrade`).

- **TV, Boost Channels.** `mCurrenMaxSupportedChannelLevel` is raised in `UpgradeBoostChannels.Run` only. Otherwise the TV keeps its basic channels, and the upgrade is no longer offered because it counts as done.
- **College brain enhancing machine.** `mMachineLevel` and the look (`techLvl2`, `techLvl3`) are set in the two upgrade actions only. A copy of a level 2 machine is at level 1 and can never be upgraded by a Sim: level 2 is offered, the Sim walks over, sees that the value is there and stops. Level 3 is not offered. A copy of a level 3 machine is at level 1, and a Sim has to upgrade it twice again.
- **Sprinkler, Auto Water.** `OnStartup` sets the alarms for 4:00 and 7:00 (the shipped tuning) only if the value is there, but at a move the value comes after it. The sprinkler does not turn on by itself until the game is saved and loaded.

The brain machine cannot be tinkered with: its class has the action, but the game never adds it to the object.

## The fix

After the import and after the upgrade is set, the object catches up by the same step the game's own action takes: all channels for the TV, the level and the look for the machine, `SetUpAutoSprinklerAlarms` for the sprinkler. That method leaves an alarm alone that is there, so nothing is doubled. TVs and machines that already have the fault in a save are put right once when the town is loaded.

The fix itself lowers nothing: a machine at level 3 stays there when the spell gives it the level 2 upgrade, until it is moved (see below). A TV that gets another upgrade loses the extra channels, as in the game.

Basement and indoor sprinklers: the alarm calls the same method as before, so docs/745 and the snow rule for sheltered sprinklers hold.

Not covered:

- When a Sim undoes the experiment (the game's own undo action, `UndoScienceTo`), the upgrade value goes back as in the game, but the machine keeps its level.
- A machine at level 3 that later got the level 2 upgrade by the spell or an experiment is at level 2 after a move or a copy, because only the upgrade value travels. Without the fix it is at level 1.

## Test

`upgradestay-force` packs and unpacks a TV and machines at level 2 and 3 with the game's own code, sets the upgrade as tinkering, the spell and the experiment do, and runs the step after a load on a TV and a machine with the fault. `sprinklerdawn-force` does the same with a sprinkler, then lets its morning alarm ring after a minute and looks which sprinklers are on. A sprinkler upgraded as by a Sim is the control. No real move, tinkering, spell or load.

## Result (2027-01-01, run solo-2417a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Off | On |
|---|---|---|
| `upgradestay` | After a copy, the spell, or in an old save: a TV with Boost Channels has its basic channels, a brain machine of level 2 or 3 is at level 1 | All channels; level 2 stays 2 and 3 stays 3. In both: another TV upgrade gives no channels, and a level 3 machine isn't lowered |
| `sprinklerdawn` | In the morning only the sprinkler upgraded by a Sim turns on | Its copy and one upgraded by the spell turn on too, at 4:00 like the first |

Forced: the objects were packed and unpacked with the game's own code and the morning alarm was pulled forward. No real move, spell or tinkering was played. The look of the brain machine wasn't read, only its level. Not seen in a natural run.
