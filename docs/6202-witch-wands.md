# 6202. Witch wand, duel and jelly bean fixes (wandattemptkeep, dueltopic, fireplacewand, favwandkeep, beanluck, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WitchWands.cs`, checks in `WitchWandsChecks.cs`.
Each fix has its own switch, all default ON (EA bug fixes). A swap is installed only when its switch is on at load. No tuning
value changes and no player order is touched. They apply to all Sims (docs/1024). Code claims are [verified, decompiled].

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `wandattemptkeep` | `kWandAttemptKeep` | 51040 / 51041 / 51042 |
| `dueltopic` | `kDuelTopic` | 51043 / 51044 / 51045 |
| `fireplacewand` | `kFireplaceWand` | 51046 / 51047 / 51048 |
| `favwandkeep` | `kFavWandKeep` | 51049 / 51050 / 51051 |
| `beanluck` | `kBeanLuck` | 51052 / 51053 / 51054 |

51055-51059 are spare.

## wandattemptkeep

`MagicWand.AttemptToCastSpell.Cleanup` unparents the wand, moves it out of the world and forces it into the actor's inventory. It does
not test whether the Sim ever took it. EA runs `Cleanup` also for an action that is cancelled in the queue, cannot route, or finds the
wand in use. The wand then vanishes from its table into the inventory, or from the hand of the witch who is using it.

Fix: an attempt that did not take the wand runs only the base `Cleanup`. "Took" is noted when `RunFromInventory` starts, which `Run`
calls right after the pick-up. After a load in mid-attempt the wand itself tells: in the Sim's hand, or in no world and no inventory.

## dueltopic

The duel is offered through the topic `ChallengeToSpellcastingDuel`. Only `Sim.GrantMagicWand` adds it, in the same block that hands out a
first wand. Topics belong to the `Sim` object. A Sim rebuilt later (after a trip, or an NPC that comes back) already owns a wand, so
the block is skipped and the duel is never offered again. EA adds its "Witch Topic" on every setup, two lines away.

Fix: `OccultWitch.SetupInstantiatedSim` adds the duel topic too when it is missing, with EA's own age test (teen or older). One pass at
world load repairs saves. After a cure nothing has to be removed: `SocialTest` asks for a witch with a wand.

## fireplacewand

`Fireplace.LightFire` and `PutOutFireInteraction` call `MagicWand.PrepareForUse`, which takes the wand out of the inventory and sets
`IsCastingSpell`. `FinishUsing` runs only after the animation. A reset in between loses the wand, and `IsCastingSpell` stays on, so
`HasWand` says yes and every spell is offered and stops at once.

Fix: `Cleanup` calls `FinishUsing` when the wand is still out, as the spells' own `Cleanup` does.

## favwandkeep

`SpellcastingSkill.FavoriteWand` is a reference to one object. Export, import and travel merge carry only the two spell counters. After a
trip the field is empty or names a destroyed wand, and `GetWandToUse` takes the most expensive wand.

Fix: the kind of the favourite is noted when the skill is exported. When `GetWandToUse` finds no living favourite, the first wand of that
kind in her inventory becomes the favourite. A favourite that exists but is not in the inventory (in her hand, or put down) is left alone.

Limit: the note is kept in memory, so nothing new is written to a save. If the game is closed during a trip, before she used a wand
there, the favourite has to be set again.

## beanluck

`BuffFeelingLucky.ShouldAdd` and `BuffFeelingUnlucky.ShouldAdd` accept the moodlet only from a running interaction with
`IAllowLuckyBuff` / `IAllowUnluckyBuff` (or by trait). `JellyBeanBush.EatJellyBean` has only the first, `EatJellyBeanAutonomously` neither.
Both moodlets are in the bush's result lists, so the Sim cheers or winces and gets nothing.

Fix: both bean interactions count as allowed for both moodlets. EA's shared `Buff.ShouldAdd` test still applies.

## Siblings

- Forced into an inventory in `Cleanup`: `PutInInventory`, `EscapeDust`, `VRGoggles`, `MoodModifier`, `MeteorMagnet`, `SketchBook`,
  `KeystonePanel` and `SnakeCharmingBasket` use a flag. `AcademicTextBook` (cheat sheet) and `PlayCatchObject` add the object whenever it is
  in no inventory. A cancelled cheat sheet can so take a book from a table: open follow-up, it needs a check of who may use the book. Not changed.
- Wand taken out: `Wardrobe.UpgradeWardrobe` never takes it out of the inventory; every spell, the duel and the fetch jig clean up.
- No other skill keeps an object in a field that has to survive a trip.

## Repros

`<switch>-force` with queue `force-<switch>-1222` and agent step `<switch>_force`. `fireplacewand-force` needs a fireplace in the world.

Run r22-q4 (2026-12-22): `beanluck-force` took an NPC who was at work. The step now takes one who is in no rabbit hole, orders the bean once he is free, tells
EA's reason when it is refused, and waits up to 120 s until he is at it. Not run since.
