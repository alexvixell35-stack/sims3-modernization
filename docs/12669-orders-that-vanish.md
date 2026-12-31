# 12669. Orders that vanish or can't work (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/DeadOrders.cs`, checks `DeadOrdersChecks.cs`. No tuning file changes, nothing new in a save.
Five bugs of the game, all Sims. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `giftwho` | on | 121640-121642: Sims listed who may not get a gift (off) / left out (on) / errors |
| `tubequeue` | on | 121650-121652: rides about to be dropped (off) / kept (on) / errors |
| `sprayhuman` | on | 121660-121662: Sims listed who can't be sprayed (off) / left out (on) / errors |
| `wallmailreturn` | on | 121670-121672: returns without a door (off) / given one (on) / errors |
| `floorservo` | on | 121680-121682: juices on the floor not reached (off) / picked up (on) / errors |

## What happens

- **Give Gift on an item in the inventory** (`Sim.GiveGiftObjectVersion.Definition`): the list takes everybody of child age or older whom the Sim knows. Pets pass that, and so do service Sims at work. The game's own rules for this social, asked when you click the other Sim, allow it for people only and refuse service Sims at work. The order itself is never tested (`GiveGift.Test()` always says yes), so the game starts a gift scene that has no part for a pet.
- **Tube elevator, "Go to floor"** (`TubeElevator.GotoFloor.Definition.Test`): meant to stop a second floor order. It asks whether a floor order is in the queue, which is true because of the ride itself, and then takes any other order for the second one. The queue asks this again right before the start, so an order added behind a waiting ride ends the ride.
- **Mosquito repellent, spray a Sim** (`MosquitoRepellent.SpraySim.Definition`): lists everybody on the lot who is no baby or toddler. The half of the scene that the sprayed one does has rules of its own: people only, and on a home lot that is not their home only indoors. A pet, a guest in your garden, or a member of your family in a neighbour's garden is listed, but the game refuses that half and nothing is sprayed.
- **Return a stolen item at a wall mailbox** (`Mailbox.ReturnStolenItem.Run`): asks for the Sim's own door. In a building where the Sim does not live there is none, and the order ends. The donation at the same mailbox takes any door then.
- **Servo juice** (`FutureBarGlass.DrinkServoJuice.RunCommon`): the Plumbot walks to what the glass stands on. On the floor that is nothing, and the order ends.

## The fix

- `giftwho` asks two of the game's rules for each Sim in the list, and for the entry itself: the age and species this social allows for the one who gets the gift, and no service Sim at work. With nobody left the entry is greyed out with the game's text. The other limits of the normal social menu are left out on purpose (liking of 20, who gives, active roles, the lot). Those gifts can start from the inventory today, and that stays: a gift to somebody the Sim hardly knows is mostly turned down, as before.
- `tubequeue`: when the game says no, the ride is kept if it is in the queue and no other floor order is. Two different floors at once are refused as before.
- `sprayhuman` asks the game's own test of the sprayed Sim's half for each Sim in the list. Whoever would be refused is not listed, and with nobody left the entry is greyed out with the game's text. A guest in the garden still can't be sprayed: that is the game's rule and it is not changed here.
- `wallmailreturn`: any door of that mailbox. The hook on `MailboxWall.GetDoorOfSim` is shared with `privateeyecase` (docs/562) and is now installed even if the mail part of that fix can't be.
- `floorservo`: the Plumbot picks the glass up, puts it in the inventory, and the game's own way to use a juice from the inventory goes on.

Not covered: ordering omni plant seeds at a wall mailbox has the same missing door. The bills there are a different matter and left alone.

## Test

`<switch>-force` for each. `make` puts test Sims beside the selected one (`sprayhuman`: a woman and a dog in a room, a second woman in the garden), `clean` takes them away, also when a run stops early. `giftwho`, `sprayhuman` and `tubequeue` read the game's lists and tests in one step. `wallmailreturn` and `floorservo` give the real order and look at the outcome later.
