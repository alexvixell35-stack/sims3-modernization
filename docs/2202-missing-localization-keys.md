# 2202: missing localization keys, `lockeyremap`

2026-12-19. Static: decompiled EA 1.67 code plus the English string tables of every installed pack (base, EP1-EP11,
SP1-SP9). Built, default on, not yet run in game with hooks that go in.

## 1. How the keys were checked

Every literal key EA's code asks for was collected: `Localization.LocalizeString("Path:Name", ...)` and the class
helpers `LocalizeString(name)` that put a constant prefix (`sLocalizationKey`, or an inlined `"Path:"`) in front, with
the prefix taken from the innermost class that has the helper. Keys built at run time were skipped. Each key was hashed
the way the string tables are keyed (FNV-64 of the lower-cased key) and looked up in the English (language byte 0x00)
STBL resources (type 0x220557DA) of every package of the install. About 11,500 lookups resolve; a few hundred keys have
no English text anywhere. Most of those are store objects (strings ship with the store item), debug names, or keys a
tool resolved to the wrong prefix; the ones left were read at their call sites.

`Localization.LocalizeString` with a missing key returns an empty string, so the player sees a blank tooltip, notice,
menu entry or dialog line.

## 2. `lockeyremap`: keys whose text exists under a sibling key

For these two, EA's text for the same message is in the tables under another key (the code was moved or copied from
there and the key path was not updated). The entry name stays the same; only the path differs.

| asked key (no text) | key with EA's text | where | what the player sees today |
|---|---|---|---|
| `Gameplay/Socializing/LongTermRelationship:GaveUpBFF` | `Gameplay/Socializing/SocialCallback:GaveUpBFF` | `LongTermRelationship.FindAndRemoveBFF` (a Sim drops a BFF) | empty notice |
| `.../VideoGameSystem/PlayVideoGameSystem:NotNerdyEnough` | `.../TV/PlayVideoGameSystemOnTV:NotNerdyEnough` | `VideoGameSystemBase.PlayVideoGameSystem` (FIFA or SSX without Nerd influence) | empty tooltip |

Fix: both classes ask through a private `LocalizeString(name, ...)` of their own that puts the path in front; the hooks
sit on those two methods. A listed key with no text is swapped for its sibling when the sibling has text; a key that
has text (a strings mod added it) is kept. Text only: no Sim, household or save data, so no `hh` variant. The hooks go in
from `Apply`; the switch `kLocKeyRemap` (default on) is read at each call. Counters 11800 swapped, 11801 kept, 11802
errors, 16250 would (switch off). Offline rule check: `tools/selftest/lockeyremap`.

Until 2026-12-23 the hook was on `Localization.GetLocalizeSpeciesString`, which the game compiles before ts3fixes loads:
the hook was refused in every load that logged it, so the switch did nothing.

## 2b. Nine keys listed before that no running EA code shows

They also have no text and a sibling with text, but swapping them changes nothing a player sees, so they were taken out:

- `AlchemyRecipes:NoSimBots`, `:IsPregnant`, `:NotOnVacation`, `:RecentlyConsumed`, `:IsTooYoung`:
  `AlchemyRecipe.CanSimConsumeAlchemyRecipe` calls the test by reflection and never copies the tooltip back out of the
  argument array, and its callers use overloads that drop it. A potion a Sim cannot drink shows EA's general
  `CanNotDrinkThisPotion` tooltip, not an empty one.
- `ServoBotArena:PracticeInteractionName`: asked only for a Sim in the Athletic career who works at the arena, and the
  arena registers only the Bot Arena career.
- `Gameplay/Objects/TimePortal:Place`: nothing reads `TimePortal.PlaceInteractionName`.
- `OccultPlantSim:AdoptPlantSimNameTitle`, `:AdoptPlantSimNamePrompt`: nothing calls `OccultPlantSim.AdoptPlantSim`.

## 3. Left out of the fix

Siblings that exist but carry other wording were not used: `AlchemyRecipes:NoPlumBots` (the ChemistryLab text names
the lab, not the potion), `OccultPlantSim:SimBotNotAdopted` (the InventionWorkbench text is the SimBot's), the
EquestrianCenter tooltips copied from Stadium (the delegates are never used there), `RewardsManager:JustSkillMulitiplier`
(the right spelling `JustSkillMultiplier` exists, but its English text is broken: two templates run together).
Keys with no text anywhere need new strings and are listed in the data-strings leads of 2026-12-19, for example the
PlantSim adoption question itself (`OccultPlantSim:AdoptAPlantSim`, `:AdoptPlantSimYes`, `:AdoptPlantSimNo`).
`Gameplay/Careers/LawEnforcement/BuildCaseTone:BuildCaseSuccessText` holds the failure text, and both branches of the
build-case result show it; the success text is in no table, so that needs a new string too.
