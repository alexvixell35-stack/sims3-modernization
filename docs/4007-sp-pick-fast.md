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

## Together with other fixes (2 January 2027)

Two other pull requests hook the same two methods. `Patch` stacks hooks: the last one installed runs first and holds the
one before it in its `...Orig` method. This hook picks by itself, so it skipped whatever lay under it [read in the code
of the branches, not seen in the game]:

| Fix | Pull request | Method | Actions it steers | Installed |
|-----|--------------|--------|-------------------|-----------|
| `homelesskin` (`HmkHook.PickHook`, 119191-119194) | 2085 | `SelectRandomHousehold` | `MoveInHousehold` | in `Apply`, always before this fix |
| `occultreason` (`TroPickHook.PickHook`, 119220-119222) | 2086 | `SelectRandomSimDescription`, 3 arguments | `AddVampires`, `AddWerewolves`, `AddWitches`, `AddFairies`, `AddMermaids` | in `ApplyTuned`, before this fix as the branches stand |

- At its install this fix looks whether another hook is already on the method. If so, the actions in the table go to that
  hook, and EA's own list is built for them. All other actions keep the one-pass pick.
- The switch of the other fix is not asked: with it off its hook must still run, because its off arm counts `would`.
- A hook installed after this one runs first and calls this one, so both work and nothing is handed over.
- Without the other fixes nothing lies under this one, and every pick is made in one pass as before.
- `townmatch` hooks the 2-argument `SelectRandomSimDescription`, which calls the 3-argument one: no clash.
- Another fix on these two methods that steers other actions must be added to `PqSteeredHousehold` / `PqSteeredSim`.

## Counters

| Slot | Meaning |
|------|---------|
| 37670 | would: picks EA made, runtime switch off |
| 37671 | household picks |
| 37672 | Sim picks |
| 37673 | errors (EA's pick) |

The `run` and `result` lines end with `handed over: move-ins yes|no, new occults yes|no`.

## Proof status

Forced repro `sppickfast-force`, queue `tools/harness/queues/force-sppickfast-1222.json`. The agent step builds a
`MergeHouseholds` (a major action, so the protection test runs) with EA's factory and calls both selectors 300 times
each by reflection. Each result is checked against EA's filters, and the spread of results, the time taken and the
heap growth are reported (the last two for information). Off must raise `would` 37670, on 37671 / 37672 with every pick
inside EA's filters and more than one distinct pick, errors 37673 at 0. In a build that also has
pull request 2085 the same step builds 20 `Move In Household` actions (none is executed) and `homelesskin` must be asked
20 times in both arms; without 2085 the line says `homelesskin not in this build` and this part proves nothing. The
hand-over to `occultreason` (2086) has no forced check here. Run in game 2 January 2027 (see the end); the
saving is not measured in game yet.

## Run of 2 January 2027, multi-29n: together with the fixes it clashed with

Sunset Valley, off and on.

| Build with #2085 and #2086 | Off | On |
|---|---|---|
| Time for 600 picks | 86 ms | 74 ms |
| Picks outside the game's own filters | 0 | 0 |
| Move-ins handed to `homelesskin` | yes | yes |
| New occults handed to `occultreason` | yes | yes |

The test passes only when `homelesskin` is asked all 20 times. `occultreason-force` of #2086 passed in the same game: of 60 choices for a new vampire, 2 were a fan or friend of one without it and 60 with it. `homelesskin-force` of #2085 could not start: this town had no homeless family with relatives in town.
