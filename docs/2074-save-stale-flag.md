# 2074: a save cut off by travel leaves "save in progress" on in the vacation world

2026-12-16. Static: decompiled game code (simler90's core). Run in game 2026-12-16 (below): PASS.

Switch (default on): `savestaleflag` (one switch, no hh twin: it is session UI state, not a household's). Code: `mods/ts3fixes/src/SaveStaleFlag1216.cs`, rule in `SaveStaleFlag1216Core.cs`,
self-check `tools/selftest/ssffix1216`, status op `SaveStaleFlagCheck` (switch, cleared count, current flag). Counter: `sSsfCleared` (static, in the status op). Nothing saved.

1. **savestaleflag** [verified]. `Sims3.Gameplay.UI.OptionsModel` (one instance per session, `Responder.Instance.OptionsModel`) has `private bool mSaveInProgress`, read through `SaveGameInProgress`.
   `SaveGame(synchronous, forceUseSaveName, forceSaveAs)` sets it true; the synchronous path clears it after `SaveGameSynchronous` returns, the async path clears it at the end of the queued `SaveGameTask`.
   While it is true, EA's `Mirror` change-appearance, `Sim` (Sim.cs, two interactions), `VanityDresser`, `Dresser`, `TattooChair`, `ClothingPedestal`, `FairyHouse` and `TravelOutfitCleaner` refuse or exit [verified].
   The test harness's `main_menu` refuses with "a save is in progress" (4 of 4 vacation jobs, every run) [verified, game logs].
   NRaas Traveler (`NRaas.Traveler.SaveGame`, prompt-to-save on) calls `OptionsModel.SaveGame(false, true, true)` (async) right before a vacation trip [verified, decompiled].
   The travel world switch happens inside that save, so the save task dies with the old world and the flag is never cleared [inferred]. In the vacation world the flag then stays true until the player's next completed save.
   Fix: once per world load, in the world-load-finished handler (`CbWorldLoaded`, next to the other world-start passes), when the flag is true it is set to false (reflection on the private field, FieldInfo cached),
   counter 24601 counts it (24600 = would, seen with the switch off; 24602 = errors), and one line is logged: `ts3fixes: savestaleflag: cleared a stale save-in-progress flag at world start (world=<name>)`.
   At that point no save of the new world can have started. No polling, no alarm. Switch off: nothing.

**In game** (2026-12-16, local runs on preview/clouding-1216, the player's NRaas Traveler with its prompt-to-save on): the four vacation jobs of the clouded sweep (`china-`, `france-`, `egypt-`, `su-clouded-sweep-1208x3`: load Sunset Valley, play, `travel_vacation` 5 days, then `main_menu` after the arrival). Without the fix (queues `cc16-sweep` and `cc16-aptravel`): 8 of 8 jobs stuck, `main_menu` answered `a save is in progress` and `save_in_progress` stayed true for 600 s. With the fix (queue `cc16-travelfix`, same build plus this commit): 0 of 4 stuck; each ts3native.log has `ts3fixes: savestaleflag: cleared a stale save-in-progress flag at world start (world=China|France|University|Egypt)`. The jobs then went on to their own clouding checks (egypt PASS; china, france and su failed later clouding checks that the stuck save had hidden before).

**Forced repro** `savestaleflag-force`, queue `tools/harness/queues/force-pr1155-1221.json`. The agent step `savestaleflag_force`
sets the stale flag and runs the fix's world-load handler, off then on. Off must count `would` 24600 and leave the flag true;
on must count `fixed` 24601 and clear it; errors 24602 stay 0. `SaveStaleFlagCheck result` logs that line. Built from code,
not yet run in game.
