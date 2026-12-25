# Talks at venues: `venuetalk` and `mingle`

Built 2026-12-25 from decompiled code and shipped data. Not run in game yet. Code: `mods/ts3fixes/src/VenueTalk.cs`; `mingle` runs in the one hook on `SocialComponent.SocializeWithMultiplier` (`SocialRel.cs`).

## venuetalk (default on)

EA's data row for "Socialize With" gives points for a place or an event: cocktail lounge 45, picnic 100, party 100 (adult, teen, child), teen party 120, funeral 200, bachelor party 200. Rows of objects are scored by `Tradeoff.GetScore`. "Socialize With" implements `IOverridesCalculateScore`, so `InteractionObjectPair.TestAndCalculateScore` asks its own `CalculateScore`, and that one counts Social, the relationship and traits only. Checked a second time on every caller: no path scores the row. The rows only make a talk a candidate when EA searches for exactly that wish; the score is the same one there.

That EA wanted the points to count is our reading. They may be left over from before the special score.

Who has such a wish:

| Wish | Given by |
|---|---|
| BeInCocktailLounge | the lot (`Lot.AddMotiveForVenue`): the Asian, Vampire and Celebrity lounges |
| BeAtPicnic | `PicnicSituation` |
| Adult/Teen/ChildEnjoyParty | `HouseParty`, `NpcParty` |
| BeAtTeenParty, BeAtBachelorParty, BeGuestAtFuneral | their own situations |

Dive bars give their guests a wish too, but the row of "Socialize With" has no points for it, so nothing changes there. The same holds for all other lots.

Now the points are added after EA's method with EA's scorer (`ScoreCommodityChange`) and EA's discount for the way. The half for a Sim who is already in a talk, the Social Butterfly factor and the blocked-target factor apply to them as to the rest of the wish. In a lounge with an empty wish that is about 11 points; a stranger has about 1.6 without it. The points are the same for everybody, so a talk with the own household rises too. No number of ours.

`venuetalkhh` (default off): the same for the free will of household and selected Sims.

## mingle (default on, beyond EA)

This is not a bug fix. EA weighs a talk with the own household 1, a friend .8, an acquaintance .2 and a stranger .05. Families on community lots therefore talk among themselves. `mingle` gives at least .5 for an acquaintance (`kMingleAcquaintance`) and .25 for a stranger (`kMingleStranger`). Both numbers are ours.

Switch it off with `kMingle` = False in the ts3fixes tuning; then EA's weights are back.

Only on community lots, both Sims human, teen or older, on the same lot, of different households, neither at work there nor a service Sim. Untouched: a weight of 0 (EA's refusal), Loner and Shy, Inner Beauty, enemies, exes, friends, every home lot, the street. EA's tests (celebrity gap, busy, asleep) run before the score. A played Sim's own free will is never changed, and a played Sim under an order is not made more attractive. A Sim in a talk is never scored for a new one (EA's test, checked again here), so nobody leaves the family's talk for this.

## With the other fixes

- `friendstalk` (docs/12404): friends and closer, same hook; no relationship is in both.
- `talkjoin` (docs/12415): lifts the half for friends in a talk; the venue points keep the half.
- docs/4100, docs/10001, docs/12001 change the short-term wish, EA's test and betrayals. None changes these two methods.
- The autonomy worker does not run "Socialize With"; `venuetalk` also steps aside there.

## Cost

Per scored Sim: a number test first. `venuetalk` then does one dictionary look-up per row (9) and calls the scorer only for a wish the Sim has. `mingle` compares two numbers and reads the lot; the rest runs only for strangers and acquaintances on community lots. No allocation, no search.

## Tests

Queue `venuetalk-1225`: `venuetalk-force`, `mingle-force`, off and on, all in one simulated call each. Counters 120141-120144 and 120151-120154 (docs/registry.md).
