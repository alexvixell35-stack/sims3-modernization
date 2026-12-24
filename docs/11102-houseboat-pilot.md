# 11102. Sailing a houseboat (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HouseboatPilot.cs`, checks in `HouseboatPilotChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `autopilotport` | on | 98050 / 98051 / 98052 | with the autopilot upgrade the helm offers "Return Houseboat To Port (Autopilot)" |
| `autopilothome` | on | 98053 / 98054 / 98055 | the Home button at sea sends the boat home on the autopilot |
| `autopilotreach` | on | 98056 / 98057 / 98058 | a place the houseboat cannot reach is greyed out in the cruise orders |
| `hbleavenotice` | on | 98059 / 98060 / 98061 | a notice when the houseboat sails while somebody of the family swims beside it |

98062-98069 are spare.

## autopilotport

- Cause: Houseboat.RequestAutopilotReturnToPort has one caller, the end of a rental; the upgrade the player paid for steers to any place on the sea, but not to the own port.
- When: Return Houseboat To Port ties a Sim to the helm for the whole way, autopilot or not.
- Fix: the helm gets one more entry, for the same Sims as Return Houseboat To Port: name from two texts of EA ("Return Houseboat To Port", "Autopilot"), order from EA (`Houseboat.RequestAutopilotReturnToPort`). It shows when the boat has the upgrade and a port, is not docked, the helm works, nobody stands at it, and the boat is not on its way there already. It acts at once, nobody walks to the helm. EA lets nobody stop a boat on its way to the port (it uses that way only after a rental); a trip the player ordered here stops with "Stop Houseboat" or an order at the helm, as every other autopilot trip.

## autopilothome

- Cause: the Home button of a Sim on his houseboat at sea sends him to the helm, also when the boat could sail home by itself.
- When: The Sim stands at the helm all the way.
- Fix: under the same conditions as `autopilotport` the button gives the boat EA's autopilot order and leaves the Sim where he is. In every other case EA's button runs (no upgrade, no port, a broken helm, somebody at the helm, a child).
- A trip the autopilot is on ends, and the trips that wait are dropped: EA's button takes the boat over at once, too. When the boat is on its way home already, or that order waits, the button answers "already in the queue". When the click falls between two legs of a trip, that trip is sailed to its end first.
- Why it is on: The user of this fork decided on 2026-12-23 that the game should work this way, so it is ON by default. Not tested in game: it is ON by that decision, not by a result. What the player loses: with the upgrade the Home button no longer sends the Sim to the helm; for that there is "Return Houseboat To Port" at the helm.

## Stopping the boat on its way home

EA's stop leaves an order home in the list, because EA lets nobody cancel it. Read again on 2026-12-23, both switches had two faults, now repaired: an order home that waited behind another trip survived "Stop Houseboat", and the boat then sailed home and could not be stopped; and a stop between two legs used up our note, so a second one did nothing. Orders home of the player that wait are now taken out by a stop, and the one that runs stays noted until it is over. The order after a rental stays EA's. The Sims on board stay on board. How far the port is plays no part; without a port of its own the boat is not sent. Read in the code, not tried in the game.

## autopilotreach

- Cause: Cruise Here and Cruise Here On Autopilot test only whether the camera may go there; Go Cruising also asks whether the boat may (Route.IsPointRoutable).
- When: The order to a shallow bay is taken and vanishes. On the autopilot nobody stands at the helm, so nobody even shakes his head.
- Fix: after EA's test passed, the houseboat's own route is asked for the point, and, because the boat stops within 10 m of it, for 16 points around it. When none is open the entry is greyed out with EA's text "Cannot reach".

## hbleavenotice

- Cause: a houseboat that sails off calls nobody back and says nothing; only small boats call their swimmers.
- When: Somebody goes for a swim, somebody else sails on: the player finds out when the swimmer is far away.
- Fix: when the houseboat begins to sail, every Sim of the player who lives on it and swims or dives beside it is named in one notice, with EA's own words for what he does ("Swimming", "Scuba Diving"). "Beside" is EA's own measure for being by a houseboat. One notice per departure: the legs of one trip (out of the port, over the sea, into the dock) follow each other within ten minutes and count once. The boat does not wait.

## Overlap

- `hbdockretry` (#1374, corrected 2026-12-22) lets the autopilot retry a blocked dock three times; with it `autopilotport` gets home past a Sim on the gangway.
- `houseboathelmend` (#1037) sends stalled NPC boats home with the same EA call. `hbautopilotload` (#1727) restarts an autopilot lost at a load, this one included.
- `helmportkeep` (#1378) and simler90's core mod change Abandon Port and Move To Port (docs/data/mod-method-diff.csv); neither is touched here. The table lists none of the methods swapped here.

## Looked at and left alone

- No text of EA says that a houseboat leaves without somebody, so the notice names the Sim and what he does.
- Go Cruising has its own test for reachable water and is unchanged.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

In game (2026-12-24, job r24-ip01b): `autopilotport` off BROKEN, on FIXED. The other three gave no verdict, their set-up failed. Since then each of them is
one command that calls EA's own method (HudModel.PushGoHome, Helm.SharedCruiseHereTerrainTests, Houseboat.SetStatus) with the values set for that call:
SIMULATED, nobody walks, swims or steers. Not run in game yet. The search of that job, up to 900 m around the active Sim, found no sea water that is shut to
a houseboat; when the wider search finds none either, the test uses a point on land and its line says so. How often a player meets such water is not known.

## Another save in the same session

What the two switches note about a boat ends with the world: before, a rest noted later than the clock of an earlier save kept the leave notice away until the boat had stopped once more. The order home is now remembered as the order itself, not as the boat: a boat once sent home by the player no longer counts as sent by him when a rental ends later. Read in the code, not tried in the game.
