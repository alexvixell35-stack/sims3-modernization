# RecordSkip on the third fold, ON (2026-12-24, branch merge/recskip-on-third-1224)

Merge of bugfix/recskip-copyfail-refuse-1220 @04ded22e17 onto 56d6214f23. Not built, not tested, not pushed.

## Conflicts
- CloudedSaveGuard.cs, CloudedSaveGuardCore.cs, savewrite.cpp, clouded-carry.inl, clouded-test.h, SaveGuardTest.cs: third fold.
  It already refuses every save whose full copy fails (not only with RecordSkip on), never trips, and has copy-only mode,
  travel-source copy, urn lists and ops 15-18. Branch's unused RsOn test stub removed.
- docs/registry.md: third fold (9581/9582 rows already there). PLAN.md, docs/51: both sides kept.

## Switches
kCloudedRecordSkip true (Instantiator.cs, build-fixes.ts XML), [Clouded] RecordSkip=1 (ts3native.ini).

## Open
- Nothing writes the pick list outside the harness op "pick" (CloudedRecSkip.cs RsOp). So for a player, ON only indexes
  records and skips nothing [inferred from callers; not run]. A player-facing picker is needed for any load gain.
- Native on + managed off (old package, XML False): native still pages back in before a save, but a failed page-in is
  then written with no guard refusal. Only possible with a pick list present.
- Keep arm throws or is unavailable: written with a warning, not refused (deliberate, third fold).
- Managed exception between arm and the native save leaves the native arm set for the next save [inferred].
- save-trip-hold @e1363bcee7: adds ClCarryImpl op 18 (SwKeepNow); the third fold already uses op 18 (g_clCarryBroken).
  Renumber it (next free op) in native and managed. Also touches savewrite.cpp, CloudedSaveGuard.cs, registry.md.
- kCloudedSaveRefuseShort left as is.

## Build and test
1. ts3native ASI + ini, ts3fixes package; register builds. 2. Native selftest, selftest-all (cloudedini pairs, saveguard).
3. Forced copy failure: queue clouding-recskip-copyfail-1220 (DRAFT, not armed; arm it with the new builds, use
   tools/harness/save-lock.ts). Expect "save keep: REFUSED", old save byte-identical, 9581 up, next save writes.
4. clouding-recskip-reconcile2 rerun (incl. playdel). 5. Travel save with a failed copy: written, warned, 9582.

## Save gaps: confirmed in code, NOT fixed yet (session stopped at the context cap, 2026-12-24)
Player-path design: docs/handoff/recskip-player-path-1224.md. One commit each, with a selftest case.
- a. CloudedSaveGuard.cs SgKeepWrite (~l.765): armed != 1 writes with a warning. Depends on the copy when strict
  (Written(travel, kind) false) and short+no-scripts+urns > 0 and kind != hold. Travel / town move: never refuse.
  Unarmed is persistent (save hooks off, carry throws), so refuse ONCE: add CloudedSaveGuardCore.UnarmedRefuses(strict,
  armed, asked) before KeepNotice; remember sSgSave (asked = 0 < n < sSgSave; not for kBackground; reset in SgShortReset);
  return 11; next save writes with warning 9582. Comment there fears Save As over a name / Passport leaving no file
  [inferred]: the loaded save is untouched and SgRefuse already refuses those. Rodney to confirm "once".
  Test: SaveGuardTest.cs (Armed=0: refused, then written; travel written).
- b. CloudedRecSkip.cs RsSaveCheck gates on RsOn() (includes kCloudedRecordSkip): gate on CbLive() && Stat(5)==1 only.
  Plus native backstop for no managed check at all: clouded-recskip-ops.inl RkSavePre !g_rkChecked branch sets g_rkUnsafe
  (true before page-in, then short>0 || g_rkOutN>0, so an SEH fault stays unsafe); SaveInfoHook (savewrite.cpp ~l.595),
  r==0 and not travel: first time return SW_KEEP_REFUSED, next time arm g_swKeepArm=1, g_swKeepStrict=1 (copy, then write);
  reset in RkQuit and on a safe save. Stub for the non-clouded build beside ClSavePre (clouded.cpp ~l.4145).
  Town move looks like a normal save natively [inferred]. Test: clouded-test.h near l.1218.
- c. Arm cleared only in SaveGameHook (savewrite.cpp:553). Add op 13 id 1 = disarm (arm, strict, g_swKeepName) in
  ClCarryImpl/SwKeep (today id 1 passes through, ignored for op 13), call it at the start of SbRunOnce
  (CloudedSaveBarrier.cs ~l.262). Older native just answers the last result.
- d. No native version check before picking. CL_IC_VERSION is 19 (clouded.cpp:130) and does not say whether strict refusal
  exists; bump to 20, have RsOn() require CloudedIc.Version() >= 20 (keep RsSaveCheck on the weaker gate of b). An old
  native still loads an existing pick file: on version < 20 also erase it (Pick(0) then Pick(2)); takes effect next load.

## Gap b FIXED (cf9eeeba33, not built, not run); gap d NOT started (context cap)
- b: RsSaveCheck runs on RsNative() (no XML switch). RkSaveBackstop (clouded-recskip-ops.inl) in SaveInfoHook for a save no
  managed check saw: refuse once, then strict copy and write; travel written. Town move there is refused once too (native
  cannot tell it, [inferred]); EA ignores that result, so that town-move save is not written.
- Both layers can each refuse once if the check faults persistently [inferred].

### d, exact steps
1. clouded.cpp:130 CL_IC_VERSION 19 -> 20 (add "20 = RecordSkip strict save / pick key k 2" to the comment at :69).
2. CloudedRecSkip.cs: RsOn() also needs CloudedIc.Version() >= 20 (inside try); RsSaveCheck stays on RsNative(). In RsSaveCheck,
   after Pick(12): if Version() < 20 { Pick(0); Pick(2) } (empty pick file, takes effect next load).
3. Older managed package: native cannot see it at load. RsPick calls Pick(11, 0, 0, 20, 0); op 11 sets g_rkClosed = a >= 20;
   op 2 writes "k 2"; RkParseTagged accepts only '2'; RkLoadPick DeleteFileW(f) on an unclosed list. Hole left: a "k 2" file
   then a package downgrade still skips (the backstop still guards the save).
4. Pins: keepidentity/run.ts:45 "1[3-9]," -> "(1[3-9]|2[0-9]),"; rhcloud/run.ts:70 "1[4-9]" -> "(1[4-9]|2[0-9])". cloudedindex,
   cloudedlotjournal, cloudedcarry (kIcVersion 15) are fine. clouded-test.h ~l.750 ck "k 1" -> "k 2", add "k 1" not closed
   and RkIcPick(11) with a=0 / a=20. saveguard/run.ts: shape pins for the RsOn version gate and the erase.

## Town move / trip, gap c, gap d DONE (not built, not run)
- Native backstop never refuses (town move looks like a normal save natively): copy if possible, then write. Supersedes the
  "refuse once" text in gaps b and above; `g_rkAsked` is now unused, delete after the player-path merge.
- Gap c: ClCarry op 13 id 1 drops a left-over keep arm, called at the start of SbRunOnce.
- Gap d: IC 20 as in the steps above.
- Still open: gap a (CloudedSaveGuard.cs unarmed). The travel hold with MoveCancels still refuses a town move and cancels
  it itself (third fold, unchanged).
- Build and test: native selftest, ts3fixes build, selftest-all (saveguard, keepidentity, rhcloud).

