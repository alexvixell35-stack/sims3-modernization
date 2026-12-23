# 6300. Witch and spell fixes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WitchSpells.cs`, checks in `WitchSpellsChecks.cs`.
Each fix has its own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value
changes. They apply to all Sims (docs/1024). All code claims below are [verified, decompiled].

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `toadbackfire` | `kToadBackfire` | on | 52000 / 52001 / 52002 |
| `freezezombiesocial` | `kFreezeZombieSocial` | on | 52003 / 52004 / 52005 |
| `convertfishkeep` | `kConvertFishKeep` | on | 52006 / 52007 / 52008 |
| `restorelot` | `kRestoreLot` | on | 52009 / 52010 / 52011 |
| `motivecharmoccult` | `kMotiveCharmOccult` | on | 52012 / 52013 / 52014 |
| `sunlightmagic` | `kSunlightMagic` | on | 52015 / 52016 / 52017 |
| `unbreakablespell` | `kUnbreakableSpell` | on | 52018 / 52019 / 52020 |
| `plaguegohomehh` | `kPlagueGoHomeHh` | on | 52021 / 52022 / 52023 |
| `applequality` | `kAppleQualityStep` | on | 52024 / 52025 / 52026 |
| `trashpileleak` | `kTrashPileLeak` | on | 52027 / 52028 / 52029 |
| `hauntrepick` | `kHauntRepick` | on | 52030 / 52031 / 52032 |

52033-52039 are spare. Unless noted, the code is in `MagicWand.cs`.

## toadbackfire

`CastToadify` adds Toad Sim to the caster on a critical failure. `BuffToadSim.ShouldAdd` refuses every Sim with an occult, and
a caster is always a witch, so the backfire only cost Fun. Fix: the buff is allowed for the caster of that failed cast when Witch
is her only occult. EA's own `BuffTransformation.ShouldAdd` still decides (pregnancy, age change, a pending outfit). Everyone else
stays immune. Sunlight Charm and a kiss cure it as usual.

## freezezombiesocial

