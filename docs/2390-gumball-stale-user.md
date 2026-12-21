# 2390: gumball machine keeps a reset or departed eater (gumballstale)

Status: built from code, default ON since 2026-12-21, **not yet run in game**. Switches `gumballstale` (non-household) and `gumballstalehh` (machines on the active household's home lot, household and unknown-scope Sims), tunings `kGumballStale` / `kGumballStaleHousehold`. Counters 12840-12844, in the angles-F block 12840-12899 reserved by hand (`kCounterSlots` 12900). Found by the angles-F sweep of 2026-12-21 (state on one object released only by a callback owned by another object).

## 1. EA code [verified, decompiled]

- `GumballMachine.ValidateForGumballSickness` stores the eater in `mGumballUser` (a saved field) on the first gumball.
- On that Sim's second gumball it arms a 40-minute `RepeatingGumballAlarm` on the Sim (`Actor.AddAlarm`, `DeleteOnReset`) and keeps the handle in `mRepeatingGumballUser`. Each further gumball while the handle is set rolls Nauseous or Sugar Rush.
- Only that alarm's callback (`CleanGumballEatCallback`) clears both fields.
- The alarm belongs to the Sim. It is removed when the Sim is reset (`DeleteOnReset`) or disposed (`AlarmManager.OnDispose`), and then the callback never runs:
  - Sim reset: the handle stays set and the Sim stays the stored eater, so every later gumball that Sim eats rolls sickness or sugar rush, for good, not only inside the 40-minute window;
  - Sim disposed (went home, moved out, deleted): the machine keeps the gone Sim, so no other Sim's eating is tracked on that machine again.

EA's evident intent: repeated eating is tracked for 40 minutes, then the machine forgets the eater.

## 2. Fix

A hook runs before EA's `ValidateForGumballSickness`. When the stored eater has been destroyed or disposed (`HasBeenDestroyed`, or no interaction queue), or the handle is set but its alarm is no longer pending (`AlarmManager.Global.GetTimeLeft` is 0), it does what EA's callback does: both fields are cleared. EA's own first-gumball path then runs as usual. A live eater with a pending alarm, and a first-gumball eater with no alarm yet, are left to EA.

The fields are saved machine data, so a machine on the active household's home lot, or a household or unknown-scope Sim, needs `gumballstalehh`. With only `gumballstale` on, those cases are counted (12842) and left to EA.

Counters:

- 12840 stale state released (NPC), 12841 released (household);
- 12842 household left to EA;
- 12843 stale state seen with both switches off;
- 12844 errors.

Check: `GumballStaleCheck run|result` gives decision rows with controls, off BROKEN / on FIXED, and a live count of machines holding a stale eater. It is exempt from a forced repro in `fix-repro-check`, because the eater has to be reset or leave the world while the machine holds them.

## 3. Siblings and overlap

- Same shape as `beeattackstale` (docs/2345): state on an object, released only by an alarm on the Sim.
- The angles-F rule (field released only inside callbacks, no release in the object's own reset or cleanup paths, field read by a condition) found 20 hits. Only `GumballMachine` keeps a stale claim. The rabbit-hole door alarms and the City Hall show alarms belong to the object itself or to the global manager. The vampire sunrise alarm is re-armed when the Sim is instantiated. The blog "blogged out" flag is re-armed by the next post.
- NRaas ErrorTrap has a dereference cleaner for `GumballMachine` that drops destroyed Sim references. It does not cover the reset case (live Sim, dead alarm). No code was taken from it.
- Not changed (EA design, left as a lead): the first eater stays stored with no alarm until they eat again, so a second Sim's eating is not tracked meanwhile.

**Default ON (2026-12-21).** `gumballstale`, `gumballstalehh` now default to ON (`kGumballStale`, `kGumballStaleHousehold` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
