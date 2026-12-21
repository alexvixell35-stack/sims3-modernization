# 2071: a Rare or ExtraordinarilyUnusual nanite terrarium cleaned on a trash pile can turn into a LiteNanite

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). In game: forced probe PASS (ball-1214l17, 2026-12-15).

Switches (default on): `nanitetrashrare` + `nanitetrashrarehh` (EA bug, so household Sims too). Code: `mods/ts3fixes/src/NaniteFix1215.cs`, rules in
`NaniteFix1215Core.cs`, self-check `tools/selftest/nanitefix1215`, status op `NaniteFix1215Check`. Counters 24120-24123, nothing saved.

**nanitetrashrare** [verified]. `FutureTrashPile.CleanWithNanites.Run` sets `insectType = LiteNanite`, then `RandomUtil.RandomChance(kChanceOfBetterNanite)` (50):
on a hit the switch upgrades only `Common` (Uncommon or Rare nanite) and `Uncommon` (Rare nanite); `Rare` and `ExtraordinarilyUnusual` fall through and stay LiteNanite,
a downgrade on the "better" roll. On a miss `InsectData.GetRandomInsect(rarity, typeof(NaniteData))` gives the same rarity. So half of all Rare / ExtraordinarilyUnusual terrariums
turn into the commonest nanite.
Hook: `Run` routes (yields), then reads the rarity, calls `Inventory.TryToRemove` and rolls, with no yield between `TryToRemove` and the pick. A pre-hook on `Run` registers the Sim
(a `finally` releases it and puts the tunable back); a hook on `Inventory.TryToRemove` that sees the registered Sim's own inventory remove a `NaniteTerrarium` above Uncommon sets
`kChanceOfBetterNanite` to 0 (`RandomChance(0)` never hits), so EA takes its own miss branch, the same-rarity pick; a hook on `InsectData.GetRandomInsect` (the miss branch's next call)
puts the number back. Other Sims' rolls are untouched. Cost when nobody cleans: one list-count check per `TryToRemove`.
Not touched: `naniteroutefail` (EpBatch1aLogic.cs). If a swap is refused the status op (`missed=`) shows it and EA's behaviour stays.

## Forced repro

Repro `nanitetrashrare-force`, queue `tools/harness/queues/force-pr1143-1221.json`. The agent step `nanitetrashrare_force` puts a Rare
terrarium in the selected Sim's inventory, places a future trash pile next to it and pushes EA's CleanWithNanites, off then on.
Counters: 24120 runs, 24121 would (switch off: left to EA's roll), 24122 fixed (chance zeroed), 24123 errors; `NaniteFix1215Check result`
logs them. Built from code, not yet run in game.
