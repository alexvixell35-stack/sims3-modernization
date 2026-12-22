# 7604. Small fixes around World Adventures: relic sets, snake prank, elders abroad, bike racks (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/AdventureSmallFixes.cs`, checks in `AdventureSmallFixesChecks.cs`. Each swap goes in,
with an original stub, only when its switch is on at load. No tuning value changes. All Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `relicradius` | `kRelicRadius` | on (EA bug fix) | 65100 / 65101 / 65102 |
| `karaokewatch` | `kKaraokeWatch` | on (EA bug fix) | 65103 / 65104 / 65105 |
| `snakepanicend` | `kSnakePanicEnd` | on (EA bug fix) | 65106 / 65107 / 65108 |
| `foreignelderdeath` | `kForeignElderDeath` | on (EA bug fix) | 65109 / 65110 / 65111 |
| `bikefadegone` | `kBikeFadeGone` | on (EA bug fix) | 65112 / 65113 / 65114 |
| `rubblecountonce` | `kRubbleCountOnce` | on (EA bug fix) | 65115 / 65116 / 65117 |

65118-65129 are spare. All code claims below are [verified, decompiled and shipped data].

## Causes and fixes

- **`relicradius`**: a completed relic set gives a moodlet in its room. When the relics stand far apart, EA writes the larger radius into the shared tuning object, not
  into a copy. From then on every relic set reaches that far, and more Sims are scanned each time, until the game is closed. Fix: the broadcaster gets a copy.
- **`karaokewatch`**: the same mistake in the karaoke machine. Each show adds the singers' skill to the shared "Sims per tick" limit. Same fix. Every other write to
  broadcaster parameters was read: `MechanicalBull` and `Podium` copy first, `ImprovedProtestSituation` writes the same value each time.
- **`snakepanicend`**: the snake prank gives its target a panic that the player cannot cancel, and ends it only when it runs already. When the target was busy, the panic
  starts after the prank is over. Fix: a panic that still waits is taken out of the queue when the prank ends.
- **`foreignelderdeath`** (found while reading how EA looks after Sims abroad): at midnight EA picks elders abroad to die, sets their age counter to 0 and leaves
  the death to an alarm 12 to 24 hours later. That alarm is never saved. A save and load or a trip in that time drops it, and the elder starts old age again. Fix:
  the counter stays, so the next midnight asks again with EA's own chance. The alarm does nothing for a Sim who has come to town in person by then: EA would
  mark that living Sim as dead.
  *In play:* locals abroad die of old age as tuned. Before, frequent saving kept them alive.
- **`bikefadegone`**: a parked bike fades in one Sim minute later. When it has been taken into an inventory by then, EA puts it into the world as well. When it has been
  sold or deleted, EA works on a destroyed object. Fix: such a bike is left alone and its place in the rack is freed.
- **`rubblecountonce`**: a second hit can come between "cleared" and the end of the animation, and counts the pile again in the adventure statistics. Fix: a cleared
  pile counts nothing.

## Read and found clean

| Subject | Result |
|---|---|
| Songs: learning, teaching, singing, knowledge over a trip | Clean. `SingingInfo.ParseSongData` appends to static lists, but EA's initializers run once per game start. |
| Greetings: bow, cheek kiss, fast handshake | Clean. The three chances and limits are read where their comments say. |
| Food, nectar, book and general store registers | Clean. World limits are tested in the food list and in the shop. The comic register is covered by `comicregalarm`. |
| Relic opportunities (19 rows, both relic tests, the reward) | Clean. A collectable relic row with exactly 4 fields would get no name, but no EA row has 4. |
| Insects, gems and metals abroad | Clean. Every type that belongs to China, Egypt or France is in at least one spawner of the data, and probabilities match. |
| Visitors in a vacation home | It is the travelling family's home lot, so EA's normal visit code runs. No code of its own. |
| Foreign roles (explorers, tourists) | Clean beyond `rolelotpick`. |
| `ChessTable`, `BandInstrument`, `Treehouse`, `DancerServiceSituation`, `BachelorParty` ("stop only if current") | On a short read: what stays in the queue tests its partner at the start or ends by itself. No fix. |

Not built: `MiniSimDescription.GetThumbnailKey` unpacks a whole Sim each time when the thumbnail database has no picture for a Sim abroad. How often that happens was
not measured.

## Works with

- `relicsetbonus` (docs/5902) swaps `CollectableRelic.OnEnteredRoomWithCompleteCollection`. No method is shared.
- `rubbleuselist` swaps `Clear.Cleanup`, not the hit handler.

## Proof status

Forced repros `<switch>-force`, queues `force-<switch>-1222`, agent steps `<switch>_force` (World Adventures needed, Showtime for `karaokewatch`).

Repro built, not yet run in game.