`BuffFrozenSolid.FreezeSim` always counts one socials block. `BreakOutSim` gives it back only when the Sim is no zombie. The block
is a counter. It also leaves `ShowSocialsOnSim` off. Nothing gives either back later, so after the cure the Sim cannot be talked to until it is
rebuilt. Fix: a thawed zombie gets both back, and is as open as a zombie that was never frozen. (Corrected 2026-12-22: the first version gave back
the counter only, so `SocialInteractionA`'s test would still have refused the cured Sim.)

## convertfishkeep

`CastConvert.Run` creates a fishbowl out of world, removes the fish from the inventory and runs `PutDown` on the bowl. If that
fails (no spot, no route, a cancel), the fish is lost and the bowl stays in the save out of world. Fix: when the bowl was never put
down, the fish goes back and the bowl is destroyed. When it was put down, the old fish object, which nothing holds any more, is
destroyed.

## restorelot

`CastRestoration` refuses a click on the world lot, but then walks to any point within `kRoutingDistance` (2 m) of the click, and
both results use `Actor.LotCurrent`. A click near the edge can restore or break the street or the neighbour's lot. Fix: before the
walk, the aim moves inward until EA's whole circle is on the clicked lot. It moves by the smallest step that is enough, at most two
radii. If no such point exists, EA's aim is used. Clicks away from an edge are unchanged.

## motivecharmoccult

EA swaps the motive only for vampires (Hunger to VampireThirst). Other cases set a motive that is disabled or missing, so the spell
costs magic and does nothing:

| Target | EA sets | Real motive |
|---|---|---|
| Mermaid, teen or older | Hygiene | `MermaidDermalHydration` |
| Alien, teen or older | Energy | `AlienBrainPower` |
| Teen vampire | VampireThirst | Hunger (thirst starts at young adult) |
| Caster with one of these occults, on a curse backfire | as clicked | as above |

Fix: EA's code runs with the motive that the panel shows (`HudModel`). A curse on an alien still makes the Sim pass out. A curse
on thirst or hydration stops at `kMotiveCurseLevel` (-90), as EA does for Hunger. At -100 thirst kills and hydration makes the
mermaid collapse. The menu name is unchanged, so a teen vampire still reads "Thirst Charm".

## sunlightmagic

`BuffBathedInSunlight.OnAddition` adds `kMotiveBoost` (tuned 10) to every motive. For `MagicFatigue`, -100 is full magic and +100
is none, so the charm took magic away. Fix: the boost is subtracted from that motive.

## unbreakablespell

Normal wear (`UpdateBreakage`) and Ice Blast on plumbing both respect the Unbreakable upgrade. The Restoration and Upgrade backfires
call `BreakObject`, which does not test it. EA's intent is clear from its own two tests, one of them for a spell. Fix: those two
backfires skip objects with the upgrade.

## plaguegohomehh

`BuffSickAndTired.DisgustSims` sends 40 % of the Sims near a plagued one home, the player's Sims included. The Pestilence Plague's
coughing fit uses the same callback. Fix: the player's Sims keep the disgust, the moodlets and the reaction, but are not sent home.
Other Sims still go.

## applequality

EA's quality table and ranges are 0-based: the tuning comments say so and list Horrifying first. `Quality.Horrifying` is 1, and the
code casts the index directly, so every apple is one step worse than the table (a "success" can be Bad). Fix: the same weights,
range and skill modifier, plus one step.

## trashpileleak

Restoration's backfire creates up to `kTrashPilesCreatedOnEpicFail` (12) piles at random spots. The first one without a free place
stays in the save out of world and ends the loop. Fix: it is destroyed and the remaining piles are still tried.

## hauntrepick

`BuffInstanceHaunted.FindUrnstone` keeps the first grave for the whole curse (48 h). If the grave is gone or its Sim was brought
back, every later alarm does nothing. Fix: the curse chooses again when the grave is destroyed or empty, or its Sim lives or is a
playable ghost. A ghost that is only out at the moment keeps its curse, as in EA's code.

## Checked and not built

| Lead | Result |
|---|---|
| Convert fails when the result is too valuable or a fish has no surface | Deliberate. `Run` sets the failure explicitly for both, from a tuned value cap per level, while the same code re-rolls results it does not want (space rocks). A re-roll would change EA's difficulty curve. |
| Imminent Nemesis fires only with Sims the target could romance | Looks deliberate. The test also keeps children, teens with adults and relatives out of a forced fight and a forced Enemy status. |

## Follow-ups (same shapes, not built)

- Fills that ignore swapped motives: `BuffPowerNap.OnRemoval` (all six needs), the genie's Clean Sim and the purple Mood Lamp
  (Hygiene on a mermaid).
- `BreakObject` without the Unbreakable test: evil gnomes, meteors, ghost hunter jobs, flooding, dumpster, daycare. EA may want a
  meteor to break anything.
- `CaughtSituation` disables socials and has no enable in the same file.

## Works with

- `outfitwaitcap` (#1180) caps EA's wait for the toad outfit, which the caster now also uses.
- `buffanimstale` (#1201), `spellchance` (#1247), `spelltargetend` (docs/590): other methods or other cases; the swaps chain.
- `UnloadDesim.cs` swaps the same `Sim.MakeSimGoHome` overload; the swaps chain.
- A fill of all needs that empties magic is a separate fix (`magicideal`). `sunlightmagic` does not depend on it.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`
(`ForceWitchSpellsHandlers.cs`). Each calls EA's own method on an NPC set up for the test. Off must read `verdict: BROKEN` with
`would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes every test change back.

`plaguegohomehh` is judged by its counters: `would` counts EA's go-home call for the active Sim, `fixed` the skipped one.
`trashpileleak` has no forced repro (`fix-repro-check` EXEMPT): the spots are random and one pile must fail while others fit.

Repro built, not yet run in game.

Load of 2026-12-22: `toadbackfire`, `motivecharmoccult`, `sunlightmagic`, `plaguegohomehh`, `applequality` and `hauntrepick` BROKEN off, FIXED on.
No verdict for four, after which their steps were corrected (not run since):
- `restorelot`: the fix moved the aim by 1.4 m, which is right. The step measured EA's circle with the 2 m of the code; the shipped tuning says 1 m.
- `freezezombiesocial`: the thaw saw no zombie, because the bare flag had gone in the 8 s before. The step sets it again at the thaw. The fix had a real
  gap too, see above.
- `unbreakablespell`: the hook counted the break of the Unbreakable sink (would 1), but 12 s later the sink was whole. What repaired it is not known. In
  the code nothing stops that break. The step now looks in every tick of the spell.
  Run of 2026-12-23 (r22-snfix2): off arm BROKEN (broken True, would 1). The on arm has no verdict: the step waited 33 s and the NPC was not on the
  object's lot, so the spell was not cast. The log does not say where he was. The step now takes the same NPC, lot and spot in both arms, resets him,
  places him and waits, up to 8 times, and names the place and what he does when it fails (`setup: ...`, no verdict). Not run in this form yet.
- `convertfishkeep`: EA's code still ran after 8 s. The repro now polls for its end.
  Two more faults, found in the code [verified, decompiled]: `Inventory.TryToAdd` destroys an ordinary item that is given to an NPC and still says yes. The
  step gave its NPC the fish that way, so the spell was cast on a destroyed fish. The fix gave the fish back that way too: right for the player's Sims, but
  an NPC's fish was destroyed and counted as fixed. Both use `TryToAddTemporary` now, and "fixed" counts only when the fish is still there.
