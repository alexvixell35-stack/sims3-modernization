# 2020: occult Sims as far Sims (clouding item 4, `kFarSimOccult`)

2026-12-13. Read from the decompiled game code, compiled, selftested. **NOT RUN in the game.** The switch `farsimoccult` is default off; the type mask `kFarSimOccultTypes` defaults to 0x80000605 since 2026-12-16 (Mummy, Vampire, Witch, PlantSim, aliens), so those types go far by default (�3).

Tags: [verified] = read in the decompiled code or measured; [inferred] = follows from what was read, not seen running;
[unknown] = not read far enough or only a game run can tell.

## 1. Question

Far-Sim must-fix M5 (`docs/handoff/far-search-1212.md`, `FarSimWho.cs`): no occult and no alien goes far until a repro shows
that its round trip is whole. The round trip of tier T4 (`FarSimT4.cs`): the Sim object is destroyed, EA's `Sim.Placeholder`
stands in, EA's `Placeholder.Rematerialize` (`SimDescription.Instantiate`) builds a new Sim. This doc lists what each occult
type keeps and loses on that trip, and adds the code that can prove it per type: a per-type mask and an in-game digest check.

## 2. What EA does

- EA sends every homed NPC through the same placeholder trip when it ages up (`AgeUp` -> `AgeUpNpcSituation` ->
  `Sim.Placeholder.CreatePlaceholder` / `RunRematerialize`), with no occult exclusion [verified]. So EA trusts the trip for
  occults across an age change. A far hold is longer (hours to days of game time), which is the part EA never runs.
- The occult state object (`OccultManager`, one `OccultBaseClass` per type) hangs on the `SimDescription` and is persisted
  [verified]. It is not touched by `Sim.Destroy`.
- `SimDescription.Instantiate` calls `OccultManager.SetupForInstantiatedSim`: per type `FixUpOccult` (takes the new Sim as
  owner) then `SetupInstantiatedSim` (which starts with `SetupSimHandlers`) [verified]. `Motives.CreateMotives` calls
  `OccultManager.CreateMotives` [verified].
- Every rebuilt Sim, occult or not, gets new motives, a new moodlet list and a new inventory: T4 carries none of them (only
  the timed moodlets with `farsimbuffs`, FarBuff.cs) [verified for motives and moodlets in our code; inventory inferred].
- While a Sim is held, each occult class still points at the destroyed Sim (`mOwningSim`) until the next `FixUpOccult`
  [verified]. The moon-rise listeners of werewolf and fairy are global (`EventTracker`), so they can fire in that window; the
  core patch B103 (`B103OwnerLive`) already drops a destroyed owner there [verified that the guard exists; its cover of
  every callback is unknown].

### Per type

Bit = the `OccultTypes` value [verified by reflection on UI.dll]. "Elsewhere" = refused by another far rule today.

| Type (bit) | Kept on the description | Lost with the Sim object | Built again by EA | Elsewhere | Proposal |
|---|---|---|---|---|---|
| Vampire (4) | type, favorite food, lists of Sims drunk from / turned / mind-read, hunted Sim [verified] | thirst value, night-benefit state, sunset / sunrise alarms, reaction broadcaster, skin override [verified] | thirst motive created and set to max, hunger removed, fatigue off, alarms, broadcaster, override, night benefits when it is night [verified] | no | allow after one green run [inferred]: the only change is a full thirst bar |
| Werewolf (64) | type, converted count, voice pitch, supernatural outfits [verified] | transform moodlet and the transformed state, full-moon and sunrise alarms [verified] | override, alarms, moon listener [verified]. A Sim destroyed while transformed: outfit and state after the rebuild [unknown] | timed-moodlet rule when transformed [inferred] | refuse until run [unknown] |
| Fairy (256) | type, trick / gift / bloom counts, wing data (`CASFairyData`) [verified] | aura motive value, running aura moodlet, wing effect object, true-form object, alarms [verified] | aura motive at max, moonlight moodlet by the clock, alarms. Wings: `FixUpOccult` restarts the old effect when the field is still set and makes new wings only when it is null [verified]; whether the old effect shows on the new Sim [unknown] | no | refuse until run [unknown]: wings |
| Witch (512) | type [verified] | magic motive value, wand and broom in the inventory [verified] | wand and broom granted again (forced), magic motive at its minimum (= rested) [verified] | no | allow after one green run [inferred] |
| Genie (32) | type, lamp, summoner, old skin tone [verified] | magic points (a new point system on every instantiate) [verified] | point system at max [verified] | a lamp genie is a service Sim (FService) [inferred]; a freed one is a resident, not refused [verified: no genie rule in the far code] | refuse [inferred]: lamp link not read |
| Mummy (1) | type [verified] | walk style, broadcaster, route callback [verified] | all three [verified] | tomb mummies have no home (FNoHome) [inferred] | allow after one green run [inferred] |
| SimBot (Frankenstein, 2) | type [verified] | short-out state [inferred] | handlers, motives [verified that the hooks exist, bodies not read] | no | refuse until run [unknown] |
| PlantSim (1024) | type, old hair / skin colours, uniform index [verified] | motive values [verified] | bladder and hunger off, topic [verified] | no | allow after one green run [inferred] |
| Mermaid (2048) | type, tail flag, reacted Sims [verified] | hydration value, dehydration alarm [verified: alarm field, value inferred] | motives, broadcaster on demand [verified] | no | refuse until run [unknown]: tail outfit and the dive-deficiency alarm |
| Imaginary friend (8) | type, owner id, doll id, real flag, pattern [verified] | antenna effect, listeners [verified] | handlers [verified]; the doll link [unknown] | a doll-form friend is not a homed resident [inferred] | refuse [unknown] |
| Robot (4096) | type, shutdown flag [verified] | trait chips: `Sim.Dispose` destroys every installed chip [verified, FarSimT4.cs] | not the chips | refused by age rule (`IsEP11Bot`) [verified] | refuse, always |
| Unicorn (16) | - | - | - | not human (FNotHuman) [verified] | refuse, always |
| Time traveler (8192) | type [verified] | [unknown] | handlers, motives [verified that the hooks exist] | usually a service Sim [inferred] | refuse [unknown] |
| Ghost (128) | no occult class; death type on the description [verified] | - | - | FDying (`IsGhost`) [verified] | refuse, always |
| Zombie (no bit) | `IsZombie` flag, set and cleared only by the zombie moodlets [verified] | the moodlet itself; the timed one is a timed moodlet, the permanent one is not [verified] | nothing puts the permanent moodlet back, so the flag would stay set with no moodlet [inferred] | timed one: timed-moodlet rule [inferred]; permanent one: none | not covered by the mask: see §5 |
| Alien (bit 2147483648, ours) | alien DNA share [verified] | brain-power motive value [verified] | brain-power motive [verified] | no | allow after one green run [inferred] |

