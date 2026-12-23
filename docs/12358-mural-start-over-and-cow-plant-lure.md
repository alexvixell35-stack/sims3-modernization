# 12358. "Start Over" at the click, and a cow plant that goes on luring

2026-12-23. Built from code, NOT RUN in game. Read in the decompiled C#; the calls the mural fix relies on also checked in the IL. Code: `mods/ts3fixes/src/MuralStart.cs`. Both switches are ON by default and read per call. Counters are would / fixed / errors. No tuning value changes, no save data is added.

## muralstartover (118231-118233, University Life)

- What the player sees: a half-painted mural offers "Continue" and "Start Over". Click "Start Over", then cancel. The old picture stays on the wall, but "Continue" goes on with another picture, quality and duration. A masterpiece can be lost that way, or won by clicking until it is one.
- Cause: `GraffitiSurface.Start.ConfigureInteraction` draws the picture and writes it onto the mural. The game calls it when the order is made, not when it starts.
- Fix, two halves:
  - At the click EA's method runs as before, then the mural gets its four old values back. An empty mural keeps what EA writes: nothing is lost there.
  - When the painting begins (EA's `Run` has set the stage to 0 and calls `TryToCatch`, before the animation), EA's `ConfigureInteraction` runs once more. It draws the picture and sets the order's times from it. 118237 counts these.
- This also settles two Sims sent to the same empty mural: the picture belongs to the one who paints, not to the later click.
- "Continue" is not touched and keeps the stored picture.
- A save between click and painting does no harm: nothing is remembered from the click.
- Downside: the duration drawn at the click is replaced at the start, so the picture depends on the skill at the start.
- Not healed: a picture already swapped by an earlier click. If the washing is finished and the painting is cancelled after it, the mural is empty, as in EA's game.
- `graffitiqueue` (#1673) hooks only the clean-up of the two orders. This fix hooks neither, so the merge order does not matter.

## cowplantlure (118234-118236, Store item)

- What the player sees: a cow plant is reset while it holds out its cake. The cake is gone, but the next Sim who comes near still gets the order to eat it, which fails. The plant remembers him as its victim, so when it is hungry again it lures nobody until somebody feeds or tends it.
- Cause: `CowPlant.DoReset` takes the cake back and forgets the reaction. `OnLureAlarm` starts a new reaction without ending a running one, for example on the plant's last day or after praise while it lures; the older one can then never be ended.
- Fix: before both, the old reaction ends with EA's own `StopLureBroadcaster`.
- Downside: none known.
- Left alone: a lured Sim whose order is cancelled stays the plant's victim as well. A plant that starved keeps its reaction, which leads to one failed order at most.

## Looked at, no fault of this kind

| Store object | Why |
|---|---|
| Garden station | The reaction starts once when the object is made and is meant to stay. When the object is gone, the lot drops it. |
| Party statue | Reset and removal both call `Deactivate`, which ends it. |
| Wishing well | Reset and removal both call `Cleanup`, which ends the night reaction. |

## Repro

Queue `muralstart-1223`, each off then on, with controls inside.

| Repro | What it does | What it does not show |
|---|---|---|
| `muralstartover-force` | EA's ground mural, set to half painted. EA's "Start Over" is made and cancelled; a second one waits and then begins. Controls: first order on an empty mural, "Continue". | The walk, the washing and the spraying; the begin is EA's call made by the test. |
| `cowplantlure-force` | EA's cow plant class on a toy's body. Lure, reset, another Sim beside it; then a second lure while the first runs. Control: a plant that does not lure. | The plant's animation, the meal. Without the Store item the class may fail on the toy's body: then the run says "setup:" or has script errors. |

The duration of 1234.5 minutes on the test mural and the 10 Sim minutes for a newcomer are numbers of ours, for the test only.
