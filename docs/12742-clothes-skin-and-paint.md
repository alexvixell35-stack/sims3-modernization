# 12742. Clothes, skin and face paint that end up wrong (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-16c, multi-16f). Source `mods/ts3fixes/src/PackWear.cs`, check `PackWearChecks.cs`. No tuning file changes, nothing new in a save. Six bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `clothesback` | on | 124440-124442: clothes for afterwards that were not noted (off) / noted (on) / errors |
| `maternitypaint` | on | 124450-124452: face paint taken off while the belly shows, left on the normal clothes (off) / taken off both (on) / errors |
| `huntskin` | on | 124460-124462: looks lost after the glow of a hunt (off) / given back (on) / errors |
| `trendwho` | on | 124470-124472: meetings with a trendsetter of Sims who cannot wear the trend, let through (off) / no order (on) / errors |
| `seaswim` | on | 124480-124482: minutes in swimwear at the sea judged by the game (off) / accepted (on) / errors |
| `pregnantskin` | on | 124490-124492: changes of skin or hair while the belly shows, the game's way (off) / on both lists (on) / errors |

## What happens

**Old clothes after nectar** (World Adventures and others). `Sim.SwitchToPreviousOutfitWithSpin` puts on what `Sim.RefreshCurrentOutfit` noted last. The hot tub, the chemistry lab, the bull and others note the clothes first. Stomping nectar, the nude sketch, a child's school audition and recital, the teleporter mishap and the mood modifier's mishap do not. The Sim then gets the clothes of some earlier occasion, or the first everyday outfit.

**Face paint comes back after the birth** (Seasons). While the belly shows, `SimDescription.RemoveFacePaint` reads the normal clothes but writes into the maternity clothes. The timer is gone, so the paint on the normal clothes never wears off. The maternity clothes are replaced by ordinary ones.

**Blue skin comes back after the birth** (Showtime with Supernatural). The same mistake in `SimDescriptionCore.SetSkinAndHairForAllOutfits`: a freed genie who is cured while the belly shows is blue again after the birth.

**The tan is gone after a hunt** (vampires with Seasons or Supernatural). A Sim has one special look at a time. The hunt puts the heat look on everybody and then clears it to nothing. The look that was there (tan, sunburn, frostbite, werewolf, or the one that goes with the pink skin tone) is not set again, although the game still counts the Sim as tanned.

**Everybody follows a trend** (Into the Future). `BuffTrendsetter` asks only for the same age and sex. Mummies and robots get human clothes as their first everyday outfit and lose it as their own look when cured. A trend from a costume mixes up the follower's own costumes, and without an outfit of that kind the order breaks off with an error.

**Swimwear at the sea.** `Sim.ConsiderStartingClothingReactionBroadcaster` accepts swimwear on a lot with a pool and on a beach lot. The sea and most of the shore belong to no lot, so people nearby react to a swimmer as to a badly dressed Sim.

## The fix

- `clothesback` writes the note, and only the note, just before the change. At the nectar maker that is after the walk, which can put a coat on. Without clothes nothing is noted, and the game's own way out (everyday clothes) stays.
- `maternitypaint` and `pregnantskin` share one helper: each list is read and written with its own flag, each outfit at its own place.
- `huntskin` sets the look again after each clearing, also when the hunt is broken off and after `vampirehuntglow`. As in the game's own colour change, a tanned werewolf looks like a werewolf, and the pink skin tone gets its look back too. A colour that is just changing is left to the game.
- `trendwho`: no trend for a Sim who may not change clothes, is changed by a moodlet, shows a belly or has no outfit of that kind, and only everyday, formal, sleep, swim, athletic and outdoor clothes make a trend. Such a Sim cheers or asks for an autograph, the game's other answer. Asked again when the order's turn comes.
- `seaswim`: swimwear is right in the water and up to 15 m from the sea, on any lot. A party with another dress code still counts.

Not covered: saves in which the paint, the blue skin or a mummy's clothes are already wrong. The bar of the resort has the same lines as `clothesback`, but the game never reaches them. Painting a Sim whose belly shows is barred by the game.

`seaswim` and `swimwearplaces` (#1921: diving lots, ports, houseboats) change the same method for different places, `trendwho` and `orderowncopy` the same order. They work together in either order.

## Test

`clothesback-force`, `maternitypaint-force`, `huntskin-force`, `trendwho-force`, `seaswim-force` and `pregnantskin-force`, with test Sims that are taken away again. `clothesback` runs the real order at a real nectar maker. In the others the belly, the hunt and the meeting with the trendsetter are set up for one step. The look itself cannot be read from the engine, so `huntskin` reads the mark the game's own colour step leaves, and for the werewolf and the pink skin the fix's own note of the look it set last. The Sims for `maternitypaint` and `pregnantskin` are drawn until their maternity top differs from the normal one.

## Result (2027-01-01, run multi-16c and multi-16f)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `clothesback` | After stomping grapes in swimwear the Sim puts on sleepwear from an earlier occasion | Back in the formal wear it had on before |
| `maternitypaint` | Face paint taken off during a pregnancy is back on the everyday clothes after the birth, and the maternity clothes change | The face is clean and the maternity clothes stay the same |
| `huntskin` | After a vampire's hunt six looks are lost (sunburn, werewolf, pink skin) | All six come back, also when the hunt is broken off |
| `trendwho` | A mummy and a Sim with a belly follow a trend, and a trendsetter without clothes is followed | Only the normal Sim follows, and nobody when there are no clothes |
| `seaswim` | Swimwear on the shore counts as badly dressed | It does not. Far from the sea it still does |
| `pregnantskin` | A genie cured while the belly shows is blue again after the birth | Human, in the same maternity clothes, with as many outfits as before |

Forced: the belly without a pregnancy, the hunt without the vampire's walk, the meeting with the trendsetter without the distance. Two earlier rounds crashed in the check itself (0x005E3270): it set skin for all outfits from a call that cannot wait for the main thread. The checks now do that in a task of their own; no crash in the rounds after that.
