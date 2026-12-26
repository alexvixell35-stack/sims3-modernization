# 2411: a music box reset while in use blocks autonomous music box use on its lot (musicboxreset)

Status: built from code, default ON since 2026-12-21, **not yet run in game**. Switch `musicboxreset`, tuning `kMusicBoxReset`. Counters 12906-12908, in the angles-G block 12900-12959 reserved by hand (`kCounterSlots` 12960). Found by the angles-G sweep of 2026-12-21 (collection or count changed in a callback that a reset skips).

## 1. EA code [verified, decompiled]

- `MusicBox` keeps a static per-lot count, `sLotAutonomousDisableCounts`.
  - `AddToUseList` adds 1 and `RemoveFromUseList` takes 1 away.
  - Starting playback adds 1 and `StopSound` takes it away.
  - `TestPlayAutonomous`, the autonomous test of Open, Wind and Play, passes only while the lot's count is 0.
- `InteractionInstance.StandardEntry` adds the Sim through `AddToUseList`, and `StandardExit` removes it.
- `GameObject.DoReset` clears `mActorsUsingMe` directly, without `RemoveFromUseList`. `MusicBox.DoReset` calls it, then only stops the playback.

A music box reset while a Sim uses it (the Sim or the box is reset, or the box is moved) leaves +1 on the lot for every user. From then on no Sim uses any music box on that lot autonomously. The count is static and not saved, so this lasts until the world is reloaded.

EA's evident intent: the count holds only while a Sim is really at the box or the box is playing.

## 2. Fix

A hook wraps EA's `MusicBox.DoReset`. Before the hook runs EA's code, it reads the number of users in the use list (each one was counted once by `AddToUseList`) and the lot id. After EA's reset it takes that number off the lot's count, never below 0. It then forgets the lot id under EA's own rule: not in use and not playing. Nothing else changes. The count is neither saved nor household data, so there is no `hh` variant.

Counters:

- 12906 use-list entries taken off the count;
- 12907 reset with users seen with the switch off;
- 12908 errors.

Check: `MusicBoxResetCheck run|result` gives count rows and a live count of lots whose count is above 0 while no music box on them is in use or playing (the leak). It is exempt from a forced repro in `fix-repro-check`, because it needs a reset during use.

## 3. Siblings and overlap

- The angles-G collection rule (a Sim or object added to a field collection, removed only in callbacks, never in the owner's reset or cleanup) found 106 fields. Of the 14 with a callback-only removal, only this count is broken by a reset. The rest are interaction-local or situation-local, or are removed by EA's own cleanup.
- Leads, not changed:
  - a music box deleted while in use or playing also strands its count, because the object is disposed without `DoReset`;
  - the static count is not cleared between worlds in one session;
  - `Stereo.mSimsWithinStereoBroadcast` can keep a Sim whose broadcaster exit never came, and is then dereferenced on a kids-station change.
- No NRaas, zoezoe or other third-party code was used. Overwatch resets objects but does not touch this count.

**Default ON (2026-12-21).** `musicboxreset` now default to ON (`kMusicBoxReset` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
