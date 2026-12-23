# 12357: Cuddle Time after a reset, the way home from the day care

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/LessonCuddle.cs`, repro steps
`mods/ts3agent/src/plugin/Handlers/ForceLessonCuddleHandlers.cs`. No tuning value changes and no number of our own.
Counters are would (switch off) / fixed (switch on) / errors. Both switches are ON by default: EA bug fixes. The hooks always go in.

## `cuddletimestuck` (118201-118203)

- **Player sees:** a child, or a Childish grown-up, with a stuffed animal in the inventory is reset while asleep. The Cuddle Time moodlet then does not run out.
- **Cause:** EA adds the moodlet with its clock stopped when the sleep begins and starts the clock in a line after the sleep. A reset skips that line; only `Cleanup` runs, and it does not touch the clock. The same holds for the crib and floor sleep, `BedSleep` and the dream pod.
- **Fix:** when one of these three sleeps has been cleaned up and the clock is still stopped, it is started. Not while the Sim is asleep or has another such sleep in the queue: that sleep's own end does it. After a normal night the clock already runs and nothing happens.
- **Old saves:** once after a load the clock is started for a Sim who is awake and has no such sleep running or queued. The others are left alone; a full sleep with a stuffed animal clears it. Nothing is removed: the moodlet runs out by EA's own clock, so there is no hold.
- `doingmoodlets` (#2028) takes six moodlets without a time limit off after a reset. Cuddle Time is not one of them, and the hooks are on other methods.

## `daycarestormhome` (118204-118206)

- **Player sees:** nobody is at the day care, the parent or sitter with the toddler waits in vain, the notice "stormed off" comes and he leaves. If his way home fails, he comes back to the door with the toddler.
- **Cause:** every other end of the drop-off sets the step `MakeAdultSimGoHome`. Storming off gives only the order to go home; the step stays "on the way in", and a retry repeats the step.
- **Fix:** after EA's notice and missed appointment that order is taken back, without counting as a failed way home, and EA's own step is set. It gives a parent with a home the same order again.
- **What becomes of the toddler, from code:** with a parent who lives in town nothing changes: he goes home with the same order. A sitter made for the drop-off has no home; today he gets the order for Sims without a home, which ends by removing him from the world, and nothing in it mentions the child in his arms. With the fix he walks to the TODDLER's home and the situation ends there, as EA wrote it for this case.
- **Not covered:** a reset on the way home still restarts the whole drop-off; that is EA's rule for every step of it.
- **Unproven:** whether the toddler is put down before the sitter leaves today or goes with him, and whether the sitter puts him down after arriving at his home with the fix.

## Not built: `toddlerlessonstop`

A lead said that a toddler goes on learning to talk or walk when only the teacher is reset. The code says otherwise: the reset cleans up the lesson, the lesson is linked to the toddler's side of it, and `InteractionQueue.CleanupInteraction` resets the Sim of a linked order that is running. That reset stops all skill gains of the toddler (`Skill.DoReset`). When the lesson ends in any other way EA's own stop runs. So there was nothing to fix. Read from code, not tried in game.

## Repros

- `cuddletimestuck-force`: the clean-up that a reset runs is called directly on orders that never started, for the crib sleep, a bed if the world has one and a dream pod if there is one; the line says how many. Then the pass after a load. Controls: a normal end, another stopped moodlet, a sleeping Sim. It does not show a real reset of a sleeping child, nor a save.
- `daycarestormhome-force`: EA's storm-off is called on a drop-off built for the test, with a clone of the day-care job. Control: the end of a normal drop-off keeps EA's step and moves no counter. Another resident stands in for the toddler and nobody is carried, so the sitter's case and the toddler are not shown.
