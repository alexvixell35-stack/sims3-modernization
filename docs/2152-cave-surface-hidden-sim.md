# 2152. A cave tunnel to a surface marker leaves the Sim invisible (cavesurfaceshow)

2026-12-19. Static (decompiled C#, ilspycmd), built, default off, **not yet run in game**. Native code untouched.

## 1. The bug [verified, decompiled]

`UnderwaterCave+Explore.Run` (Island Paradise dive lots) registers `HideSimCallback` on script event 201 before the "Explore" state; it sets the Sim's hidden flags to `Model`. Only the "Exit" branch registers `ShowSimCallback` (event 202, flags back to `Nothing`).

When the cave is linked to a surface destination (`UnderwaterCaveSurfaceDestinationMarker`, `IsCave` false) and the player accepts the tunnel, Run moves the Sim to the marker, calls `Posture.CancelPosture` instead of playing "Exit", and then `StandardExit`. `Cleanup` clears the flags only while `StandardExit` has not run. `EndScubaDive` and `ScubaDiving.OnExitPosture` only fade (opacity) and never touch hidden flags. The Sim surfaces with its model hidden until it is reset.

## 2. The fix

`cavesurfaceshow` (`kCaveSurfaceShow`, off) and `cavesurfaceshowhh` (`kCaveSurfaceShowHh`, off, acts only with the base switch); `CaveSurfaceShow.cs`, hook `CssHook` around `Explore.Run`. After EA's Run, when the interaction's destination is a non-cave and the Sim's hidden flags are exactly `Model` (EA's hide and nothing else), they are set to `Nothing`, as `ShowSimCallback` does. Other flags, cave-to-cave tunnels and declined tunnels are left to EA. The base switch acts for NPCs; the `hh` twin adds household and selected Sims.

Counters 10900-10903 (10904 spare): shown / left to EA (switch off for this Sim) / flags not EA's hide / errors. Check: `Ts3Fixes.Fixes.CaveSurfaceShowCheck` (decision with controls, live members).

## 3. Repro

Isla Paradiso dive lot with a cave linked to a surface marker; a Sim with the cave's scuba level runs Explore and accepts the tunnel. Switch off: the Sim surfaces invisible. Switch on: visible. Overlap: none found in NRaas, simler90 or zoezoe (ErrorTrap's `DerefUnderwaterCave` only drops destroyed Sims from the cave's list).

Forced repro `cavesurfaceshow-forced` (2026-12-25, SIMULATED, one command `cavesurfaceshow_force`): the end of the tunnel is prepared on EA's Explore and its Run is called for the active Sim on land. It tests the fix at that end; EA's dive, dialog and warp are read in the code, not run. Not yet run in game.
