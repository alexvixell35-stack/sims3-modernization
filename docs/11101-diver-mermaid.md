# 11101. Divers and mermaids (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/DiverMermaid.cs`, checks in `DiverMermaidChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `mermaidleaveboat` | off | 98030 / 98031 / 98032 | a grown mermaid leaves a houseboat at sea by the ladder and swims to land |
| `divetired` | on | 98033 / 98034 / 98035 | a tired Sim does not dive of his own free will |
| `diveagain` | on | 98036 / 98037 / 98038 | a dive the player ordered goes on after the pause for breath |

98039-98049 are spare.

## mermaidleaveboat

- Cause: EA's route options give a grown mermaid no boat (SimRoutingComponent.SetRouteOptions) because she swims, and the way off a houseboat at sea switches swimming off (ExitHouseboatThroughBoat) because one takes a boat; EA turned the boat back on for her only on visits to dive lots.
- When: Visit, Go Here on land and a job without a carpool would fail while the boat is at sea. This effect is INFERRED from the two options, not seen: the off arm of the repro shows whether a plan fails and she stays aboard. NOBUG in the off arm means the lead is wrong and the switch goes.
- Fix: OFF. When every Sim of the group is a grown mermaid and the boat lies still at sea, `SimShouldEnterWaterThroughLadder` answers yes; its three users in EA's code (route plan, houseboat jig, ladder portal) then send her down the ladder, and she swims on. While the boat sails there is no ladder: the option `EnablePlanningAsBoat` goes on for that plan, EA's own line for a mermaid on her way to a dive lot. A docked boat, a visit to a dive lot, and a mermaid with a child or pet in her arms are left to EA.

## divetired

- Cause: ScubaDive may be chosen by free will and advertises Fun 100, and neither its test nor its tuning knows Fatigued or Exhausted; GetInPool refuses both.
- When: An exhausted Sim begins to drown when the swim posture starts, so also when he comes back up from a dive he chose himself.
- Fix: after EA's test passed, a choice by free will is refused for a Sim with Fatigued, Exhausted or ExhaustedPet, the list of `GetInPool`. Orders of the player pass, and so do grown mermaids, whom swimming never tires.

## diveagain

- Cause: after every dive a Sim must wait (shipped kWaitToDiveTimePerLevel, 160 to 60 minutes by skill level), and the order is over when the air is.
- When: To dive for an afternoon the player watches the Repressurizing moodlet and orders each dive again.
- Fix: when a dive the player ordered ends because the air is out (Gasping For Air, not his own Return To Surface), the Sim dives again when Repressurizing ends. Only when nothing was ordered since, no need shows a bad moodlet, the Sim is not tired, still at the same dive lot in the water or in a boat that lies still, and EA's dive tests pass. The order can be cancelled like the first; any other order ends it. The diving suit stays the one he chose. Of this session only: nothing is saved.

## Overlap

- `oceanswimtired` (#1391) and `poolswimtired` (#1396) are the same rule for sea and pool. They leave mermaids out while `mermaidnodrown` (#1677) is on. A dive needs no such condition: `divetired` leaves grown mermaids out always, as they breathe under water.
- `gaspsurface` (#1369) and `surfacefallback` (#1722) bring a Sim up when the air is out; `diveagain` begins when he is up, whoever brought him.
- `diveboatwait` (docs/11100, own branch): the boat is still there between the dives.
- simler90: docs/data/mod-method-diff.csv lists none of the methods swapped here.

## Looked at and left alone

- `GoHereAndScubaDive` is not open to free will (tuning), and `ProxyGoToTargetsLotAndScubaDive` advertises nothing.
- The way onto a houseboat (`EnterHouseboatThroughBoat`) sets its options itself; mermaids come home without trouble.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Another save in the same session

What was noted about a running dive is forgotten when the world is left, so a save made under water no longer takes over the order of the game played before. Read in the code, not tried in the game.
