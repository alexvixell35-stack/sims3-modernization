# rc-v034-onswitch-1211 trim: dropped jobs and EA evidence (2026-12-11)

Trimmed 2026-12-11 (Rodney approved): rc-v034-onswitch-1211 22 -> 3 jobs, est 165 -> 47 min.
Reason: all 14 introducing commits touch only mods/ts3fixes + mods/ts3agent (git show --stat, native/ files 0; git grep of every switch name in native/ at 3e9737bd9 = 0 hits), so the managed code is identical on both editions. Lenovo reported EA 1.69.47 ON-switch checks 20/22 PASS (dev PR #3 comment 7602575814, 2026-12-10); the 2 FAILs were repro bugs (fire-clip, vhomefadewalk), reruns on EA pending. Source queue: tools/harness/queues/rc-v034-onswitch-ea.json.
Kept (3): bp-onsw-vhomefadewalk-force-rc1211, bp-onsw-fire-clip-rc1211 (EA FAIL, repro bugs), sv-onsw-reachuse2-force-rc1211 (repro UNVERIFIED, no per-job EA PASS; restored).
Dropped (19 jobs, EA PASS, managed-only), switch (introducing commit):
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
Caveat: the reachuse2 repro was marked UNVERIFIED in the Steam queue note; it is counted inside Lenovo 20/22 PASS (not confirmed per job).
