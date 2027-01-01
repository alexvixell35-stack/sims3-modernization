# 9502. Parties and the prom (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PartyRules.cs`, checks in `PartyRulesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `npcpartycrash` | on | 82060 / 82061 / 82062 | with University installed, a party in town nobody of the house is invited to still takes place and can be crashed |
| `partynexthost` | on | 82063 / 82064 / 82065 | planning a party in town goes on to the next host when one knows nobody |
| `socialiteinvite` | on | 82066 / 82067 / 82068 | keggers and bonfires in town invite a household member with enough social group influence |
| `invitelate` | on | 82069 / 82070 / 82071 | a guest invited after the others were called comes too, and counts |
| `poolpartylate` | on | 82072 / 82073 / 82074 | a pool party in the evening lasts as long as a party has to |
| `partyleavecancel` | on | 82075 / 82076 / 82077 | a guest who leaves cancels his own party actions only |
| `feastcancel` | on | 82078 / 82079 / 82080 | guests of a feast that is called off get hungry again |
| `slumbervisitnull` | on | 82081 / 82082 / 82083 | a slumber party starts although the first guest has no visit on record |
| `giftpilenodoor` | on | 82084 / 82085 / 82086 | a gift party in a house without a front door calls its guests |
| `promdatenull` | on | 82087 / 82088 / 82089 | one teen who cannot be brought into town does not keep the others from the prom |

82090-82119 are spare.

## npcpartycrash

- Cause: with University the step an hour before a party in town is a phone call to the invited member of the household, and it returns when there is none; without University it opens the party.
- When: The party never shows on the map, no guests come, and it cannot be crashed. The wishes and challenges about crashing a party never come up.
- Fix: when nobody of the household is invited, EA's own opening step runs right away, as it does without University: the party gets its map tag, the hosts dress, and it waits for a visitor. Its notice goes to an invited Sim only, so nothing pops up. An invited Sim is still called or texted.

## partynexthost

- Cause: the loop over up to ten hosts returns when a host has no guest at all, and only goes on when he has too few.
- When: There is no party that day although the next host would have found guests.
- Fix: a host with no possible guest is taken off the list like one with too few, and the next is tried, up to EA's own ten.

## socialiteinvite

- Cause: the rule that invites Sims with influence among the socialites asks for the types of the player's own parties, but the town uses types of its own, so the rule and its tuned level are never used.
- When: A Sim with influence among the socialites is invited to a kegger or bonfire only when he knows the host.
- Fix: when EA's choice finds nobody for a kegger or bonfire in town, a household member with EA's tuned level of influence among the socialites is invited. Who is invited today still is.

## invitelate

