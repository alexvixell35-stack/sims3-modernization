# 2202: missing localization keys, `lockeyremap`

2026-12-19. Static: decompiled EA 1.67 code plus the English string tables of every installed pack (base, EP1-EP11,
SP1-SP9). Built, default off, not yet run in game.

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

For these eleven, EA's text for the same message is in the tables under another key (the code was moved or copied from
there and the key path was not updated). The entry name stays the same; only the path differs.

| asked key (no text) | key with EA's text | where | what the player sees today |
|---|---|---|---|
| `Gameplay/Excel/AlchemyRecipes/AlchemyRecipes:NoSimBots`, `:IsPregnant`, `:NotOnVacation`, `:RecentlyConsumed`, `:IsTooYoung` | `Gameplay/Objects/HobbiesSkills/ChemistryLab:` same names | `AlchemyConsumptionTestFunctions.CanUse*` (EP7 potions) | empty greyed-out tooltip on a potion a Sim cannot drink |
| `.../VideoGameSystem/PlayVideoGameSystem:NotNerdyEnough` | `.../TV/PlayVideoGameSystemOnTV:NotNerdyEnough` | `VideoGameSystemBase` (FIFA without Nerd influence) | empty tooltip |
| `Gameplay/Objects/RabbitHoles/ServoBotArena:PracticeInteractionName` | `.../Stadium:PracticeInteractionName` | `ServoBotArena.WorkInRabbitHoleName` (pro athlete) | empty menu name |
| `Gameplay/Objects/TimePortal:Place` | `Gameplay/Objects/Miscellaneous/TimePortal:Place` | `TimePortal.PlaceInteractionName` | empty menu name |
| `Gameplay/Socializing/LongTermRelationship:GaveUpBFF` | `Gameplay/Socializing/SocialCallback:GaveUpBFF` | `LongTermRelationship` (a Sim drops a BFF) | empty notice |
| `Gameplay/ActorSystems/OccultPlantSim:AdoptPlantSimNameTitle`, `:AdoptPlantSimNamePrompt` | `.../HarvestPlant/HarvestPlantSim:` same names | `OccultPlantSim.AdoptPlantSim` name dialog | empty title and prompt |

Fix: a hook on `Localization.GetLocalizeSpeciesString(ref entryKey, ...)`, which every `LocalizeString` overload calls
first and whose `entryKey` the caller then uses. A listed key with no text is swapped for its sibling when the sibling
has text; a key that has text (a strings mod added it) is kept. Text only: no Sim, household or save data, so no `hh`
variant. Installed only when the package turns `kLocKeyRemap` on (from `ApplyTuned`), so the default package has no hook.
Counters 11800 swapped, 11801 kept, 11802 errors. Offline rule check: `tools/selftest/lockeyremap`.

## 3. Left out of the fix

Siblings that exist but carry other wording were not used: `AlchemyRecipes:NoPlumBots` (the ChemistryLab text names
the lab, not the potion), `OccultPlantSim:SimBotNotAdopted` (the InventionWorkbench text is the SimBot's), the
EquestrianCenter tooltips copied from Stadium (the delegates are never used there), `RewardsManager:JustSkillMulitiplier`
(the right spelling `JustSkillMultiplier` exists, but its English text is broken: two templates run together).
Keys with no text anywhere need new strings and are listed in the data-strings leads of 2026-12-19, for example the
PlantSim adoption question itself (`OccultPlantSim:AdoptAPlantSim`, `:AdoptPlantSimYes`, `:AdoptPlantSimNo`).
`Gameplay/Careers/LawEnforcement/BuildCaseTone:BuildCaseSuccessText` holds the failure text, and both branches of the
build-case result show it; the success text is in no table, so that needs a new string too.
