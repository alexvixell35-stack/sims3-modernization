# 7003. Mermaids in trouble (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MermaidRescue.cs`, checks in `MermaidRescueChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes, and no player order is blocked or
redirected. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `mermaidnodrown` | `kMermaidNoDrown` | on | 59060 / 59061 / 59062 |
| `rehydrateflag` | `kRehydrateFlag` | on | 59063 / 59064 / 59065 |
| `skiswimstate` | `kSkiSwimState` | on | 59066 / 59067 / 59068 |
| `signalmermaidhome` | `kSignalMermaidHome` | on | 59069 / 59070 / 59071 |

59072-59079 are spare.

## mermaidnodrown

A Sim who starts swimming with the Fatigued moodlet gets a 12-hour timer on it (`StartSwimmingUpdates`, `kSwimFatiguedDeathTimeInHours`).
When it ends in the water, `BuffFatigued.OnTimeout` drowns the Sim. A mermaid is not asked for. Fatigue comes back at 8 points an hour (motive
tuning), so from the bottom it takes about 25 hours and the timer ends first. EA spares her everywhere else: swimming does not tire her, starving
in the water does not drown her, she has no hold-breath contest, and she is no job for the lifeguard.

The case is rare: she must be fatigued when she goes in, stay 12 hours without a break, and be in a pool. `Sim.CanBeKilled` spares everybody
outside a lot, so not the open sea, and an NPC only dies with a household Sim on the same lot.

Fix: the end of that timer does not kill a swimming mermaid.

**Corrected 2026-12-25:** the first version also refused her the Drowning moodlet. That was not needed: EA's moodlet data say
`DisallowedOccults: Mermaid` for Drowning, so `Buff.ShouldAdd` already refuses it. A game run showed it (switch off, no Drowning). That hook is
removed.

`poolswimtired` (#1396) and `oceanswimtired` (#1391) keep tired Sims from swimming on their own, because they would drown. Both make an
exception for mermaids while this fix is on.

## rehydrateflag

`OccultMermaid.Rehydrate` sets `IsBeingRehydrated` on the lying mermaid, plays its animation and only then gives the water. If the helper is
reset or deleted in between, the mark stays. `IsDehydrated` is then false, so nobody else may help her and `DieFromDehydration` skips her. At
-100 her hydration does not move and her interaction cannot be cancelled. Only rain or a reset frees her.

Fix: her own loop takes the mark off when no Sim on the lot is running Rehydrate on her. That covers a reset, a deleted helper and a save made
in that state. `SimTemperature.ThawOut` and `FreezeSolid` have the same shape and get the same check.

## skiswimstate

`Boat.GetSimIntoWaterskiingPosition` puts the skier in the sea, turns the tail off for that posture and stops the swimming updates. Afterwards
`WaterskiSki` pushes Board Boat. When boarding fails, the Sim keeps the posture: no swim style, no fatigue, skill or moodlets, and a mermaid
swims on legs. This affects every skier, the tail only mermaids.

Fix: when Board Boat ends and the Sim is still in the sea with the updates off, EA's `StartSwimmingUpdates` runs again with the tail
allowed. `boatskireboard` (docs/2643) keeps the stand-in driver at the helm in the same case. The two swap different methods.

## signalmermaidhome

`SignalMermaid.Run` brings the mermaid into the world first. Then it looks for a spot and a route for the caller. If that fails, or her
queue refuses the call, she stays where she was put. Fix: she goes home with EA's `MakeSimGoHome`. Only a mermaid this very call brought in,
never a household Sim. `mermaidgohome` (docs/2164) does the same for dive-lot visits.

Not checked: who sends her home after a successful visit.

## Soaked and hydration

Soaked holds a mermaid's hydration at its maximum. `Motives.RestoreDecays()` (jobs, rabbit holes, classes) ended that early.
`decayfreezerestore` (docs/2034) already repairs this for five other moodlets. Soaked is now in its list, with no new switch.

## Left out

- **"Ask to rehydrate me".** `Rehydrate.AskedToRehydrate` and its five tunables are never used. The frozen Sim's twin has an "Ask To Thaw Me"
  interaction with a text. EA's English string tables have no text for the mermaid version, so it was cut before release. Not built.

## Read, no bug found: mermaids, water and boats

| Area | Result |
|---|---|
| Resorts | The pool bar and the lounger take the tail off and put it on again after leaving. The spa's makeover is covered by docs/7001. |
| Travel | The occult, its data and the special outfits with their index table are all merged. The alarm starts again in each world. A Sim who turned on the trip gets the occult object at home, and a missing tail is made by docs/7001. |
| Cave WooHoo | Both Sims set the mermaid animation flag. The wait for a partner who never comes affects everybody, it is no mermaid bug. |
| Windsurfing | The tail comes off when she is put on the board. After a fall she gets a new sea posture with the tail. |
| Kraken | Occupants are put in the water with the tail, and swimmers panic with the mermaid animation. |
| Ghost mermaids | They cannot collapse or die of dehydration (the interaction refuses ghosts). Their hydration stays at the bottom with a moodlet. |
| Eating kelp while diving | Refused by EA, so no Sim changes form under water. |

## Forced repros

| Repro | What it does | Off | On |
|---|---|---|---|
| `mermaidnodrown-force` | Simulated: a household Sim counts as a swimming mermaid for one call of EA's `BuffFatigued.OnTimeout`; the death order is taken back at once | death ordered | no order |
| `rehydrateflag-force` | One pass of the dehydration loop, marked, no helper | marked | free |
| `skiswimstate-force` (Isla Paradiso) | The sea posture as skiing leaves it, then the step after Board Boat | swimming off | on |
| `signalmermaidhome-force` | The step after a failed Signal Mermaid | nothing queued | goes home |

The last two call the fix's own step, not EA's whole interaction. The thaw half of `rehydrateflag` is not forced.
