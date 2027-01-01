# 12708. The shape a Sim was made with, and four things that break or stay wrong (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01b, multi-01c and multi-03a). Sources `mods/ts3fixes/src/ShapeKeeps.cs` and `ShapeKeepsChecks.cs`. No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `shapekeeps` | on | 123220-123222: original shapes overwritten (off) / kept (on) / errors |
| `clawmarks` | on | 123230-123232: furniture that may be marked (off) / left alone (on) / errors |
| `cageflies` | on | 123240-123243: flies left (off) / taken away (on) / errors / of these at load |
| `unbreakable` | on | 123250-123252: upgraded things that may break (off) / left alone (on) / errors |
| `tubefree` | on | 123260-123263: tubs left locked (off) / freed (on) / errors / of these at load |

## What happens

- **Body shape.** A Sim has two shapes: today's, and the one the Sim was made with (`SimDescriptionCore.mInitialShape`). Weight and fitness drift back to the second, and the Body Sculptor can return the Sim to it. Every transformation moodlet (`BuffTransformation`) writes the shape of the worn outfit into both, when it builds the changed outfit (`GenerateTransformOutfit`, again at every change of clothes) and when it ends (`RemoveTransformOutfit`). So a Sim who is heavy on that day is heavy for good. All 25 moodlets of this kind share these two methods: the colours and "feeling" moodlets, toad, zombie and lasting zombie, werewolf, robot form, poisoned, tragic clown, glow, inner beauty. Flight of Felicity builds no outfit, but it ends the same way.
- **Claw marks.** Sofas, chairs, tables, desks, rugs and other furniture have `ScratchableRepairable`: "broken" means scratched. No repairman takes that away: the thing has to be replaced, or a witch's successful Restoration spell on the lot mends it (a genie's Enchant House too, but not in the rooms of the player's own home). Meteors leave these things out. An alien's shockwave (`AlienUtils.AlienShockwave`), the worst failure of the Restoration spell (`MagicWand.CastRestoration`) and a failed experiment (`ScienceComponent.FailureBreak`) do not.
- **Flies.** A bird cage or bird tree starts its flies when it is very dirty. Only the Clean action stops them. The maid's last tidy-up, a spell, a genie or a gnome clean without it, and then Clean is not offered any more.
- **Unbreakable.** `RepairableComponent.CanBreak` looks at a date and at another mark, not at the upgrade. A Plumbot that takes power from a thing, and a failed experiment, ask only that. Ordinary use and resorts look at the upgrade.
- **Hot tub.** A fairy's repair locks the tub (`StartRepairVFX`). When it fails or is cancelled nothing opens it again. Only a repair, upgrade or tinkering by hand does, or a reset. After a repair by an alien, a Plumbot or magic the tub works, and everyone who walks up to it turns away.

## Who may write the original shape

Create a Sim (for a new Sim, and for an existing one that is worked on there directly), the making of a genie, a time traveller, a service Sim or a Sim of the town, the import of a town, and story progression's own "change fitness" for townspeople. These mean it, and they are not touched. Plastic surgery, the Body Sculptor, food, sport and male pregnancy change only today's shape. Growing up writes neither. The transformation is the only one that does it by mistake.

## The fix

- `shapekeeps`: the original shape is taken before the game's two methods and put back after them. Today's shape stays as the game sets it. The game reports a change of weight and fitness to wishes and opportunities from the original shape too. This is held back, as it would now come with every change of clothes. Nothing is remembered between the start and the end of a transformation, so one that runs while the game is saved and loaded has nothing to lose. The first method itself can wait, because dressing a Sim sleeps between two clothes. A save in such a moment is harmless by reading: the game writes the shape only after these waits, so the field still holds the original, and the only thing missing, the link to its Sim, is set again by `SimDescription`'s own fix-up at load.
- `clawmarks`: the three skip this furniture, as meteors do. Other things break as before, and cats and werewolves still scratch. When an experiment cannot break the thing the game draws another outcome.
- `cageflies`: the flies go as soon as the cage is less than very dirty. Flies left in an old save go at load.
- `unbreakable`: `CanBreak` says no for a thing with the upgrade. Tinkering asks the same question and is covered too. Meteors and ghosts still break everything. An alien's shockwave is left out on purpose, because `unbreakablemore` in another open pull request has that case.
- `tubefree`: when the fairy's order ends and she had the tub to herself, the lock is taken away. A tub that is locked at load while nobody uses it is opened, also when a Sim has an order on it in the queue. Whoever works on a tub is in its use list before the game locks it.

Not covered: an original shape that is already lost cannot be found again. Marks that are already on furniture stay. `unbreakable` covers only what asks `CanBreak`. An alien's shockwave, a failed Restoration or Upgrade spell, an evil gnome and a child's tantrum still break an upgraded thing with this pull request alone. The fixes for these, `unbreakablemore` (shockwave, gnomes, tantrums) and `unbreakablespell` (Restoration and Upgrade spells), are in open pull requests of their own.

## Other fixes on the same methods

`GenerateTransformOutfit` is also swapped by `transformbakeonce` and `simbuilderdispose`. `CanBreak` by `botstationfirst`, `BreakObject` by `unbreakablespell` and `unbreakablemore`, `ApplyShockwave` by `shockwavelot` and `unbreakablemore`, and the fairy's `Cleanup` by `trueformbind`. The order does not matter. Some of them leave the game's part out on purpose: `transformbakeonce` skips a bake, `unbreakablespell` and `unbreakablemore` skip a break. Nothing is lost then, as without a bake no shape is written and without a break there is no mark. `shockwavelot` can do the blast itself and pass the swap on `ApplyShockwave` by, so `clawmarks` also looks at what the Sim is doing.

## Test

`shapekeeps-force`, `clawmarks-force`, `cageflies-force`, `unbreakable-force` and `tubefree-force`, with a test Sim that is taken away again. The first puts on a real moodlet and takes it off. The others call the game's own code in one step. Forced: the break chance and radius of the shockwave, the fairy's place at the tub. Not shown in the game: saving and loading during a transformation, the walk and animation of the Plumbot and the fairy, and the bird tree, which has the same code as the cage.

## Result (2027-01-01, run multi-01b, multi-01c and multi-03a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `shapekeeps` | A Sim made with weight 0.1 and fitness 0.2 takes today's shape (0.6 and 0.7) as the original one with a transformation moodlet | The original shape stays 0.1 and 0.2, today's shape is not changed |
| `clawmarks` | A shockwave, a failed spell and a failed experiment scratch a chair as a cat does | No claw marks; a television still breaks. A cat still scratches |
| `cageflies` | Flies stay round a cage that was cleaned or is only half dirty, also after a load | Gone. A very dirty cage keeps them |
| `unbreakable` | A failed experiment and a Plumbot can break an object with the Unbreakable upgrade | They cannot. Without the upgrade nothing changes |
| `tubefree` | After a fairy's failed repair and a repair by magic nobody may get into the hot tub, also after a load | Free again. While somebody works on it, it stays closed |

Forced: the game's own code was called with test Sims and objects.
