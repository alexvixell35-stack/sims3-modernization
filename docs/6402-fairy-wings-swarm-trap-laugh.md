# 6402. Fairy wings, swarm and trap laugh (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FairyWings.cs`, checks in `FairyWingsChecks.cs`. Each fix has
its own switch, all default ON (EA bug fixes). A swap is installed, with an original stub, only when its switch is on at load. No
tuning value changes. They apply to all Sims (docs/1024).

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `wingshapeinherit` | `kWingShapeInherit` | 53050 / 53051 / 53052 |
| `hoveralarmonce` | `kHoverAlarmOnce` | 53053 / 53054 / 53055 |
| `wingswhilehidden` | `kWingsWhileHidden` | 53056 / 53057 / 53058 |
| `traplaughlot` | `kTrapLaughLot` | 53059 / 53060 / 53061 |

53062-53079 are spare. Code claims are [verified, decompiled] unless marked.

## wingshapeinherit

EA picks each inherited look on its own: eye colour and hair colour each roll for a relative, a grandparent at a tuned chance, else a
parent. `Genetics.InheritWings` does the same for the wings, twice: one relative for the colour, a second one for the shape. But it
reads the wing data only once, from the first relative. The second pick is thrown away. A child of two fairies never mixes one
parent's colour with the other's shape; only the mutation gives something new.

Fix: the shape comes from a second pick. No odds are added:

- The pick is made by the game's own method, run a second time, so its rule and its grandparent chance apply.
- A mutation stays one roll for both features, as in EA's code. The second run cannot mutate.
- The second run has its own dice, seeded from the baby's mutation roll. The baby's other features get the same numbers as without the
  fix, and a reload gives the same baby.

EA's two grandparent chances are crossed: the one named for the shape drives the colour. Both ship with the same value, so this
changes nothing. With this fix the shape uses the one named for it.

`FutureDescendantService` calls the same method, so future descendants are covered.

## hoveralarmonce

A Fairy Queen or King has a swarm effect with a 30-minute alarm that is saved. `AddHoveringFairies` overwrites the alarm's handle.
`FairyPester.Cleanup` calls it through `ShowHumanAndHideTrueForm` whenever the show event has not run, also when the social ended
before the fairy vanished and the swarm is still on. The old alarm can then never be removed. Each such Pester adds one, for the
Sim's life.

Fix: EA's `RemoveHoveringFairies` runs first, as it does in `GrantWings`. The other callers (`GrantWings`, the reward in `HudModel`, the
show event after a hide) already have no alarm at that point.

Extra alarms already in a save stay. They only restart the swarm effect.

## wingswhilehidden

Inside a fairy house the fairy is hidden and her wings are stopped. Pick New Wings and the wing colour menu test only for the
pool, and `GrantWings` starts a new effect at once. On a load, `FixUpOccult` starts the saved wings too. The wings, and a Queen's swarm,
then show at the house [the look is inferred from the code].

Fix: the new effect is made with the new type and colour but stopped. `ShowHumanAndHideTrueForm` starts it on the way out. After a
load, the fairies inside a house are handled once, under the loading screen. A true-form prop left by a reset does not count as
hidden, because that Sim is visible.

The player can still pick wings inside the house.

## traplaughlot

`BoobyTrapComponent.OnTrapTriggered` lets a fairy laugh when her room id and the victim's are the same. Outdoors is room 0 on every lot,
and small indoor ids repeat. A fairy outside anywhere in town stops what she does, a player's order too, and laughs at nobody.

Fix: with the same room id on another lot, everything else of the trap happens, without the laugh.

Sibling, not fixed: `SeePetVomitFeedbackFunction` compares only room ids too, so a pet that vomits indoors on another lot can count as
seen.

## Works with

- `wingsnull` in `OccultGuards.cs` (#1187) swaps `ShowHumanAndHideTrueForm`, a caller of `AddHoveringFairies`. No shared method.
- `genetics-1214` (#1131) calls `InheritWings` for its own babies and gets this fix.
- The core mod in the test install changes `InheritWings` (an adoption test). The fix runs the installed method, so that stays.

## With wingcolorseed (docs/6504, #1654), corrected 2026-12-22

Both fixes swap `Genetics.InheritWings`. With this one outside, `wingcolorseed` replaced the dice that `wingshapeinherit` hands down for descendants; the mutation roll was never seen, and the shape was not
picked a second time. The dice are now a small class in a file that is the same on both branches (`WingDice.cs`), and `wingcolorseed` changes the dice inside it. Colour comes from one rule, shape from the other, in either order.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | What it does |
|---|---|
| `wingshapeinherit-force` | two NPC fairies with different wings, 200 calls of EA's method, counts babies that mix |
| `hoveralarmonce-force` | an NPC Queen gets the swarm twice, reads the first alarm |
| `wingswhilehidden-force` | an NPC fairy in the true form gets new wings, reads whether the effect runs |
| `traplaughlot-force` | an NPC fairy's trap goes off with a victim on another lot; the counters tell whether the laugh ran |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes everything back. The load
path of `wingswhilehidden` needs a save with a fairy inside a house.

Repro built, not yet run in game.
