# 2162: burglarfightspot: the burglar walks to a spot where the cop's fight fits

Status: built 2026-12-19 from decompiled code, default off, offline self-check 24/24 (14/14 mutants), **not yet run in game**.
Code: `mods/ts3fixes/src/BurglarFightSpot.cs`, `BurglarFightSpotCore.cs`. Counters 11100-11108 (reservation `fixes-11100`,
11109-11149 spare). Self-check `tools/selftest/burglarfightspot`.

## 1. Case (player report)

On a cramped vacation-home lot in China, a Brave Sim could not fight the burglar, and the police officer showed a
route-fail balloon over and over; the burglar then left with the loot.

## 2. Root cause (decompiled, confirmed with ilspycmd)

- `PoliceSituation+FightBurglar.Init` sets the burglar's situation to `BurglarSituation+WaitToBeFought` (the burglar stands
  still, autonomy off), pushes other Sims within 8 m away and forces the cop's `SituationSocial "Fight!"` on the burglar
  with `OnFightFailed` as its failure callback.
- The fight jig (`SocialJigTwoPerson.PlaceJig`) is placed with `GlobalFunctions.FindGoodLocationNearby` around the burglar's
  position only (`PreferEmptyTiles | Routable | TemporaryPlacement`). In a tight room or hall it finds no place, the social
  fails and the cop's balloon shows.
- `OnFightFailed` re-arms `DoAssessment` after 1 sim-minute while `++NumFightsAttempted <= Police.kMaxNumFightFailures` (2).
  After that it calls `burglarSituation.SetToLeave()`; `HasBeenDefeated` is false, so that is `LeaveSuccessful`: the
  burglar escapes with the loot.
- Nothing moves the burglar between tries, so every retry fails the same way.

## 3. Fix (switch `burglarfightspot`, tuning `kBurglarFightSpot`, default off)

At EA's retry point, `FightBurglar.DoAssessment` (only `OnFightFailed`'s retry alarm calls it, so a retry always follows):

1. **Scope:** the cop's situation is still in this `FightBurglar`, cop and burglar are alive, the burglar is on the cop's
   lot and in `WaitToBeFought`, and the burglar is not a household, selected or unknown-scope Sim. Otherwise EA's
   `DoAssessment` runs at once.
2. **Case:** EA's own jig test (the `PlaceJig` call above, on an out-of-world jig made by
   `SocialJigTwoPerson.CreateJigForTwoPersonSocial(cop, burglar)`) fails where the burglar stands. If it passes, the fight
   failed for another reason and EA is left alone.
3. **Spot:** `GlobalFunctions.FindGoodLocation` for that jig from the burglar's position, same constraints, at most 8 m
   (EA's own radius in `Init`). The walk's end is the jig's burglar slot there. It must be on the same lot and level, a real
   move (0.3-8 m), with no Sim standing there and no crib within 0.9 m (blockeduse's and the clip engine's tests), and EA's
   jig test must pass there. The test jig is destroyed in every case.
4. **Walk:** EA's `Terrain.GoHere` pushed on the burglar: a normal route, never a teleport.
5. **Retry:** EA's own retry alarm is armed again (1 minute, "Police delay alrm", kept in `mDelayAlarm`) while the walk is
   in the burglar's queue, at most 10 times. Then EA's `DoAssessment` runs unchanged, and EA's next `FightBurglar.Init`
   places the jig around the burglar's new spot.

EA's retry count, delay and every EA value stay as they are. Any surprise (no spot, walk refused, alarm not armed,
state moved on, an exception) runs EA's `DoAssessment` at once. State is session-only (a dictionary of the waiting
`FightBurglar` states); no save data is touched, so there is no `hh` variant (only the NPC burglar is moved). The swap
goes in only when `kBurglarFightSpot` is True at load (`ApplyTuned`).

Not covered (lead): `BurglarSituation+ReactToBurglar.Run` queues a Brave or CanApprehendBurglar Sim's `Fight!` with
`AddNext` and no callbacks, so its failure has no hook point; the burglar is in `Stealing` then, not standing still.
Moving it there would fight the burglar's own situation, so it is left to EA. `PoliceSituation+ArrestBurglar` retries
the same way (`OnArrestFailed`, 1 minute), but the arrest uses no two-person jig, so it is a different cause.

## 4. Counters

| Counter | Meaning |
|---|---|
| 11100 | cases (EA's jig test looked at) |
| 11101 | walks pushed |
| 11102 | retry alarms re-armed while the burglar walks |
| 11103 | walks ended, EA's retry ran |
| 11104 | wait cap reached, EA's retry ran |
| 11105 | jig fits where the burglar stands (EA untouched) |
| 11106 | no spot found (EA untouched) |
| 11107 | walk not pushed or alarm not armed (EA untouched) |
| 11108 | errors (EA's DoAssessment ran) |

Log lines `burglarfightspot: ...` (at most 40 per session). The agent's `patches` report lists the counters as
`burglarfightspot_*`.

## 5. Repro (not yet written)

A burglar caught by the police in a room too tight for the fight jig (for example a 1x2 hall with doors at both ends) on
a home lot. Off arm: the cop's `Fight!` fails `kMaxNumFightFailures + 1` times and the burglar leaves with the loot. On arm:
`must` 11101 >= 1 and the fight runs. Before the arms, a setup gate must check that EA's `PlaceJig` fails at the
burglar's tile and that a free spot within 8 m exists on the same level.
