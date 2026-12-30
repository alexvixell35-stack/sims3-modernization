# refs-lost on fountain sound handles (bugfix/refs-lost-handles-1229, 2026-12-29)
- [verified, log] quit-freeze-on-ea page-in of 0xF5900033BA9E8C60 left Fountain.mSoundHandle and mVfxHandle null; a later page-out had the effect again, a later one did not.
- [verified, IL] Fountain.RefreshSoundAndEffects stops both and restarts only if not IsExtremeCold (below 32 F); OnStartup, OnFreeze, OnThaw call it. FountainJet does the same with its own mSoundHandle. Both implement IReactToExtremeCold.
- [inferred] It was freezing at that page-in: temperature is not logged. `recloud refs cold-off <id>:Type.field` now marks an excused handle; a refs-lost line for a fountain now means it was not cold.
- Fix: RecloudCore.ColdStopped (those two fields, only while cold). Selftest only, no gate, no game run, needs fold.
- Open: the fx census still reads differs for the cold fountain; Stereo.mSoundHandle/mSoundBroadcaster/mPlayingStationsData refs-lost in older runs not analysed.

## Other refs-lost fields (2026-12-29, unfinished: stopped at the token limit, no code change)
Native logs with a `refs-lost` line (file names only were searched for these; the lines were mostly not read, log-lines limit). They sit under `C:\ts3wt\*\probe-out\queue`:
- Stereo.mSoundHandle / mSoundBroadcaster / mPlayingStationsData (4 logs): season-preshow-rerun3-1222 (12-22), season-fix-rerun3-1223 preshow and owed-on (12-23), gap2-festival-rerun26 (12-25).
- FishingSpot.mActiveEffects / mInactiveEffects (2): gap2-festival-rerun17 (12-22), season-fix-rerun3 owed-off (12-23).
- UberBoxPedestal.mViewIop (2): fcbw-sm-make (12-26, lot 0x6C110033F0DC7D60), ip-savematrix-sepsave-rerun1 (12-28). Fix on bugfix/refslost-after-replay-1228 (7c2272e33), in-game unproven; not checked whether this branch has it.
- FirePit.mTestChair (2): rt-homes (12-24), farlife-home-force-pin3 (12-24, lot 0x6C11001C113080A0). Not analysed.
- Fountain.mSoundHandle (4): settled above. gap2-festival-rerun17 has more than 8 keys, so it may hold further fields.

Stereo, verified in IL (ea169):
- `Sound` is Persistable + `IPersistPostLoad`; `PersistPostLoad` restarts it if not disposed, mHandle != 0 and mName set. `Stereo.OnStartup` starts no music; `OnLoad` only refills mPlayingStationsData.
- `DoResetInternal` and switching off both null the three fields. Whether that happened in the four runs is not known.

Stereo, found in git, not re-verified:
- `docs/handoff/season-fix4-1224.md` (season branches) analysed the community stereo and built `CloudedStereo.cs` (`kCloudedStereoKeep`, 2dd330177, later 8b5aeaf10 and 8fb56b44c): the page-in keeps or restarts music and broadcaster, and tolerates the three fields only for a stereo EA's alarm switched off.
- **That code is not in this branch**, and no master/release/merge/dev branch name contains 2dd330177 (only season-*, searchlight-*, epvenue-* branches). The merger should settle whether it goes into the release. Residential stereos: not checked whether it covers them.

Next step: log-lines (`--dir <worktree>/probe-out/queue`) on the four Stereo logs for `recloud in` TurnedOn/mPlayingStation; the two FishingSpot ones (docs/405 §31 says EA clears them on frozen ponds, RefLost has no exception for that); FirePit.mTestChair in IL; the playing-stereo refusal check and unmodded far-lot behaviour (both not started).
