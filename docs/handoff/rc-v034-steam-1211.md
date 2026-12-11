# Handoff: v0.3.4 contributor RC Steam checks (2026-12-11)
- Set rc-v034-1211 (release/v034-rc 3e9737bd9, 0.36.338-rc1210): asi 3e893218c76e, ini d52761c338b4, ts3fixes d0b085f5fb03 (tuning = rc-v034-1210 row, 1285/1285 equal), agent aa304400c1bf; builds.ts check OK x4; native selftest ok (build.cmd).
- Clouding OFF read back: [Clouded] Born=0 Verbose=0 RecordSkip=0 KeepScriptState=0; 37 kClouded* False, no other cloud tunable.
- Queues (dry-run exit 0): rc-v034-smoke-1211 (1), release-verify-v034-rc1211 (13), rc-v034-onswitch-1211 (22), ageupdupinst-rerun-rc1211 (1).
- Chain: probe-out/queue/chain-rc-v034.sh pauses clouded-1208x at its queue boundary (chain-run.lock), writes chain-clouded-1208x-left.txt, starts chain-clouded-1208x-resume.sh (chain clouded-1208x-r); chain-clouded-1208x2.sh waits for clouded-1208x-r END.
- OPEN: full selftest-all was still running at commit time (log in the agent scratchpad); rerun `node tools/selftest-all.ts` here if no result stamp in probe-out/selftest/.

## On-switch queue trim (12-11)
Trimmed 2026-12-11 (Rodney approved): rc-v034-onswitch-1211 22 -> 2 jobs, est 165 -> 22 min (143 min saved).
Reason: all 14 introducing commits touch only mods/ts3fixes + mods/ts3agent (git show --stat, native/ files 0; git grep of every switch name in native/ at 3e9737bd9 = 0 hits), so the managed code is identical on both editions. Lenovo reported EA 1.69.47 ON-switch checks 20/22 PASS (dev PR #3 comment 7602575814, 2026-12-10); the 2 FAILs were repro bugs (fire-clip, vhomefadewalk), reruns on EA pending. Source queue: tools/harness/queues/rc-v034-onswitch-ea.json.
Kept (2): bp-onsw-vhomefadewalk-force-rc1211, bp-onsw-fire-clip-rc1211 (EA FAIL, repro bugs).
Dropped (20 jobs, EA PASS, managed-only), switch (introducing commit):
- playpenflags, voodoobindwait, saunawoohoopreg (5ce981f79)
- frontdoornull (b8d99a4c3)
- stairstop (a0f7b4a2d)
- stairchain (#957) (82ace697d)
- stairadj, stairobjpass, stairreset (#955) (248cf330a)
- celebwaitreact, autographfan, celebimpress (604cd5860)
- inusesweep, siteatchair, napseat, tileguard (a37ecc7f5)
- showstagerelease, npcshowautonomy (ff36a87cf)
- penwait, flagwait (2b8e24341)
- whackwatchnull, horsejumploop (#941) (c0bb512f2)
- owidlehome (da3ea28b3)
- reachuse2 (ReachAssist) (d26001520)
Caveat: the reachuse2 repro was marked UNVERIFIED in the Steam queue note; it is counted inside Lenovo 20/22 PASS (not confirmed per job).
