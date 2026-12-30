# Handoff: direct-sim-save-1211b (DONE: queue and docs, see docs/1004 section 8; nothing run)

Done and pushed on `feature/direct-sim-save-1211`:
- dev `feature/direct-sim-items-1211` @7522e3830 merged.
- `ede7e061f`: both item-loss fixes ((a) purge, (b) past 512 NPCs), its own commit on `bugfix/desimsave-1211` @a445f804e, so it fast-forwards there.
- `2ed3772eb`: a used starter item is kept (same inventory entry EA made, not in use = fresh); the restore skips a Sim that was already there.
- Mutants killed: unloaddesim 55 of 55, directsave 41 of 41. Package `ts3fixes.package.direct-sim-save-1211b` in builds.json and game-copy. Not run.

## Left: step 3, the queue (jobs still pin the old package)
`28-direct-sim-save.sh` and its sidecar are NOT changed yet. It starts after `chain desimsave-fix-1211 END`; as it is, it runs the OLD queue.
Check with the Read tool / `track.ts status` that it has not started, else write a successor. In the .sh change only `AGENT` and `PINS`.
- `patches` read-back [read in PatchHandlers.cs and fixes-require.ts, not run]: the step's result is JSON text holding
  `"unlisted":{"directsimsave":true}`, so the present regex `"directsimsave":true` matches. But it only echoes what was set. Add the mod's own
  answer: `{"cmd":"reflect_call","args":{"path":"Ts3Fixes.Fixes.ShortcutOn","args":["directsimsave"]},"mustMatch":"^true$"}` (a bool answer is
  JSON `true`), the same for `directsimitems`; regexCases `^true$` / `^false$`.
- Set `patches {directsimitems:true}` right after the "Mod Scripts Found" step, before any world loads: starter items are noted when a Sim is made.
  Do not set directsimsave early in make / cost: their warm-up save must stay vanilla.
- Jobs: smoke with `directsimitems:false` first, then a copy `directsim-smoke-items-bp` with true (ledger and save names of its own:
  direct-sim-items-1211, Repro-DirectItems1211), then the present jobs on the new package with both on.
- Round job (`directsim-items-bp`, 5 job entries, one fresh game each; the items smoke makes the first save): load Repro-DirectItems1211,
  item check, the smoke's far-stack steps, homes-in, normal 60 s, mark, fade 60, normal 60 s, pause, ledger save, item save, timed-save to the same name.
- The item count needs a new agent command (test only, agent rebuild with `tools/harness/build-agent.ts`, name `ts3agent.package.direct-sim-save-1211`):
  `npc_items {from,count}` next to NpcRecordsHandlers.cs, same household filter plus not the active household; per household, count by type of
  SharedFamilyInventory and of each live Sim's inventory. npc-ledger.ts actions `items-save` / `items-check`: FAIL if any type count in a household is lower
  than at the previous save, if the total is over 110% of the first save's, or if the count is 0 (hollow). Compare only after a fade or a
  load: starter items noted in this session go with the Sim at the fade, so a count taken before the first fade looks like a loss.

## Left: step 4, docs
docs/1004 items section and row 23, docs/51 (a new section via tools/registry.ts), PLAN.md line 2247 (names the old pin).
Known limits for that section:
- Growth [inferred]: a Sim that exists at a save comes back with its starter set as its own items; fading it later moves that set to the family
  inventory and the next make grants another. The "flat" claim holds only for NPCs held at the save; the round job must settle it.
- With the switch off, a purgeable item stays in the family inventory for good, and any same-type copy in a Sim just made is still swapped.
- Still lost: an item marked in use at the fade (`TryToRemove` refuses it), and one the family inventory refuses.
- "Unused" does not see a change made to an item in place, without taking it out or marking it in use.
- Without our mod: nothing lost, one starter set per held NPC at the first load (from docs/handoff/direct-sim-items-1211.md).
