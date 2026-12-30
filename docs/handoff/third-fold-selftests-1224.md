# Third fold: three selftest failures (2026-12-24)

Branch `bugfix/third-fold-selftests-1224` from ac73f94668. Stopped on the context limit. No code or test list changed yet.

## waitinglocals: cause [verified]
- The check and `waiting-hooks.txt` come from the v0.3.6 line; master has no such list. The merged master/clouding code never ran this check.
- v0.3.6 patches MapTag with static hooks (`ResetHook(MapTagManager)`); the fold has instance swaps (`ResetHook()`): 10 stale lines.
- Earlier work exists and is NOT in the fold: `bugfix/fold-waitinglocals-1222` @193cc57d23 (triage in `docs/handoff/fold-waitinglocals-1222.md` there). It fixes the 12 career hook frames (SaveHold number), the invalid workplace id written to the save, the rebind after a lend, and makes the checker see stubs named `O` (128 slots).

## The 55
- (a) 10, signature drift: MtShellHooks.LotIdHook; MtHooks.ResetHook (2), TargetHook, GuidHook, CustomHook, PosHook, FilterHook, IconHook, IconsHook. Fresh `no-sleep` lines from `node tools/waiting-hook-sleep.ts <dll> --emit-allow`. Bodies not diffed one by one against v0.3.6.
- (b candidates) 6, tool says sleep-free: FlLotHook.NameHook, VenueHook, EtcDeleteHook.ProcessHook, FslHudHook.RelHook, IpCsHook.EngHook, PlaceHook. `CloudedMapTag.cs`/others; all on master, none in v0.3.6.
- Open question on the triage [inferred]: it only counts calls between first and last use of the local. A sleep AFTER the last use still has the value in the slot if nothing clears it. Seen after last use for NameHook, VenueHook, EtcDelete (CloudedNative.Version unresolved), ResetHook (2), TargetHook, IconHook, IconsHook. NameHook/VenueHook return early when the local is non-null, so the later sleep runs with null [read, NameHook only partly]. Read each body before relying on the line.
- (c, not proven) 39: all `yes`/`unknown` in the triage.
  - 12 career hooks (RhHhSchool.Assign, RhGateManager.Acq, RhGateCareer.Leave/Prom/Dem, RhGateXp.Xp, RhGateHousehold.Add, RhGateStatic.Active x2, RhHhPs.Carpool/Start/End), `CloudedRhGate.cs` / `CloudedRhHhProSports.cs`: REAL per earlier triage, fixed on 193cc57d23. 13 findings with Active's enumerator counted.
  - 2 MtHooks.AlwaysHook, AddrHook (`CloudedMapTag.cs`): undecided; open in v0.3.6 too.
  - 3 RouteBackoffHook.Uf*_v035; 3 PwGuarded + closure body; 2 CbHomesHooks.Deeds/Uni; UdDescHook.PosHook; 15 save/rc path (CbRunChecks, CbJudgeLateRun, RcSaveFinish 3, CbEnsureLate 2, RcSavePageInAll 5, CbSaveFlush 2, SgRetry) and SmLateRun: earlier triage "probably not real", task types not read.
  - CbEnsureLate CbCheck and RcSavePageInAll RcLot are sleep-free per finding but their method is not, so no `no-sleep` line is emitted.
- BtStart (`BoatTrip.cs:786`) is NOT among the 55 and not a violation in the fold's build.
- v0.3.6 has `MtHooks.AlwaysHook`/`AddrHook`; master has 53 of the 55 (same method and type; not the closure body, not UdDesc.PosHook).

## Not started
- householdexempt: look at `duet/followup-test-pins-1223` @4329e1f33 (dev), take only the sites.json part, keep the author, confirm the household rule.
- proven-fixes: `repairlostsim`, `seasonsdeadsim`: find the commits that changed the defaults. Change no default.

## Next
1. Merge 193cc57d23 into the fold line (mod code: new ts3fixes build needed).
2. Re-run waitinglocals, then add the (a) and (b) lines and settle the rest.
3. The two not-started checks.

