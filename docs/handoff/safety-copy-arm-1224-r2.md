# Safety copy arm, round 2 (2026-12-24): investigation done, NO code changed (context cap)

Branch bugfix/safety-copy-arm-1224 at d1cba62538. This file is uncommitted (the cap hook blocked Bash).
Round 1: docs/handoff/safety-copy-arm-1224.md.

Task: (1) no refusal may leave a save gone; (2) one refusal in total, one message; an armed copy that FAILS always
refuses; (3) "refused once" per save name, also reset at world quit and after a successful save. Trips and town moves
never refused.

## Order (under game-copy/decompiled/Sims3GameplaySystems, read in code)
EA calls `GameUtils.DeleteSaveFile(name)` (name without .sims3) before `LoadSaveManager.SaveGame`, so before every
managed and native refusal:
- `Sims3.Gameplay.UI/OptionsModel.cs:1026` (first save / Save As over a listed name; SaveGame at :1109)
- `Sims3.Gameplay/LiveModeState.cs:204` (forced save of a town move; save at :221)
- `Sims3.Gameplay.Passport/PassportWizardModel.cs:311` and `:364` (save later)

Not verified: whether the native delete (0xEC12A0) removes a save given the bare name (queue saveas-delete-1222, never
run). Treat as "can be gone". A plain save or an autosave with a set name deletes nothing.

## Refusals in the barrier path (mods/ts3fixes/src), all after the delete
- `CloudedSaveBarrier.cs` SbRun: travel-hold move cancel; "another save is still running" (cannot write instead).
- SbRunOnce: `DsRefuse` (NPC without Sim); `DvRecheck`; `CnCopy` and `GoRun` (ClearNpc).
- write lambda: `CslSaveRefuse` (lot out, every save), `SgRefuse` (short, no scripts), `BuSaveRefuse` (urns).
- `SgManifestWrite` (op 15 strict); `SgKeepWrite` (unarmed, d1cba625; armed copy failed).

## Design (not written)
1. `CnSave` (ClearNpc.cs:52, from SaveGameHook before the barrier): before its switch gate, when !SbBusy(), set new
   statics in CloudedSaveGuard.cs `sSgName = info.ID`, `sSgGone = !CnFileThere()` style (a throw = gone). No EA hook
   needed: a target not listed at write time was deleted or is new; writing harms no existing save either way.
2. `sSgGone` counts like `Written(travel, kind)` (never refuse, warn) in CslSaveRefuse, SgRefuse, SgNoScriptRefuse,
   BuSaveRefuse, DsRefuse / DvRecheck (also skip the CnCopy / GoRun path), UnarmedRefuses and op 15 strict. Leave the
   copy's strict as is (a gone target answers 2, never -1). Lot-out and NPC written that way need their own notice
   (they are in no KeepNotice list). This is an exception to "never written empty": tell Rodney.
3. One refusal: among the four guard refusals the only double is refusers first, then SgKeepWrite unarmed. In the write
   lambda, when a refuser refuses: probe the arm if damaged (op 12, then op 13 id 1), send ONE notice (short, no
   scripts, urns, "no copy can be made"), record the name. SgRefuse and BuSaveRefuse each notify today; tests call them
   directly and expect a notice.
4. Replace `int sSgUnarmed` with a per-name set (lower case); skip the unarmed refusal when the name is in it; clear on a
   successful non-travel write and in SgShortReset. Update the `// mutant:` lines naming sSgUnarmed, SaveGuardTest.cs
   (round 1 "no copy can be made" block) and the write-lambda shape check in tools/selftest/saveguard/run.ts.

## Open for Rodney
- Lot out refuses every save (rule of 12-13) and DsRefuse has its own refusal: neither folded into "one refusal".
- EA's own failed write after its delete still loses the target (vanilla; needs a hook on the delete).

## Written (same day, later agent): design 1-4 implemented, NOT built, NOT run
- One commit for all three fixes (they share CloudedSaveGuard.cs). `Written()` includes `TargetGone` (never for kHold); CnSave sets the
  name and TargetGone; SgAskTell gives one message and probes the arm; refused-once for "no copy" is per save name (sSgTold).
- Lot/urn/no-script "asked" stays per lot until world quit (a per-name reset would refuse the same lot at every other save).
- Left to check when running saveguard: older cases that expect a notice right after SgRefuse / SgOutRefuse need SgAskTell(...)
  around the call (only the "copy:" case and GoneCases were adjusted; around lines 305-395 and 580-640).
- "another save is still running" (SbRun, DisposeSpread.cs:186) still refuses even with a gone target.
- No new mutant lines for TargetGone / SgAskTell yet (needed at the fold).
