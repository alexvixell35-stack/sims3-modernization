# 12728. Timers that survive a reset, a new pet's surname, and a Plumbot doctor (2027-01-01)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/KeepAlive.cs` and `KeepAliveChecks.cs`; `keeptimers` works inside the existing hook of `SimResetAlarms.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `keeptimers` | on | 124010-124012: timers deleted by a reset (off) / kept (on) / errors |
| `newpetname` | on | 124020-124022: pets with a stranger's surname (off) / given the family's (on) / errors |
| `botdoctor` | on | 124030-124032: medical talks without the chip (off) / chip added (on) / errors |

## What happens

- **`keeptimers`.** When a Sim is reset inside a building or at an object, that is reset too, because it is the container of his posture. `GameObject.DoReset` asks the lot's `AlarmManager.OnReset`, which deletes every `DeleteOnReset` and `NeverPersisted` alarm the object owns. Many daily alarms are added only at startup, so they are gone until the next load. At the stadium no game sets the score back to 0:0 or ends it. An athlete's own end-of-game alarm still rings and compares the old score, so he wins every game or loses every game, and the season never ends. Fish are no longer fed by the family on its own. After a prank at school nobody can play another, because the morning bell clears it.
- **`newpetname`.** An animal adopted by phone, a stray and a wild horse get the surname of the Sim who takes it. A horse bought at the equestrian center, a unicorn that accepts an invitation and a pet from a neighbour's litter do not. They keep a random surname or that of the former owner.
- **`botdoctor`.** `ActionData.Test` refuses every talk for a Plumbot unless the talk lists one of his chips. The medical career takes Plumbots with the Professional chip, and "Give Medical Advice" is encouraged for that chip, but Vaccinate, Diagnose, Give Medical Attention and Give Follow Up Exam list none. So a Plumbot doctor is sent to clinics and house calls and may treat nobody. Each patient who gives up costs him job performance.

## The fix

**`keeptimers`.** For the length of the game's own `OnReset` the alarms on a fixed list are taken out of the manager's owner index, and put back after it, entry by entry (the game keeps one entry per timer, so a bell of five days has five). The timers are not touched and none is added, so none can ring twice. If the reset destroyed the object, they are removed with it. A sale or deletion goes another way in the game and still takes all alarms.

| Object | Kept |
|---|---|
| Stadium, daily | `RollForConcert`, `PrepareForConcert`, `UpdateSandwichBoardsForShow`, `UpdateSandwichBoardsForGame`, `StartSearchLights`, `ResetScore`, `StopScore` |
| Stadium, running show | `GameScoreUpdate`: without it the score stands still for the rest of the game; the next start or end of a game takes it away by its handle. `StartConcert`: the lights are on already. `StopConcert`: nothing else ends the music, the effect and the lights, and the reset does not either |
| School | `PlayStartBell`, `PlayEndBell` (two of them) |
| City hall | `TestForProtest` |
| Criminal hideout | `StopSignFX`, `StartSignFX` |
| Military base | `PlayRevelry` |
| Fish bowl, fish tank | `StartFeedAutonomouslyBroadcaster`, `OnShouldFeedAutonomously` |
| Outdoor recycling bin | `EmptyBin` (weekly) |
| Plumbot pedestal | `OnMidnightReset` |
| Haunted gnome | `SpawnGhost`: its own reset removes the old alarm and adds a new one just before the game deletes them all; that one stays |

Left out on purpose: the look changes of all buildings (`ChangeVisualState`), the treehouse, the community stereo, the sprinkler and the weather stone. They add their alarms again after a reset and would have them twice.

**`newpetname`.** The pet gets the surname of the Sim who took it, as on the other roads, once it is in the household (`PetAdoption.PetAdoptionEnd`). For a purchase this happens when the player has chosen and named the horse (`PetAdoption.BuyHorse` returned true); the purchase puts it into the household in the next lines without another condition. A pet that already has the surname of any human in the family is left alone. Friendship stays as it is: that only the buyer gains is the game's design.

**`botdoctor`.** At every world load the Professional chip is put on the list of required traits of the four talks, in memory. The game asks a human only for traits on that list that are not a Plumbot's, so people may do what they could before. A talk that already has such a list is left alone, so a tuning mod wins. "Give Great Lecture" is not changed: a teacher loses nothing without it.

## Not covered

- A pet taken by a Plumbot keeps its surname: he has no surname to give.
- Pets that already have a stranger's surname keep it. Foals take the mare's, as the game does.
- Day and night sounds of building shells and hidden rooms, and the weekly alarm of a partnership deed, can be lost in the same way and are not on the list.
- If a save already has the stadium's alarms twice (docs/746), a reset now keeps both, where it used to delete both.
- The Plumbot sees the four talks also under his trait in the menu, like his other chip talks.

## Test

`keeptimers-force`, `newpetname-force`, `botdoctor-force`. The first resets a bought fish bowl and the stadium and the school with the game's own `SetObjectToReset`, and counts the timers and their entries in the owner index. A building in use or with a show on is not reset; the check waits up to four minutes until the bowl and at least one of the two buildings are free, and its line names what was tested. An idle building without its timers gives WRONG. What was deleted is added again in the same step. Each forced step also says WRONG when a hook of its switch is not in place. No Sim is reset inside: that the building follows him is read from the code. The second calls the game's own last step of a unicorn's invitation and of an adoption. The purchase of a horse needs two windows of the player, so only our step after them is called. The third asks the game's own test of the four talks for a Plumbot with the chip, one without, and a human. No clinic is held.
