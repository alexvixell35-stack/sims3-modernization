# Lot repair follow-up 3, lane 6b (WIP)

Done: (1) `CloudedSaveGuardCore.RefuseAllowed(kind)` (separate-save hook and game/background/first save)
gates the refusals in SgOutRefuse, SgNoScriptRefuse and SgRefuseShort. (2) NoOlderNotice once per lot and
not when an older page loaded in part (`sSgNoOlderTold`).

Left:
- `node tools/selftest/saveguard/run.ts`: 75 FAIL after (1); old asserts expect a refusal without the hook.
  Set `Separate = true` where the test means the hook path, add tests for the no-hook path through
  SgOutRefuse/CslSaveRefuse, and a NoOlder test. Both must fail with the fix removed.
- Not run after the change: sepsave part, saveaudit, householdexempt, travelhold, savekept. Not compiled after (2).
- Build ts3fixes 1.67 and EA 1.69.
- Update comments that still say "refused once per lot" (CloudedSaveGuard.cs ~248, ~372, ~445; Core ~459;
  CloudedSaveLoad.cs ~852) and the "one save is refused" log line (~666). OutNotice is now unreachable.
- Still refuses once, not looked at: broken NPC urns (BuSaveRefuse).
- Selftest log of the earlier agent showed `saveaudit 124` (looks like a timeout): check it.
