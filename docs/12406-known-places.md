# 12406. Friends' homes, neighbours and places of one's own (2026-12-25)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/KnownPlaces.cs`. Four swaps always go in; the switches are read at each call. No tuning value changes. Claims about EA's code are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `knownhomes` | on (EA bug fix) | 119741 / 119742 / 119743 | friends who moved are on an NPC's list of homes again, homes where he knows nobody any more go |
| `newneighbours` | on (EA bug fix) | 119746 / 119747 / 119748 | the homes next to the played one are on every NPC's list |
| `regularplace` | on (goes beyond EA) | 119749 / 119750 / 119751 | every Sim has two or three places of his own, pull x2 |
| `friendsthere` | on (goes beyond EA) | 119752 / 119753 / 119754 | a place where a friend or partner is now pulls x1.5 |
| `favfoodpick` | on (goes beyond EA) | 119755 / 119756 / 119757 | free will prefers the favourite dish, score x1.5 |

119744 counts homes added, 119745 homes taken off, 119758 pulls held below 2000, 119759 looks at who is where. 119760-119780 are spare.

## knownhomes

- Cause: an NPC visits only homes in `Autonomy.mLotIDsKnownAbout`. `Relationship.MakeAcquaintances` adds the two homes once, at the first meeting. Nothing adds the new home of a friend who moves, and nothing takes a home off. Pairs whose "has met" was set by `UpdateKnown` alone, and Sims whose body was made anew, lack the homes from the start.
- Fix: once a day per NPC, right before he looks for a place, the homes of his friends, loves, parents, children, brothers and sisters are added with EA's `AddLotKnownAbout`; the played home too when he has met somebody of it. Somebody he dislikes adds no home. A home goes when nobody he has met lives there; his own home and lots of other worlds stay.
- Existing saves are repaired the same way, each NPC at his first search after the load, so there is no pass over the whole town.
- Seen in game: in one ordinary town the step put about two dozen homes on the lists in the first minutes after the load, some of them while the tests asked for it. No home of the town's own came off, so the second half (homes taken off) is rare in a normal town.
- Save: only EA's own list changes. Without the mod the list stays valid.

## newneighbours

- `Lot.UpdatePlayerNeighbors` works out the three homes next to the played one; they have a row of their own in the Venues table with a much higher pull than other homes. They enter the NPCs' lists only in `Autonomy.OnLoadFixup`, called from `Sim.OnLoad`.
- Load order, by reading: `Lot.PlayerNeighbors` is not saved. It is filled only when a household is moved in or out and when the played household changes. `PlumbBob` remembers the played household in the save (`sCurrentNonNullHousehold`), so loading the same family is no change, and `Sim.OnLoad` calls `MoveIn` only for a household its lot has lost. So after a normal load the list is empty, or holds the ids of the save loaded before; no NPC gets the neighbours, and until the next move in town EA does not even treat those homes as neighbours [inferred from the callers; not printed in game].
- Fix: after a load EA's method is called once, when the played Sim has a home. Whenever its answer changes, each NPC gets the new homes on the list of this session at his next search, and former neighbours go unless he knows somebody there. Nothing of it is saved, as in EA's code.

## regularplace

- Today two Sims with the same matching traits like all places equally; EA keeps favourite places for the player only.
- Now: two or three public places per Sim, from a fixed calculation with the ids of Sim and lot, so nothing is stored in the save and the answer is the same in every session. One or two come from `Sim.HasReasonToGoToVenue`, EA's own answer for his traits, skills and job (`Autonomy.PreferredVenues` holds the same answer, but only as of the last skill, trait or load); the last one is any other place, so everybody has at least one if the town has one.
- Only places that are in this world, that EA's table does not keep him away from, and that want guests at 12:30, 15:30, 18:30 or 21:30 on a usual day. That is read from EA's table directly: `DesiredNumSims` also looks at the day's random hot spots and dead zones, at where the played Sims are and at the moon, and the choice would change with them (it did in the first game run: 9 places of 30 Sims). Bars and clubs not for children. Hospitals, town halls, graveyards, festivals and other places nobody is a regular of are left out.
- A closed or full place still scores 0. The choice changes when he learns a skill or changes his job, or when the town changes.

