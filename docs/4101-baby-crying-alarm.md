# 4101: the baby crying alarm stays lot-wide (cryroomdrop, swingcryalarm)

Status: built from code 2026-12-22, **not yet run in game**. Switches `cryroomdrop` and `swingcryalarm` (tunings `kCryRoomDrop`, `kSwingCryAlarm`), both **default ON**. Counters 38210-38214 (block 38210-38219, `kCounterSlots` 38260). Forced repro `babycry-force`, queue `tools/harness/queues/force-babycry-1222.json`.

## 1. EA code [verified, decompiled]

`IdleManager` keeps a bit set of crying causes: Lot causes (`Smelly`, `Hungry`, `Energy`, `Social`, from the Starving/Smelly/Exhausted/Desolate buffs) and Room causes (the four `*Warning` bits, from the Hungry/VeryHungry/Tired/Lonely/Smelly-warning buffs). One repeating alarm per baby or toddler (`Sim.CryingAlarm`, every `CryingBabyPulseTime` = 15 sim-minutes) does the crying:

- `StartCrying` arms "Crying Baby in Lot" (`Sim.CryingBabyInLot`: every Sim on the lot, or within the outdoor radius, gets the crying-baby reaction) when the first Lot cause comes, and "Crying Baby in Room" (`Sim.CryingBabyInRoom`: a short TimedCry) only when a Room cause comes and no Lot cause is set.
- `StopCrying` clears the bit and touches the alarm only when no cause at all is left.

So **cryroomdrop**: when the last Lot cause clears but a Room cause is still set (the baby is fed out of Starving and is still Hungry-warning, or it is also Smelly-warning), the Lot alarm keeps running. The whole lot keeps hearing it every 15 sim-minutes, where `StartCrying` would have armed the room-level cry for the very same causes. No other code swaps the alarm from Lot to Room.

**swingcryalarm**: the store baby swing (`BabySwing+InSwingPosture`) makes a nauseous baby cry with `StartGenericCrying`: it sets `Hungry | StolenCandy` and replaces `Sim.CryingAlarm` with its own "Crying Baby in Baby Swing" alarm. Each pulse clears `Hungry`, calls `CryingBabyInLot` and sets `Hungry` again. `StopChildCrying` (posture exit, or the nausea ends) stops `StolenCandy` and then `Hungry` (unless Starving). With any other cause set, which is normal for a crying baby, the causes never reach none. The swing's alarm survives the exit and puts `Hungry` back every 15 sim-minutes, so the baby cries lot-wide until it is reset or ages up.

## 2. Fix

One helper, `CryRebuild`: the old alarm is removed and EA's own alarm is armed from the causes left, exactly as `StartCrying` arms it from none (Lot alarm if a Lot cause is left, else Room alarm and the `Cry` idle parameter off, else no alarm). There is no extra pulse at the moment of the swap.

- `cryroomdrop`: after EA's `StopCrying`, when it just cleared the last Lot cause and a Room cause is left.
- `swingcryalarm`: after EA's `StopChildCrying`, when causes are left and an alarm is still armed.

Gameplay difference: a baby or toddler with only room-level causes left cries at room level (as EA arms it from the start); the swing's endless Hungry pulse ends when the baby leaves the swing or stops being nauseous. Alarms are `DeleteOnReset` and not a save change, so it applies to every Sim (docs/1024).

Hooks go in only when the switch is on at load; with a runtime switch off, they count the would-fix case and keep EA's result. Counters: 38210 lot alarm dropped to room, 38211 swing alarm replaced, 38212 would (room), 38213 would (swing), 38214 errors. Check: `BabyCryCheck run|result`.

## 3. Forced repro

`babycry-force` (a `make_sim {age: Toddler}` setup step is optional; the force step picks an existing baby or toddler first). EA's own calls, synchronously, on that Sim: `StartCrying(HungryWarning)`, `StartCrying(Hungry)` (Lot alarm), `StopCrying(Hungry)`; then `StartCrying(Smelly)`, `new BabySwing.InSwingPosture(child, null, null)`, `StartGenericCrying`, `StopChildCrying` (what the posture's `OnExitPosture` runs). The crying state is cleared afterwards. Off: would 38212 and 38213 (BROKEN). On: fixed 38210 and 38211 (FIXED). Errors 0.

## 4. Siblings

- `TimedCry` (Fell, Scared, StolenCandy one-shots) stops its own reason at its end and arms no alarm: not affected.
- `BuffStarving` and the other cause buffs only call `StartCrying` / `StopCrying`: they are covered by the `StopCrying` hook.
