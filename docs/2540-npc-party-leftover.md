# 2540. NPC party end states skip OnOver (kegleftover, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `kegleftover` (tuning `kKegLeftover`), **default ON**: it restores
EA's intended behavior (EA logic that never runs is made to run, through EA's own `OnOver`). Source
`mods/ts3fixes/src/KegLeftover.cs`, check `Fixes.KegLeftoverCheck run|result` (`KegLeftoverChecks.cs`).

## What goes wrong

- [verified, decompiled `NpcJuiceKeggerParty` / `NpcBonfireParty`] `OnHappening` places a juice keg or a bonfire on the
  host lot. Only `OnOver` fades it out and destroys it (and gives the guests their social-group influence).
- [verified, decompiled `NpcParty`] `OnOver` is called only on the no-show path and from `CheckIfGuestsNeedToGoHome`
  once the party end time is reached. The two end states `AllGuestsHaveLeft` and `AllHostsHaveLeft` call
  `OnStartedPartyFinishes` and `Exit` only. `HouseParty`'s end states of the same names call `OnStartedPartyFinishes`,
  then `OnOver`, then `Exit`: the NPC copies lost the middle call.
- [verified] `NpcParty.CleanUp` does not touch the props, so an `Exit` from `Pulse`'s catch or a deleted host leaves them
  too.
- [verified] after the end time, `CheckIfGuestsNeedToGoHome` runs on every pulse while stay-over guests linger, and calls
  `OnOver` each time: the six University overrides (juice kegger, bonfire, tailgating, victory, video game LAN,
  masquerade ball) give those guests `AddSocialInfluence` again on each pulse.

In game: a Greek-house or dorm kegger or bonfire party that ends before its end time (every guest left tired or in a bad
mood, or the hosts walked off) leaves the keg or a lit bonfire on the host lot for good, one more per such party, and the
guests get no influence. Parties that reach the end time give lingering guests influence repeatedly.

## Fix

- (a) After `NpcParty.OnStartedPartyFinishes` (private; its only callers are the two end states), the party's `OnOver`
  runs once, the order `HouseParty` uses.
- (b) Each of the six `OnOver` overrides runs once per party (a list of parties already over, pruned of exited
  situations and cleared at `CleanUp`); repeats are skipped and counted.
- (c) After `NpcParty.CleanUp`, a keg or bonfire still set is faded out and destroyed the way `OnOver` does it.

No EA tuning value changes. Scope: all Sims (an EA bug fix: household guests at an NPC party get what EA's `OnOver` gives
them, once). No teleport, no fake, no save-data change. Cost: hooks go in only when the switch is on at load; each runs
once per party end. Unbounded worlds: per-party work only.

## Counters

| Slot | Meaning |
|------|---------|
| 13400 | `OnOver` run at an early end state |
| 13401 | keg or bonfire removed at `CleanUp` |
| 13402 | repeat `OnOver` skipped |
| 13403 | errors |

## Proof status

Not run in game. Offline: build, `KegLeftoverCheck run` rows, repo self-checks. Forced repro to run later: in a
University world, `NpcJuiceKeggerParty.StartNpcJuiceKeggerParty(now, true)` with the selected Sim on the host lot; after
`Happening`, move every guest off the lot (or the host away). Off: the keg stays on the lot after the party exits; on:
0 kegs, 13400 counts. A second arm lets the party pass its end time with one stay-over guest: off, the guest's influence
rises on every pulse; on, once, and 13402 counts.
