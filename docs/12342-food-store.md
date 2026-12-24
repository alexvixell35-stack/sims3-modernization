# 12342: food and Store appliances: plasma dish, Store grill and oven, dryer

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/FoodStore.cs`, checks `FoodStoreChecks.cs`
(`FoodStoreCheck run`, `result`, `count`, `heal`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceFoodStoreHandlers.cs`. No tuning file changes.
Counters are would (switch off) / fixed (switch on) / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call.

## `plasmadishtrip` (default ON: EA bug fix; 117711-117713)

- **Player sees:** plasma fruit chowder in a fridge or inventory feeds vampires. After a trip or a household move the same dish no longer does.
- **Cause:** the mark "food for vampires" is not written when the household is exported (`CookingProcess.ExportContent`) and not read when it comes back. An ordinary save keeps it.
- **Fix:** when a dish is read back in, EA's own rule for new dishes decides again: first ingredient plasma fruit = marked.
- That the game calls this export for each thing in an inventory is inferred from the code around it, not seen in game.

## `storegrillinuse` (default ON: EA bug fix; 117714-117716)

- **Player sees:** while one Sim cooks at the Store's teppanyaki grill, another starts to clean it, or starts to cook at the same grill or wood fire oven.
- **Cause:** `InUse` of both compares the Sim's running order with the order's definition. These are never the same object, so the answer is always "free". The cook orders don't ask at all.
- **Fix:** both count as in use while a Sim in their use list runs their cook order. The cook orders ask that first. The cook himself is exempt: he can line up the cleaning or his next meal.
- **Nothing can stay locked:** the test needs a running cook order. After its end, a cancel or a reset the answer is "free" again.
- The egg and onion tricks don't count as use, as EA wrote it.

## `storeplatterleak` (default ON: EA bug fix; 117717-117719)

- **Player sees:** nothing. Every meal at the grill or oven leaves one more platter with food outside the world, and it stays in the save.
- **Cause:** EA makes a first platter for the picture of the cooking food and a second one to serve. Nothing removes the first.
- **Fix:** when the cook order ends, the first platter is destroyed with its food picture.
- **Never removed:** the served platter, and any platter that has a parent, lies in an inventory, is in use, or stands anywhere in the world. While another Sim still cooks there nothing is removed.

## `dryerreset` (default ON: EA bug fix; 117720-117722)

- **Player sees:** a dryer that runs for good. It takes no clothes and gives none back.
- **Cause:** when the drying time is up, a short task plays the end and then says "done". A reset of the dryer in that moment kills the task (`OneShotFunctionDisposeFlag.OnReset`), and nothing else sets "done". EA's washer handles a reset, the dryer does not.
- **Fix:** 30 Sim minutes after the drying alarm the dryer is looked at once. If the same drying still "runs" without an alarm, it is done and the clothes can be taken. **30 minutes is our number;** the end animation takes seconds. The look runs on the world's alarm list, not the dryer's own: a reset of the dryer drops its own unsaved alarms (`AlarmManager.OnReset`), and the first version lost its look that way (job r37-big01, on arm: stuck after a reset at the end).
- **Old saves:** after a load the same look is started for each dryer that runs without an alarm.
- **The hook** is on the dryer's own `DryerFinishedCallback`. The reset itself (`GameObject.DoReset`) is shared by every object and is not touched.

## Downsides

- `plasmadishtrip`: a dish that lost its mark earlier gets it back only on its next trip or move.
- `storegrillinuse`: a second Sim's cook order that comes up while the first still cooks is dropped, not kept waiting. Meanwhile the entry is missing from the menu, without a grey reason.
- `storeplatterleak`: platters already in old saves stay (`FoodStoreCheck count` lists them). If the oven's animation moves its platter into the world, that one stays too: its animation file was not read.
- `dryerreset`: the dryer stays stuck for up to 30 Sim minutes before it is freed.

## Overlap

- Among the open PRs, none installs a hook on these methods with a direct `Patch` line. #1099 names `Dryer.DryerFinishedCallback` in a table of alarm callbacks (`GenericCatchUpCore.cs`); what it does there was not checked. #1712 names the grill's and the oven's `InUse` in a list; not checked either.
- #569, #614, #704, #977 and #1099 mention `DoReset`, but only of other classes, never the shared one.
- `cleanupvfx` (in main) acts on the `Cleanup` of the cook orders in the mod "Sims 3 Store Updates", which brings its own copies of the grill and oven. Our four fixes act on EA's classes, so `storegrillinuse` and `storeplatterleak` do nothing for those copies.

## Repros

`plasmadishtrip-force`, `storegrillinuse-force`, `storeplatterleak-force`, `dryerreset-force`; the queue `foodstore-1223` runs all four in one session. Off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. A line with "setup:" is no verdict.

- `plasmadishtrip` needs Late Night. The dish is written and read with the streams of EA's household export; no real trip. Control: another dish gets no mark.
- `storegrillinuse`: the Store content is missing on the test machine, so EA's classes stand on the body of a toy xylophone. SIMULATED: nobody cooks for real. For one call, in which no time passes, the cook's order stands at the head of his queue and EA's own tests are asked. Controls: nobody cooks; the cook himself; after the cook's end. A reset of the cook is not tested. Load r38-big01 (2026-12-24) stopped with the switch off at "after the cook's end the grill stays locked": a fault of the test, not of the fix (with the switch off it locks nothing). Likely the other Sim was Neat: EA lets a Neat Sim do nothing but clean at a dirty object, and the test makes the grill dirty. The test now takes only Sims who are not Neat and asks the parts of that control one by one. Not yet run in this form.
- `storeplatterleak`: the two lines of EA that keep the platters stand behind the Store's animation and are done by hand. Controls: a platter in the world and the served one stay.
- `dryerreset` needs Ambitions. The dryer runs without a Sim. Cases: a reset while the end is played; a stuck dryer at the look after a load. Controls: an empty dryer that is reset; a drying without a reset. A reset in the middle of the drying is reported, but is no part of the verdict.

Not covered: a real trip or move, a real Store grill or oven with a whole meal, a real save and load.