## 3. Switch and mask

- `farsimoccult` (`Instantiator.kFarSimOccult`, default False): ON = every occult type and aliens may go far, as before.
- `Instantiator.kFarSimOccultTypes` (uint, default 0x80000605 since 2026-12-16 = Mummy, Vampire, Witch, PlantSim and aliens, the "allow after one green run" rows, so the first runs test them; was 0): with the switch OFF, the types that may go far. Bit = the
  `OccultTypes` value of §2; aliens are bit 2147483648 (`FarSimWhoCore.kAlienBit`). A Sim passes only when every one of its
  types is in the mask (a hybrid needs all its bits; an alien vampire needs both). 0 = none = today's behaviour.
  Example: vampires and witches = 4 + 512 = 516.
- A Sim whose occult manager cannot be read is refused in every setting (unchanged).
- Rule: `FarSimWhoCore.OccultOk`, selftest `tools/selftest/farsimsearch` (cases for mask, hybrid, alien bit; 9 mutants).
- `cloudedborn farstate` second line now ends with `occult-mask=0x..`.

## 4. The check

`Ts3Fixes.Fixes.FarOccultCheck(op)` (`FarOccultCheck.cs`), test only, no counter. It throws on WRONG, as `FarSimT4Check`.

| op | does |
|---|---|
| `census` | counts NPCs that pass every far rule but the occult one, per type combination; never throws on a count |
| `arm` / `arm Vampire` / `arm Alien` | forced go-far (FarSimCorrect.cs `FscForce`, the real path) of the lowest-id such NPC, of that type when named; records the digest |
| `held` | throws unless that Sim is a T4 placeholder with no Sim object |
| `wake` | camera to its home lot (approach wake) |
| `compare` | digest of the rebuilt Sim; lists every difference |

Digest. Hard (a difference is WRONG): occult types, alien DNA, zombie flag, favorite food, supernatural data class, visible
trait count, outfit count per category, every plain field of each occult class (numbers, flags, names, list sizes, read by
reflection), which of the occult motives exist (Hunger, VampireThirst, AuraPower, MagicFatigue, AlienBrainPower,
TraitLycanthropyHuman). Soft (listed only): motive values, moodlets, inventory size, outfit worn, and the vampire's
night-benefit flag (it follows the clock). Soft rows are what any rebuilt Sim gets new (§2); read them in the result line.

Repro `farsim-occult-roundtrip` (save `Baseline-BP`, switches `farsimoccult`): the steps of `farsim-fs16-placeholder`, with
census before the forced go-far, `arm` after it, then demote, `held`, `wake`, `compare`. Hollow (N/A) when no occult NPC is
far-eligible or the Sim was held again before the compare. To prove one type, change the arm step to `arm <Type>`.

## 5. Open

- Not run. The first run decides the "allow after one green run" rows; a type is proven only by a run whose `arm` line names it.
- Not in the digest: effects (fairy wings), the skin override, alarms and listeners. A whole digest does not prove them; fairy
  needs a look at the rebuilt Sim.
- Permanent zombies are not an occult type, so neither the switch nor the mask sees them, with farsimoccult off too. With
  `farsimbuffs` off any timed moodlet keeps the Sim near; whether a permanent zombie is taken today was not checked [unknown].
- The stale `mOwningSim` window during a long hold (§2) is covered for moon rise by B103 only [verified]; other paths into
  an occult class of a held Sim (a household vampire's hunt target, an imaginary friend's owner) were not read [unknown].
