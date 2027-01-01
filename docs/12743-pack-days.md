# 12743. Prom evening, a snow day and food from the future (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-16a). Source `mods/ts3fixes/src/PackDays.cs`, check `PackDaysChecks.cs`. No tuning file changes, nothing new in a save. Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `promsitter` | on | 124500-124502: orders to the prom, or limousine lists, with a babysitter on duty (off) / left out (on) / errors |
| `tripsnow` | on | 124510-124512: alarms for a field trip on a day without school (off) / taken back (on) / errors. Every pupil in town who starts school counts |
| `guestfuturefood` | on | 124520-124522: lists with dishes of the food synthesizer (off) / lists without them (on) / errors |

## What happens

**The babysitter goes to the prom** (Generations). An hour before the prom `PromSituation.PushAllNpcTeensToLocationOneShot` orders every teen of the town there, except boarding school pupils, teens of the played family and their dates. Babysitters are the one service whose people are teens. The order has the priority of a service order, so it comes before her own care for the toddler. `GetSimsRequiringCarpool` puts every teen on the home lot on the list of the limousine, so she is on that one too. That the small child is then alone until the prom ends is not shown: she looks after the children every ten minutes, and a lonely one may bring her back.

**A field trip is lost to a snow day** (Generations with Seasons). The parents allow a trip, and the next morning the school is closed. `School.RegularWorkDayStartAlarmHandler` sets the alarm for the trip all the same. Half an hour later `BeginFieldTrip` finds the child neither at school nor on the way, says that the trip was missed, and forgets it. The next question comes after 2 days (children) or 4 days (teens) at the earliest. The game asks for no trip when tomorrow is a holiday, so a closed school was thought of, only not the snow.

**Food from the future** (Into the Future). `Recipe.GetListOfKnownGroupMeals`, used for what guests bring to a party and for a dish taken along to another lot, asks for the group size and the cooking level. The four dishes of the food synthesizer (Nutrition Cube, Sphere of Destiny, Chocolate Mini Gnome, Statuesque Surprise) have level 0 and cannot be learned. So everybody "knows" them: 4 of 67 dishes for a guest without the Cooking skill, 4 of 16 at level 1. Where the game picks recipes elsewhere (`RandomRecipeOfSkillLevelRange`) it asks whether they can be learned.

simler90's core has the same bodies for all of these methods.

## The fix

- `promsitter`: the order to go to the prom is left out for a Sim at work for a service, and she is taken off the limousine's list. Only a babysitter who is at work at that moment is left out; one who is free is sent like everybody else. The game sends the teens an hour before the prom and once more when the limousine arrives at the school, and does not ask again later: a babysitter who comes home after that gets no order any more that evening. The order itself is looked at (`Situation.ForceSituationSpecificInteraction`), not the loop, so it also holds when `promdatenull` has replaced the loop. Teens of the played family are never left out. Townspeople out for a stroll belong to a service class too, but are not at work.
- `tripsnow`: when school starts and there is no school for the pupils on the list, the alarm is taken back. Nothing else is needed: the list is saved with the game, and the next school start sets the alarm again. There is no message. `BeginFieldTrip` itself is not hooked, so it does not matter whether `fieldtripempty` is there.
- `guestfuturefood`: outside the future, dishes that cannot be learned and belong to the future are left out. The bar snacks (not learnable either) and the dishes from China, France and Egypt stay. If nothing remained, the game's list would stay.

## What can come in between (tripsnow)

- **Save and load:** the list, the place, the school and the age are saved. The alarm is not, and it is not needed until school starts.
- **A second snow day:** the trip waits again.
- **A holiday:** the game never met this case, because it does not ask the day before a holiday. Now it can come after a snow day, so the trip waits for that too.
- **A weekend:** no school starts, so nothing happens until Monday. The snow is judged anew two hours before school.
- **A birthday or the end of school:** the game takes the pupil off the list when he leaves the school. The last one clears it.
- **A child who died or is away:** the game drops him when the trip begins. When nobody on the list is a pupil in town any more, everything goes on as before the fix.
- **A child who moved out:** stays on the list and goes along, as before.
- A teenage brother or sister whom you send to school by hand on the snow day: the game may ask about a new trip there, and the answer replaces or ends the waiting one (very rare).
- A child whom the player sends to school on a snow day before the bell, alone or with the others on the list, is left to the game.

## Test

`promsitter-force`, `tripsnow-force` and `guestfuturefood-force`, all in Sunset Valley with Generations, Seasons and Into the Future. Each makes its own Sims on the home lot and takes them away. All stand-ins last one step, in which nothing else runs.

- `promsitter`: a prom of today is made without its notice and alarms, and the town list holds the test family only, so that no other teen is sent. One test teen gets the babysitter service, as the game does when she starts work. Then her work is taken away and the teens are sent a second time by hand: this shows that a free babysitter is not left out, not that the game asks her again after work. A whole babysitter's evening is not played.
- `tripsnow`: the snow day is set by hand and the date of the next holiday is moved. The step half an hour later (`BeginFieldTrip`) is not run, because it sends a grown Sim of the town to the school. Judged is whether the alarm is set while the child has no school. In a season without a holiday the line says "holiday not tried".
- `guestfuturefood`: the game's list twice, and 40 dishes made from it.

## Result (2027-01-01, run multi-16a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `promsitter` | A babysitter on duty is sent to the prom and is on the list of the limousine | She is not. The other teen goes, and so does the same babysitter when she is free |
| `tripsnow` | The field trip is started and lost on a snow day, a second snow day and a holiday | It waits each time and starts on the next school day |
| `guestfuturefood` | Guests can bring 4 dishes of the future: 4 of 67, and 4 of 16 at Cooking level 1 | None. Bar snacks and dishes from abroad stay: 63 and 12 in the lists |

Forced: the prom, the service and the school mornings were made by the test. Not shown: a whole babysitter's evening, and the bus trip itself.
