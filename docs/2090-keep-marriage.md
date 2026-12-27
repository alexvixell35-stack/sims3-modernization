# 2090: a marriage that turns into a friendship

Switch `keepmarriage` (`kKeepMarriage`, default on). Files `KeepMarriage.cs`, `KeepMarriageChecks.cs`.

A player's married couple of the played family stood as "Friend", without the "Ex-wife / Ex-husband" mark. Nobody had broken up.

## What can do that

Every way EA ends a couple leaves a mark on the relationship: a break-up, a divorce, a split household and a death all add the `BreakUp` or `Divorce`
bit, and the state is then `Ex` or `ExSpouse`. NRaas StoryProgression uses the same calls. [decompiled] What writes another state over a couple without a mark is
a copy or a calculation:

1. **The way home from a trip.** `GameStates.PostTravelingFixUp` gives every Sim who stayed at home the state in the travel record
   (`SimDescription.MergeTravelInformation`), `Sim.Instantiate` does it for a Sim who came back (`LongTermRelationship.UpdateFromMiniRelationship`), and two who
   travelled together get a copy of the relationship from there (`CopyLtr`). None of them asks which side is older. With a record from before the wedding the
   couple are friends: the marriage bit is gone, no ex bit is set, and both still name each other as partner. That is the reported state.
2. **The state calculation.** `LongTermRelationship.CalculateLTRState` answers `Stranger` in simler90's core when the family record of one side has no Sim (EA's
   code crashes there). `ChangeState` then clears the partner, although the bits still say married.

How the record of the reported family got old is not known: EA refreshes all records on departure. The log lines below are there to catch it.

## The fix

- On the way home, a travel record that makes a couple anything else and holds no `Divorce`, `BreakUp`, `BreakEngagement` or `HaveBeenPartners` bit is older
  than the couple. It is brought up to date first; the rest of EA's method runs as before. A record with such a bit is news from the trip and counts.
- On the way out nothing changes: there the home world is the newer side.
- `ChangeState` ignores an answer that ends a couple of two adults while the bits still say couple and no ex bit is set.
- At a world load, two living Sims who name each other as partner but are no couple get back the state that their family record holds (married,
  engaged, going steady). No events, wishes or moodlets. This repairs a save that already lost it.
- Every other end of a couple without an ex mark is left alone and written to the log with its caller (at most 20 lines in a session).

Orders of the player are not touched: a break-up, a divorce and the relationship commands of NRaas MasterController set or clear the bits first.

Cost: a compare in `ChangeState`, which runs only when a relationship changes its state; one pass over the town's couples at a world load.

Save-safe: the fix writes only the two fields EA writes.

Not covered: NRaas Traveler has its own copy of the homecoming code.

## Test

`keepmarriage-force`: a married couple of the town goes through EA's own methods with the travel state set as on the way home (Bridgeport, 2026-12-27, with
simler90's core loaded):

| case | switch off | switch on |
|---|---|---|
| old travel record, one who stayed at home (`MergeTravelInformation`) | Friend, not married, no ex mark, still each other's partner | Spouse |
| the same record, one who came back (`UpdateFromMiniRelationship`) | the same | Spouse |
| both travelled (`CopyLtr`) | the same | Spouse |
| the state calculation answers Stranger (`ChangeState`) | Stranger, marked as married, partner gone | Spouse |
| a save that already lost it, at a world load | stays Friend | Spouse again |
| control: divorce on the trip | ExSpouse with the ex mark | the same |
| control: on the way out, the home world is the newer side | Friend | the same |
