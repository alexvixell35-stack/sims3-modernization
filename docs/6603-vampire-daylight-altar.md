# 6603. Vampires in daylight and the altar bed (vampgoinside, vampumbrella, eclipsefog, altarexitwait, 2026-12-22)

Status: built from code, runs in game see Repros. Source `mods/ts3fixes/src/VampSun.cs`, checks in `VampSunChecks.cs`. Each fix has its own
switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes and no player order is
redirected.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `vampgoinside` | `kVampGoInside` | on | 55060 / 55061 / 55062 |
| `vampumbrella` | `kVampUmbrella` | on | 55063 / 55064 / 55065 |
| `eclipsefog` | `kEclipseFog` | on | 55066 / 55067 / 55068 |
| `altarexitwait` | `kAltarExitWait` | on | 55069 / 55070 / 55071 |

55072-55079 are spare. All code claims below are [verified, decompiled].

## vampgoinside

When an NPC vampire starts to heat up, `BuffHeatingUp.OnAddition` sends it home, once. `GoHome.Test` refuses a Sim whose current lot is
its home. In its own yard the vampire stays outside, and after 180 minutes it is Knocked Out and has Too Much Sun for 48 hours.

Fix: outside on its own home lot, the NPC also gets EA's "go inside" action (`Sim.GoInside` with `FixTemperatureSingleton`), at the
priority EA uses for the trip home. EA's own test for that action still decides: it needs a front door and refuses a Sim that is already
protected from the sun. Never for a selectable Sim.
The action is queued as an autonomous one: the shipped tuning of `FixTemperatureDefinition` has `DisallowUserDirected="True"`, and EA's queue
refuses it otherwise. The first version queued it as an order, so the vampire stayed outside with the switch on too (r22-q6, r22-asn5).
The test is asked before anything is counted, and a refusal after it counts as an error.

## vampumbrella

`Umbrella.ChanceUseUmbrellaBasedOnWeatherAndTraits` lets a vampire use its umbrella by day only in `Weather.Sunny`. `SimUpdate` heats a
vampire up in every daytime weather. In fog the start is only later (120 minutes instead of 60). Fix: the same answer in daylight fog,
for a vampire that burns, with EA's chance that a forgetful or careless Sim does not think of it. Rain and hail are EA's own cases. Snow, Bewitching
Rain and Reviving Sprinkle stay as they are, because EA keeps umbrellas out of them for every Sim.

## eclipsefog

The Weather Stone's Eclipsing Fog is plain heavy fog. A vampire in it still heats up, only later. `SimUpdate` reads the current weather
right before the burn test and does not use it, which looks like a removed check. With the fix, no vampire gets Heating Up while a
fog summoned by a vampire lies, and a moodlet from before the fog ends. The fog lies while a stone is in `AfterSuccessfulSummon` with the
type `EclipsingFog` and the weather is fog. The stone leaves that state on EA's weather-stopped event.
The town is searched for stones at most once a sim minute for all vampires together, also when it has none, and only for a vampire EA would let heat up or who has the moodlet (1 Jan 2027, proven in game, run solo-1658r).

The user of this fork decided on 2026-12-23 that the game should work this way, so it is ON by default. It changes
balance: a vampire who can summon the fog has safe days outside. The unused read is a hint of what EA wanted, not a proof. A community mod,
"Truly Eclipsing Fog", has the same aim. This was made from EA's code only.

## altarexitwait

At the end of `Altar.Sleep.Run`, when the Sim's side of the bed is blocked, EA waits in a loop until one of the two sides is free. The loop has no
exit reason and no time limit, and the Sim is still asleep in it. A chair or a wall on both sides holds the vampire there for good, and
Cancel does nothing. There is one Sim and no linked interaction, so the queue's cleanup cannot end it.

Fix, in `GameObject.IsRoutingSlotObstructed(Sim, Slot)` for a Sim in that loop only:

1. Sims in the way are pushed off both sides, as `GetOutOfBed` does for other beds.
2. After `kClipGraceMinutes` (the project's wait before a trapped Sim may pass) its own side counts as free, and EA's normal exit
   plays there.

## Checked and not built

| Lead | Result |
|---|---|
| The sun test in `SimUpdate` runs before the vampire test, for every Sim | True: a walk of the posture chain and two engine calls, once per Sim every 2 sim minutes. It sits in the middle of `CalculateSimEnvironmentBuffs`, so a reorder means replacing that whole method, and other fixes hook it. The gain is too small for that. |
| Other endless waits on `IsRoutingSlotObstructed` | The showers and the space simulator are known (docs/686 and an earlier list). `PoolBar` has a limit. The altar was the only new one. |

## Works with

- `showertogether` swaps the 8-argument `IsRoutingSlotObstructed`, which this hook's original calls.
- `vampnightlate` (docs/6600) works on the end of Too Much Sun and shares no method with this file.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`, on an NPC made a vampire for the
test:

| Repro | What it does | Off | On |
|---|---|---|---|
| `vampgoinside-force` | outside at its own home by day, `BuffHeatingUp.OnAddition` | nothing queued | "go inside" queued |
| `vampumbrella-force` | fog by day, EA's umbrella chance | no | yes |
| `eclipsefog-force` | fog and a stone after a vampire's summon, `BuffHeatingUp.ShouldAdd`. | heats up | does not |
| `altarexitwait-force` | sleeps in an altar bed, a chair on both sides, the sleep is ended | still in bed after the wait | up |

`undo` puts the chairs, the stone and the NPC back and cures it.

`eclipsefog-force`: Run r22-rt3a (2026-12-23) with the old default: off BROKEN, on FIXED. Whether the others have run is not said here.

Save (2026-12-26): the hook of `altarexitwait` holds nothing of ours while it moves Sims off the altar's sides, so a save made meanwhile can write it. After a load the wait is measured again from its start.
