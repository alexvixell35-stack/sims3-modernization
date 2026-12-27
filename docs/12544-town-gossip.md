# 12544. New families and some deaths never become gossip (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TownGossipKeep.cs`, check in `TownGossipKeepChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`Notifications`, `CreateHousehold`, `Gossip`, `GossipElement`, `GossipManager`). Mutation run: skipped (small fix).

| Switch | Default | Counters | What it does |
|---|---|---|---|
| `towngossipkeep` | on | new family would / fixed 120512 / 120513, death would / fixed 120514 / 120515, errors 120516 | a new family in town and nine kinds of death become gossip, as EA's other news does |

## Cause

- New family: `Notifications.OnFamilyMovedToTown` picks one of `Household.Sims` for the MovedIn gossip. The only sender of that event, `CreateHousehold`, sends it while the family has descriptions only and no bodies. The list is empty, so the gossip is never made. The newspaper article is made.
- Death: `Notifications.OnSimDied` lists 13 kinds of death and leaves at once for all others, also before the general Death gossip, which needs no text per kind. Left out for humans: Freeze, Thirst, MummyCurse, BluntForceTrauma, HumanStatue, WateryGrave, Jetpack, Causality, Robot.

## Fix

- Two hooks. EA's handler runs first and unchanged; the gossip it left out is then added with EA's `Gossip.AddGossip` (same list of 30, same rule against doubles).
- New family: only when no one of the household has a body. The person is drawn evenly among the family's humans of teen age or older. That limit is the one in EA's own search for somebody to gossip about; EA's handler itself has none.
- A piece of gossip works without a body: it holds the description, and the test, the score and the text read nothing else.
- Death: humans of the nine kinds who are dead by EA's `IsDead`. EA's handler has no further condition for the gossip of the other kinds.

## Not covered

- No phone call and no newspaper article for the nine kinds: EA has no words for them.
- Pets' deaths, and Sims who die in another world (`OnMiniSimDied`, a call only).
- Sims and families who leave the town.
- `gossipwedding` (docs/12381, another branch) hooks another method of the same class.

## Test

Repro `towngossipkeep-force`, queue `tools/harness/queues/force-towngossipkeep-1227.json` (Baseline-BP-Spring). A scratch household (an adult and a child without bodies) goes through EA's handler for a new family, then the adult's description through EA's handler for a death, once per kind and once with OldAge. No event is sent and nobody dies. The gossip list and the newspaper are set aside and put back in the same command.

- off: gossip 0 for the family, 0 of 9 deaths, 1 for old age: `verdict: BROKEN`
- on: gossip 1 for the family (never the child) with a text, 9 of 9 deaths, 1 for old age: `verdict: FIXED`
