# 2933. Lightning Magnet and eight more moodlets: the effect goes on after a Sim reset (`lightningrearm`)

2026-12-22. Built from the decompiled 1.67 code, **not yet run in game**. Switch `lightningrearm` (tuning `kLightningRearm`), default **ON**: it restores EA's own moodlet effect. Doc and counter numbers were picked by hand (the contributor range is full).

## Cause

All claims below are `[verified]` in the decompiled code.

- The Lightning Magnet moodlet (Seasons) strikes its Sim through a chain of one-shot alarms. `BuffLightningMagnet.OnAddition` arms "Time until next bolt" (`TimeTilNextBolt`, 30 Sim minutes, `AlarmType.DeleteOnReset`) on the Sim; the callback `DoLightning` rolls `ChanceOfBeingHitByLightning` for a Sim outside and arms the next alarm. Nothing else arms it.
- A Sim's alarms live in `AlarmManager.Global` (`GameObject.AddAlarm`: "`this is Sim`"), and the global manager is the world lot's manager.
- `GameObject.DoReset` calls `mLotCurrent.AlarmManager.OnReset(this)`, which clears the object's `DeleteOnReset` alarms in that manager. For a Sim on a built lot that is the lot's own manager, which does not know the Sim: nothing is cleared. For a Sim on the world lot (street, pavement, open terrain) it is the global manager: every `DeleteOnReset` alarm the Sim owns is cleared.
- The moodlet survives the reset (`BuffManager.OnReset` only resets the transform buff; `Sim.DoReset` removes Heart of Gold and Frozen Solid only), and its timer runs on.
- The alarm is persisted (`DeleteOnReset` sorts below `NeverPersisted`), and so are the moodlet's `mSim` and handle fields, so a healthy moodlet keeps its alarm over save and load and a moodlet saved after such a reset stays without it. Travel adds the moodlet again through `OnAddition`, which arms a new alarm.

In game: a Sim with Lightning Magnet who is reset while off-lot (any reset: stuck recovery, a mod's reset, `resetSim`) keeps the moodlet until it times out and is never struck again.

### Siblings (same shape, same fix)

Sweep `b2/sweep.sh` (all `Buff*.cs` that arm a `DeleteOnReset` alarm on the Sim): eight more moodlets are built exactly the same way (public `mSim`, one alarm field, a callback that arms the next alarm, armed only in `OnAddition`):

| moodlet | alarm | delay |
|---|---|---|
| Not So Healthy Glow | next faint | `TimeTilNextFaint` |
| Giddy | next giggle | `MinTimeBeforeGiggling` .. `MaxTimeBeforeGiggling` |
| Giggle Fits | next giggle fit | `MinTimeBeforePossibleFit` .. `MaxTimeBeforePossibleFit` |
| Cotton Mouth | next lick lips | `MinTimeBetweenLickLips` .. `MaxTimeBetweenLickLips` |
| Wretching Rainbows | next rainbow | `MinTimeBeforeVomitingARainbow` .. `MaxTimeBeforeVomitingARainbow` |
| Do I Even Exist | next blink | `MinTimeBeforeBlinking` .. `MaxTimeBeforeBlinking` |
| Blinking In And Out Of Existence | next blink | `MinTimeBeforeBlinking` .. `MaxTimeBeforeBlinking` |
| Plasmatic Platitudes | possible faint | `MinTimeBeforePossibleFaint` .. `MaxTimeBeforePossibleFaint` |

Same family, not folded in (other shape; leads for a later pass): Creepy Crawlies and Convince That Sky Is Falling (no `mSim`, the callback goes through the SimDescription), Pestilence Plague (two alarms, staged), Malfunctioning (delay computed from the bot's state), Hairball, Drowning and On Fire (repeating alarms with their own end conditions), Singed, Exhausted and Mentally Ravenous (one-shot, no chain).

## Fix

- After EA's `Sim.DoReset`, each of the nine moodlets on that Sim whose alarm is gone (handle invalid, or no longer in the global manager) gets the call its own `OnAddition` makes: the same delay tunables read at use, the same callback, name and alarm type. A live alarm is left alone, so there is never a second one.
- One pass per world load does the same for a Sim saved in that state.
- No tuning value changes; the fix moves no Sim and pushes or cancels no interaction itself. All Sims, household included: this is EA's own moodlet effect.
- The `DoReset` hook is installed only when the switch is on at load. With the hook in and the switch turned off at runtime, the case is only counted. The load pass counts either way.

On a 4x or streamed world the load pass is one walk over the instantiated Sims and their moodlets per world load; the hook reads the reset Sim's moodlet list once per reset.

## Counters

| slot | meaning |
|---|---|
| 31030 | alarms armed again after a reset |
| 31031 | alarms armed again at world load |
| 31032 | would: a moodlet left without its alarm, switch off (after a reset, or seen at load) |
| 31033 | errors |

31034-31039 spare. `reflect_call Ts3Fixes.Fixes.LightningRearmCheck ["run"]` gives the pure rows and a live census (Sims, carriers, moodlets with no alarm); `["result"]` writes the counter line to ts3native.log.

## Forced repro

Repro `lightningrearm-force`, queue `tools/harness/queues/force-lightningrearm-1222.json`, agent step `lightningrearm_force`:

1. `setup` picks an instantiated human NPC (one standing on the world lot first) and adds Lightning Magnet with EA's `BuffManager.AddElement`; the alarm is armed.
2. `trigger` resets the NPC with EA's `SetObjectToReset`. For an NPC that is not on the world lot the step first calls EA's `AlarmManager.Global.OnReset(sim)`, the call `GameObject.DoReset` makes for a Sim on the world lot (the line says which case ran).
3. `read` (after the reset has run): off arm `verdict: BROKEN` (moodlet still there, alarm gone, would 31032 up); on arm `verdict: FIXED` (alarm armed again, 31030 up); errors 0.
4. `undo` removes the moodlet.

The eight siblings share the code path (`LmrBuff`); they are judged by the counters in normal play.

## Overlap

None in this repo or its open PRs (`crystalrearm`, docs/2114, is the same idea for an object alarm). `Sim.DoReset` had no hook before; `Sim.SetObjectToReset` (OverwatchResetGoneHook) is another method. simler90's core mod does not patch these moodlets.
