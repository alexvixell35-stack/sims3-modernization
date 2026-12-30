# Lent job state in old saves (2026-12-24)

Question: can a save from v0.3.5 or v0.3.6 hold state lent by the RhHh hooks that a dropped frame never gives back?
Answer: no, for the shipped releases. Static reading only, no game run. Line numbers are v0.3.5 `CloudedRabbitHoleHousehold.cs`
unless named.

- The shipped packages have `kCloudedRabbitHoleHold`, `Live` and `Household` = False [verified: tuning text inside both downloaded
  release packages, sha256 0140b3c5 and 8b3f0908, and `docs/data/builds.json`]. `mods/ts3fixes/src` at the build commits
  (b817d1aa2, 09baaeb69c) equals the tags [verified: empty git diff].
- With the switch off the hooks are not installed (:308) [verified]. Exception: v0.3.6 `FoodFix.cs:90` installs `RhHhCostHook`
  for culinarydiscount. It lends nothing, because no Sim is parked (:821) [verified].
- What is lent: `Career.mCareerLoc`, not a household. EA marks the field not persistable, so it is never in a save. The save holds
  only the owner id `mCareerLocOwnerGuid`; `Career.OnLoadFixup` finds the building again from it [verified in EA's code].
- `RhHhSchoolHook.AssignHook` lends nothing (:418) [verified].
- With the switch turned on by hand: EA's setter can clear the saved owner id during a lend when the stand-in has no building
  (leave school). That school has then left the manager or is the graduated school, so the active job and school are not hit
  [inferred]. Third fold writes the id back before a save (`RhHhSaveIds`) [verified].
- Not traced: which EA originals sleep. The answer does not depend on it.

No fix needed. repairlostsim is not involved: nothing here changes a Sim's household.
