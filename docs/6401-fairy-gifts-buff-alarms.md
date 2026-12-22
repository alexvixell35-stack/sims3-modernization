# 6401. Fairy gifts and moodlet alarms (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FairyBuffs.cs`, checks in `FairyBuffsChecks.cs`. Each fix has
its own switch, all default ON (EA bug fixes). A swap is installed, with an original stub, only when its switch is on at load. No
tuning value changes and no player order is touched. They apply to all Sims (docs/1024).

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `innerbeautyonceapply` | `kInnerBeautyOnceApply` | 53020 / 53021 / 53022 |
| `innerbeautyrepair` | `kInnerBeautyRepair` | 53023 / 53024 / 53025 |
| `felicityloadalarm` | `kFelicityLoadAlarm` | 53026 / 53027 / 53028 |
| `buffloadalarm` | `kBuffLoadAlarm` | 53029 / 53030 / 53031 |
| `moonbuffsunrise` | `kMoonBuffSunrise` | 53032 / 53033 / 53034 |
| `giftreceiver` | `kGiftReceiver` | 53035 / 53036 / 53037 |

53038-53049 are spare. Code claims are [verified, decompiled] unless marked. The repair and the two alarm fixes share one pass over
the Sims at world load, under the loading screen.

## innerbeautyonceapply

Inner Beauty lasts 1440 minutes. The only block against a second gift is the 60-minute "tricked" moodlet. On the second gift
`Buff.OnReAddition` keeps the old instance, whose outfit is ready, so `OnBestowInnerBeauty` runs `ApplyEffects` at once:

- Charisma gain gets +2 again.
- A second "point and laugh" broadcaster replaces the first one in `mPointAndLaugh`.

Removal takes back one boost and ends one broadcaster. The Sim keeps the other boost for life.

Fix: when the effects are already applied, only the pause is lifted. EA's re-addition has already refreshed the time.

Siblings: Toadify and the robot form test for the moodlet first. The werewolf and zombie changes belong to the work on those
occults.

## innerbeautyrepair

The user's condition: repair a save only if the leak can be told apart from a real boost with certainty.

The modifier alone is no proof. It is one sum of trait, moodlet, aura and playpen boosts, and other mods can add to it. The leaked
broadcaster is proof:

- `ApplyEffects` makes exactly one broadcaster and one boost each time.
- The lot saves its broadcasters in `mSavedData.mReactions`, each with its callback. The callback's target is the Inner Beauty
  instance that made it.
- `RemoveEffects` ends only the one in `mPointAndLaugh`.

So a broadcaster of an Inner Beauty instance that is still running, and that the Sim's moodlet does not hold, stands for one
boost that was never taken back. The pass ends it and takes back one `kCharismaSkillGain`.

It does nothing when:

- the moodlet is active and its own broadcaster is not in the list (no proof);
- the modifier is lower than the boost;
- the broadcaster is gone, for example because the Sim travelled. Such a boost stays.

That the callback's target survives a save and load is inferred from its `Persistable` mark. If it does not, the pass finds nothing
and changes nothing.

## felicityloadalarm, buffloadalarm

These moodlets do their work in an alarm of type `NeverPersisted`, made in `OnAddition`. The instance is saved with the old handle,
the alarm is not, and nothing makes a new one:

| Moodlet | Lost after a load |
|---|---|
| Flight of Felicity | it no longer ends when the mood drops |
| Soaked (not from rain) | puddles |
| Soaked, pets | shaking dry |
| Terrified | fear reactions |

Fix: a dead handle is replaced at world load, with EA's own times. EA does this for `BuffSeasickness`. Terrified uses 20 minutes, the
repeat time that is a constant in EA's `OnAddition`. `AlarmManager` saves its counter, so an old handle never names another alarm.
Lunacy, the fifth of this kind, is fixed already (docs/572).

## moonbuffsunrise

The moonlight moodlets are added while `SimClock.IsNightTime`, which uses the world's sunrise. They are removed by an alarm at a
fixed 5:00. If the sunrise is later, a fairy who comes in between keeps the moodlet for 24 hours. If it is earlier, the moodlet
stays on in daylight.

Fix: the alarm is set to `World.GetSunriseTime`, as `OccultVampire` does. Seasons moves the sunrise a little each day, so the alarm is
set again every morning. If the sunrise has moved later, the alarm waits for it.

## giftreceiver

`OnAskForFairyGiftSuccess` and `OnAskForFairyGiftDemandFailure` test `DisallowClothesChange` on the fairy. The moodlet goes to the
Sim who asks. EA's own `BestowFairyGift` tests the receiver. A mummy, simbot, plumbot or time traveler can roll Inner Beauty,
`BuffTransformation.ShouldAdd` refuses it, and the Sim gets nothing. Flight of Felicity is a transformation too and fails the same
way, also for a pregnant Sim.

Fix: gifts that the receiver's `ShouldAdd` refuses get weight 0 for this one roll. The tuned weights of the others stay. If no gift
is left, EA's roll runs unchanged.

## Works with

- `fairygiftweights` (#1137) swaps the same two callbacks. Both put another array in the static field for one call and restore it.
  They chain in any order.
- `moonriselistener` (docs/582) swaps `OccultFairy.SetupSimHandlers` too. It chains; it does not touch the alarm.
- `innerbeautyonce` (docs/582) and `buffloadlisten` (#1353) work on Inner Beauty's listener, not on these methods.
- `transformlateswap` (docs/6101) swaps the caller of `ApplyEffects`.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | What it does |
|---|---|
| `innerbeautyonceapply-force` | gives an NPC Inner Beauty twice the way EA's callbacks do, removes it, reads the Charisma gain |
| `innerbeautyrepair-force` | makes the leak by hand, removes the moodlet, runs the load pass |
| `felicityloadalarm-force`, `buffloadalarm-force` | drops the alarm but keeps the handle, runs the load pass |
| `moonbuffsunrise-force` | moves the sunrise 1.5 h later, makes an NPC a fairy, reads the alarm's hour |
| `giftreceiver-force` | a mummy NPC asks a fairy NPC for a gift 12 times |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes everything back. The
three load repros imitate a load; a real save and load round is still to be done.

Repro built, not yet run in game.
