# 7101. Curing a PlantSim (plantcurepays, plantcurehair, plantcureborn, cureplant, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PlantSimCure.cs`, checks in `PlantSimCureChecks.cs`. Each fix has its
own switch. A swap goes in, with an original stub, only when its switch is on at load. No tuning value changes and no player order is
touched. They apply to all Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `plantcurepays` | `kPlantCurePays` | on (EA bug fix) | 60020 / 60021 / 60022 |
| `plantcurehair` | `kPlantCureHair` | on (EA bug fix) | 60023 / 60024 / 60025 |
| `plantcureborn` | `kPlantCureBorn` | on (EA bug fix) | 60026 / 60027 / 60028 |
| `cureplant` | `kCurePlant` | on (EA bug fix) | 60029 / 60030 / 60031 |
| `plantspecialoutfits` | `kPlantSpecialOutfits` | on (EA bug fix) | 120411 / 120412 / 120413 |
| `lefthandkeep` | `kLeftHandKeep` | on (EA bug fix) | 120431 / 120432 / 120433 |

60032-60039 are spare. All code claims below are [verified, decompiled, shipped tuning and shipped English text].

## plantcurepays

**This fix costs the player money: a cure that was free by mistake now costs 3000, EA's own price.**

`ScienceLab.CurePlantSim` is offered by the Science Lab and the College of Science. The price is on the screen before the player picks it:
EA's menu entry reads "Cure (name) of Botanitis Minorous (price)", the same form as "Get A Flu Shot (price)" and "Purchase Vampirism Cure
(price)". A household that cannot pay sees it greyed out with "Cannot afford to cure Botanitis Minorous". But the code that runs the cure
never takes the money.

Fix: when the cure has worked, the Sim pays `kCurePlantSimCost` with `Sim.ModifyFunds`, as the other paid actions of the building do. A
cancelled cure costs nothing. If the household no longer has the money at the end of the hour, the price goes on its bills with EA's notice
"Expect a hefty bill in the future!". `RestoreGhost` in the same class has that rule. The infection cure is the same menu entry and costs the
same.

Siblings: all 13 tuned costs that are compared with `FamilyFunds` were followed to their payment. Only this one is never paid.

## plantcurehair

Turning puts leaf hair into every outfit. EA stores the old hairstyle and saves it, and no line reads it back. The cure asks
`SetSkinAndHairForAllOutfits` for random hair, which that method rolls for each outfit. Fix: one hairstyle for all outfits: the stored one, if
it fits the Sim's age now, else the one the Sim inherited (`GeneticHairstyleKey`), else one random pick with EA's own method.

Not covered: the beard. The turn overwrites it with leaf hair and EA stores no beard, so there is nothing to put back. A mirror fixes it.

## plantcureborn

Babies from the forbidden fruit tree and from a sample become PlantSims with `addOutfit: false`, and then EA stores no old look. The cure
falls back to human skin with shade 0, the palest. After a trip the empty saved copy also replaces the stored hair colours, so the hair turns
black. The leaf clothes stay on, because EA looks for the outfit by a key that is empty. Turned Sims have the last fault too, once they age up
or change that outfit, because the key changes.

Fix:

- at birth the look that EA stores for a turned Sim is stored too;
- at the cure, a missing skin or hair colour comes from a parent, as `Genetics.InheritSkinColor` does it. A PlantSim parent counts with its
  look from before. Without a parent it is human skin with a random shade, EA's rule for new Sims;
- the leaf outfit is found by its clothes. If it is the only everyday outfit, EA's `AddMissingParts` picks clothes for a new one first.

Not covered: the skin in the `SimDescription` of a born PlantSim stays green after the cure, and `Genetics.InheritSkinColor` reads it for the
children. [read in code, not tested]

## plantspecialoutfits

Special outfits are the costumes, skating boots, mascot suit and so on. The game finds each by a name that points to a place in a list. When a
Sim turns or is cured, `SetSkinAndHairForAllOutfits` rebuilds every outfit with the new skin. It takes a special outfit away by its place and
puts the new one at the end, but the places noted for the others are not moved. With two or more special outfits only one name is left. With
three it shows its own clothes, with two or four those of another outfit. Some outfits are skipped and keep the old skin. The genie calls the
same method when it turns and when it is freed.

Fix (`PlantSpecialOutfits.cs`): the new outfit goes to the place of the old one, as EA does for all other outfits. No name and no place changes.
`surgeryspecial` (docs/12505) cures the same fault in the face surgery, which goes by the names; both leave each name with its own clothes.

