# 8300. Boats and houseboats (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BoatFixes.cs`, checks in `BoatFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `rowboatseat` | on | 70000 / 70001 / 70002 | a Sim who climbs back into a rowboat gets a free seat |
| `boatgetinflag` | on | 70003 / 70004 / 70005 | a boat whose "somebody is getting in" mark was left behind can be boarded again |
| `boatstowfree` | on | 70006 / 70007 / 70008 | a boat nobody took out in the end is free again at once |
| `waterskiqueued` | on | 70009 / 70010 / 70011 | cancelling a waiting Waterski order changes no clothes and drops no other skier |
| `waterskistandin` | on | 70012 / 70013 / 70014 | the passenger who takes the helm for "Waterski" of the driver is freed of actions he chose himself |
| `hbentryplace` | on | 70015 / 70016 / 70017 | with no free spot at the houseboat entrance the Sim goes aboard at the entrance itself |
| `hbautopilotload` | on | 70018 / 70019 / 70020 | a houseboat on autopilot that lost its worker at a load goes on to its goals |

70021-70029 are spare.

## rowboatseat

- Cause: BoatRowBoat picks the seat by the head count and gives none when that one seat is taken; the base class tries the old seat, then any free one, and takes the Sim off the swimmers list; the rowboat does neither.
- When: Two passengers sit left and right. The left one dives in and comes back: the head count is two again, so EA asks for the right seat, which is taken. The Sim stays invisible or stands inside another passenger. He also stays on the swimmers list and is called back aboard at later starts.
- Fix: when EA finds no seat, the free one is used: the back seats first, the second rower's seat only with three passengers. The Sim is taken off the swimmers list, as the base class does for every other boat.

## boatgetinflag

- Cause: Boat.SimIsGettingIn is set before a boarding and cleared after it without a finally, and it is saved.
- When: A boarding that ends in an error or a reset leaves the mark. From then on every Sim waits at the boat and the boarding fails.
- Fix: when the wait runs out and no Sim is on his way into this boat, the wait runs once more (a seat change may just be slow). If the mark still stands, it is cleared and the Sim boards.

## boatstowfree

- Cause: the search for a boat marks it as taken (PendingUse); only parking takes the mark off, and a boarding that ends in the wait at the shore never parks.
- When: The player cancels, or a new plan goes on foot. The boat on its post or in the pocket is then refused to the whole family, cannot be picked up, and they take the water taxi.
- Fix: when a boarding ends before the boat was taken out, the mark goes off at once. Only for a boat that is still on its post, on its trailer or in a pocket, with nobody in it.

## waterskiqueued

- Cause: WaterskiSki.Cleanup never asks whether the skiing began.
- When: Cancel "Waterski" while it waits in the queue: the Sim is in swimwear at once, and the boat forgets the Sim who is skiing behind it.
- Fix: clothes change only when this action put the skis on, and the skier behind the boat is kept when he is another Sim, or the same Sim with an earlier Waterski that goes on (this last case is not in the forced repro). A Waterski run that began ends as before.

## waterskistandin

- Cause: the wait for the passenger ends one action and then looks for a moment without any for 15 minutes.
- When: A passenger with a few autonomous actions in the queue goes from one to the next, so the order of the driver ends without a sign.
- Fix: the passenger's waiting autonomous actions are dropped and his autonomy rests until EA's wait is over. An order of the player in his queue is never touched; then EA's wait may still fail, as today.

## hbentryplace

- Cause: Houseboat.PlaceSimAtEntrance gives up when the search finds no spot, and neither of its two callers in the boat code reads that.
- When: A crowded deck: the Sim leaves the boat where it is, beside the houseboat, and his walk from there fails.
- Fix: with no free spot the Sim is put at EA's own entrance slot. He may overlap with another Sim there for a moment.

## hbautopilotload

- Cause: the list of autopilot goals and the current route are saved with the boat; the worker that sails them is a saved task, and the game drops a saved task when one of its methods changed (a game or mod update); nothing starts it again.
- When: Save in mid-cruise, update a mod, load: the boat stands still, every new autopilot order and "Return to Port" only queues behind the dead goal, and a Sim at the helm waits for ever.
- Fix: after a load every houseboat on autopilot is looked at every five sim-minutes. One that has not moved in 20 minutes, has no Sim at the helm and is in none of EA's own holds gets the boat part of EA's own reset (route, status, footprint) and the same goals again, in EA's worker. If it still does not move, it stops where it is and can be steered. No Sim, object or visitor on board is moved or reset. Nothing in the save or load code changes, and a boat whose worker came back is left alone.

## Overlap

- simler90's core mod changes `GetInBoatRouteAction.PerformAction` (docs/data/mod-method-diff.csv), which `boatstowfree` swaps. The swap acts after that method returns and changes nothing in it. The table lists none of the other methods swapped here.
- `vehgetinleak` (and `vehresetpocket`, open) also swap `PerformAction`; they deal with boats that were taken out, `boatstowfree` with boats that were not.
- `boatstaleswimmer` guards the walk over the swimmers list; `boatdriverhandoff` and `boatskireboard` (open) touch other methods.
- `houseboatgangwayrescue` puts Sims at the same entrance after the fact; it now also gets a place on a full deck.

## Looked at and left alone

- `BoatTaxi` gives no seat on purpose (hidden riders). The seats of all other boats use the base class, which is right.
- A driver who is reset at the helm: EA resets the houseboat with him, so nothing is left behind.
- `BecomeDriver` clears the "getting in" mark in a finally.
- Boats left loose after they were taken out: `vehresetpocket` and `vehgetinleak`.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
