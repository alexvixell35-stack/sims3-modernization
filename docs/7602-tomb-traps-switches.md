# 7602. Tomb traps, floor switches, statues and tomb doors (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TrapFixes.cs`, checks in `TrapFixesChecks.cs`. Each swap goes in,
with an original stub, only when its switch is on at load. No tuning value changes. All Sims (docs/1024). No puzzle gets easier.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `torchedshared` | `kTorchedShared` | on (EA bug fix) | 65040 / 65041 / 65042 |
| `traploadkeep` | `kTrapLoadKeep` | on (EA bug fix) | 65043 / 65044 / 65045 |
| `hiddenswitchcount` | `kHiddenSwitchCount` | on (EA bug fix) | 65046 / 65047 / 65048 |
| `switchresetnear` | `kSwitchResetNear` | on (EA bug fix) | 65049 / 65050 / 65051 |
| `shelldoorsting` | `kShellDoorSting` | on (EA bug fix) | 65052 / 65053 / 65054 |
| `statuehoveronce` | `kStatueHoverOnce` | on (saving) | 65055 / 65056 / 65057 |

65058-65069 are spare. All code claims below are [verified, decompiled and shipped tuning].

## Causes and fixes

- **`torchedshared`**: a tomb fire trap gives the Torched moodlet. EA keeps its panic broadcaster and the "was already singed" flag in fields of the
  one `BuffTorched` object that all Sims share. When a second Sim catches fire, the first one's broadcaster is lost and never ends: Sims near
  that Sim keep running from a fire that is out. The broadcaster is saved with the lot. The pass-out roll uses the wrong Sim's flag. Fix: one set per Sim. At a load,
  and when a Sim is put out after a load, broadcasters of `BuffTorched` on Sims who do not burn are ended. The callback names the class, so nothing else is touched.
- **`traploadkeep`**: `TombTrap.OnStartup` runs `RefreshState` at each load, which switches to the previous state and back with all side effects. The alarm
  that ends a timed burst is removed and not set again: a save made during a burst loads with a trap that fires for good. A firing trap sends its "turned on"
  trigger again, a disarmed trap fires for a moment and can catch a Sim. Fix: the refresh restores the volume callback, the look and the constant effect. It
  sends no trigger, hits nobody and leaves the burst alarm.
  *Not repaired:* a trap that already fires for good in a save looks exactly like one that a trigger has set to fire. It is left alone.
- **`hiddenswitchcount`**: a hidden switch counts a statue pushed onto it, but not off it. When it appears, EA looks for a statue on top, but the count is already
  above zero, so the switch counts as pressed: no trigger, "Stand On" refused, puzzle stuck until a reset. Fix: a hidden switch counts
  nothing, and starts at zero when it appears. That also frees such a switch in a save, if it is still hidden. The solution stays the same.
- **`switchresetnear`**: a reset looks for statues within 1.2 m and ignores "cannot activate switches". When a statue is pushed or pulled, EA uses 0.8 m and
  that flag. So a statue on the next tile, or one that is not meant to press switches, presses a switch at a reset. Fix: a reset uses the rule of a push.
- **`shelldoorsting`**: an open tomb entrance plays its "mystery" sting at every load. Fix: only when it opens.
- **`statuehoveronce`**: hovering over a movable statue tests push and pull at every mouse event. Each test creates an object, makes up to four placement tests and
  destroys the object. Fix: the answer is kept for one Sim minute while the statue, the side and the Sim stay where they are. The arrow on the
  statue can be up to one Sim minute late when something else blocks the way. The menu and the push itself always test.

## Checked and not a bug

| Item | Result |
|---|---|
| "Constant traps restart their effect every Sim minute" (lead B2, C2) | False. That needs the values in the C# file. The shipped tuning has 0 minutes on for this rate, which is EA's non-stop branch, and no pause of 0. |
| Fire once again during a burst | The first alarm ends the burst and removes the second one. Clean. |
| "Reset Object" on a firing trap | Loses both alarms (`DeleteOnReset`). The class has no reset of its own, so a fix would sit in `GameObject.DoReset` for every object. Not built. |
| `GetCaughtByTrap` without disposing its outfit helper | The interaction cannot be cancelled and the helper has finished by then. No effect found. |
| Objects created in a test elsewhere | `OccultUnicorn` is covered in docs/7401. `MagicCauldronRegency` (while drinking a potion) and `PlantObjectHere` (a loose seed outdoors) test cheap conditions first. Rare. |
| Logic gates, levers, trigger panels, floor switch redraw | Clean. |

## Works with

- The door fixes on `main` also swap `BuffTorched.OnAddition` and `OnRemoval`. The swaps chain. `buffstate` (docs/557) has the same idea for six other moodlets.
- `trapdisarmskill`, `statuearrowquit` and the switch and rubble use lists swap other methods.

## Proof status

Forced repros `<switch>-force`, queues `force-<switch>-1222`, agent steps `<switch>_force` (World Adventures needed).

Repro built, not yet run in game.
