# 12661. Elders abroad die too early, and birthdays without a message (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2371a, solo-2371b). Sources `mods/ts3fixes/src/ForeignElder.cs` and `BirthdayNotice.cs`, each with its `...Checks.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `foreignelderage` | on | 121450-121452: elders called old enough too early (off) / held back (on) / errors |
| `birthdaynotice` | on | 121460-121462: stale notes left (off) / cleared (on) / errors |

## foreignelderage

Every midnight `AgingManager.AgeVacationWorldSims` asks for each Sim of a vacation or university world who is not in town: old enough for the next age? For an elder `SimIsOldEnoughToTransition(MiniSimDescription)` compares his years with `SimDaysToAgingYears(GetElderMinimumAge(species))`. `GetElderMinimumAge` is in years already (`GetElderMinimumAgeInSimDays` multiplies it to get days), so it is divided by the days of a year a second time.

| Life span | Days a year | Should be safe for | Is safe for |
|---|---|---|---|
| Short | 2 | 4.9 days | 2.4 days |
| Medium | 4 | 9.7 | 2.4 |
| Normal | 7 | 17 | 2.4 |
| Long | 15 | 36 | 2.4 |
| Epic | 75 | 182 | 2.4 |

From then on the daily chance of dying runs (3 to 30 %). The same line serves pets, with 2 years for dogs. Sims of the home town are tested in days and are right.

The fix lets the installed test answer first. A "yes" for an elder below the game's own minimum becomes "no"; a "no" stays. So the chance per day is unchanged from the minimum on. simler90's core mod has its own test, which is right: with it our part never finds anything to change. `questsimsafe` hooks the same method and also only turns "yes" into "no", so the order of the two does not matter.

The other places that turn years into days and back were read (the ageing options, the age panel, midlife crisis, boarding school, wishes, after-school activities, daycare, life fruit, travel): no second mix-up. A life fruit that shortens a longer extension is `lifefruitextend` (docs/2037).

## birthdaynotice

`AgingState` notes per age that a played Sim was told "birthday soon" and "birthday today", and never takes the note back. Two things start an age afresh:

- growing younger (`AgeDown`: the Young Again potion for Sims and pets, and the other callers),
- `ResetAndExtendAgingStage`: ambrosia, and coming back from the dead.

The Sim then reaches the end of that age again and no message comes, so there is no hint to plan a party. The one note for "graduation in a few days" is kept the same way: a teen who eats ambrosia is not told again.

The fix clears the notes for the age that starts and for older ones at that moment, and the graduation note when that age is teen or younger. Notes for younger ages stay. A life fruit or a good meal, which add a day or so, change nothing: the same birthday was announced.

**Alarms of the old birthday.** `ResetAndExtendAgingStage` leaves them running: the messages at 06:30, set just after midnight, and the birthday itself in the evening (for an elder: the death), whose callback does not look at the age again. With the notes cleared, ambrosia eaten between midnight and 06:30 would bring "birthday soon" for a birthday that is a whole age away. The fix therefore stops these alarms at the same moment, with the game's own `CancelAgingAlarmsForSim`, which a life fruit calls too. So ambrosia eaten on the birthday itself is no longer wasted, unless the growing up has already begun or is waiting in the queue. `AgeDown` stops the alarms by itself. `ageuprecheck` (docs/2190, a separate change) looks at the age again when the alarm fires; the two do not get in each other's way. simler90's core mod cancels these alarms itself; there only the notes are left to clear.

**On a trip** the Sim has another `AgingState`. On the way home `SimDescription.MergeTravelInformation` brings age and years into the Sim of the home town, but not the notes. When this merge makes him younger, or sets his years back by more than the days of the early message (`kDaysEarlyToShowBirthdayMessage`), the notes at home are cleared in the same way.

Not covered:

- A Sim in an existing save who was made younger before this fix keeps the old notes until his next potion or ambrosia.
- Ambrosia eaten early in a long trip, when he comes home with his years less than those few days behind where they were at the start.
- A mod that replaces the game's merge on the way home, as NRaas Traveler can: the notes at home then stay as they were after a trip.

## Test

- `foreignelderage-force`: a loose elder, human and dog, at an age between the wrong limit and the right one, 1000 midnights each; then just above the minimum. With a core mod whose test is right already the line says `game's own test False`: the game's formula is then worked out in the check and only our part answers, a SIMULATED proof. For a real one run it without that mod.
- `birthdaynotice-force`: a young adult made by the check, with the notes for teen, young adult and adult; then the game's own two calls. The messages are modal windows and are not shown, the notes that hold them back are read.
- `birthdaynotice-alarms`: a loose teen with all four alarms set and the graduation note given first gets our step alone, then eats ambrosia (the game's own call). The alarms are counted each time. simler90's core mod stops these alarms in the game's method itself; with it only the first part shows what the fix does about them, and the note of the graduation stays without the fix.
- `birthdaynotice-trip`: the game's merge of the way home on loose Sims made by the check, not a real trip: an adult whose copy comes back as a young adult, and one who only had a good meal there and must keep his notes.

## Result (2026-12-31, runs solo-2371a and solo-2371b)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `foreignelderage` (simulated) | Elder abroad below the minimum age, human and dog, 1000 midnights each | Can die | Can't die |
| `foreignelderage` (simulated) | The same just above the minimum age | Can die | Can die |
| `birthdaynotice` | Notes left after Young Again or ambrosia | Teen, young adult and adult, so those birthdays are not announced again | Only teen |
| `birthdaynotice` | Four birthday alarms of a teen, our step alone | All 4 left | None left |
| `birthdaynotice` | Notes at home after Young Again on a trip | Teen, young adult and adult | Only teen |
| `birthdaynotice` | Only a good meal on a trip | All kept | All kept |

`foreignelderage` is a simulated proof: simler90's core mod has the right rule already, so the check works out the game's own rule itself and only our part answers. That mod also stops the four alarms when a Sim gets younger; what the fix adds beside it are the notes. The trip is the game's own merge on Sims made by the check, not a real trip. Not seen in a natural run.
