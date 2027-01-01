# 11503. Where the townies go: small corrections to EA's scores (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TownScore.cs`, checks in `TownScoreChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Shipped values this rests on (`Venues` table and tunings):

| Value | Shipped |
|---|---|
| Venues, `EncouragedDays`, lounges and dance clubs | Friday 4, Saturday 5 |
| Venues, `EncouragedDays`, dive bars | Monday 2, Tuesday 2, Wednesday 4, Thursday 3, Friday 3 |
| Venues, dance club, wanted Sims at midnight | 4, with the player there 15 |
| `kChanceOfBringingOtherPeopleToCommunityLot` | 80 ("percentage chance of a Sim bringing other members of his household") |

More counters: 102058 lots that `venuenowant` skipped and the shadow scored as well, 102059 of those with a score above 0 (must be 0).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `laundryleave` | on | 102040 / 102041 / 102042 | a townie at the laundromat whose washer or dryer is done takes his clothes and may leave when nobody watches him |
| `venuelastplace` | on | 102043 / 102044 / 102045 | the last free place of a venue pulls by EA's share like every other, not as hard as an empty venue |
| `nightday` | on | 102046 / 102047 / 102048 | after midnight a bar or club has the pull of the day it opened on |
| `venuenowant` | on | 102049 / 102050 / 102051 | a lot that wants nobody now is not tested and scored for every Sim that looks for a place; the answer is 0 for all of them |
| `familyfits` | off | 102052 / 102053 / 102054 | a townie takes only as many of the family along as the place still wants, by EA's rule for buildings |
| `staffguests` | on | 102055 / 102056 / 102057 | bartenders, bouncers and other staff do not take the places of the guests in EA's count of a lot |

102058-102079 are spare.

## laundryleave

- Cause: a townie who does his laundry at the laundromat is stuck there once the player leaves. EA keeps him on the lot while a machine is his, and the next step is free will on the lot, which stops when nobody watches; the machine stays taken, too.
- When: Player at the laundromat with townies washing, then drives home. Sim.IsSimInSituationWhichRulesOutMetaAutonomy.
- Fix: only for a Sim with nothing to do on a lot nobody watches, when his machine there has finished. The washer is emptied (EA gave the fresh clothes to the household when the cycle ended), the dryer gives its clean sheets with EA's `TakeClothes`. He gets EA's "Did Laundry" topic, so he does not start again, and the event counts. A machine that still runs keeps him, as before. Wet clothes on the floor are left alone.

## venuelastplace

- Cause: a nearly full park pulls as hard as an empty one. With less than one Sim missing EA gives the full pull; that is meant for places that want half a Sim, but the wanted number is multiplied by the size of the town and nearly never whole.
- When: All day, every venue, building, pond and garden. Autonomy.ScoreMetaObject.
- Fix: the share that EA uses for every other number: missing Sims / wanted Sims. EA's daily chance for "less than one" stays. For an empty place that wants less than one Sim the answer is the same as before. No number of our own.

## nightday

- Cause: the party night ends at midnight. The clubs have five times the pull on Saturday, but at 0:00 it is Sunday, although they are open until 4:00; and the night to Friday already has the pull of Friday.
- When: MetaAutonomyTuning.GetIntensity reads the calendar day. Shipped EncouragedDays: lounges and clubs Friday 4, Saturday 5.
- Fix: for a venue that closes after midnight, the hours before closing take the factor of the day before. The pull of 2000 for the player's place has no day in it and stays.

## venuenowant

