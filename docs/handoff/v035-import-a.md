# v0.3.5 import lane A (branch import/v035-a, base master 58bc891e3)

Written 2026-12-12. Offline only, no game run. A fresh agent continues from here.

## Done (one commit per PR, all pushed to dev)
#1024 pet idle re-arm, #1017 basementgreet (net after f57e24d2b), #895 turnrealwalk, #1028 npcloopexit/posturecastguard/npcstallendlog,
#1019 windowreachmemo, #1025 dish part only (shared memo ReachMemo.cs + ReachMemoDish.cs, no puddle; repro reachmemo-dish),
#1034 hudselectkeep/stalelevel/levelpin, #1037 houseboat helm, #1046 tendclip/tendskip, #1030 fridgeskip only (FridgeSkip.cs, docs/895 s6),
#1047 servicefadewalk guard, #1052 serviceleave/timeralarmleak. Plus a defaults-flip commit (last commit).
New PR files are byte-identical to PR head (checked by blob id), except the intended #1025/#1030 omissions.

## Defaults flip (as committed; header comments in tools/harness/sets/proven-fixes.txt are UNTIDY: a few rewrite patterns did not match, some old "default off" header lines remain; the self-check passes)
ON: petidlerearm, petidleversion, basementgreet, turnrealwalk, npcloopexit, windowreachmemo, reachmemodish, hudselectkeep, houseboathelmend, tendclip, tendskip, fridgeskip.
OFF: every hh variant, petidletrace, petreactionclips (no off/on verdict), posturecastguard(+hh) (forced repro VOID), npcstallendlog, houseboatwait (not proven), houseboatwaitlog (log only), stalelevel*, levelpin* (no repro), reachmemofire* (rides along with shared memo, not requested).
Evidence per PR: #1024 repros pet-idle-rearm/pet-idle-version PASS (his Linux/Proton); #1017 s2532; #895 s1351/s1352; #1028 soak s2791-s2794 + forced s2795; #1019 s2591 (before its review fixes); #1025 s2665; #1034 hudselectkeep-check; #1037 s2846/s2847, s2852/s2853; #1046 clipr1210a (tendskip s2796 from #1030 text); #1030 fridgeskip s2803; #1047 sfwforce1211d; #1052 queue refused-hooks-1211.

## Status 2026-12-12 (later): all steps done except merge
Done: docs index regen, proven-fixes headers, EA asi + native selftest ok, ts3fixes + ts3agent compiled against EA 1.69 refs (Steam compile = Alienware gate),
selftest-all 501 PASS / 0 FAIL (four mechanical failures fixed), 62 hand-run mutants over 8 Core files (survivors are boundary / equivalent), rule review
(findings in the results file), results file docs/data/results/2026-12-12-import-v035-a.md with draft CHANGELOG + PLAYERS bullets.
Left: nothing for lane A except Rodney's call on the weakest ON switches (tendskip, windowreachmemo, turnrealwalk, petidle*, hudselectkeep) and the merge.
CHANGELOG.md / docs/PLAYERS.md were not edited (lane B conflicts); the drafts are in the results file.

## Missing evidence and risks
- posturecastguard: no in-game case. stalelevel/levelpin/petreactionclips/houseboatwait: unproven, off.
- #1047 InWorld guard: code reading only. #1019 proof predates its review fixes.
- hudselectkeep ships six unproven sibling UI listeners under the same switch.
- #1052 swap target SituationComponent.OnReset unchecked on EA 1.69.
- builds.json rows of #1028/#1047 not imported. CHANGELOG/PLAYERS v0.3.5 lines not written.
- Method notes: git apply flips CRLF/LF (Fixes.cs is CRLF); scratch helper scripts lived in the session scratchpad and are gone with it.
