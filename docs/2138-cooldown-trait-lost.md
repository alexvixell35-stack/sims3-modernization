# 2138. Cooldown traits kept when the Sim-owned alarm is lost (cooldowntraitlost, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `cooldowntraitlost` (tuning `kCooldownTraitLost`), default ON because it
restores EA's intended behavior. One switch and one doc for two siblings of the same shape. Source
`mods/ts3fixes/src/CooldownTraitLost.cs`, check `Fixes.CooldownTraitLostCheck run|result` (`CooldownTraitLostChecks.cs`). Found by
the 2026-12-22 "leaks" sweep; sibling of `conventioncooldown` (saved flag, Sim-owned alarm).

## EA's code

EA marks a cooldown with a trait in the Sim's `TraitManager` (saved with the SimDescription) and removes it from an alarm owned by
the Sim object. [verified, decompiled] In both cases the alarm's callback is the only `RemoveElement` of that trait in the game, and
[verified, decompiled `AlarmManager`] the manager drops all alarms of a disposed owner. The Sim object is disposed and rebuilt on a
trip (vacation, university, future, and the return home) and whenever a townie despawns, so a trip inside the cooldown leaves the
trait for good.

| Sibling | Trait | Alarm | Effect when the trait sticks |
|---|---|---|---|
| Release the Kraken (`Boat+RewardReleaseTheKraken`) | `KrakenCooldownHiddenTrait` (hidden) | `Actor.AddAlarm(kKrakenReleaseCooldownHours` (12 h), `MakeInteractionAvailable)` | `Definition.Test` greys the interaction out ("KrakenCooldownTooltip") for ever |
| University class (`AcademicCourse+AttendUniversityClassInRabbitHole.InRabbitHole`) | `RecentlyGotUniversityOpportunity` | `AlarmManager.Global.AddAlarm(kOpportunityCooldown` (16 h), `RemoveRecentlyGotUniversityOpportunityAlarm`, owner `Actor)` | no class ever gives an opportunity again (the branch needs the trait absent) |

The University case: a student who gets a class opportunity less than 16 hours before going home (typical on the last class day of
a term) keeps the trait into every later term. docs/572 listed this one as "inferred, not fixed"; this doc confirms it from the
decompiled code (the Sim-owned alarm is the only removal) and fixes it.

## Fix

Lazy repair at the read site, so it also repairs Sims that are already stuck and never runs before alarms are loaded:

- before EA's Kraken `Definition.Test`, and
- before EA's `AttendUniversityClassInRabbitHole.InRabbitHole` (the opportunity branch is at the end of that method),

a Sim whose trait is set while `AlarmManager.Global` keeps no alarm with the clearing callback for its Sim object loses the trait
through EA's `TraitManager.RemoveElement`, which is exactly what the lost alarm would have done. A pending alarm, or an alarm table
that cannot be read, keeps the trait. All Sims, household included: this restores EA's result and adds no teleport, fake or new
save data (CLAUDE.md, docs/1024). No EA tuning value changes; no player order is blocked or redirected.

- Cost: the hooks go in only when the switch is on at load. Per call one `HasElement`; the owner's alarm list is read only when the
  trait is set.
- Unbounded worlds: per-Sim work only.

## Counters

| Slot | Meaning |
|------|---------|
| 28624 | Kraken cooldown trait removed |
| 28625 | University opportunity trait removed |
| 28626 | would: a stale trait seen with the runtime switch off (kept) |
| 28627 | errors (trait kept) |

## Proof status

Forced repro `cooldowntraitlost-force`, queue `tools/harness/queues/force-cooldowntraitlost-1222.json`. The agent step
`cooldowntraitlost_force` gives an NPC EA's hidden Kraken cooldown trait without its alarm (the state a trip leaves) and calls EA's
own Kraken `Definition.Test`. Off must show `would` 28626 up and the trait kept; on `fixed` 28624 up and the trait removed; errors
28627 at 0. The University sibling runs only inside a class rabbit hole and cannot be called from the agent: the repro's pure check
(`CooldownTraitLostCheck run`) covers its decision rows and counts stale traits live; in play its counter is 28625. Built from code,
not yet run in game.