- Cause: a lot that is full or wants nobody is tested and scored again for every Sim, although every answer is 0. At night that is nearly every lot, and most townies are at home and ask every few minutes.
- When: Autonomy.ScoreInteractionsForMetaObject, Lot.HowMuchItWantsSimToCome.
- Fix: the wanted number and the count are asked first, with EA's own two calls. If as many Sims are there or on their way as the lot wants, `HowMuchItWantsSimToCome` gives 0 to every Sim, and the test and the two scores are left out. "Wants nobody" is worked out fresh at every search. A show soon changes the wanted number as in EA's code. Not used on the worker, for a Sim with free will on his lot, for festivals, for homes, or for a lot that has anything but EA's two visits on offer.
- Repair: a lot that wants somebody is not asked again for 75 ticks (2 sim-minutes); EA scores it itself in that time, as without the fix, so no score changes. Before, each search asked every such lot for nothing, and each ask walks the whole played family (1 Jan 2027, proven in game, run solo-1842w). The word `asks` of the check compares old and new answers and times both. It also counts the town's own asks and says NO GAIN IN TOWN when that saved the town no time.

## familyfits

- Cause: a bar that wants two guests gets a family of five. EA's own code for buildings stops when the place is full, the code for lots does not.
- When: VisitCommunityLot.GetFollowers against RabbitHole.ConsiderAddingFollowers.
- Fix: the loop of `RabbitHole.ConsiderAddingFollowers`, with the lot's own numbers; people before pets. Off by default: families that go out together look nice, and a limit splits them.

## staffguests

- Cause: staff counts as guests: a club that wants four has four people at work, so nobody comes before the player does.
- When: Lot.NumSimsGoingToOrAtThisLot.
- Fix: Sims with an active role on that lot, or in a service job that is running, are taken out of the count (people only: deer and raccoons have a role, too, but EA does not count animals). The wanted numbers and EA's cap for them stay. On by default because the user wants fuller venues: EA's count includes the staff, so guests and staff together are now more than EA's column says. It brings no new Sims to town, the same townies are only elsewhere, and bed time and work still hold. `nightlifestay` (docs/11501) reads the same count, so nobody is kept whom EA would not call. The player's family still counts.

## Overlap

- `venueintensity` (main, corrected in fix/venueintensitybody) hooks `GetIntensity`, too: the hooks stack, one changes the column, one the day.
- `venuememo` (main, off) works out the same score; both ask the same count and wanted number.
- `nearvenue` (main) scales the score afterwards. 0 stays 0.
- `nightlifestay` (fix/nighttown1222) asks `ScoreMetaObject` whether a guest is wanted (above 0 or not). `venuelastplace` never changes that.
- #1445, #1448, #1545 make the same numbers cheaper; `venuenowant` leaves whole lots out. No shared hook.
- The go-live search (`ScoreInteractionsForMetaObject`, installed later) stays outside of `venuenowant` and sees every lot.
- simler90's core mod leaves these methods as EA has them, except `GetIntensity` (same factors per day).

## Looked at and left alone

- **Only the selected Sim makes a place attractive (2000), a family member who is there alone does not.** Not changed. The wanted number already counts the whole family, so a place with any of them wants its high number. With a pull of 2000 for each of them, two or three places would compete for the same townies. The price of EA's rule: switching between two Sims in different places moves the crowd.
- Staff in buildings (`GetNumUniqueReferences`): the same as `staffguests`, left as it is until that one has been seen in game.
- Visits that are too short, rain on an empty town, disliked venues at 2000: checked, EA's design or not true.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
`laundryleave-force` is simulated in one command: a townie is set down on the lot of a finished washer that is made his, he counts as idle and
unwatched for the call, EA's own check is asked, then he is put back. How a townie gets into that state is read in EA's code, not shown.

## Evening soak and shadow

Queue `town-scores-1222`, one evening in Bridgeport (18:00 to 04:00, the player's Sim in a club), two loads: the switches off (`familyfits` is off in both); on, with
`venuenowantverify`. The agent step `town_evening` (docs/11501) writes guests, staff, idle Sims and lost groups per hour and venue.
In the second load every lot that `venuenowant` skips is scored as well: `venuenowant shadow: checked N, mismatches 0` is required.
How many more guests `staffguests` brings together with the other night switches: queue `nightbars-1225` (docs/11501).
