# 12670. Cancel at a light, a delay for the room, and the way from the gallery (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2381a). Sources `mods/ts3fixes/src/LightCancel.cs`, `GoboRoom.cs` and `GalleryGo.cs`, checks in `LightCancelChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `lightcancel` | on | 121690-121692: cancels taken for an answer (off) / commands ended by Cancel (on) / errors |
| `goboroom` | on | 121700-121702: orders for a room that reached one lamp of several (off) / the whole room (on) / errors |
| `gallerygo` | on | 121710-121712: entries missing at a gallery (off) / given (on) / errors |

## What happens

- **Cancel in the box of a light** (`LightGameObject.SetIntensity.Run`): `StringInputDialog` gives an empty text for Cancel. The command reads it as a number, fails, and takes 1.0. The light, the room or the whole house goes to level 1.0, and the level the player had typed before is lost. The colour commands (`LightGameObject.SetColor`, `SetGobuleColor`, `ClubLight.SetColor`, `BubbleColumn.SetColor`, `BaseHoloGraphicPlantPedestal.SetPlantColor`, `StageLightObject.SetColor`) keep the old custom colour, but switch the light to it. The delay boxes of the strobe light and the stage light stop on an empty text.
- **Set Delay, This Room on the club spot light** (`GoboLight.SetDelay.Run`): calls `SetLightDelay`, the method for one lamp. `SetDelayRoom` exists and has no caller.
- **Go to Library, Go to Gym** (`Sim.GoToLibrary` and `Sim.GoToGym`, `Definition.Test`): both carry the line of Go to Art Gallery that hides the entry at an art gallery.

## The fix

- `lightcancel`: while one of the seven commands runs, an empty answer of the box ends it there. Nothing has been changed at that point, except that the stage light has stopped the alarm of its random colours, which is set again. All other boxes of the game are passed on as they are.
- `goboroom`: every club spot light of the room gets the delay. One that is switched off or has no motion only remembers it and uses it once it is turned on or gets a motion. The game's unused `SetDelayRoom` is not called, because it would start the motor of a lamp that is off, and turning that lamp off would not stop it.
- `gallerygo`: at an art gallery the two entries are given to a Sim with the trait when the town has another library or gym. Comparing with a library or gym instead would have hidden the entry for a Sim who wants to go from one library to a second one.

Not covered: the fairy's wing colour, where Cancel sets the same colour again. Lamps that got a wrong level before stay so until they are set again. The game's own room orders for speed and motion, and its delay for the house, still start the motor of a club spot light that is switched off.

## Test

`lightcancel-force`, `goboroom-force` and `gallerygo-force`, each in one step after the lamps are bought. The bought lamps stay on the lot; what the step changes on lamps, traits and the lot is put back. Without a globe lamp or a club light on the home lot, `lightcancel-force` ends in "verdict: SETUP" and does not count as passed.
The box waits for a click, which the test command may not do. So the check gives the answer in the place where the box would give it: the empty text for Cancel, as `StringInputDialog.OnEnd` leaves it, and "4" as a real answer. Everything before and after it is the game's command. That a real press of Cancel gives this empty text is read in the code, not shown by the test. Of the seven commands the test runs four (level, colour, globe colour, club light); bubble column, hologram plant and stage light are not tested.

## Result (2026-12-31, run solo-2381a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `lightcancel` | Own level 3 (lamp at level 2), then Cancel for this light | Level 1, own 1 | Unchanged |
| `lightcancel` | The same for the whole house | Level 1, own 1 | Unchanged |
| `lightcancel` | Red lamp, globe lamp and club light, then Cancel in the colour box | Custom colour | Red |
| `lightcancel` | A real answer (4) | Taken | Taken |
| `goboroom` | Delay 5 for the room, two club spot lights | 5 and 0 | 5 and 5 |
| `goboroom` | Delay 10 for the room, the second lamp switched off | 10 and 0 | 10 and 10, its motor stays at rest |
| `gallerygo` | Library and Gym offered at an art gallery | No, no | Yes, yes |
| `gallerygo` | The same without the traits | No, no | No, no |

Forced: Cancel is the empty answer that the game's box gives, no window was opened. A lit lamp without motion, the bubble column, the hologram plant and the stage light were not tested. Not seen in a natural run.
