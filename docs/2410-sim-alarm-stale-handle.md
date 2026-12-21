# 2410: saved Sim data keeps a handle to an alarm that died with the Sim object (simalarmstale)

Status: built from code, default ON since 2026-12-21, **not yet run in game**. Switches `simalarmstale` (non-household) and `simalarmstalehh` (household and unknown-scope Sims), tunings `kSimAlarmStale` / `kSimAlarmStaleHousehold`. Counters 12900-12904, in the angles-G block 12900-12959 reserved by hand (`kCounterSlots` 12960). Found by the angles-G sweep of 2026-12-21 (timers whose owner differs from the state owner).

## 1. EA code [verified, decompiled]

`Sim.AddAlarm` puts the alarm in `AlarmManager.Global`, indexed by the Sim object, and `AlarmManager.OnDispose` drops it when the Sim object goes (a townie is despawned, a household is rebuilt after a trip, any re-creation of the Sim). The data below is saved with the SimDescription and outlives the Sim object. Only the alarm's own callback resets the handle, and EA's re-arm runs only when the handle is `kInvalidHandle`:

- `HealthManager.mSickCheckAlarm` ("Periodic Sick Alarm", callback `TimedSickCheck`). `HealthManager.Startup`, run by `SimDescription.Instantiate`, arms it only when the handle is invalid. With a stale handle the Sim's periodic illness check (Seasons) stops for good.
- `HealthManager.mSickIncubationAlarm` (callback `ActivateSickness`). `GetSick` needs the handle invalid, so the Sim can never catch an illness again.
- `PrivateEye.mOpportunitiesAlarmHandle` (callback `PlaceOpportunityCall`). `OnStartup` and `OnSetupWorkDayAlarms` schedule the next case call only when the handle is invalid, so the private eye gets no more case calls.
- `ActiveFireFighter.mGratefulSimAlarm` (callback `PlaceGratefulCall`, 5 Sim hours after a rescue). `StartGratefulSimAlarm` arms it only when the handle is invalid, so the firefighter gets no more thank-you calls. `ActiveFireFighter.mReturnToStationAlarm` (callback `ReturnToStation`): `StartReturnToStationAlarm` arms only when the handle is invalid, so the firefighter no longer goes back to the station by itself, and `CanWorkFromCurrentLot` treats a set handle as "may work from this lot". EA's `OnDispose`, run when the Sim object goes, leaves both set; only `LeaveJobNow` clears them. Added by the angles-H sweep.
- `InventingSkill.mDetonateWarningHandle` (callback `ForgetDetonateAlarmCallback`, 2 days). `NotifyOfCommunityDetonation` gives a warning while the handle is invalid and a fine while it is set. With a dead alarm, the next detonation after the notice period is fined without a warning. Added by the angles-H sweep.

EA's evident intent: these alarms run for the Sim's whole life, re-armed by the gated code whenever none is pending.

## 2. Fix

A hook runs before EA's `HealthManager.Startup`, `PrivateEye.OnStartup`, `PrivateEye.OnSetupWorkDayAlarms`, `ActiveFireFighter.OnStartup` (run by `Sim.OnStartup` for every new Sim object) and `InventingSkill.NotifyOfCommunityDetonation`. When the handle is set and `AlarmManager.Global` keeps no timer under it that runs this object's callback (the handle is gone, or the number now belongs to another alarm), the handle is set to `kInvalidHandle`. EA's own gated re-arm then runs as usual. The handle is written directly: EA's `RemoveAlarm` on it could hit another alarm that reuses the number. It only acts with an instantiated Sim, because EA's re-arm needs one. A pending alarm, or an alarm table that cannot be read, is left to EA.

The handles are saved Sim data. A household or unknown-scope Sim therefore needs `simalarmstalehh`. With only `simalarmstale` on, those cases are counted (12902) and left to EA.

Counters:

- 12900 stale handles reset (NPC), 12901 reset (household);
- 12902 household left to EA;
- 12903 stale handles seen with both switches off;
- 12904 errors.

Check: `SimAlarmStaleCheck run|result` gives decision rows (gone, reused by another owner, pending, unset, unreadable) with controls, off BROKEN / on FIXED, and a live count of Sims holding a stale sick-check or incubation handle. It is exempt from a forced repro in `fix-repro-check`, because the Sim object has to be re-created inside the alarm window.

## 3. Siblings and overlap

- Same shape as `deflectcooldown` (docs/2163, `CelebrityManager`, open PR), `gumballstale` (docs/2390) and `beeattackstale` (docs/2345). The stale test follows deflectcooldown's rule (no timer of this owner's callback under the handle). When both are merged, deflectcooldown's `DfcTimers` and this file's `SasHandleStale` should become one helper.
- The angles-G rule `desc-handle-sim-alarm` (saved handle on SimDescription-level data, alarm owned by the Sim object, handle used as a gate) found 49 handles, 12 of them gates. Not changed:
  - Witch and fairy tutorial alarms (tutorial only);
  - Werewolf moon alarms (re-armed by the occult's own setup);
  - Buff-instance and posture alarms (die with the Sim);
  - `SocialComponent` adoption alarms (the component is rebuilt with the Sim).
- The angles-H sweep widened the rule to handles of an alarm owned by another Sim or object (172 hits, 84 gates). Not changed: `Daycare` (its `OnDispose` removes the alarms), `Career` / `Medical` / `CelebrityManager` free stuff (they remove and re-add, with no gate), `Punishment`, `SleepDreamManager` and dreams timers (they live on the Sim object), situation and interaction handles (they die with their owner), and `TraitManager.mTraitDesiredItemsAlarm` (already converted, `s9-trait-desire-alarm-refresh-instead-of-toggle`).
- NRaas Overwatch and ErrorTrap clean dead references and alarms in general. Neither resets these handles. No code was taken from them.

**Default ON (2026-12-21).** `simalarmstale`, `simalarmstalehh` now default to ON (`kSimAlarmStale`, `kSimAlarmStaleHousehold` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
