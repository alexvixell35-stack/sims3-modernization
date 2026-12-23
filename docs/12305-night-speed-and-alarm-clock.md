# 12305. The automatic night speed after a family switch, and the partner's alarm clock (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/NightSpeed.cs`, checks in `NightSpeedChecks.cs`. The hooks are always
installed and read their switch per call. No tuning value changes. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `autospeedswitch` | on (EA bug fix) | 116553 / 116554 / 116555 | after a switch of the family or a load the automatic night speed belongs to the family that is played now |
| `alarmpartner` | off (EA meant it; the player decides) | 116556 / 116557 / 116558 | the alarm clock of a Sim who is up and at home doesn't wake the others in its room |

116559-116572 are spare.

## autospeedswitch

- EA: `LotManager.SetAutoGameSpeed` raises the speed to 3 when the whole family sleeps (or is at work or school) and notes that in a flag. When any Sim in town falls asleep or wakes, it looks again: somebody of the family awake and the flag set means speed 1.
- Cause: the flag doesn't know whose it is. After a switch from a sleeping family to one that is awake, the speed the player picks there drops to 1 at the next change of sleep in town. If the new family goes to bed before that, its own night never speeds up.
- Fix, at the change of the family (`PlumbBob.CheckForChangeInActiveHousehold`), only when the flag is set and somebody of the new family is awake: the flag is cleared. If speed 3 is still EA's raise, it ends at once with speed 1, as EA does it when somebody wakes. A speed the player chose stays.
- "The player chose it": he pressed 1, 2, 3 or skip after the raise, or it was 3 before the family slept. EA's own windows that put the speed back after closing count as the player's choice too. In doubt the speed stays.
- Which speed 3 is EA's raise: `SetGameSpeed` with 3 from the game itself, flag clear, the whole family asleep. Other code of EA that puts a speed back doesn't count.
- Pause stays pause: in pause, or while a window holds the clock, only the speed that follows changes from 3 to 1.
- New family asleep too: nothing changes. The flag is theirs from now on, and a speed the player had lowered stays until one of them wakes, as in any night.

| Way to switch | What happens |
|---|---|
| Edit Town, change of the household, moving, marriage, social worker, cheat | all go through `PlumbBob.DoSelectActor` and the hooked method |
| Edit Town without a change; another Sim of the same family | same household, nothing changes |
| Last Sim dead, nobody selected | EA leaves the method at once, and `SetAutoGameSpeed` does nothing without a selected Sim. The next family counts as a switch from the last one |
| Load | the selected Sim comes from the save, the hooked method isn't called. See below |

Load (`LotManager.PostWorldLoad`): the flag is neither saved nor cleared at a load. That it survives from one save to the next in the same
session is [inferred] from how other statics behave. EA then calls `SetAutoGameSpeed` before the saved speed is put back (`InWorldState`).
With a flag left over, a family that is awake starts at speed 1 whatever was saved, pause included, and a family that is asleep gets no fast night.
The fix clears the flag before that call and changes nothing else. So a family that sleeps in the save starts at speed 3, even if it was
saved in pause: EA's own way, with or without the fix. Speed 3 that was saved counts as the player's at a later switch, because whose choice it was isn't known.

Not changed: with the flag clear, a family that already sleeps when it is chosen is sped up at the next change of sleep in town, as EA does.
That also holds for a switch away from a sleeping family and straight back.

## alarmpartner

- EA: the callback of the alarm wakes the owner if he sleeps in the clock's room. If he isn't in that room, everybody who sleeps there is disturbed: Rude Awakening, and they get up. So the partner pays when the owner got up early and is in the kitchen.
- **Why it is off:** EA wrote that branch on purpose. A clock nobody turns off wakes the room. This is another taste, not a bug fix, so the player turns it on himself.
- With it on: when the owner is awake and on the home lot, his clock rings but disturbs nobody. Asleep in another room, or away from home: as EA has it.
- Sleepers with their own alarm still get up by it.

## Overlap

- `alarmmodernwake` (docs/9900, #1788) gives the modern clock the waking it lacks, and it takes over this branch too: without `alarmpartner` a modern clock then wakes the partner as well. Both fit together. `alarmmodernwake` disturbs the room through the same method of EA, where `alarmpartner` steps in, in any order of the hooks. Without #1788 the modern clock wakes nobody, and `alarmpartner` matters for the cheap clock only.
- `alarmclockdayoff` (docs/9701, #1801) keeps the clock silent on the owner's days off. Same callback, the hooks chain.
- docs/data/mod-method-diff.csv: simler90's core replaces none of these methods.
