# Handoff: clouded-doorjig-1211 (WIP, stopped at the context cap)

Done: part B in source. `CbDoorJigs` (CloudedBorn.cs) reads each lot rabbit hole's own jigs per hole and door slot (combo pieces on
their proxy); `CbKeptNote` drops them from the kept spawns and hidden ids; `CbSettleKept` never moves a jig. identitykeep 16/16 source
mutants. NOT compiled (no game-copy junction in this worktree), no build registered, not run live.
sRkKeep / RkKeptRef / RkArm do not exist on 286d77895; identity pairing is a class count only, so it needs no change.

Left:
1. Link game-copy, `node tools/setup/build-fixes.ts --tag <name>`, register, `builds.ts check`; `gate-check --record-mutation` (6 new
   mutants); selftests cloudedborn, cloudedcensus, epcensus, recloud, householdexempt.
2. repros.json `clouded-hbdock-ip` + queue `clouded-hbdock-ip-1209-1208z`: candidates line = `units=0 ports refused=[1-9]\d* household sails True`.
   Drop mark units whole, marked unit, born visual capture unit, hbvis mark/list/shown/quit shown=[1-9], and the copied lines with 0 hits
   on 1208y (manifest, npcpick, roundtrip, hold left, arch-twins x2, spawn lot, counters x2, clouded summary). Regex
   `^ts3fixes: recloud unit out unit=...` (count 2), with regexCases. Keep the live-capture and departure-gate lines.
3. Queue `clouded-hbsail-1211-1208z` (29-hb-sailing.sh), both jobs: keep held, a regex fix is not enough. Same wrong units/sails lines,
   and H0 logs only born decks (HsWorldLoaded, CbIndex) while "sail" refuses without one (HsDeckBorn); a new game has none.

Design answer [verified in source]: no mark runs on a save load (CloudedBorn.cs, savedLoad: no .world source), so the household is
never asked there. The born mark runs at new-game world start with no active household (Household.ActiveHousehold = Sim.ActiveActor's).
Save-load deferral stages its list at save time with the household known, but never builds houseboat units, so it refuses them.
So load-time houseboat clouding, and sailing with it, never runs. Proposed: once the household is known (the Cb2Step due rule), feed NPC
units to the existing unit re-cloud (RcUnitRun, passed live on 1208y), keeping hull and gangway live. Unknown still = household.
Unexplained: `in-differ 4` in the 1208y re-cloud status.
