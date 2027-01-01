# 12703. A phone that loses its photos on a trip, and two smaller things (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2424a). Sources `mods/ts3fixes/src/PhoneKeeps.cs` and `PhoneKeepsChecks.cs`. No tuning file changes, no new types in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `phonekeeps` | on | 123090-123093: phones that arrived without their data (off) / with it (on) / errors / photos moved from one phone to another |
| `herbkeeps` | on | 123100-123102: herbs lost (off) / put back (on) / errors |
| `catchkeeps` | on | 123110-123112: catchers lost (off) / put back (on) / errors |

## What happens

On a trip (there and back), on a move to another town and in the library the game makes new objects. Each thing writes its state (`ExportContent`) and the new one reads it (`ImportContent`).

- **The phone.** A phone writes its silence, its ringtone and, as a smart phone, everything in its own album. `Inventory.ImportContent` calls the reader of each thing, but for a phone it only tests whether there is one already. It never calls the phone's reader. So photos taken with a University Life phone and left in it are gone after a move. On a trip they are gone as soon as the Sim arrives there. A silenced phone rings again after a trip and after a move. After a move the ringtone is a random one.
- **The way home from a trip.** Before it, `GameStates.CopyPhotosToInventory` moves every photo in the phone to the Sim's pocket. So photos taken abroad were safe, but not in the phone.
- **A second place with phones.** `BinCommon.CreateSimInventories` (a household from the library, also merged into another one) lets a Sim keep the smart phone it already has and destroys the one that arrives.
- **A herb on a meal** (University Life, "Add an Herb" on the finished dish). `ServingContainer.mAddedHerb` is not written. Who eats the leftovers after a move gets no effect of the herb.
- **Who caught the prey** (Pets). `CatHuntingComponent` writes nothing. After a move the small animal, fish or beetle was caught by nobody: it can't be viewed, and the cat can't present it. A small animal or beetle even arrives without that component, because the game adds it before the new object knows its kind.

## The fix

- `phonekeeps`: just before the game reads a pocket, each phone in it reads its own data, in the game's own order (read, then add). A pocket with two phones keeps one, as before: the photos of the other go to it. In the second place the photos, the silence, the ringtone and the skins go over to the phone that stays. A photo that finds no room there goes to the Sim's pocket, and if that is full too, to the family inventory. Photos are moved, never copied. If a phone fails to read, it stays as it is today. The game's step before the way home is left out while the switch is on. It only saves photos from a phone that arrives empty, and it would put all photos from home and from the trip into the pocket. If the reader could not be installed, that step stays.
- `herbkeeps`: the name and quality of the herb travel under two keys of ours.
- `catchkeeps`: the cat's id and name, and whether the prey was presented and is unconscious, travel under three keys of ours. When the cat got a new id, the game's own map of ids is used. The missing component is added as the game would.

On a trip the game also puts back the worn skin, the ringtone and whether the phone is broken by itself, later and with the same values. It does not do that for the silence.

`libmergeurns` (docs/2756), `mergeurnlink` and the fix for small things in a move (`MoveKeepsSmall.cs`) hook the same methods or the ones below. Read side by side: no clash.

`phoneskinkeep` (docs/12362) writes the skins into the phone's data, but for a phone in a pocket nobody read that. Together with `phonekeeps` it works there too. Alone, `phonekeeps` brings back no skins after a move.

## Not covered

- What was lost earlier stays lost. Families already in the library are different: their phones' photos, ringtone and silence are in the file, and come back when the family is placed.
- The feather, snake skin, leaf and chip bag that a cat brings after a failed hunt.
- When a family from the library is merged into another one, the game empties its map of ids before it reads the pockets. A cat with a new id is then not known as the catcher. The prey can still be viewed.
- A prey in a person's pocket can't be presented by a cat, before a move or after it. That is the game's rule.

## Test

`phonekeeps-force`, `herbkeeps-force` and `catchkeeps-force`, each in one step with a Sim of their own. The pocket goes through the game's own store for pockets and back, so the game makes the new objects and calls `Inventory.ImportContent`. No trip is made. `phonekeeps` then runs `CreateSimInventories` for a Sim who holds a phone with room for one more photo, and last the game's step before the way home, for a made-up trip with only the test Sim, and the pocket's store and back again. `herbkeeps` sends a dish with and one without a herb, as a group meal and as single plates. `catchkeeps` sends a small animal, a fish and a beetle three times: caught, caught by one who gets a new id, and never caught.

## Result (2027-01-01, run solo-2424a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Off | On |
|---|---|---|
| `phonekeeps` | Two photos in the phone: none left after the pocket was stored and read back, and it rings again | Both are in the phone, ringtone and silence kept. Way home from a trip: 2 stay in the phone |
| `phonekeeps`, a phone is there already | Keeps its one photo, the others are lost | Takes photos until it is full (2), the rest goes to the pocket, settings are taken over |
| `herbkeeps` | The dish with perfect basil has none afterwards, group meal and single plate | It still has perfect basil, and the dish without stays without |
| `catchkeeps` | Small animal, fish and beetle: caught by nobody | Caught by the same cat, also when the cat got a new number in a move. What nobody caught stays so |

Forced: the pocket's own store and read steps were called with test things. No real trip or move was played. Not seen in a natural run.
