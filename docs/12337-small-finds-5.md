# 12337: small finds, part 5: clapping at a Plumbot that stands still, the mysterious device, the Science Fair's cash

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallFinds5.cs`, checks `SmallFinds5Checks.cs`
(`SmallFinds5Check run`, `SmallFinds5Check result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceSmallFinds5Handlers.cs`. No tuning value changes.
Counters are would (switch off) / fixed (switch on) / errors. With `robotclapend` off, "would" counts every look of the watching, not every order.
All hooks are always installed (`Fixes.Apply`) and read the switch per call.

## `robotclapend` (default ON: EA bug fix; 117501-117503)

- **Player sees:** a Sim is still busy while a Plumbot dances for them. The dance ends, then the Sim comes to watch and claps at a Plumbot that stands still, until the player cancels. The cancelled order does not count for the story step `EP11_StoryArc_Bots05`.
- **Cause:** the dancer tells the watcher to stop only if they are watching at that moment. The watching has no end of its own, and the shipped tuning gives it none (no fun exit, no stress exit).
- **Fix:** nobody dances when the watching would start: the order ends at once and does not count, there was nothing to see. The player can ask the Plumbot to dance again. A second look during the watching ends the order as done when the Plumbot no longer dances (see Edge).
- **Unchanged:** a dance that ends normally (EA's own end), a cancel in the middle of a dance, which still does not count, and a dance broken off by a reset: EA then resets the watcher too, so nobody goes on clapping (seen in the game 2026-12-24 with the switch off).
- Edge: a Sim who comes while the Plumbot is just taking its bow, or walking to its place for a second dance, starts watching and it counts. The order then ends by the second look, with no test for it.

## `devicedoorstep` (default ON: EA bug fix; 117504-117506)

- **Player sees:** a Sim opens the mysterious device in Oasis Landing with the key. The player cancels meanwhile, or somebody stands in the way, and the Sim does not walk in. The key is gone, the device was open, but the story step `EP11_StoryArc_Wasteland05` stays open and needs a new key within its two days.
- **Cause:** the order reports only whether the walk inside worked.
- **Fix:** the order counts as done once EA has marked the device as opened.
- **Unchanged:** an order that ends before that does not count and the Sim keeps the key. No lock is opened that EA did not open. EA's message still appears only when the Sim walks in.

## `sciencefairprize` (default OFF; 117507-117509)

- **Player sees:** the task `ScienceCareer_AttendScienceCompetition` of the science career offers a "cash prize", and the text on winning says "1st Prize goes to you, as well as this cash bonus". No money comes.
- **Cause:** the shipped row pays friendship with the co-workers and job performance only.
- **Fix:** on a win EA's own payment runs once more with a sum of money, right after the rewards of the row. EA's trait and moodlet bonuses for task money apply (an Opportunistic Sim gets double).
- **Why off: EA left no amount. This one is borrowed.** It is what the two other science tasks with a cash reward pay, `ScienceCareer_FixIt` and `ScienceCareer_NeedMoreFoodForAnimals`, read from their loaded rows: 1000 each as shipped. If a mod made them differ, the smaller one counts.
- Nothing is paid when the row already has money or a win function of its own, as a mod may give it.

## Hooks

`Sim.WatchRobotDance.Run` and `.WatchLoop`, `MysteriousDeviceDoor.InsertMysteriousKey.Run`, `Opportunity.ShowCompletionText` (EA calls it once per finished task, right after the rewards; it tells us whether the task was won).

## Repros

Queue `smallfinds5-1223`: `sciencefairprize-force`, `robotclapend-force` (needs Into the Future), each off (BROKEN) then on (FIXED) with controls.
`devicedoorstep` has no repro: read in EA's code, not forced in game. EA's order first walks to the device and sets its "door opened" mark only after the key animation, so no single call reaches the case.
Not covered: the story steps themselves (the repros read whether EA's order ends as done, which is what the steps listen for), a blocked way into the device, save and load.
