# 9903. Out of the swimwear before going inside (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SwimIndoors.cs`, checks in `SwimIndoorsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How EA does it:

- `SimScriptAdaptor.CheckForClothingChangesBeforeRouting` runs before every walk of a child or older Sim. From the garden into the house it returns early, and from room to room `LeavingRoom` changes pyjamas only.
- `RoutingComponent` takes off outerwear when a walk that began outside ends inside (Seasons).
- EA's switch "how long the player's choice of clothes counts" (`kClothingChangeHoursPlayerChoiceIsSticky`) is 0 in the shipped game, so EA's own test for the player's choice never holds. That is why this fix compares the times itself.
- Nothing is saved: after loading, a Sim whose clothes the player ever chose is left alone until he was seen in something else.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `swimindoors` | on | 86060 / 86061 / 86062 | a Sim who comes in from the pool to do something else puts his clothes on again |

86063-86069 are spare.

## swimindoors

- Cause: EA changes a Sim out of pyjamas and outerwear at the door, but nothing changes him out of swimwear until the next wash, night, day at work or trip.
- When: Every home with a pool, every swim: the family cooks, eats and watches TV in swimwear for the rest of the day.
- Fix: when a Sim in swimwear stands outside and is about to walk to a place inside, he changes with one spin before he sets off, by EA's own method and with EA's own reason for leaving a room in the wrong clothes. He puts on everyday clothes, or the clothes of a party that is about to start.

  He keeps the swimwear when
  - what he does, or does next, is about water: pool, hot tub, shower, bath, toilet, sink, sauna;
  - he changes there anyway: bed, gym machine, dresser;
  - somebody swims in an indoor pool on the lot, or the room he goes to has a pool;
  - the lot is a beach or a houseboat, or he is at a pool party;
  - the player chose the swimwear. EA notes the time of the player's last choice; the Sim is left alone until he was seen in other clothes after it;
  - he works there (service, role, on duty), is a mermaid, or something forbids other clothes;
  - he is in an emergency (anything above a player order);
  - he was changed this way less than one sim-hour ago. This hour is our own number, there is no EA value for it.

  Traits still count: an Inappropriate Sim stays in swimwear, an Insane one picks something at random. An order of the player is carried out as given; the spin comes first, as with pyjamas.

## Overlap

- `outfitofflotstale`, `toweloutdoors` and `bathpjpick` (open PRs) deal with other moments; none swaps this method.
- docs/data/mod-method-diff.csv: simler90's core mod does not replace this method. A player with that mod sees the same.
- The spin waits, so a save made in that second holds this method on the Sim's stack, as with the other fixes that wait (docs/293; the swap-stack-audit row says how it is resolved).

## Looked at and left alone

- Workout clothes: not part of the decision, and EA leaves them on by design.
- Coming home in swimwear from another lot: EA changes the Sim when he leaves that lot.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
