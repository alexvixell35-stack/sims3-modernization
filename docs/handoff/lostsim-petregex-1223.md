# lostsim-petregex-1223: pet-recreate repro, after rerun4 (2026-12-23)

Branch bugfix/lostsim-petregex-1223, not pushed. Same builds as rerun3 (harness-only change since).

Rerun4: dog-off PASS, dog-on FAIL at `petwait=1$` (read 0). Repro fault: the pet is queued only once a copy of the old save
exists. Refused save 1: no copy (`clearnpc: refuse ... sure=0`). Refused save 2: makes the copy (`save keep: full copy`), too
late for that save's repair. Refused save 3 queues the pet. dog-on and cat-on now save three times (repros.json).

Start (from this worktree, TS3_PROPAGATE=0, about 8 min, not armed):
queue file `tools/harness/queues/pet-recreate-rerun5-1223.json` (dog-on only).

Done: repros.json, rerun5 queue. Not done at the context limit: `node tools/selftest-all.ts`, `test-audit.ts --at write`
on the rerun5 queue, `attention.ts ack` of pet-recreate-rerun4-1223 and repairlostsim-once-1223.

Unverified (read in code, not seen live):
- On save 3 the plain Instantiate at the door does not succeed for this pet (else no refusal, or `sDsRe[1]` stays 0).
- DsPetTick rebuilds in the 10 s unpaused window; save 4 written; pet_state still finds the pet after the reload.
- The injected far record has no sFt4 record and stays in sFt4Desc after the rebuild.
- Why save 1 had sure=0: probably the save list not yet showing a name first written this session.
- Product gap: a household pet left bodiless by something other than our code is not looked at by the save.
- PetStock.cs human-stock review leads (own[0], face/skin CC, yield in a save): not looked at, outside this repro.

The rebuild itself (recreatelostsim) is still unproven.

## After rerun5 (triage, stopped at the context limit)

Rerun5 dog-on: all 3 saves refused as expected, petwait=1, after 10 s unpaused petwait=0, `sDsRe[1]`=0 (FAIL).
Save 3 reached the rebuild in the save and queued the pet (`recreate failed` + `repair failed ... reset=none`, expected there).
The frame tick then logged nothing. Its early exits and most rebuild failures use `ShortcutLog`, which is memory only,
so the cause is not known. Read in code: it left before the end of `DsRepair` (gone, has a body, no copy, or a throw).

Done, NOT built or tested: probe in `PetStock.DsPetTick` (`sDsTrace` mirrors `ShortcutLog` into ts3native.log, plus
`pet tick sim=/repaired=` lines).

Next:
1. Build ts3fixes (new tag), register with lineage, repin `pet-recreate-rerun6-1223.json` (dog-on), selftests, test-audit, queue dry run.
2. Read the rest of the path before rerun6, not shown to hold yet:
   - `DsPetClean` rejects a preset silently; parts from `AddMissingParts` outside EP5 would reject every breed (add a log line).
   - `DsMissing` part list is unchecked live: a `body incomplete` can drop a good pet body.
   - `pet_break`'s far record has no sFt4 record, so `sFt4.Drop` leaves it in `sFt4Desc`; check what save 4 (`SaveMake`, `DsDecide`) does with it.
   - `pet_state` after reload uses the agent's static `sAdoptedId`.
3. `attention.ts ack` of rerun4 and repairlostsim-once-1223; `selftest-all.ts` not run.

## Review of the four open points (2026-12-23, stopped at the context limit; no code changed)

1. `DsPetClean` rejects every breed: fails (cannot happen with EA parts). Counted from the install's packages: every CASP
   with a pet species flag is in group high byte 72 (EP5; 480 CASPs in EP5, 2 in GameData), which is the byte
   `PetStock.cs:267` accepts (`ResourceUtils.cs:114`, `(id-1)<<27`). It still rejects silently: add a log line.
2. `DsMissing` (`DesimSave.cs:132-158`) drops a good pet body: holds as safe (no pet-specific null part). `Sim.OnCreation`
   creates the managers, queue, social and look-at for every species (decompiled `Sim.cs:51924-51990`), routing and
   inventory at 52167 / 52944-52946 (enclosing conditions not read), `AllSimDescriptions` includes pets. Not seen live;
   a miss logs `body incomplete part=`.
3. Injected far record stays in `sFt4Desc`: true. `DsHandBack` (`DesimSave.cs:598-603`) only calls `sFt4.Drop`, which has
   nothing to drop without a record. Save 4: `DsDecide` (`DesimSave.cs:413-430`) answers "has a Sim", so it is not remade
   (read in code, `SaveDecide` = `Reinstate(hasSim,...)`, `Reinstate` body not read). The leftover is still wrong: it holds a
   live Sim as far-held until the next world reset. Fix: after `sFt4.Drop` in `DsHandBack`, and at `DesimSave.cs:377`,
   `if (sFt4Desc.ContainsKey(id)) sFt4Ops.Forget(id);` as `ClearNpc.cs:202-203` does (check `FarSimParkCore.Clear` first).
