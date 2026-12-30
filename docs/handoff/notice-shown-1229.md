# Handoff: notice-shown-1229 (lost-save note deleted although Show returned null)

Branch bugfix/notice-shown-1229 from merge/clouding-final-1229 @ d1439b045. Worktree C:\ts3wt\notice-shown-1229 (game-copy is a junction).

## Done
- [verified, IL of UI.dll] 5-arg StyledNotification.Show returns null when TutorialModel.IsTutorialRunning is true or the NotificationManager instance is null.
- SgShow is true only for a non-null notification. SgNotice queues unshown text; SbOweStep asks again every 5 s. The note file is kept until every line is shown.
- ts3fixes compiles for Steam and EA 1.69 (csc, 0 errors) at 9cee2c44d.
- Queued words are dropped at world quit or load (not travel, not compaction's reload) in SbOweDrop; kSbLaterLost stays (names no save). The note file is not touched; it is per machine and is told in the next world.
- Queue code moved below SbNoteUnmark: saveguard's note region had picked up a second SgNotice and did not compile.
- At 9cee2c44d: desimrefs 35/35, savebarrier 8/8, 36/36, 89/89. Against d1439b045 code (with a SgNotice shim) the 4 new notice rows fail.
- After the queue clear: saveguard 555/555, savebarrier 8/8, 36/36, 90/90.

## Native selftest (no native change against d1439b045 [verified, git diff])
- Full Steam build.cmd fails at clouded-test.h:1096 here too: ClPageInPrep(0x61, q) returns -5 (lot not found), wanted -8 [verified, temporary printf, reverted]. 2 runs of 2 that got that far; a third, earlier run stopped at saveslim-test.h:247 (temp file write), not seen again.
- [verified, code] -5 comes before the older-mark busy check, so the mark part of the test is never reached. It is not the file lock or a timeout.
- [inferred, unchecked] The fake lot is `static DWORD lot[0xC0]` (0x300 bytes); ClLmRec (clouded.cpp) takes a lot only if 0x410 bytes are readable and its vtable passes ClIsLotVt. Check both first.

## Branch callers of SgNotice (by diff against d1439b045)
- urn-save-through-1229: 1 direct call (kSepFailed) and SgSay calls; none reads the result. SgSay marks "said" before showing, which the queue makes true.
- save-lock-retry-1229: 3 calls in CloudedBorn.cs; none reads the result.
- At merge: these texts are now dropped if still unshown at world quit, including "Your game was saved, but the list of clouded lots could not be stored" and the urn warnings (tutorial or no notification manager only).

## Not done
- Line 1096 cause not fixed. Queue-clear has no game run. PLAN.md, fix ledger, builds.json, gate-check not touched.
