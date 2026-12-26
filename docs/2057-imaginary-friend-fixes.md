# 2057: EA imaginary friend doll moodlet throws after a load (cuddledollload)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). Built, not run in game.

Switch (default on, `cuddledollloadhh` twin on, EA bug so household Sims too): `cuddledollload`. Code:
`mods/ts3fixes/src/ImaginaryFriendFix1215.cs`, rules in `ImaginaryFriendFix1215Core.cs`, self-check `tools/selftest/imffix1215`, status op
`ImaginaryFriendFix1215Check` (`status`, `result`). Nothing saved. Counters 23840 would (switch off: EA throws), 23841 would hh,
23842 fixed (doll found), 23843 fixed (no doll: empty name), 23844 errors.

1. **cuddledollload** [verified]. `BuffCuddleTimeImaginaryDoll.BuffInstanceCuddleTimeImaginaryDoll.DescriptionParameter3` is `mDoll.GetLocalizedName()`. `ImaginaryDoll.PrePlayWith` sets `mDoll` with `SetDoll`, but the buff instance writes nothing of its own (no `ExportContent`; the sibling `BuffHeartBroken` exports its `MissedSim`), so after a load `mDoll` is null and the moodlet tooltip throws a `NullReferenceException`. Hook on the getter: with `mDoll` set it is EA's path; with it null it looks for the `ImaginaryDoll` whose owner's `BuffManager` holds this very buff instance, stores it with EA's `SetDoll` and answers its name; no doll found: an empty string. The doll search runs only while `mDoll` is null (a tooltip, not a tick).

## Proof status

Forced repro `cuddledollload-force`, queue `tools/harness/queues/force-pr1136-1221.json`. The agent step `cuddledollload_force`
makes the buff instance the way EA's BuffManager does (mDoll null, as after a load) and reads `DescriptionParameter3`, off then on.
Off must show `would` 23840 counting up, on `fixed empty` 23843, errors 23844 at 0; `ImaginaryFriendFix1215Check result` logs that line.
Built from code, not yet run in game.
