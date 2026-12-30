# Handoff: bugfix/clouded-deeds-1213 (2026-12-13, EA laptop)

Base: dev `merge/cand-1212e-ea-1213` fe33f5366. Nothing ran in the game. Details: docs/1003 §7, docs/51 §857.

## Done
- One helper for household properties (`HouseholdDeeds.cs`, rules in `CloudedCore.DeedLot` / `DeedHolds`), used at seven sites.
- The in-play re-cloud trigger passes over NPC workers hidden inside a rabbit hole; household, selected and unknown-scope Sims still hold the lot.
- Self-tests run one by one, all green: cloudeddeeds, rhcloud, recloudtrigger (these three with mutants), householdexempt, cloudedcarry, recloud, unloaddesim, frozenpageout, keepkinds, cloudedcensusflags, cloudedsaveloadgroups, farobj, faron, hhshared, hhaudit, rhlive, cloudednativeguard. Both editions compile.
- Queues `clouded-rabbithole-1211-rerun2-1213` (Steam) and `-ea`: three jobs. Their rules were checked with a throwaway copy pinned to int1212c-ea169; its only complaints were the trigger switch and the new log line that the old build lacks. Not armed.

## Left
1. Merge into the candidate; build and register the sets. The queue pins say `integration-1212e` (0.36.362-int1212e) and `int1212e-ea169` (0.36.362-int1212eea1).
2. Other set names: `node tools/harness/repin.ts <set> --queues clouded-rabbithole-1211-rerun2-1213` (or `-ea`).
3. Run both queues. Read in `sv-rh-auto`: `recloud-auto: rh lots>=1 inside>=1 player=0`, no `household deed: object` line.
4. All jobs pass on both editions: merge `feature/rabbitholecloud-on-1213` (RabbitHoleCloud=1).
5. `bugfix/ini-recloudkeep-1213` is stacked on this branch: merge it after this one, never before.

## Not done
- No native build, `run-mutants.ts` or `selftest-all.ts` (a game chain ran). No native source changed here.
- No save with a real partnership was tested; the offline cases cover it.
- `FindProperty(Lot)` in UnseenFallbackLoop, UnseenService88 and DishPileCap has the same gap. Not clouding, ships in v0.3.5, not changed.
