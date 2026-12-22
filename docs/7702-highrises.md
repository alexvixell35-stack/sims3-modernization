# 7702. Elevators and high-rises (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HighriseFixes.cs`, checks in `HighriseFixesChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled]
unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `elevatorslots` | `kElevatorSlots` | on | 66060 / 66061 / 66062 |
| `elevatordelete` | `kElevatorDelete` | on | 66063 / 66064 / 66065 |
| `floornumbers` | `kFloorNumbers` | on | 66066 / 66067 / 66068 |
| `butlerkeep` | `kButlerKeep` | on | 66069 / 66070 / 66071 |
| `highrisemail` | `kHighriseMail` | on | 66072 / 66073 / 66074 |
| `residentdoor` | `kResidentDoor` | on | 66075 / 66076 / 66077 |

66078-66099 are spare.

## elevatorslots

An elevator car has six spots. A large dog at a front spot also takes the two spots behind it off the free list, whether they were free or
not. On leaving, `UnregisterSim` puts all three back. A spot that a rider stood on is then listed as free, and is added once more when that
rider leaves. Later riders stand inside each other. The list is saved, and only a reset of the elevator makes it new.

Now, after each EA step, the free list is compared with the riders and their own spots (EA's rule for the dog included). It is made again
only when the two do not match, so a wrong list in a save is put right by the next rider. No Sim is moved, and EA's order of spots and the
line at the door stay as they are. Doors and spots given to Sims stay EA's choice.

Siblings: no other object takes spots in pairs. `elevgone`, `elevskip`, `elevparked`, `elevhold` do not touch the list.

## elevatordelete

`ElevatorDoors`, `ElevatorShaft` and `TubeElevator` link the floors again in `OnHandToolDeleted`. The hand tool calls the piece itself, so it
is still on the lot and is linked again. Nothing links the floors after that until the next load or another edit. Sims can then be sent
through a shaft that is gone. During that callback the deleted piece (and the cabin in deleted doors) now counts as gone. No task and no
delay are used. That the piece leaves the lot only after the callback is [inferred] from the call; if it left before, nothing changes.

Siblings: `Stairs`, `Ladder`, `FirefighterPole` and `StaircaseSpiral` link only themselves.

## floornumbers

"Go to floor" rounds the height in storeys to one decimal and then up. "Go to floor with" and the mailbox wall only round up. A floor whose
height comes out as 3.0001 m is then "3" in one menu and "2" in the other. All three now use EA's rounding. Unit numbers that a mailbox has
already given out stay.

## butlerkeep

`Lot.MoveOut` and the four `Lot.VirtualMoveOut` versions end with `Service.OnMoveOut(this)`, which sends the lot's butler away. The virtual
versions are for neighbours in the building. So every townie or service Sim who leaves a neighbour flat (story progression, death, a deleted
service Sim) dismissed the player's butler, and his bed was unset. `MoveOut` clears `Lot.Household` first; the virtual ones do not. The call
is now skipped while a household lives on the lot and has a butler. Firing him, and moving out, work as before.

## highrisemail

`Lot.VirtualMoveIn(List<Household>)`, used when Edit Town places a lot, tells the mailbox that the neighbours are real households; the
version for one household says neighbours. On a full mailbox wall a real household takes a slot from somebody else. The list version now
calls the single one for each household.

## residentdoor

`SimDescription.Instantiate(lot)` lets a high-rise resident come out of the own door when the hall outside is public. It asks `lot` for that,
the lot the Sim is called to, not the building. For a call to any other lot the answer is no, and the resident appears at an elevator or a
lot corner instead. The building is now asked. `lot` is not used for anything else in that case.

## Not built

- "Go to floor with" in a group takes along members on other floors, whom the picker for single Sims does not offer. A group order means the
  whole group: EA's design. Members who cannot ride (children in arms, horses) cannot be in a group.
- `Service.CreateSim` looks for a ground floor elevator on level 0 only; with a foundation the ground floor is level 1. The worker then starts
  at EA's normal far-off spot. Hard to see, and a fix would need a copy of the whole method.

## Works with

simler90's core mod changes none of the hooked methods (docs/data/mod-method-diff.csv). `virtualmoveindup` hooks another `VirtualMoveIn`.

## Repros

`<switch>-force` for all six (steps `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`, save Baseline-BP. Expected:
off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. `residentdoor` needs a resident without a Sim behind a door that the selected Sim can
reach; without one the setup step says so.