## Worktree
`game-copy` here is a junction to the main checkout: remove only with `tools/worktree-clean.ts`. Run with `TS3_REF_DIR=<main>/game-copy/assemblies`.

## Second agent (2026-12-24)
- householdexempt: keeper line listed, PASS. Duet 4329e1f333 re-pins another line, nothing taken.
- proven-fixes: self-check ok. No default changed.
- 193cc57d23 merged (c4a710c042). savebarrier, savehold, rhhousehold PASS; ts3fixes compiles (waitinglocals build). No release build registered, no selftest-all, no game run.
- waitinglocals: 43 new and 10 stale left, no career hook among them. Parallel triage decides.
- Invalid workplace id: the code path is in master 20b72d2f94 (CloudedRabbitHoleHousehold.cs:897, :909-913, switches ON) and v0.3.6 (:843, :855-859, switches OFF). Not seen in a game.
- Open: repairlostsim ON commit 1ba0755203 says merge to master only after queue repairlostsim-smoke-1223 passes.

## Third agent (2026-12-24): frame fixes designed, NO CODE CHANGED (stopped on the context limit)

Task: fix hook frames that hold our class, closure or delegate values at a sleep (items below). Not in scope: save/re-cloud path and Uf*_v035. No allow lines added.

Design per item (read, not built):
1. `CloudedMapTag.cs` MtHooks (~650-766). `MtNeed(MapTag t, MtRec r, string)` (:320) must take `ulong lot` instead of `MtRec` (its own frame holds r across CbPageIn); the failure log's `r.Obj` needs a plain helper. TargetHook: `ulong lot = MtLotOf(t); if (lot != 0) MtNeed(t, lot, "target");`. AddrHook: same `MtLotOf`, then LotManager.GetLot. AlwaysHook: `if (!MtOut(t)) return AlwaysOrig();` plus `static bool MtIs(MapTag t, Type face)` (false when no record); no MtRec or Type local. IconHook/IconsHook: `MtHasProto(t) && tag.TagType == MapTagType.RabbitHole`, then `MtProtoOf(t).…Key`; no prototype local across `tag.TagType`. ResetHook: move the `foreach (RhqRec e in sMtShellPend)` that fills sMtShellLots into a helper.
2. `PlayWait.cs:129` PwGuarded: one-call-at-a-time is not provable, so keep state in a static dictionary keyed by the helper ObjectGuid value (PwAnswer holds the PlayWaitClock). Helpers create the LoopTask and closure, read state, feed the clock; the hook frame keeps guid and ints only. Missing key (resumed after a load) = failed, EA's own wait runs. Remove the entry in finally, clear in PwReset, size-count it. Keep the pinned lines of `tools/selftest/playwait/run.ts`.
3. `CloudedHomesAtLoad.cs:74-135`: split HlBefore into a page-in helper (calls CloudedHomesCore.PageBefore with `delegate { }`, returns born, fills `left`) and an after-log helper; DeedsHook/UniHook call DeedsOrig/UniOrig directly between them; HlArrivalWorldStart calls both. Update the pins in `tools/selftest/householdexempt/run.ts` (~109-111).
4. `UnloadDesim.cs:700` PosHook: `DsRec claim` is a class of ours held across PosOrig. Token: `int k = DsClaim(id)` into `Dictionary<int, KeyValuePair<ulong, DsRec>>`, `finally DsUnclaim(sd, k)` checks the id then calls DsKeep; clear in DsReset (DesimSave.cs:75). Alternative is a proof that Instantiate cannot sleep (hookbodies allow.txt:110 claims it, the sleep tool says reachable): check with `waiting-hook-sleep.ts --report`.
5. `tools/waiting-hook-sleep.ts` slotRange filter: apply only when the type is a BCL struct enumerator (`System.…+Enumerator`, no `Ts3Fixes` class as the local itself); class, closure, delegate locals use all call sites. Selftest case in `tools/selftest/waitinglocals/run.ts` (PlantedSleep block) for both.

