# 2084: graduations that never come, and gift parcels called "Omni Plant"

Switches `gradrestart` (`kGradRestart`) and `parcelname` (`kParcelName`), both default on. Files `GradRestart.cs`, `ParcelName.cs`.

## gradrestart

Report: a teen becomes a young adult on Saturday, and on Monday evening there was no graduation: no notice, no ceremony, no diploma.

What should happen [verified, decompiled]: the night after the birthday `AgingManager.DayPassedCallback` (0:06, `kDaysBeforeGraduation` 1) calls `School.GraduateSim`; the notice comes at 6:30 and the Sims are sent to City Hall at 10:30 (`kHourToHoldGraduation`). EA holds this back while another teen of the played household has a birthday within two days (`kDaysBeforeAgingToDelayGraduation`), so that they graduate together. That is not a bug and stays.

The bug: `GraduateSim` adds the Sim to `School.sGraduatingSims` and sets the 6:30 alarm only when that list was null. The list becomes null again only when its last Sim has a diploma. A Sim whose graduation ended without one stays in the list, also in the save:

- the player cancelled the trip to City Hall (state `None`, only an autonomous one falls back to `GraduateInPlace`);
- the Sim was removed or moved away on the way (`Cleanup` does nothing without a `CreatedSim`).

From then on every new graduate goes into the old list, no alarm is set, and nobody in that town graduates again.

A second way: `GraduateSim` reads `simDesc.Household.SimDescriptions` after it added the Sim. Without a household it throws, `DayPassedCallback` ends there and the Sim is tried again each night, where `Dictionary.Add` throws for the same key. Graduates after it in the loop never start.

Fix: at 0:03, half a day after any ceremony began and just before the day pass, whoever is still in the list is a leftover. The list is dropped and each leftover without a diploma goes through EA's `GraduateSim` again. `GraduateSim` skips a Sim that is in the list already; a Sim without household or careers graduates without a ceremony, as EA does for all Sims outside the played household. A save that is stuck already heals at the next midnight. The check is one alarm (`GrsMidnight`), set only while there is a list: when a graduation starts and after a world load.

It is not a hook on `DayPassedCallback`: NRaas Overwatch (`ReplaceAgingAlarm`) takes EA's alarm away and runs its own copy of that method. The first version was hooked there and never ran.

`hsgradkeep` (docs/546) covers one of the ways into the list: a player's own "Graduate" that fails on the way after the force hour. Counter 2199: leftovers put back.

## parcelname

Report: gifts of attracted Sims "are said to be omni seeds".

The object `Package` (OBJD instance 0x580, `FullBuild0` and `DeltaBuild0`) has the catalog name key `CatalogObjects/Name:OmniPlant` [verified in the game files]. Gifts of attracted Sims, wedding guests and daycare customers come in it, so the parcel in the mailbox is called "Omni Plant". The gift inside is a normal decoration, painting or plant. The text `CatalogObjects/Name:Package` ("Package", "Colis", "Paczka") is in the language files and used by nothing. `GameObject.BaseGetLocalizedName` returns it for a `Gift`; `CatalogName` itself is compiled before script mods load, so it cannot be swapped.

## Test

In game (Icopolis, player's mods with NRaas Overwatch, simler90's original core mod, which has EA's `GraduateSim`). One Sim sits in the list as after a cancelled trip, a second one had the birthday the day before:

| | switch off | switch on |
|---|---|---|
| after the next midnight | both in the list, no alarm | the leftover starts again, both in one list, notice alarm set |
| that day | nothing happened by 11:00 | notice 6:30, on the way 10:30, ceremony, both have the diploma at 16:30, list null |
| parcel of an attracted Sim | "Omni Plant" | "Package" |

The mods folder of the first test had a core mod with an own repair of this list, so its run showed no difference between off and on.

Repros `gradrestart-check` and `parcelname-check`.
