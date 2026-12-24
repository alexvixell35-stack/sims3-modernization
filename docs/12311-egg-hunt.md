# 12311: the spring festival's egg hunt (a cancelled walk to an egg, a lot that became a festival late)

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/EggHunt1223.cs`, repro steps
`mods/ts3agent/src/plugin/Handlers/ForceEggHuntHandlers.cs`. No tuning value changes. Counters are would / fixed / errors.
The hooks are always installed and read the switch per call.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `eggcancelkeep` | on | 116663 would / 116664 fixed / 116665 errors | an egg stays (and stays on the hunt's list) when the walk to it was cancelled or interrupted |
| `egghuntlate` | on | 116666 would / 116667 fixed / 116668 errors | a lot that is a spring festival but has no hunt gets one, after a world load and after the daily clean-up |

116669-116682 are spare.

## eggcancelkeep

- Cause: the "pick up egg" order destroys the egg when its walk fails. That branch is meant for an egg nobody can reach, but a cancelled or interrupted walk takes it too, and EA has already taken the egg off the hunt's list.
- What the player sees: after a change of mind (a click elsewhere) the egg is gone, and the hunt has one egg less.
- Fix: the hook sits on the destroy call of that order. An egg whose walk ended with an exit reason other than "route failed" stays, and its place on the hunt's list is put back. An egg nobody can reach is destroyed as before. A destroy while the egg is picked up (the Sim arrived) and every other caller go through EA's body unchanged. The hook is not on the order's `Run`, because another patch of ours changes that body and finds it by name.
- Not changed: after a cancel the Sim's "Search for eggs" starts again, as in EA's game.

## egghuntlate

- Cause: only the lot change at the start of spring makes the hunt, and only when the lot's season marker is behind. Edit Town and leaving build mode set the marker themselves, so a lot made a spring festival in spring has no hunt until next spring.
- What the player sees: a spring festival lot without eggs for the whole season.
- Fix: in the first Sim minute after a world load (in the load event itself no lot has its kind of venue yet: that is not saved, EA works it out a moment later) and after EA's daily clean-up, in spring only, a lot that is a spring festival, has no hunt, and has a marker showing spring with spring objects gets EA's own hunt object; EA's alarm in it lays the eggs at its refill hour. While the marker is behind, EA's change is still due and the lot is left to it. A lot without spring objects gets no hunt; the missing festival notice is not added.
- EA's refill places nothing in the last half day of the season or outside spring; a lot with spring objects gets EA's own season change at the first clean-up after spring, which ends the hunt and its alarm.

## Saves

Nothing of ours is saved. A lot that is a spring festival without a hunt in an old save gets the hunt at the load pass. Risk for the save repro: without a season marker in town, the marker of the made lot is EA's class on an egg's model, and whether that survives a save is not known. Then `afterload` says NOBUG, which is no pass, and the repro needs a lot of the save with a real marker.

## Limits

- Not tested in game. Read only in code, not seen.
- Our own numbers (EA gives none): the repro puts the egg 12-25 m from the Sim and polls up to 60 times, and forces the season when fewer than 3 days of it are left. The clock is not put back: the queues use `rewind auto`, the save queue `rewind off`, alone and last.

## Test

Repros `eggcancelkeep-force` and `egghuntlate-force`: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0 (the egg nobody can reach is gone in both arms). `eggcancelkeep-force` is SIMULATED: it calls EA's own steps after a failed walk (`RemoveEggAndAreMoreEggsAvailable`, `DestroyObject`) on EA's order, with the reason a cancel leaves and with the reason of a failed route; the walk itself is not tested. Queues `force-eggcancelkeep-1223`, `force-egghuntlate-1223`. Save test: repro `egghuntlate-saveload`, queue `egghunt-save-1223`: a spring festival lot without a hunt is saved, loaded with the switch off (BROKEN), then on (FIXED: a hunt, one refill alarm), refilled, saved and loaded again (FIXED, same number of eggs), then the season ends and the hunt ends (`hunt over: YES`). The scratch save `Repro-h1223-egghunt` is deleted.