## friendsthere

- Today only the number of Sims at a place counts, never who they are.
- Now: x1.5 where a friend or partner is at this moment, whom he does not dislike. Same kinds of places as `regularplace`; homes are left to `visitfriends`.
- No crowding: the wanted number of guests is EA's, and a full place scores 0.
- Cost: who is on which community lot is looked up at most every 10 sim minutes for the whole town; per question one relationship look-up per Sim at the place.

## favfoodpick

- `Food.GetInterestInPreparedFood` weighs quality, spoiled, vegetarian and ghost, not the favourite, though EA cooks the favourite with a chance of 90 %.
- Now: x1.5 when the dish is the favourite, is not spoiled and EA's answer is above 1 (1 and less is what EA gives bad food). Only free will asks this method; orders of the player do not. The hook goes in from `Fixes.Apply`: in `ApplyTuned` the game has already compiled the method and the hook is refused (first game run).

## Our own numbers

x2, x1.5 and x1.5; two or three places; 10 sim minutes; the four hours; once a day; the limit of 1900. EA gives none of them.

## How the factors combine

- Together the two pulls here give at most x3. The result never goes above 1900, so the played Sim's place (EA's fixed 2000) stays the strongest. Where EA's answer is 1900 or more nothing is added.
- `GetIntensity` is also hooked by `venueintensity` (main), `nightday` (#1842), `venueskill` / `venuecrowd` / `visitfriends` (docs/12386). All call the body below them. This hook goes in last and sees their result, so the limit covers all of them as long as `ApplyKnownPlaces` stays after the others when merging.
- `venuelastplace` and `venuenowant` (#1842) work on the share of missing guests, `nearvenue` on the finished score: other methods, and 0 stays 0.
- `nightlifestay` (#1840) asks only whether a place wants him at all; no factor here turns a 0 into more.
- `visitfriends` weighs homes that are on the list; `knownhomes` sees to it that the friends' homes are.
- simler90's core replaces `GetIntensity` with the same 2000 and the same factors. Only the answer of the installed body is raised, so it works with and without it. It does not replace the other three methods.

## Players and other Sims

`knownhomes` and `newneighbours` are for NPCs only. The pulls and the dish count for the played household only when it acts by its own free will. Sims with a role or a service job are left out of the pulls. No Sims are added to the town, and the wanted numbers stay EA's.

On the background worker (`[AutShadow]`) only finished answers are read; the lists are written on the game's own thread.

## Downsides

- NPCs go to fewer different places, and places without regulars get fewer guests.
- With `newneighbours` the neighbours of the played home get guests who do not know them, as EA's table asks for. `visitfriends` holds that down.
- Without `visitfriends` a friend's home pulls no harder than any other known home, so `knownhomes` shows mostly at the played home.

## Repros

Queue `knownplaces-1225`. All `-force` repros are simulated in one command per arm and take everything back.

| Repro | What it does | Not shown |
|---|---|---|
| `knownhomes-force` | a townie gets a friend at a home where he knew nobody, and a home without friends on his list; then the step before his search. Control: a stranger's home, his own home | a real move, visits per day |
| `newneighbours-force` | EA's method and the same step; neighbours on the list are counted. Control: none twice, none in the saved list | the load itself, a real move |
| `regularplace-force` | the pull of all public places for up to 30 townies, against the switch off. Controls: other places, different Sims, asked again with his places as dead zones | a week of visits |
| `friendsthere-force` | somebody at a public place as stranger, friend and disliked. Control: disliked, a full place | that he then goes there |
| `favfoodpick-force` | one dish as favourite and not. Control: spoiled | a real buffet |
| `knownhomes-save` | the step for every townie; for up to five of them a friend's home is taken off the list first and must come back; save, reload, lists compared | |
