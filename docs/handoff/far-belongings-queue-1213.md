# Belongings queue: state (2026-12-13, branch bugfix/far-belongings-1213, WIP)

Done, not run in the game:
- `tools/harness/npc-ledger.ts`: actions belong-seed, belong-base, belong-home, belong-out, belong-away, belong-check, opp-start, opp-cloud, opp-check (the header lists them). belong-out and opp-cloud wait for the re-cloud's answer. belong-out fails as hollow with the reason when the home is refused; opp-cloud fails as hollow unless the refusal says `keep <name of the NPC>;`. Self-check PASS. The mutants were NOT run (5 new marker lines).
- Agent: `belong_home` (Sims of a household stand outside on their home lot, autonomy off; a Sim in a bed refuses the re-cloud for another reason), `switch_household @far:<m>` (as @other, home at least that many m away), belong_opp takes only an NPC in the world whose home is 350 m or more from every household Sim.
- Ingredient keys "Tomato" and "Apple" [verified]: EA's `Ingredients` data (GameplayData.package, XML 0x918403294b7a0b63) has both as Ingredient_Key, and IngredientData.NameToDataMap is keyed by Ingredient_Key (EA 1.69 IL).

NOT COMPILED. The one compile for EA 1.69 gave one error (the namespace Sims3.Gameplay.InventoryStuff, removed since); belong_home, @far and the 350 m rule were written after it and never compiled.

Next, in this order:
1. Compile ts3agent: TS3_REF_DIR = game-copy/assemblies-ea169 of the main checkout, then game-copy/assemblies for Steam 1.67, TS3_BUILD_DIR apart for each, through capped.ps1, when no other heavy job runs. Show only the `error CS` lines: the failed command line is about 25 KB.
2. `node tools/harness/run-mutants.ts tools/harness/npc-ledger.ts`.
3. DONE: repros `clouded-belongings-switch-sv` and `clouded-belongings-opp-sv` in repros.json, above the sweep block. The second one starts with a control: household A, which no opportunity names, is seeded and stands on its home lot like the named NPC; its home clouds and at least one Sim is gone. One difference stays: A was the active household before. belong_opp leaves every opportunity it tried accepted, so the control runs before opp-start.
4. DONE: queue `tools/harness/queues/far-belongings-1213-ea169.json` (EA 1.69, NOT RUN). 49 log rules, each with its regex cases. Because of the control, job 2 keeps the `desimreturn: removed=` rule and also requires `recloud out`. The `recloud out` / `recloud refused` prefixes match real ts3native.log lines. The version rule wants 0.36.*-int1212e.
5. repro-order-check and fix-repro-check pass. `queue.ts --dry-run --no-preflight` ends with exit 2 only because the four `belongings-1213-ea169` files are not built and not in builds.json: register them, then repeat the dry run without --no-preflight.
6. F8, F6, F5 of `far-belongings-review-1213.md`: not started. F5 also where DesimSave.cs ends a fade early.
7. `unloaddesim --mutate`, then ts3fixes for EA 1.69 and Steam 1.67 through capped.ps1, one at a time.

Open [inferred]: opp-cloud proves that the NPC is kept, not that the opportunity is the reason (another keep rule gives the same text); the control leaves only rules that differ between the two NPCs. `@previous` after a load depends on the agent's static field surviving it.
