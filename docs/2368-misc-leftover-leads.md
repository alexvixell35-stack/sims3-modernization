# 2368: wardrobe woohoo exit, plumbot roommate kill, future-world stipend (`wardrobewoohooshow`, `killroommatebot`, `stipendfuturehh`)

2026-12-21. Decompiled code (ilspycmd), built from code, not yet run in game. Three switches, all default ON since 2026-12-21, each
swapped only when True at load (`ApplyTuned`). Source `mods/ts3fixes/src/EaMisc1221.cs`, rules in `EaMisc1221Core.cs`,
check `tools/selftest/eamisc1221` (13 checks, 7/7 mutants).

## wardrobewoohooshow

`Wardrobe+WooHooInWardrobeB.Run` (the partner side): when A's interaction stops being A's current one while B waits
inside, B calls `Actor.SetOpacity(0f, 0f)`, moves to `RoutingSlot_1`, plays `Exit` and returns false. Wardrobe A and the
caravan sibling (`WooHooCaravanB`) call `SetOpacity(1f, 0f)` on the same branch. B relies on the Exit clip's event 103
(`ShowY`, one-shot); its persistent `HideSim` handler (101) hides the first Sim again if the clip fires it, so B can walk
off invisible. Fix: after B's `Run` returns false with `mIsInWardrobe` still set (only that branch: EA's earlier
returns come before the flag is set, the full path clears it), `SetOpacity(1f, 0f)`. A Sim that is already visible is
unchanged. Counters [12810] shown, [12811] would show (off). NRaas Woohooer replaces these interactions with its own
(and keeps the 0); with it installed this hook never runs. Nothing of NRaas is used here.

## killroommatebot

Story progression's `KillRoommate.CanKillSim` tests ghost, killable-on-job, boss, coworker and pregnancy; its sibling
`KillSim.CanKillSim` also tests `!IsEP11Bot`. A plumbot roommate can be picked. Fix: an EA yes for a plumbot becomes no.
Counter [12812]. Rare: EA does not generate bot roommates.

## stipendfuturehh

`SkillBasedCareer.WeeklyStipendAlarmCallback` skips only vacation worlds. `ActiveCareer`'s stipend also skips the future
world unless the career is `AvailableInFutureWorld`. Fix: the same test. The stipend is paid only to the active
household, so this switch is the household variant. Counters [12813] skipped, [12814] would skip (off); errors [12815].
With #1112's `skillstipendload` (re-arms the alarm after a load) the alarm runs in more worlds, which makes this test
matter more.

**Default ON (2026-12-21).** `wardrobewoohooshow`, `killroommatebot`, `stipendfuturehh` now default to ON (`kWardrobeWooHooShow`, `kKillRoommateBot`, `kStipendFutureHh` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