- Cause: inviting one more guest only puts him on a list that is read once, an hour before the party, while EA's phone action for it is written to be open until the party begins; he does not count for the limit of guests, and a rented lot does not know him. EA never put that action on a phone, so the case is only reached in play with a fix or mod that adds it (`partyinvite`, #2241).
- When: Where such a fix or mod is used, the Sim says yes on the phone and never comes.
- Fix: a guest invited after the call went out gets EA's own steps from that call: he is made a guest, dresses and sets out. Late invitations count for EA's limit of guests, so the menu entry ends where EA meant it to. On a rented lot he, and the fiancee EA adds after the lot was rented, are put on the list of the lot, so an exclusive rent does not turn them away. A guest who joins a party that is under way (a policeman at a kegger) is left to EA.
- Repair (1 Jan 2027, proven in game, run solo-1773s): `partyinvite` (#2241) hooks the same method and counts the new guest too, so with both fixes one guest counted as two and the phone stopped offering the option after half of the free places. Now he is counted here only when the number has not changed yet. Tidied in the same place: the late guest dresses by the rule of the party's own kind (a bachelor party has clothes of its own). This hardly ever shows in play and has no check. Check: `InvitelateCheck count`, two steps of `invitelate-force` (switch off and on). With this fix alone a stand-in counts first; the clash with `partyinvite` itself is tested only in a build that holds both, and the check says UNKNOWN when `partyinvite` is off or did not count.

## poolpartylate

- Cause: guests of a pool party go home from 20:00 on, whenever it began, and the planner accepts 20:00 and 21:00.
- When: Guests of a late pool party arrive, change and leave at the next check.
- Fix: until the shortest time of a party is over (EA's own two hours after the start) the hour alone sends nobody home. Bad mood and the death of the host still do. After that EA's rule applies. Parties that begin before 18:00 are not changed.

## partyleavecancel

- Cause: teen parties, bonfires and keggers cancel every action the party has given anybody when one guest goes home.
- When: Guests who are still on their way lose the trip, and after four times they are off the list. Late guests stay away.
- Fix: only the actions of the guest who leaves are cancelled, in all seven parties with this line. Entries that are over are taken off EA's list, which was never emptied.

## feastcancel

- Cause: hunger of the guests is switched off on arrival and only comes back with the meal, on the way home or with a reset; the end of the party does not do it.
- When: After a switch to another household, a move or an error during a feast, its guests are never hungry again.
- Fix: when a feast ends for any reason, guests whose hunger is still switched off get it back with EA's own method, without the extra hunger of the meal.

## slumbervisitnull

- Cause: the arrival step uses the visit of the guest without a test; the wild party has the test.
- When: In an apartment building the first guest can arrive without one: the error stops the arrival and the party never begins.
- Fix: the step for the visit is left out when there is none; the guest is greeted and gets his pyjamas, and the party begins.

## giftpilenodoor

- Cause: the place for the presents is looked for beside the front door, without a test whether there is one, and the error comes before the guests are called.
- When: In a house without a front door nobody ever comes to a gift giving party.
- Fix: such a house counts as one without room for the presents. EA has a notice for that, and the party goes on without the pile.

## promdatenull

- Cause: both steps that send teens to the prom use the Sim they have just made without a test.
- When: When one teen cannot be made, the dates of the other teens are not sent, and every NPC teen after him in the list misses the prom.
- Fix: a teen without a Sim is passed over, in the step for the dates and in the one for all NPC teens. The second one also ends as it should, so it can run again.

## Overlap

- `giftpilenodoor`, `feastcancel` and the bonfire and masquerade part of `partyleavecancel` are in the core patch list (docs/data/ilpatch-convert.csv, 99_s18a) and were not converted; they are now switches.
- `npcpartytext` (#1561) covers the text to an invited Sim and works with `npcpartycrash`. `partyguestdup` (#1114) hooks the same method as `partynexthost`; the two chain in either order. `bdayguests` (#1305) hooks the same method as the rent part of `invitelate` and chains too.
- `feastlateguest` (#1345) covers guests who arrive after the meal, `hostleftscore` (#1298) hosts who leave, `slumberbedtime` (#1297) the bedtime, `promrelated` (#1499) the phone call for the prom.
- `weddingguestpartner` (docs/9500) puts the partner of an engaged child on the guest list; `invitelate` puts everybody on that list on the one of a rented lot.
- simler90's core mod changes the outcome of parties and three planning methods of parties in town, none of the methods here.

## Looked at and left alone

- "An invited guest who is reset on the way never comes": not so. A reset drops the alarms first and stops the trip after that, so EA's callback for a failed trip runs and sets a new alarm that stays. Only a second reset within those five minutes loses him.
- After a great party, the invitation to the party of a celebrity leaves out members who may already socialise with that host. This can be meant as a door opener, so it stays.
- Prom events, carpool, king and queen: clean, or covered by earlier fixes.
- The other calls in Phone.cs: read for docs/573 and in the phone lead list; nothing new for parties and visits.
- Same shapes elsewhere: the holographic visit freezes six needs of its guests, who are visitors from another world and go when it ends; the filming job puts its listener back after a load.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`poolpartylate-force` is SIMULATED and has no op setup: one command makes a pool party of two NPCs that begins now, sets EA's hour to go home to 0 for
that moment and calls EA's `CheckIfGuestsNeedToGoHome`. The guest has an empty queue of the test's own meanwhile, so nobody walks. A control in the same
command: with the shortest time of the party over, the guest is sent home in both arms. Still to do by hand: a real pool party at 20:00.

Save (2026-12-26): the hooks on the prom, the late guests, the pool party and the feast keep no list enumerator while EA's methods wait, so a save made meanwhile can write them.
