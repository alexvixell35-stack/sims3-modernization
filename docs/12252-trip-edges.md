# 12252. What a trip cuts off: a party, a booked visit, an order (2026-12-23)

Status: the three `-force` repros ran in game (r22-new5m: off BROKEN, on FIXED) and `tripedges-save` passed (r34-save01); a real trip and the new `tripedges-trip` have NOT RUN. Source `mods/ts3fixes/src/TripEdges.cs`, checks in `TripEdgesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

All three have one root: a change of worlds takes something away that the family has started, and says nothing. What was found in EA's code is in the parts below; none of it was seen in the game yet.

The order at the end of a trip: `GameStates.ReturnFromVacationWorld` puts up the loading screen and resets the family, `SwitchWorlds` stores moodlets and wishes and moves the family out, and each Sim who goes tells his parties that he is gone. The host is among them, and `HostedSituation` then only calls `Exit`.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `partytripend` | on | 115250 / 115251 / 115252 | a party that is on when a trip or term ends gets its result |
| `foreignvisittrip` | on | 115253 / 115254 / 115255 | a visit booked with friends from abroad outlives a trip |
| `svctravelreorder` | on | 115256 / 115257 / 115258 | a repairman or a pizza on the way when the family leaves is ordered again |

115259-115279 are spare.

## partytripend

- Cause: the result of a party (notice, moodlet, score, the event "party over") is given only when the guests or the hosts leave the lot. The way home takes the host out of the world, and then the party just stops.
- When: A trip or a university term ends while your Sim gives a party. Trips end by themselves, so a party on the last evening is enough.
- Fix: before the loading screen of the way home, each party of the family that a guest has come to is ended through EA's own state for "all hosts have left". That gives the notice, the moodlet, the event and the points once. EA scores only guests who have left, so the guests who are there leave first, through EA's own step. EA remembers that a party has had its result; such a party is left alone, and so is one no guest has come to. A result is also given in the first two hours, in which EA waits with it, because there is no later moment. A birthday party without the cake and a wedding party without the wedding count as failed, as EA has it when the hosts leave. In the first minute at home EA's notice is shown again, because EA empties the notices with the old world. The moodlet is given again if it was lost: of the five only "Threw a Great Party" is marked as one that travels. It then starts with its full time. No dialog is opened, and one that a wish or an opportunity might open is closed by EA's own first step of the loading screen. If our step fails, the exception is counted and EA's way home goes on. The result is given once, also when EA starts the way home twice.

## foreignvisittrip

- Cause: before each trip EA ends every visit from abroad, so that no guest is left in town. This also ends visits that are only booked and have no guest yet, without a word.
- When: You invite friends from abroad for 9:00, travel before that and come home at the same hour, because the time at home stands still. Nobody comes.
- Fix: a booked visit without a guest yet is left out when EA ends the visits before a trip. EA writes the save of the home town while the whole family is still in it: the travellers are only reset, which does not end a visit, and nobody is taken out before the save is written. So the host, the visit and its alarms, which EA marks as kept in the save, are in that save, and on the return EA loads it and gives the host of the save what he went through on the trip. The visit takes place at its time. EA ends it without a word if the host's body is made anew, which happens when he reached another age on the trip, or if he died. A dead host with a grave at home keeps his body and only leaves the family; his booked visit is ended one minute after the return with EA's own `Exit`. A visit that has no host any more before the trip is not kept. If the time has passed, EA's own check shows its notice that the visitors did not come. Before the guests are made, each record is replaced by the current one, because a trip may have renewed it; a guest who has died or lives in town by now is left out. One who is in town only as a visitor: see Overlap. When the family moves to another town for good, the visits end as before.

## svctravelreorder

- Cause: an order is crossed off as soon as the worker is made, and the start of a trip takes the worker away.
- When: You call the repairman or order a pizza and leave on a trip before he is there. Back home nobody comes. No money was taken.
- Fix: an order of the family's home whose worker has not begun is placed again with EA's own `MakeServiceRequest`, after EA has taken the workers away. EA keeps the open order in the save of the home town and sends somebody after the return. Nothing has to be paid back, because both services take the money only at the end. Only the repairman and the pizza: repeated orders (maid, gardener) stay anyway, EA leaves the butler alone, and police and fire brigade must not come days later. A repairman who is already at work is not sent again, and none is ordered when nothing at home is broken any more. The clock at home stands still during a trip, so by that clock the pizza comes about when it was due, although days have passed abroad. If the family moves house in town, EA clears the orders of the old home. A move to another town places no order.

## Overlap

- `foreignvisitdup` (#1367, docs/2753) swaps the same method, `UnpackForeignVisitors`. It is there for a booked friend who is in town already another way, as a tourist or a graduation guest: the Sim who is here joins the visit. Until 2 January 2027 `foreignvisittrip` struck every guest who is in the world, so `foreignvisitdup` never found one and the friend did not come. Now a guest in EA's tourist household, where EA puts each of them, stays on the list while `foreignvisitdup` is on (at load too, because its hook goes in only then). Without it he is left out as before, or EA would make a second copy of him. One who really lives here is left out in both cases. The order of the two hooks does not matter.
- `partybuffstay` (#1912, docs/12230) starts the timers of two guest moodlets when a party is over for any reason. It gives no result. Both run together.
- `hostleftscore` (#1298, docs/2542) scores the guests when every host leaves. Here they have been scored already and are no longer on the list, so nothing is counted twice.
- `partyoutcome` (docs/554) corrects `GetPartyOutcome`. This fix calls that method and gets its answer.
- `adoptpetarrive` (#1923) and #1774 treat other services. No open PR was found that names the methods swapped here.
- simler90's core mod replaces `OnStartedPartyFinishes` and `GetPartyOutcome` (by the method table). Both are called, so its version decides. The table has no entry for the visit from abroad.
- `tripgrow1223` (#1938) works on the way home after the import, on other methods.

## Looked at and left alone

- A notice when a party is booked for a time after the end of the trip: EA ships only texts of the kind "Your vacation will be over in one day" and none that says you will not be there. Left out, because we add no texts of our own.
- One number is our own: the notice, the moodlet and the check for a visit without a host come one sim-minute after the return, so that the
  loading screen is over.
- Saving: the notice at home and the second moodlet are kept in memory only, between the end of the trip and the first minute at home. Who saves and quits within that first minute loses both. Nothing of ours is written to the save. A kept visit and an open order are stored in EA's own fields.
- A visit whose guests are already in town ends before a trip as before, and so does a visit by hologram.
- A party at home that is on when the family leaves for a trip: not looked at.
- A party of a Sim who left the trip early: he is no longer in the family at that moment, and his party gets no result.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
The party repro calls the step in front of the way home and then ends the party as EA does; it does not start a trip. `tripedges-trip` covers the first minute at home. The other two call EA's own steps before a trip.

- `foreignvisittrip-force`, step `both` (2027-01-02, NOT RUN): simulated. A Sim from town stands for a friend who is here as a visitor, and EA's own step is called with our hooks. The answer says whether `foreignvisitdup` is in the build. With it: he is the guest, `FIXED`. Without it or with it off: nobody comes and no copy is made, `ALONE`. `CLASH` is the old fault. Only a build with #1367 and #1944 shows the combined case.
- `tripedges-save`: A visit that was kept over the step before a trip has to be there after a save and a load, and the order too. Before and after the load: one visit with one guest and a host, the repairman ordered or on his way; no script error.
- `tripedges-trip`: simulated, no trip. A party with one guest, our step before the way home, the moodlet taken away as the change of world does, then our step of the first minute at home. Off: no moodlet. On: the same moodlet is there again. That EA's way home and the return call our two steps is read in EA's code, not forced in game.

Save (2026-12-26): the hook on the end of the foreign visits keeps no list enumerator while EA's method waits, so a save made meanwhile can write it.
