# 4007. Story pickers in one pass (sppickfast, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `sppickfast` (tuning `kSpPickFast`), default ON (performance).
Source `mods/ts3fixes/src/SpPickFast.cs`, check `Fixes.SpPickFastCheck run|result` (`SpPickFastChecks.cs`).

## The problem

- [verified, decompiled `StoryAction.SelectRandomHousehold`, `SelectRandomSimDescription`, `IsFullProtected`] Every
  story action picks its households and Sims with these two methods. Each call walks every household (and every
  member), adds every item that passes to a new `List`, and takes one at random. A story round builds several actions
  per bad demographic and each one picks once or twice, so each round allocates lists as long as the town and drops
  them at once.
- The filters run dear-first: for a major action `IsFullProtected` walks every member and fetches (creating it when
  missing) a `MiniSimDescription` before the cheap forced-bucket test can rule the item out.
- Building the whole list to take one item is a work-saving shortcut; the result needs only one pass.

## Fix

Swaps of `SelectRandomHousehold` and the 3-argument `SelectRandomSimDescription` (the 2-argument one calls it):

- the same filters (not special, not active, not the travel household, the forced bucket, the caller's predicate, the
  full-protection rule `ProtectionFlags & FullFromOccupationJob` for major actions), in one pass without a list;
- reservoir sampling: the n-th item that passes replaces the pick with chance 1/n, so every passing item stays equally
  likely (the check's rows enumerate all draw sequences for 4 items);
- cheap tests first (bucket, then predicate), the protection test last, so fewer MiniSimDescriptions are fetched or
  created.

The result set and its odds are EA's; which item a given random draw returns differs, and the random generator is
called once per passing item instead of once per pick. No EA tuning value changes.

Existing hooks: upstream's `spoccultpick` (`BSpOccultHook`, Batch588Logic.cs) already replaces
`FindOccultSimDescription` with a call to `SelectRandomSimDescription`, so it runs through this hook with no second swap.
`StoryAction` is not changed by simler90's core mod (docs/data/mod-method-diff.csv); its predicates (for example its
`GetJob+SimSearchContext.IsValid`) still run as the caller's predicate.

The hook holds no enumerator or closure across a game call (`waitinglocals`): the game cannot save one that is asleep at that moment.

## Counters

| Slot | Meaning |
|------|---------|
| 37670 | would: picks EA made, runtime switch off |
| 37671 | household picks |
| 37672 | Sim picks |
| 37673 | errors (EA's pick) |

## Proof status

Forced repro `sppickfast-force`, queue `tools/harness/queues/force-sppickfast-1222.json`. The agent step builds a
`MergeHouseholds` (a major action, so the protection test runs) with EA's factory and calls both selectors 300 times
each by reflection. Each result is checked against EA's filters, and the spread of results, the time taken and the
heap growth are reported (the last two for information). Off must raise `would` 37670, on 37671 / 37672 with every pick
inside EA's filters and more than one distinct pick, errors 37673 at 0. Built from code, not yet run in game; the
saving is not measured in game yet.
