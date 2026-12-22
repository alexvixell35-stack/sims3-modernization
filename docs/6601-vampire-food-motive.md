# 6601. The vampire's food motive (vampthirstchecks, vampmotivefill, teenstarvedeath, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/VampMotives.cs`, checks in `VampMotivesChecks.cs`. Each fix has
its own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes and no player
order is touched. They apply to all Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `vampthirstchecks` | `kVampThirstChecks` | on | 55020 / 55021 / 55022 |
| `vampmotivefill` | `kVampMotiveFill` | on | 55023 / 55024 / 55025 |
| `teenstarvedeath` | `kTeenStarveDeath` | on | 55026 / 55027 / 55028 |

55029-55039 are spare. All code claims below are [verified, decompiled and shipped motive data].

A vampire that is young adult or older has the `VampireThirst` motive and no `Hunger` motive. Its moodlets are Thirsty, Very Thirsty
and Madly Thirsty, never Hungry, Very Hungry or Starving. A vampire child or teen has `Hunger`. Many places know only one half.

## vampthirstchecks

| Place | EA | With the fix |
|---|---|---|
| Jail (`PoliceStation.GoToJail.LoopDel`) | Feeds a Starving inmate, with a plasma branch for vampires that can never run | A Madly Thirsty vampire gets its plasma and Nauseous "from jail plasma" |
| After cooking one serving (`ServingContainerSingle`) | A hungry Sim eats, a thirsty vampire puts its plasma meal down | It eats, vampire food only |
| After cooking a group meal (`ServingContainerGroup`) | A hungry Sim takes a serving, a thirsty vampire does not | It does, vampire food only |
| Mood colour of the portrait and the skewer (`MoodManager.GetMotiveSingleColor`) | Never shows thirst | Madly Thirsty as Starving, Very Thirsty as Very Hungry |
| Going home when idle (`Lot.SelectableSimsCanGoHomeAutonomously`) | Reads `Hunger`, which is 0 for a vampire | Reads thirst, with EA's threshold and EA's wait since the last order |

## vampmotivefill

`Motives.SetMax`, `ForceSetMax` and `SetValue` do nothing when the Sim has no such motive.

- `SetMax(Hunger)` on a Sim that lives on thirst fills thirst. This covers Power Nap, the Medical career's experimental drugs and the
  Teppanyaki grill, which has a branch for vampires only that fills Hunger.
- `ForceSetMax(Hunger)` does the same for NPCs. EA uses it to top up paparazzi, vaccination and emergency crowds. It is limited to
  NPCs because its one other caller is Pemmican, which is no vampire food.
- An NPC guest starts a visit with its thirst at EA's 100, as other guests start with Hunger.
- A vampire child or teen gets EA's share of hunger from a serving eaten at a picnic. EA leaves out every vampire there.

## teenstarvedeath

The Hunger motive's failure asks for `DeathType.Thirst` for any vampire. The branch above it in the same method tests the age. A vampire
teen has only Hunger, so it gets the wrong tombstone and ghost, and EA then writes to a thirst motive the teen does not have. Fix:
`Sim.Kill` changes Thirst to Starve for a vampire that is not young adult or older and whose Hunger is at its minimum.

## Other occults whose food motive is replaced

| Occult | Result |
|---|---|
| Plumbot | Hunger is removed and there is no food motive. The hunger tests are rightly false. |
| PlantSim | Hunger stays, held at 100. No case. |
| SimBot, mummy, genie, witch, fairy, werewolf, mermaid, alien | They keep Hunger. No case. |

## Hunger tests that were checked and left alone

| Place | Why |
|---|---|
| `Motives.StressInteractionTest`, `FunInteractionTest` and the motive failure reaction | They grey out or end actions, player orders included. A thirst case would block orders that EA allows today, and nothing shows that EA wanted it. |
| `GoHome.Test` | Its hunger test only skips the wait that `SelectableSimsCanGoHomeAutonomously` now answers. |
| `Fridge_EatLeftovers`, `FoodMenuInteractionDefinition` | They let a very hungry Sim help itself although a butler is there. A butler serves no plasma, and the effect is small. |
| `GroupingSituation.GetLeavingHappiness` | A vampire counts as fed when it leaves a group. It changes only the mood it leaves in. |
| Pizza box, picnic basket, toy oven, resort buffet, dried food | No vampire food. |
| Babysitter, punishment, children's sleep, prom, field trip | Children and teens, who have Hunger. |
| Restaurant fill | Already planned with the cooking fixes. |

## Works with

- `travelbuffsideeffects` (`BuffFix.cs`) swaps `BuffPowerNap.OnRemoval`; this fix works one level lower, in `Motives.SetMax`.
- `motivetrigflip` changes when motive moodlets start, not who reads them.
- `restaurantcompanionmeal` and the cooking fixes share no method with this file.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`, on an NPC made a vampire for the
test:

| Repro | What it does | Off | On |
|---|---|---|---|
| `vampthirstchecks-force` | Madly Thirsty: asks for the mood colour; one pass of the jail loop if the world has a police station | no colour, thirst stays | colour, thirst full |
| `vampmotivefill-force` | thirst at -50, then `Motives.SetMax(Hunger)` | -50 | full |
| `teenstarvedeath-force` | an NPC teen with empty Hunger, then `Sim.Kill(Thirst)` where `CanBeKilled` is false, so nobody dies | Thirst asked for | Starve |

The two cooking sites, the idle trip home, the guest and the picnic serving are not forced. Their counters show them in normal play.

Repro built, not yet run in game.
