# 2057: EA imaginary friend doll moodlet throws after a load (cuddledollload)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). Built, not run in game.

Switch (default on, `cuddledollloadhh` twin on, EA bug so household Sims too): `cuddledollload`. Code:
`mods/ts3fixes/src/ImaginaryFriendFix1215.cs`, rules in `ImaginaryFriendFix1215Core.cs`, self-check `tools/selftest/imffix1215`, status op
`ImaginaryFriendFix1215Check`. No counters, nothing saved.

1. **cuddledollload** [verified]. `BuffCuddleTimeImaginaryDoll.BuffInstanceCuddleTimeImaginaryDoll.DescriptionParameter3` is `mDoll.GetLocalizedName()`. `ImaginaryDoll.PrePlayWith` sets `mDoll` with `SetDoll`, but the buff instance writes nothing of its own (no `ExportContent`; the sibling `BuffHeartBroken` exports its `MissedSim`), so after a load `mDoll` is null and the moodlet tooltip throws a `NullReferenceException`. Hook on the getter: with `mDoll` set it is EA's path; with it null it looks for the `ImaginaryDoll` whose owner's `BuffManager` holds this very buff instance, stores it with EA's `SetDoll` and answers its name; no doll found: an empty string. The doll search runs only while `mDoll` is null (a tooltip, not a tick).