4. `pet_state` after reload: holds [inferred]. It looks the pet up by `SimDescriptionId` from the agent's static
   `sAdoptedId` (`PetHandlers.cs:243-253, 293`); `load_save` stays in one process and the plugin assembly is only replaced
   by a mailbox reload. A lost static would FAIL, not pass hollow.

Still to do (task items 2-5):
- `DsPetTick` (`PetStock.cs:28-48`): one line per leave with its reason (gone, has a body, copy not confirmed
  [`DsNoCopy`, `DesimSave.cs:683`], exception, preset rejected [`DsPetClean`], make failed); keep the pet queued up to 3
  tries with a frame gap for the repeatable ones; clear the try count in `DsReset` (`DesimSave.cs:71`) and log a non-empty
  queue there. Put the keep/leave rule in `PetStockCore` with a case in `tools/selftest/petstock`.
- Counters: NOT done. `DesimSave.cs:694-695` still uses 9622-9629; reserve 9680-9687 via `tools/registry.ts`, move `kDsRe`.
- Build, register, repin `pet-recreate-rerun6-1223` (dog-on), selftests, test-audit, dry run, start.

## rerun6 started (2026-12-23)

The list above is done. Code f1ac3791fc, queue commit 813b7c43e4, build ts3fixes.package.lostsim-petregex-1223d, not pushed.
Counters 9680-9687 (`fixes-9680`; `fixes-9622` released). Chain pet-recreate-rerun6-1223 running (TS3_PROPAGATE=0).
Next: `verdict.ts pet-recreate-rerun6-1223`; on FAIL look for the `desimsave: pet` lines of that job (`log-lines.ts`).
Open: docs/registry.md row (third fold moves it), attention.ts ack of rerun4/5 and repairlostsim-once-1223.

## Triage of rerun6 (2026-12-23, stopped at the context limit; no code changed, no rerun queue)

Class: ours/EA not separated. The repro is not hollow: the tick ran (its trace lines are in the ts3native log).

Verified (`log-lines.ts` on the job's `-0659-ts3native` log), in order:
- `make threw NullReferenceException sim=Dusty Dog repair`, `body incomplete part=returned ... repair`
- many `preset rejected why=CC part 034aeecb:48xxxxxx:... in Everyday`
- `make threw ExecutionEngineException sim=Dusty Dog recreate`, `body incomplete part=returned ... recreate`
- no `recreate failed`, `pet try failed` or `pet left` after it; petwait stays 1, `sDsRe[1]`=0.

Separate finding (verified): the rejected instances checked (9794719c64953884, 16b092d1793e50c6, 792a377665c41fed) are
EA parts in `EP5/.../FullBuild0_p10.package`, group 0x48000000, while the runtime key has nonzero low group bits.
So `DownloadContent.IsCustomContent` calls EA pet parts CC. Inferred: the low group bits cause it (mask with
0xFF000000 before the call; not proven, check live or in the native function). `DsHumanStock` uses the same test.
This review's earlier point 1 ("cannot happen") was wrong: it checked only the group byte.

Inferred: after the ExecutionEngineException the drop/cleanup after `body incomplete ... recreate` never returns (the
script task dies or blocks), so the `finally` in `DsPetTick` never runs. Not known: whether the exception comes from
`DsPetStock` (SimBuilder) or `d.Instantiate` (both sit inside the one build delegate, `DesimSave.cs:715-722`).

Next:
1. Trace lines in that delegate (before and after `aside()`, after `Instantiate`) and after `DsDropBody`; log the
   exception message and stack of `make threw`; log `IsCustomContent` for the raw and the masked key once.
2. Then fix, build, rerun dog-on. A smoke job of about 8 min.

## After rerun6, cause and fix (2026-12-24; code committed, NOT built, NOT tested)

CC misread (cause, high confidence, not checked in the native function): an outfit's part key carries the layer in the low
24 bits of the group (EA `OutfitUtils.BaseKeyFromResourceKey`), and `IsCustomContent` was asked with it, so EA pet parts read
as CC and every breed was rejected. Fix: `DsCc` in `PetStock.cs` asks with the base group (all four call sites).

ExecutionEngineException (cause NOT known): thrown in the first recreate build, after two full passes over the presets,
outside the candidate steps (no `pet step N threw` line), so `Instantiate`, the builder's dispose or between. Detector:
`make threw` now logs `at=<step>`, message and stack.

The "tick never returned" reading above does not hold as a hang: the log ends in a later pass of presets, still working.

CC coat patterns: the preset path puts on an EA breed coat, `DsPetClean` checks its parts; an own outfit with a CC coat
part is rejected and falls to a preset. A CC pattern texture named inside a preset is not checked (inferred harmless).

Next: after the third fold, build ts3fixes tag `lostsim-petregex-1224a`, register with lineage, `selftest-all.ts`,
`queue.ts tools/harness/queues/pet-recreate-rerun7-1224.json --dry-run`, then start. Read the `make threw` line if it recurs.
