# 12634. A lot keeps its front door when another door is removed (`[FrontDoorKeep]`, 2026-12-31)

Status: **proven in game (2026-12-31).** Native only (`ts3native.asi`), default on. Origin: a read of the engine's door and stair ("portal") code for wrong answers.

## The mistake [verified disassembly, Steam 1.67]

The engine keeps two front doors per lot in the lot's routing record: the one the player chose (`+18h`) and the one the game worked out
(`+1Ch`). Both are **positions** in the lot's portal list (`+44h..+48h`), set by `World.SetLotFrontDoor` (`0x6318B0`) and read by
`World.GetLotFrontDoor` (`0x631800`) and when the lot is saved (`0x6321A0`).

| Function | Removes | Callers |
|---|---|---|
| `0x635EE0` | all portals of one object (`Route.RemovePortals`) | `0x6399E0`, `0x639A80` |
| `0x636130` | one portal | `0x80CB40`, `0x82ABB0`, `0x82D2E0` |

Both fill the hole with the last portal of the list and shorten it. Both write -1 when the removed portal was the front door. Neither
corrects the position when the **moved last** portal was the front door. `0x635EE0` has a second slip: its counter goes up after a
removal too (`0x636049`) although the list pointer stays, so for an object with two or more portals the later comparisons are off.

What follows:
- the position points past the end: `GetLotFrontDoor` answers "none";
- or a portal is added again and takes that place: another object is the front door. `Lot.GetFrontDoor` erases the player's choice
  when that object is not a door, and uses it when it is one;
- the wrong owner is written into the save.

When it happens: the front door is the last portal of the lot's list, and an object earlier in the list loses its portals. In build
mode by deleting or moving a door or stair. In live mode garage doors and secret doors remove their portals when they close and add
them when they open (`NonAnimatedDoor`), elevators refresh theirs.

## The fix

`native/ts3native/frontdoorkeep.cpp`: entry detours on both functions. Before the call the two portals the positions name are noted,
after it their positions are looked up again. A portal that is gone gives -1, which is what the game writes for a removed front door.
Which door is the front door is never chosen here.

Each correction is logged (at most 20 per kind): "moved" = the position was wrong, "wrongly cleared or kept" = the second slip.

`[FrontDoorKeep] Enabled`: 1 on (default), 0 the game's behaviour. The addresses for the EA 1.69 and retail 1.67 builds follow from the
constant offset of the neighbouring mapped addresses on both sides (`0x635700` and `0x636BF0`: +0x15F0 and +0x820) [inferred]; the
bytes are compared at start, and a difference means "not installed".

A front door that was lost before this fix does not come back by itself: choose it again in build mode.

## Tests

- `frontdoorkeep-test.h` (`TestFrontDoorKeep`): stand-ins that remove as the game does; the front door last, removed, in every place
  of a five-portal list; unknown lot and busy flag untouched.
- In game: choose the last door of a lot as front door, remove and add the portals of an earlier door, ask for the front door.

## Result (2026-12-31, runs ar-ef0 off, ar-ef4 on)

| All 49 lots with several doors: a door is chosen as front door, an earlier door is removed and put back | Off | On |
|---|---|---|
| Front door still the chosen one | 27 | 49 |
| Another door in its place | 22 | 0 |

Not tested: how Sims then walk in play.
