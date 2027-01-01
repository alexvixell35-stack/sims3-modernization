# 12669. Orders that vanish or can't work (2026-12-31)

Status: proven in game 2027-01-01 (forced run solo-2380b and solo-2380c). Source `mods/ts3fixes/src/DeadOrders.cs`, checks `DeadOrdersChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game, all Sims. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `tubequeue` | on | 121650-121652: rides about to be dropped (off) / kept (on) / errors |
| `sprayguest` | on | 121660-121662: Sims listed who can't be sprayed (off) / left out (on) / errors |
| `wallmailreturn` | on | 121670-121672: returns without a door (off) / given one (on) / errors |
| `floorservo` | on | 121680-121682: juices on the floor not reached (off) / picked up (on) / errors |

## What happens

- **Tube elevator, "Go to floor"** (`TubeElevator.GotoFloor.Definition.Test`): meant to stop a second floor order. It asks whether a floor order is in the queue, which is true because of the ride itself, and then takes any other order for the second one. The queue asks this again right before the start, so an order added behind a waiting ride ends the ride.
- **Mosquito repellent, spray a Sim** (`MosquitoRepellent.SpraySim.Definition`): lists all people on the lot except babies and toddlers. The half of the scene that the sprayed one does has a rule of its own: on a home lot that is not their home only indoors. A guest in your garden, or a member of your family in a neighbour's garden is listed, but the game refuses that half and nothing is sprayed.
- **Return a stolen item at a wall mailbox** (`Mailbox.ReturnStolenItem.Run`): asks for the Sim's own door. In a building where the Sim does not live there is none, and the order ends. The donation at the same mailbox takes any door then.
- **Servo juice** (`FutureBarGlass.DrinkServoJuice.RunCommon`): the Plumbot walks to what the glass stands on. On the floor that is nothing, and the order ends.

## The fix

- `tubequeue`: when the game says no, the ride is kept if it is in the queue and no other floor order is. Two different floors at once are refused as before.
- `sprayguest` asks the game's own test of the sprayed Sim's half for each Sim in the list. Whoever would be refused is not listed, and with nobody left the entry is greyed out with the game's text. A guest in the garden still can't be sprayed: that is the game's rule and it is not changed here.
- `wallmailreturn`: any door of that mailbox. The hook on `MailboxWall.GetDoorOfSim` is shared with `privateeyecase` (docs/562) and is now installed even if the mail part of that fix can't be.
- `floorservo`: the Plumbot picks the glass up, puts it in the inventory, and the game's own way to use a juice from the inventory goes on.

Not covered: ordering omni plant seeds at a wall mailbox has the same missing door. The bills there are a different matter and left alone.

## Looked at and left out: gifts to pets

From the code the list of Give Gift on an inventory item seemed to contain pets. It does not: `Lot.GetSims()` gives people only, pets are in a list of their own (run solo-2380a: a dog the Sim knew was not listed). The switch for it was taken out again.

## Test

`<switch>-force` for each. `make` puts test Sims beside the selected one (`sprayguest`: a woman in a room, a second one in the garden), `clean` takes them away, also when a run stops early. `sprayguest` and `tubequeue` read the game's lists and tests in one step. `wallmailreturn` and `floorservo` give the real order and look at the outcome later.

## Result (2027-01-01, runs solo-2380b and solo-2380c)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `tubequeue` | A ride is ordered and another order waits behind it | The ride may not start any more | It may |
| `tubequeue` | A second floor is ordered | Refused | Refused |
| `sprayguest` | Guest in the garden, who can't be sprayed | Listed | Not listed |
| `sprayguest` | A woman in a room | Listed | Listed |
| `wallmailreturn` | A Sim who does not live there returns a stolen item | Keeps it | Gives it back and gets the moodlet |
| `floorservo` | A Plumbot is told to use a servo juice on the floor | It stays there | It is used and the motive goes up |

Forced. The elevator check asks the game's queue and test before the start, no ride was taken. The wall mailbox is the game's class on the model of a street mailbox. Not seen in a natural run.
