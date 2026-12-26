# 6203. Cheaper witch tests (witchspellgate, haswandfast, 2026-12-22)

Status: built from code, NOT RUN in game, gain not measured yet. Source and checks: `mods/ts3fixes/src/WitchPerf.cs`. Both default ON: the
answers are the same as EA's, with less work. They apply to all Sims.

| Switch | Tuning | Counters |
|---|---|---|
| `witchspellgate` | `kWitchSpellGate` | 51060 tunings that would be gated, 51061 gated, 51062 errors |
| `haswandfast` | `kHasWandFast` | 51063 calls EA's way, 51064 calls the short way, 51065 errors |

51066-51079 are spare.

## witchspellgate

[verified, decompiled and shipped tuning] Every Sim carries ten spell interactions as a target. Seven of them (Good Luck, Love, Sunlight,
Pestilence, Fire Blast, Ice Blast, Toadify) advertise Fun, Social or anger. A Sim's search for one of those tests them against every Sim in
reach. `InteractionDefinition.Test` runs in this order:

1. tuning flags, then `Autonomy.CheckAvailability` (age, world, traits, skill, lot, **occult**);
2. `UpdateCacheIfNeeded`, `CommonTests`, `SpecialCaseTests`;
3. the spell's own `Test`, which says no to every Sim that is no witch.

EA's tuning has a filter for step 1 (`OccultRestrictionType`). The werewolf, genie, unicorn and mermaid interactions use it. The witch
tunings all leave it at `Ignore`, so step 2 runs for nothing for almost every Sim in town.

Fix: 17 spell tunings (the ten above plus Practice, Upgrade, Convert, Reanimate, Ice Blast on plumbing, Fire Blast on ground and
Restoration) get `Inclusive` with every occult allowed and humans not. `CheckAvailability` then refuses a Sim **without any** occult.

- Same result: each of these spells needs `WitchHiddenTrait` or a wand owned by a witch, so such a Sim was refused before too. A Sim with an
  occult still reaches the spell's own test, so a hybrid made by a mod keeps its spells. Only the internal reason code differs.
- It is data in memory only, as in `simbotworld` (docs/870). No method is swapped, nothing is saved, and no balance value is touched.
- A tuning that is not in EA's shape (another mod restricts it) is left alone.
- The switch is read at startup, at world load and by `Fixes.WitchSpellGateSync()`. Flipping it at runtime needs that call.
- Not included: Ice Blast on a fire and the two statue spells, whose own test order differs. They are rare targets.

## haswandfast

`MagicWand.HasWand` calls `Inventory.FindAll<MagicWand>`, which visits every item in the inventory and builds a list, only to ask whether it
is empty. For a witch it runs once per spell and target. `Inventory.AmountIn<MagicWand>` looks at one item per stack and builds nothing. EA
uses it for the same question in `Sim.GrantMagicWand`.

## Leads not built

- **C1, Magically Upgrade entries for every Sim:** only the menu code calls `InteractionObjectPair.AddInteractions` [verified: its callers are
  `GameObject`, `Sim`, `Urnstone` and `Posture` menu lists]. Autonomy tests the plain entry. The cost is a few strings per click.
- **C4, Animal Familiar added again on every environment update:** one household walk and one inventory list per witch every 2 sim-minutes. The
  code is in the middle of `SimUpdate.CalculateSimEnvironmentScore`, which `unseenthrottle` and the autonomy offload already swap. A fix
  would mean a copy of that whole method, for a few Sims.

Behaviour in a larger world: both save more, because more Sims are in reach of a search.

## Repros

`<switch>-force` with queue `force-<switch>-1222` and agent step `<switch>_force`. Both print the time of a fixed number of calls, so one run
also gives the first measurement.
