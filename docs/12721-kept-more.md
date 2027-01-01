# 12721. Music boxes, voices, costumes, kegs and jukeboxes that do not stay what they were (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-02a and multi-03a). Source `mods/ts3fixes/src/KeptMore.cs`, checks `KeptMoreChecks.cs`. No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `musicboxkept` | on | 123700-123702: second figurines (off) / not made (on) / errors |
| `botvoice` | on | 123710-123712: voices rolled anew (off) / put back (on) / errors (not used) |
| `friendpattern` | on | 123720-123722: other patterns than the costume (off) / read from the costume (on) / errors |
| `kegrefill` | on | 123730-123732: kegs left empty (off) / filled (on) / errors. An upgrade by hand of an empty keg counts too |
| `jukeboxquiet` | on | 123740-123742: switched on by a repair (off) / left off (on) / errors |

## What happens

- **Music box** (`MusicBox.ImportContent`): a new box makes its figurine at once, in `OnStartup`, which asks whether the place is taken. Unpacking calls `CreateFigurine` again without that question. The second figurine does not fit, `CreateObjectParentedToSlot` throws, and `Inventory.ImportContent` or `Lot.ImportContent` catches it and destroys the box. All six kinds.
- **Plumbot** (`OccultRobot.OnAddition`): the voice is packed and read back rightly. The kind is packed as one number only, so live mode adds it again with `fromRestore` true, and `OnAddition` rolls pitch and voice letter every time. SimBots are not hit: their voice is rolled only where one is built.
- **Imaginary friend made real** (`OccultImaginaryFriend`): the pattern is not packed. The restored friend gets one of 12 by chance. The old costume still works until the next birthday, when `SimBuilderTask` makes the costume of the new age from the pattern.
- **Juice keg**: only the upgrade action calls `Fill`. The Upgrade spell and the science experiment just set the value. With it, Refill and the upgrade are both refused, and an empty keg cannot be poured from.
- **Jukebox** (`JukeboxRepairable.OnRepaired`): always calls `TurnOn`. Stereo, TV and wall speaker ask whether they were on.

## The fix

- `MusicBox.CreateFigurine` does nothing when the place is taken, by the question of `OnStartup`. The same goes for a copy of a box (`GameObject.Clone`), which failed for the same reason.
- `OccultRobot.OnAddition`: when the kind is restored, pitch and letter are put back after the game's own step. A Plumbot with the value every new Sim has (0.5, A) keeps the roll: the Plumbots a town comes with are made from a list without a voice.
- `OccultImaginaryFriend.OnAddition`: when the kind is restored, the pattern is read from the costume, which travels under a name with the pattern in it. Once after every load the same is done for friends moved before the fix who had no birthday since.
- The setter of `UpgradableComponent.CurrentUpgrade` fills an empty keg that got the refill upgrade, and so does one pass after every load. The game's own empty callback in `JuiceKeg` cannot be swapped.
- `RepairableComponent.BreakObject` notes a jukebox that is off when it breaks, and the repair leaves it off. This is not saved: one that broke before the last load is switched on by the repair, as before.

Not covered: music boxes that are gone already. A voice or a costume that has changed already, apart from the friends named above. After sabotage the jukebox plays once it is repaired, as before: the saboteur switches it off first, so it is not known whether it played. An empty water trough upgraded by magic is left alone, its order Fill is still offered.

## Test

`musicboxkept-force`, `botvoice-force`, `friendpattern-force`, `kegrefill-force` and `jukeboxquiet-force`. The first puts a real music box into a pocket of its own, packs and unpacks it with the game's own `Inventory.ExportContent` and `ImportContent`, and makes a copy. Voices and costumes are tested by packing and restoring the kind of Sims without a body. No real trip, move, spell or load is made.

## Result (2027-01-01, run multi-02a and multi-03a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `botvoice` | A Plumbot's chosen voice is replaced by a random one | The voice stays. New Plumbots still get one by chance |
| `friendpattern` | An imaginary friend's patterns change with a birthday | All stay, and an old save is put right |
| `kegrefill` | An empty keg stays empty after the upgrade by magic | Full, also one that was stuck in a save. Without the upgrade it stays empty |
| `jukeboxquiet` | A jukebox that was off when it broke plays after the repair | Silent. One that played goes on |
| `musicboxkept` | A music box that is packed is gone after unpacking | It comes back with its figurine |

Forced: the game's own code was called with test Sims and objects. No real move or trip.