Not covered: a pregnant Sim (EA's method reads one list and changes the other), and lists that a saved game already has in disorder.

Siblings, all loops over the game code that take outfits away by their place: the other rebuilds put the new outfit back at the same place or
go by the names, so they are right. Three loops for resort uniforms (`ResortWorker`, `ResortMaintenance`, `Sim.SpinSimIntoOutfit`) count up
while they remove, so they leave every second old uniform when there are two or more. The worn uniform is right, so they are left alone.

## lefthandkeep

Nothing to do with PlantSims, it is here because it was found beside them. EA makes each new Sim left-handed (30%), right-handed (60%) or both
(10%) in `SimDescription.Init`. An accepted Create-a-Sim and the stylist end in `SimDescription.UpdateFromOutfit`, which writes the outfit's
age, gender and species over all of the Sim's flags. The hand is one of those flags and is gone after that. The phone shows it: only a
left-handed Sim holds it in the left hand (`PhoneCell`).

Fix (`LeftHandKeep.cs`): the hand from before is put back if EA's method left none. A hand that comes with the outfit wins.

Not covered: Sims that lost it earlier stay without one. The library and travel are fine: `ExportContent` saves all flags and `ImportContent`
reads them back. The extra `kHandedness` value that nothing reads is only one of the labels of a shared Sim.

## cureplant

- `BuffFeelingCured.CureTheSim` (the Cure elixir) removes occults, zombie, toad, plague and sickness, but not the PlantSim infection. The Sim
  drank the Cure and still turned within four hours. Fix: the moodlet goes and the change that its end asks for is taken back, with the two
  lines the Science Lab cure uses.
- `RewardsManager.GetOccultsThatCanBeRemoved` lists ten occults for the Cure and not PlantSim, although the elixir cures one. So the
  alchemist's count and the event for a cured Sim are skipped. Fix: PlantSim is on the list. `CanRemoveOccults` says yes for all: clean.

`curebite` (docs/2036), the same idea for vampire and werewolf bites, is off as a design call: the bites are not an illness in EA's text. The
infection is one, and EA's own cure for it exists.

## Works with

- `curebite` also swaps `CureTheSim`. The hooks chain.
- `travelbuffsideeffects` (docs/2041) already keeps a trip from starting the change of an infected Sim.
- `occultltwkeep` (docs/6602) and `vampcuretrait` (docs/2036) act on other parts of a cure.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | What it does | Off | On |
|---|---|---|---|
| `plantcurepays-force` | EA's cure in the building, one minute long for the test | money unchanged | 3000 less |
| `plantcurehair-force` | cures an NPC PlantSim whose old hairstyle is stored | other hair in the outfits | the old hair in all |
| `plantcureborn-force` (SIMULATED, one command) | cures an NPC with green skin whose stored look was cleared, reads the skin of its outfits | human skin, shade 0 | a parent's or a random shade |
| `cureplant-force` | gives an infected NPC EA's Feeling Cured moodlet | still infected | not infected |
| `plantspecialoutfits-force` (queue `plantoutfits-1225`, SIMULATED) | EA's method on a Sim made for the call, with three special outfits, values of the turn and of the cure | outfits lost or mixed up | six of six right |
| `lefthandkeep-force` (queue `plantoutfits-1225`, SIMULATED) | EA's `UpdateFromOutfit` on a Sim made for the call: left, right, both, none | the hand is gone | all three kept |

`plantcureborn-force`: the first game run in one command (2026-12-26, switch off) gave no verdict, only `ExecutionEngineException: Internal error occurred`. The test undid its changes in a `finally`, and that hid the real exception. It now undoes them after the catch and names the step and the exception. What went wrong is still unknown.

The next run (2026-12-26, switch off) answered NOBUG, "shade 0.49". That reading was wrong, not the claim: the test read
`SimDescription.SkinToneKey` and `SkinToneIndex`, which `SetSkinAndHairForAllOutfits` never writes, so it saw the NPC's skin from before the test.
The cure puts the skin into the outfits. The test now reads it there and compares it with the parents' skins, or without a usable parent with
human skin of any shade but 0. It also makes the skin in the `SimDescription` green first, as at a birth. The repaired test has not run yet.

Not forced: the unpaid bill, the leaf outfit and the alchemist's count.

Repro built, not yet run in game.
