# 7401. Unicorns: the home lot, a late adoption, and the way back to the wild (2026-12-22)

Status: built from code; two of the three proven in game (see Proof status). Source `mods/ts3fixes/src/UnicornFixes.cs`, checks in `UnicornFixesChecks.cs`. Each swap goes in,
with an original stub, only when its switch is on at load. No tuning value changes. All Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `unicornhomelot` | `kUnicornHomeLot` | on (EA bug fix) | 63040 / 63041 / 63042 |
| `unicornadoptstay` | `kUnicornAdoptStay` | on (EA bug fix) | 63043 / 63044 / 63045 |
| `unicornwildgone` | `kUnicornWildGone` | on (EA bug fix) | 63046 / 63047 / 63048 |

63049-63059 are spare. All code claims below are [verified, decompiled and shipped tuning].

## Causes and fixes

- **`unicornhomelot`**: with top Wildlife Friend skill or enough pet friends, the unicorn may visit the home lot. `UnicornPool` first asks for
  every human of the household whether they dislike a pet. A missing relationship counts as dislike. `Household.Add` gives every new member,
  babies too, a relationship with everyone in the house, except an NPC roommate: `RoommateManager.AddRoommate` marks him first, and then
  makes his relationships with the humans only. So a roommate who moves in where pets live keeps the unicorn away until he has met each pet.
  Fix: only a liking below 0 counts. EA's test for the same rule at the invitation (`SocialTest.UnicornInviteAcceptProcTest`) does it that way.
  (Corrected 2026-12-22: the first text named babies and new members. The first load answered "the two have met already", and the code says why.)
- **`unicornadoptstay`**: at 5 AM the unicorn gets an interaction in which it fades out and is destroyed. When it is talking, the interaction waits.
  If the talk ends in an adoption, the new household member disappears until the next load. Fix: the interaction ends at once when the unicorn is
  no longer in EA's pool.
- **`unicornwildgone`**: "return to the wild" (also used by the social worker) takes the unicorn out of the household and the world, but its description
  stays valid, with its partner and its aging. Fix: it is disposed, with the arguments EA uses in `RemovePet`, so foals keep the family tree
  entry. It does not go back into EA's pool: that has been filled again since the adoption.

## Read and not built

| Item | Reason |
|---|---|
| Full magic points after a trip (unicorn and genie) | It helps the player and breaks nothing: the Power Failure moodlet does not travel (no `Travel` in its data). Same answer as docs/2036 section 8. |
| `UnicornTeleport` builds a horse-sized object before it looks at the magic points | Once per click on the ground, and only without points could it be saved. No gain. |
| `UnicornInviteAcceptProcTest` | The pattern used here. Clean. |
| Leave interactions of strays, wild horses, deer and raccoons | They walk home. After an adoption that is the new home. Clean. |
| Unicorn wishes (9 functions) | Clean. `WatchUnicornCheckFunction` is not named in the shipped data, so "Watch Unicorn" can stay after the unicorn has left. Any later unicorn fulfils it. `HaveABarebackRideableHorseCheckFunction` has a wrong test, but only in a branch the data never reaches. |

## Works with

- `unicornalarm` (docs/2624) keeps the handles of the two daily alarms. `straycap` (docs/2051) swaps `SpawnNPCUnicorn`. No method is shared.

## Proof status

Forced repros `<switch>-force`, queues `force-<switch>-1222`, agent steps `<switch>_force` (Pets needed). Each makes a unicorn with EA's creator in the
household of an NPC without pets.

Run in game 2026-12-22: `unicornadoptstay` and `unicornwildgone` BROKEN off, FIXED on. `unicornhomelot` has no verdict yet: its step expected a pair
without a relationship right after `Household.Add`. It now removes the relationship first. That is the roommate's state.
