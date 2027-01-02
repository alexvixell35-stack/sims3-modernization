# 2324. After-school clubs and school days with NRaas Careers

Code: `mods/ts3fixes/src/ModClubs.cs`. Each part has its own switch, on by default. The first two do nothing without NRaas Careers. The faults are in the
mod's copies of the game's school code; its released version and its source are the same here.

## `clubown`: only the first child of a club is offered the audition

**What the player sees:** two children go to the same club. The first is offered the audition and the recital, the second never is.

**Cause:** the game makes a new club object for each pupil. The mod puts one object, its own template, into the list of every pupil. That object also
holds the marks "audition offered" and "recital offered", so one offer counts for all. The save keeps the shared object.

**Fix:** a pupil gets an own object at sign-up. At a load, pupils who share one get own objects too. Their marks are set from each pupil's own history.

## `cluborder`: a teen is never offered the recital

**What the player sees:** a teen in one of the added clubs (chess, bugs, geology, explorer) and, after it, in a club of the game never gets the graduation
recital of the second club. In the other order it works. The added clubs are in a separate package of the mod.

**Cause:** three days before the birthday the game offers the recital of the first club in the list and stops. The added clubs have no recital.

**Fix:** clubs with a recital come first in the pupil's list. The order has no other effect: each club has its own days.

## `schooldayonce`: a school day counts twice

**What the player sees:** the honour student moodlet comes after two days with an A, not three.

**Cause:** on a day without a club the mod ends the school day when the lessons are over, and a second time when the pupil leaves. Each end counts a day with
an A and sends the event "school day finished".

**Fix:** a second end of the same school day within five minutes is left out.

## Test

`modclubs-force`, Steam 1.67, Bridgeport, simler90's core and NRaas mods loaded, one start of the game.

| | switch off | switch on |
|---|---|---|
| two children join Ballet: one object for both | yes | no |
| second child offered the audition | no | yes |
| teen with the chess club, then the music club, two days before the birthday: recital offered | no | yes |
| days with an A after one school day | 2 | 1 |

The children join through the mod's own sign-up method, and the check after school is called by hand. The chess club's package was not installed: the test
enters that club as the mod does from its file. The school day is a real one, from the way to school to its end. Not tested: the repair of a save in which
pupils already share an object, and a whole recital.
