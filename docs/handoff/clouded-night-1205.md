# Clouded load/unload: session handoff 2026-12-05 ~13:00 PHT

**Goal (Rodney):** load and unload every lot and object in every world at will, with saves safe. A clouded lot is terrain only, with no kept objects. It is the streaming base for Atlas.
**Atlas is parked** (12-05 ~12:30): no Atlas agents or reruns. The R1 ladder stopped at `atlas-rebase-p3-t5-sv` FAIL (the Rd cull line is missing and 3 rebase slices took >100 ms). That job is untriaged.

## Rules decided today (memory `terrain-only-target`, `load-unload-all-lots-goal`)
- **Saves:** S4 option A. An opt-in switch pages all out lots in before a save, then clouds them again after it.
- **Rabbit holes:** caught at the interface level; a Sim waits for the page-in, and jobs are never penalized. Household job lots may cloud whenever no household Sim is there or on the way.
- **Identity:** stable IDs plus one central reattach list. ID collisions use reserve, with remap as fallback.
- **Proxies:** the mod-robust proxy pattern. EA types only; known readers are served from the record; unknown callers page in and are logged by assembly.
- **Born cemeteries:** option B. Ghosts are de-instantiated when unseen, after a cancel, and respawn at the urn. Dead Sims with no household count as non-household.
- **Random state:** random-equal is accepted (EA's own draws, looks the same). Deterministic state must be exact.
- **Tombs, festivals, dive sites, beaches, time statue:** all cloud and uncloud.

## Branches (all under `.claude/worktrees/`, nothing pushed)
| Branch (head) | Content | Build | Queue | Armed? |
|---|---|---|---|---|
| gaps/clouded-integ-1205 (d6be46e65) | 15 merges + stairs fix + set_speed fix + scan decoders | clouded-integ-1205 | clouded-integ-1205 (9 worlds) | ARMED, running |
| gaps/lots-special-1205 (f57038b23) | tombs/festivals/dive/beach/tomb keys | *.clouded-special-1205 | clouded-special-1205 | ARMED |
| gaps/time-statue-1205 (3a5a658e8) | kCloudedTimeStatue | *.clouded-timestatue-1205 | clouded-timestatue-1205 | ARMED |
| gaps/clouded-identity-1205 (837ffcbf4) | stable IDs, reserve/remap, ghost rule, static fail-closed | ts3fixes.clouded-ids-1205b | clouded-ids-1205 | ARMED |
| gaps/maptag-c-1205 (15338e987) | map tags C part 1+2 (null cases, save sweep, mods) | ts3fixes.clouded-maptag-1205 | clouded-maptag-1205 | ARMED |
| gaps/maptag-c-1205 (f3a591fc7) | part 3: born tag height (native op 9), shell tags, City Hall from record | *.clouded-maptag-1205b | clouded-maptag-1205b | not armed |
| gaps/holders-r2-1205 (6d5ea3981) | spawners (random-equal), weather stone, shell record, small replays; 790/937 born | ts3fixes.clouded-holdersr2-1205 | clouded-holdersr2-1205 (BP/OL/AP/Egypt) | ARMED |
| gaps/rh-household-1205 (ec4edfc17) | 73/73 household job-lot guards, car menu, CareerLoc stand-in | ts3fixes.clouded-rhhh-1205b | clouded-rhhh-1205 (repinned) | not armed |
| gaps/born-script-1205 (75e35cc80) | generic stranded script state (native 0x9503F3 + held states + parked alarms); urns on generic path | NOT registered (native built without selftest) | not written | — |
| bugfix/recloud-plantdef-1205 (2337352d2) | rc1k FAIL: PlantDef null after re-cloud page-in → repair + null-field diag (not root fix) | ts3fixes.recloud-rc1l-1205 | recloud-rc1k-1204-r1 | not armed |
| bugfix/rewind-smoke-views-1205 (5238e8b29) | rewind-smoke flake fix (thread-wait retry) | — | — | cherry-pick into integ |
| gaps/savesafe-a-1205, gaps/rh-live-1205, gaps/born-urn-1205, gaps/create-detector-1205 | earlier lanes (see their handoffs) | registered | queues exist | some armed earlier |

Each branch has `docs/handoff/<name>.md` with its next steps; docs/370 §55–§64 hold the designs.

## Chains running or waiting (main checkout `probe-out/queue/chain-night1205-*.log`)
integ → special → timestatue / ids → maptag → holdersr2. Also census-1205c, createdetect-ip-r1, gape3-r1, recloud-rc1k (FAILed, see above) and recskip. Read them with `node tools/harness/verdict.ts` / the ts3-run-verdict skill.

## To arm after the handoff (in this order; append with `--after` to the last chain)
1. ARMED 12-05 13:10 as night1205-rc1k-r1. `recloud-rc1k-1204-r1`: `TS3_NIGHT=1 node tools/harness/chain.ts start night1205-rc1k-r1 --after night1205-holdersr2 C:/Users/<user>/IdeaProjects/sims-3-modernization/.claude/worktrees/recloud-plantdef-1205:tools/harness/queues/recloud-rc1k-1204-r1.json`. Caveat: the job had 6 script errors that didn't fail it, and the same NRE (`Plant.StartVFX`) fires before the repair. Check the script-error filter first.
2. ARMED 12-05 13:10 as night1205-maptag-b (after rc1k-r1). `clouded-maptag-1205b`.
3. `clouded-rhhh-1205` (rh-household worktree). First add the missing steps: leave job, car menu, fake-sick visit, ProSports, save/reload.
4. born-script: run `build.cmd` in a gap with no game job (native selftest), register `native.` + `ts3fixes.clouded-bornscript-1205`, write `clouded-bornscript-1205.json` (SS + MF + SV), dry-run, arm.

## Open work (no agent yet)
- **rc1k root cause:** why `Plant.PlantDef` is null after page-in when every name token resolved.
- **ProSports hold** (rh-household): readers → lend or page-in.
- **Houseboat unit lots in re-cloud:** carrying the unit data needs a native change.
- **Rabbit-hole lots in re-cloud:** wire rh-live's refuse/detach at the merge.
- **Catch-up after elapsed time:** fish tanks, coops, feeders, registers, fishing spots.
- **NRaas StoryProgression job finder:** guard it.
- **Time portal pin:** the travel-return arrival reads the portal before a page-in.
- **48 rare rabbit-hole query sites** that still page in.
- **Re-cloud per-frame recheck cost** while waiting on a ghost or Sims (up to 60 s).
- **Merge round into integ:** savesafe-a, rh-live, rh-household, identity, lots-special, born-urn, time-statue, maptag-c, holders-r2, born-script, plantdef, rewind fix. Ledger IDs I-660-51..53 (time statue) need renumbering. Then lift the random-equal pins (tomb treasure, 3c, B1).
- **Census lever ranking** once census-1205c finishes.

## Decisions for Rodney
1. **Map tags:** if all 3 page-ins fail and the object is gone, the caller gets EA's null (vanilla's answer for a deleted target). Accept, or block instead?
2. **Born script state, save rule:** all remaining born lots page in before a save. Keep that, or have the mark record which lots hold state?
3. **Household home lot:** may it unload while the household is away?
4. **The save-complete cost**, once it's measured.
