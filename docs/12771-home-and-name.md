# 12771. Roommates who come home from the future, and reviews called "***" (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-27a). Source `mods/ts3fixes/src/HomeAndName.cs`, check `HomeAndNameChecks.cs`. No tuning file changes. Two bugs of the game where packs meet. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `roomiestays` | on | 125460-125462: roommates who go along (off) / who stay in the town (on) / errors |
| `showname` | on | 125470-125472: menu entries left with three stars (off) / named (on) / errors |

125463-125469 and 125473-125489 are spare.

## What happens

- **Roommates** (University Life and Into the Future). The phone order to take roommates is refused on lots of dormitories and apartments, and in the World Adventures towns (`RoommateManager.CanControlRoommateServices` asks `GameUtils.IsOnVacation`). Oasis Landing is not in that test. A roommate is a member of the family with the mark "never selectable". On the way home `GameStates.ReturnFromVacationWorld` lets the roommates go when the family comes from the university, and from nowhere else. From Oasis Landing they are packed with the family. The roommate list is saved with each town, so at home nobody knows them as roommates: they take a place in the household, cannot be selected, and the order to dismiss them as roommates is not there. By the code the Move order of another family member treats them as ordinary members (`GameplayMovingModel`), so it can probably still move them out. That was not tested.
- **Reviews** (Pets, Supernatural, University Life or Into the Future). A journalist who can write reviews gets one for each show watched to the end. `Journalism.GetLocalizedEventName` has no name for a horse race, a planetarium show, a bot competition, or a convention that a fortune teller or a video game developer holds at the theatre, and answers "***". The computer menu lists it like that, once under good and once under bad reviews.

World Adventures towns: the phone order is refused there, and the social "Ask to be roommate" is limited by the game's own table to home towns, downtown and the university (`AWT val="Base,Downtown,University"`). So without other mods the case comes up in Oasis Landing only.

## The fix

- `roomiestays`: before the game's own code for the way home, from any town but the university, the family stops looking for roommates, and each member on the game's own roommate list takes the game's two steps (`KickRoommate`, `MakeSimGoHome`). They stay as residents of that town with their job, their own things, and a pregnancy, as the game does it for the university. A roommate who married into the family or was asked to move in is off that list and comes along. Roommates who stayed at home are not touched, their list is in the home town. What the game packs for the trip is made later and is not changed. When nobody but roommates is in the family, nothing is done, so the family does not go home without members. The game's loop `KickExistingRoommates` is not used, because it never ends when the list holds a Sim who no longer exists.
- `showname`: after the game has made the entries, one whose text is "***" gets the name of the place the review is about. Every other name is left alone. The game's texts for the race, the planetarium show and the bot competition all begin with a verb ("Watch ...", "Attend ...") and do not fit in a list of "Concert", "Movie", "Restaurant". The name of the place is what the game itself puts in the notice when the review is done, in every language.

Both hooks work with other hooks on the same methods in either order.

## Not covered

- Roommates who already came home this way in an existing save are not repaired.
- A baby whose other parent is a roommate left behind: the roommate stays there with the pregnancy, as at the university.
- The order at the venue itself never says "Review ..." for these shows and conventions.

## Test

`roomiestays-force` and `showname-force`, Sunset Valley, each with three test Sims that are deleted again.

- `roomiestays-force`: no trip is made. It answers SETUP when the played family has roommates, looks for some, or gives a party. Two test Sims become roommates of the played family, one of them is then taken in for good. `ReturnFromVacationWorld` is called with a made-up name of the town (the game's own `CheatOverrideCurrentWorld`): university, Oasis Landing, China. The hook stops before the game's body, so nobody travels. What is tested is the decision and the leaving, not the packing and the homecoming.
- `showname-force`: a test Sim becomes a journalist at a level with reviews. Twelve reviews are put on the list as the game does it after a show, no show is watched, and the places need not be race tracks. The menu is asked from the game at a computer of the town.

## Result (2027-01-02, run multi-27a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `roomiestays` | On the way home from Oasis Landing a roommate of the trip family comes along as a member of the family | The roommate stays behind in a household of that town. One taken in for good goes home with the family, as before |
| `showname` | The menu for writing a review lists 12 of 24 entries as *** | The 12 carry the name of the place; the other 12 are as the game has them |

Forced: no real trip was made. The check calls the start of the way home with a made-up town and stops before the travel. From China a roommate is not carried along with the switch on either. The review menu was asked for a made-up journalist.
