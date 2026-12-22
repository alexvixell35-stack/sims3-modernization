# 4703. Second season kick from an overwritten alarm (seasonkickonce)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Bug [verified, decompiled 1.67 Lot]
When a lot's `SeasonalLotMarker.IsKickNeeded()` holds, two methods arm the lot's season change (`ChangeSeason`):
- `Lot.MagicallyCleanUp(bool, bool)`, with a 1 minute alarm, or 1 hour on a community lot with Sims after `MakeSimGoHome`;
- `Lot.MagicallyChangeSeason`, with a 1 minute alarm.

Both write the new alarm into `mGoHomeForSeasonChangeTimer` without removing the one already pending. `MagicallyCleanUp` has many callers:
- the nightly `LotManager` pass;
- the maid;
- the genie;
- the wand;
- travel;
- the terrain cheat.

So a second call within the pending hour leaves two `ChangeSeason` alarms. The first changes the season. The second fires afterwards: on a community lot it runs `SetToResetAndSendHome` on every Sim who came back. The only other place that removes this alarm is lot teardown (Lot.cs ~4090), so nothing else catches the stale one.

## Fix (seasonkickonce, ON: logic fix)
After EA's body, if the field holds a new handle, the hook removes the old one when it is still pending.
- `AlarmManager` handles are unique, and removing one that has already fired is a no-op.
- The result is one pending season change per lot, which is what the single field means.
- The hooks go in only when the switch is on at load.

Not done: a cap on `ChangeSeason`'s own 30 minute re-arm while the Reaper or a dying Sim is on the lot. Forcing the reset onto dying Sims is unsafe, so EA's wait stays.

Sibling noted, not changed: the lot teardown at Lot.cs ~4088 removes `mVfxAlarmHandle` but only resets `mEnchantmentAlarmHandle`.

## Counters 41830-41832
| Slot | Meaning |
|---|---|
| 41830 | stale alarms removed |
| 41831 | stale alarms left pending (switch off) |
| 41832 | errors |

## Proof
- Forced repro: `seasonkickonce-force`.
- Queue: `force-seasonkickonce-1222.json`.
- `SeasonKickOnceCheck("force")` calls EA's `MagicallyChangeSeason` twice on a lot that needs a kick.
- Expected: off leaves 2 pending alarms, on leaves 1.
- Not yet run in game.
