# 6504. Fairy auras, wings and menu (aurafreewill, soothelevel, wingcolorseed, fairymenutest, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FairyAura.cs`, checks in `FairyAuraChecks.cs`. Each change has its
own switch, all ON. Swaps are installed, with original stubs, only when on at load. No tuning value changes.

| Switch | Tuning | Kind | Counters (would / fixed / errors) |
|---|---|---|---|
| `aurafreewill` | `kAuraFreeWill` | logic | 54070 / 54071 / 54072 |
| `soothelevel` | `kSootheLevel` | logic | 54073 / 54074 / 54075 |
| `wingcolorseed` | `kWingColorSeed` | logic | 54076 / 54077 / 54078 |
| `fairymenutest` | `kFairyMenuTest` | performance | 54079 / 54080 / 54081 |

54082-54099 are spare. All code claims are [verified, decompiled].

## aurafreewill

An aura finds Sims through a `ReactionBroadcaster`, which keeps only Sims that `CanReact(AutonomyLevel.One)`. The player's own Sims
fail that with Free Will off, so the aura does nothing for the household. The aura only adds and removes a moodlet and makes no Sim do
anything. Fix: the aura's broadcaster gets its own copy of the params with the level EA uses for "NPCs only". Asleep, busy and posture
tests stay. Difference from EA: with Free Will off, household Sims in range now get the aura moodlets.

282 of 309 shipped broadcasters ask for level One. Most are real reactions and stay.

## soothelevel

The Soothe moodlets read the fairy's level once, when they start, although projecting trains the skill. Fix: when her level gives
more, her moodlet and those of the Sims in her aura are raised with EA's `ChangeMoodValue`. A value is never lowered, so a stronger
fairy's aura keeps its effect.

The first game run had the new value on her own moodlet and one error: `new ArrayList(Keys)` always throws in the game's mscorlib
(`KeyCollection`'s `ICollection.CopyTo` casts the `object[]` to `TKey[]`), so the Sims in her aura kept theirs. The keys are copied one by
one now, and an exception's text is logged once per type. [verified: decompiled; not yet run in game again]

## wingcolorseed

`CASFairyData()` and `FutureDescendantService.FixupOccults` roll wings with `new Random()`, which is seeded from the clock. The members of
a descendant household are done one after the other in one loop, so they can get the same seed and the same rolls. Fix: these rolls use
one shared `Random`. A pregnancy passes its own `Random`, which makes the baby repeatable; that one is kept.

## fairymenutest

`SetWingColor` and `ProjectAura` build all their entries each time the menu of a Sim is collected (an enum walk, 11 definitions and 22
texts; three definitions), and every entry's Test then refuses a Sim that is no Fairy Queen or no fairy. Fix: that test first. The menu
is the same.

## Checked and not built

| Lead | Result |
|---|---|
| B5, fairy house without a guest limit | EA design. `kMaxOccupancy` is used (bed counts), and a limit would refuse a player's Get In. |
| B6, tricked / trapped / gift counters | Nothing reads them, so counting them changes nothing. |
| B6, tired idle while starving for moonlight | The roll exists, the idle does not: no animation or call to restore. |
| B6, `OnFadeOut` / `OnFadeIn` for wings | No callers, and whether wings stay visible in a fade is not known. Needs a look in game first. |
| C2, aura glow colour | Two effect calls per Aura Power update of a projecting fairy. The value changes nearly every time, so a skip would save almost nothing. |
| C3, dead alarm while starving for moonlight | One alarm per fairy per new moon. |
| C4, Queen's swarm restart | One stop and start per Queen every 30 sim minutes. |
| C5, aura broadcaster | General broadcaster cost, `bcastorder` (docs/3208) covers it. At most a few auras run. |
| C6, frolic motive sync | One small dictionary per loop pass of one pair of Sims. |

## Works with

- `fairyauraoverlap` (docs/3300) swaps the aura's exit callback, not these methods.
- `wingshapeinherit` changes `Genetics.InheritWings` too. Install `wingcolorseed` after it, so this wrapper stays outermost and still
  knows whose `Random` it is.

## With wingshapeinherit (docs/6402, #1649), corrected 2026-12-22

`wingshapeinherit` hands its own dice down to `Genetics.InheritWings` to see the mutation roll. `wingcolorseed` replaced them for descendants and so switched that fix off. It now changes the dice inside the wrapper
(`WingDice.cs`, the same file on both branches). Colour comes from one rule, shape from the other, in either order.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`: an aura's broadcaster level, a level-up
during a Soothe aura, 40 colour rolls with one seed, and the wing menu of a Sim that is no fairy. Off must read `verdict: BROKEN` with
`would` up, on `verdict: FIXED` with `fixed` up, errors 0. Listeners' moodlets and the descendant loop are not forced.

Repro built, not yet run in game.