Release facts:
- Map tag hooks: released v0.3.5/v0.3.6 bodies are static with one more parameter (`ResetHook(MapTagManager)`), the fold's are instance with none: other signature, no frame matches by name and types.
- v0.3.6 has the same fault by source read: `CloudedMapTag.cs` at tag v0.3.6 :633-634 (RhqRec `e` across ResetOrig), :651-653 (MtRec across TargetOrig and MtNeed). AlwaysHook :687-692 holds r over Inventory.Find. AddrHook, IconHook, IconsHook not re-read at the tag. Whether a saved task really sleeps there is unproven.
- UdDescHook.PosHook released body (v0.3.5 = v0.3.6) has no `claim` local; HEAD already differs from it (v0.3.6 run: FAIL; v0.3.5: allow.txt:110). A `PosHook_v036` copy is the project rule if the v0.3.6 keeps are done.
- CloudedHomesAtLoad.cs and PlayWait.cs are not in v0.3.5 or v0.3.6.

Baselines at 5cfa4b7031 (before any edit), in %TEMP%: `wl-before.txt` (waitinglocals FAIL, expected), `hb036-before.txt` (hookbodies --base=v0.3.6: FAIL, 113 changed, many pre-existing). Default base: PASS, 3270 compared, 0 changed, 65 kept, 187 allowed.
Run with `TS3_REF_DIR=<main>/game-copy/assemblies`; waitinglocals builds `build/selftest-waitinglocals/real/Ts3Fixes.dll`.

### Extra item from the coordinator (not done, only after the fixes above)
Leg 3 of `%TEMP%/waitinglocals-triage-1224.md` says 16 save/re-cloud findings and 3 Uf*_v035 are SAFE. Add allow lines to `tools/selftest/waitinglocals/waiting-hooks.txt` for exactly those 19, one separate commit. Reason for the 16: "save path or CbTask: plain Task, never written (SaveObjectStack needs a ScriptProxy)". For the 3: "resumed v0.3.5 frames only, line is null there". Commit body states the limit: the proof for the 16 assumes no other mod calls SaveGame from inside a Sim interaction or a Gameplay.OneShotFunction. A name that does not match leg 3 exactly: leave it out and report it.

## Fourth agent (2026-12-24): items 1-5 done
Frame fixes for CloudedMapTag, UnloadDesim, CloudedHomesAtLoad, PlayWait; 19 allow lines. ts3fixes compiles, householdexempt PASS, hookbodies (v0.3.5) PASS after three `#locals` lines (Addr/Icon/IconsHook).
waitinglocals still FAILs on 11: FlLotHook Name/Venue, MtShellHooks.LotIdHook, MtHooks Guid/Custom/Pos/FilterHook, EtcDeleteHook.ProcessHook, FslHudHook.RelHook, IpCsHook Eng/PlaceHook; plus 10 stale allow lines (old static map tag signatures).
Open: `tools/waiting-hook-sleep.ts` filter (design item 5 of the third agent).

## Fifth agent (2026-12-24): the last 11 fixed in code
All 11 `waitinglocals` findings fixed by helpers that return bools / numbers / EA values; 10 stale allow lines removed; IpCowHook::CowHook no-sleep line regenerated (6 calls, all sleep-free). `waiting-hook-locals.ts` crashed V8 once no finding stopped the test earlier (merged stack types doubled round a loop): fixed by a union. `waitinglocals` PASS (known-offenders backlog still open).
`hookbodies` `#locals` lines: the reason is now "v0.3.5 body is static, other signature" (checked at the tag for Addr/Icon/Icons/LotId/Guid/Custom/Pos). Unproven: what the game does when a v0.3.5 save holds one of those static frames; older `#locals` lines still say "nothing under it yields", which `waiting-hook-sleep.ts` does not confirm.
Not run: game, selftest-all, gate.
