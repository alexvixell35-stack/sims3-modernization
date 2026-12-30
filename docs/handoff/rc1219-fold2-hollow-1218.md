# rc1219 fold2 hollow triage (2026-12-18), branch bugfix/rc1219-fold2-hollow-1218 (off fold/rc1219-1218)

Done (2 commits): RcRankNpc skips UdKeepers lots (CloudedRecloud.cs); clouded-born-bp steps 14 retryOn "(retry)" (repros.json, both copies).
Open:
- Cause 1 (U1 sv-mbx-npchome-1217-u1): CONFIRMED hollow, not fixed. Mark line `lots=10 vacant=10 ... ; npc-homes=0` with the far gate open: NpcHomeLift (UnloadDesimCore.cs:121) needs SimsOn==N and SimRefers==N; all 24 NPC homes had a Sim on the lot / household near (refused 24 + 14). `npc-digest homes 24` counts every NPC home, so it proves nothing about listing. Fix: in repro save-mbx-npchome-sv (and clouded-saveload-npc-sv*) before the first save, force a few NPC homes empty (far take via FarTake harness ops, see farnpc in repros.json ~line 244130, or ClearArea desim), then keep the regex.
- Not done: Ts3Fixes build + register, selftest --changed, gate-check --base fold/rc1219-1218, rerun queues, propagate.ts add.
