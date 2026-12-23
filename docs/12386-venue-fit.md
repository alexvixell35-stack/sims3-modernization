# 12386. Where NPCs go and whom they visit depends on who they are (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/VenueFit.cs`. One swap always goes in; the switches are read at each call. No tuning value changes. All code claims are [verified, decompiled], table claims are from the shipped Venues table, unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `venueskill` | on (EA bug fix) | 119131 / 119132 / 119133 | a skill or job in a venue's row draws a Sim there as a trait of the row does |
| `venuecrowd` | on (goes beyond EA) | 119134 / 119135 / 119136 | where the played Sim is, NPCs whom the place suits come first, those EA's table keeps away stay away |
| `visitfriends` | on (goes beyond EA) | 119137 / 119138 / 119139 | friends and family visit more often than strangers, disliked Sims not at all |

119140 counts the looks at the town for `venuecrowd`, 119141 the pulls left at EA's number because too few NPCs fit. 119142-119170 are spare.

## How a place is chosen

`MetaAutonomyTuning.GetIntensity` gives the pull of a place for one Sim; the score is that pull times the share of guests still missing. The Sim takes one of his ten best scores by a steep chance (`kRandomness` 0.2 as shipped): a place with half the best score is taken about an eighth as often as the best, one with a fifth about a fortieth as often. A smaller pull therefore means "somewhere else, if anything better is open", not "never".

## venueskill

- Cause: `Sim.HasReasonToGoToVenue` marks a venue as preferred for a trait, a skill or a job of its row. `GetIntensity`, the only reader in the choice, then multiplies for traits only. Skills and jobs are worked out and change nothing: Painting at the gallery, Athletic at the gym, the criminal career in the criminals' bar.
- Fix: for a preferred venue with a fitting skill or job the pull is raised to the factor of the row. Several fitting ones count once. What a trait of the Sim gave already counts towards it, so a trait and a skill together never give more than the factor (or than the traits alone gave). A factor below 1, EA's brake for vampires in some bars, stays in force.
- **Our choice:** EA gives no number for skills and jobs. We take the best trait factor of the same row, at most 5 (EA's usual trait factor), and 5 where the row has no traits. Rows whose traits have factor 1 (skating pond) stay as they are.
- A skill counts at any level, as in EA's own test. It applies to every Sim whose free will picks a place.

## venuecrowd

- Today: `GetIntensity` returns 2000 for every Sim as soon as the played Sim is at the place or on the way, before it looks at the row. Couch potatoes come to the gym and loners to the club.
- Change, for NPCs only: 0 when a trait of the row keeps him away; EA's 2000 when a trait (factor above 1), skill or job fits, or when the row names nothing that would fit; otherwise 2000 divided by the row's factor, mostly 400. EA gives trait 5 to 1 everywhere else, and 400 is also EA's pull of a neighbour's home, so such a Sim still comes when nothing better is open.
- **Guard for small towns:** once per sim hour the NPCs in the world who fit are counted. If they are fewer than the guests the place wants now, EA's 2000 stays for all, the ones kept away included. This rule is ours.
- Untouched: venues with an empty row, festivals, NPCs with a role or a service job, the played family. Parties and invitations don't use this number.

## visitfriends

- Today: only at the played home, and only liking below 0 with a member of the household, matters (no visit). Friends, family and strangers weigh the same. Between NPC homes nothing is asked.
- Change, for NPC visitors, at every home: liking below 0 with any member of the household in the world: no visit (EA's rule, now for NPC homes as well). Friend, love, parent, child, brother or sister: twice the pull. Known: EA's pull. Stranger: a fifth of it for a while after the last visit there, then EA's pull again.
- The while: EA lets a home rest after a visit, 24 hours at the played home, 3 at others. Strangers wait half as long again (until 36 and 4.5 hours). A home without friends therefore still gets its visits.
- **2, 1/5 and half as long again are our numbers.** The levels are EA's (`LTRData.IsFriendly`, `IsRomantic`, liking below 0).
- EA's other limits stay: a Sim visits every 3 days at most, and a home takes no more guests than it wants. The number of visits should stay about the same or fall a little; that is inferred, not measured.

## With simler90's core mod

His `GetIntensity` was read: it takes the right one of the two pull columns (Bridgeport or not) and checks for a missing household. It has the same 2000 and leaves out skills and jobs too, so all three switches have work to do there. The fix calls whatever body is installed and only multiplies its answer. In case a later core mod counts skills itself, the installed body is asked once per session with a test row, and `venueskill` then does nothing.

## Overlap

`GetIntensity` is also swapped by `venueintensity` (VenueIntensity.cs, corrected in #1839) and `nightday` (#1842). All call the body below them and multiply or swap columns, so the order does not matter; `nightday` leaves the 2000 case alone by asking for the played Sim, not for the number. The preferred venues this fix reads are refreshed more often with #1497 and computed cheaper with #1447. No open PR changes how liking counts in the choice of a visit; #1772, #1911, #1932 and #1950 act on guests who are there already or were asked.

## Background worker

The worker calculates the same method. The rules only read game state; the switches there are the last answers of the sim thread. The guest count is published in one step by whoever needs it first. It is dropped when a world is left or loaded.

## Cost

One call per Sim, search and open place; the calls are EA's, none is added. Per call: a type test and, for a preferred venue with a skill or job in its row, a few dictionary look-ups; at the place of the played Sim the traits of the row; for a home one relationship look-up per member of the household in the world, only when EA already wants a visit there. No list is built and no relationship list is walked. Once per sim hour the Sims in the world are gone through for the place of the played Sim. The number of calls per Sim hour and the time were not measured.

## Repros

Queue `venuefit-1223`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Only pulls are asked for; nobody is sent anywhere.

- `venueskill-force`: a townie gets a skill of a venue's row and loses it again. Controls: a Sim drawn by a trait gets nothing on top; a venue without skills and jobs pulls as before. When the town has no such Sim or venue the line says "not checked". Not shown: jobs, more painters at the gallery.
- `venuecrowd-force`: the townies at a made place that says the played Sim is there, with the row of a real venue. Controls: too few fitting NPCs gives 2000 for all; an empty row gives 2000 for all; the played Sim keeps 2000. Not shown: a real evening at a venue, how fast it fills.
- `visitfriends-force`: one townie and one NPC home as stranger, known, friend and disliked. Controls: known has EA's pull, a stranger after a long rest too. Not shown: the played home, family, the number of visits per day.
