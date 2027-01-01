# 12688. Visitors who cannot reach the front door (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2402a, solo-2402d). Source `mods/ts3fixes/src/YardDoor.cs`, checks in `YardDoorChecks.cs`. No tuning file changes, nothing new in a save, nobody is moved.
Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `yarddoor` | on | 122560-122562: walks planned with the yard door banned (off) / with it open (on) / errors |
| `doorfallback` | on | 122570-122572: visits given up at the door (off) / begun in the open (on) / errors |

## yarddoor

- Cause: `SimRoutingComponent.AboutToPlanRouteCallback` bans every door of a home for a Sim who is not greeted there. Gates and arches are left out, a real door in the wall of a yard is not. But `Lot.GetRoomConnectedToOutside` accepts a front door behind such a yard, and "Set As Front Door" is not offered on the yard door itself. So the bell hangs behind a door the visitor may not use.
- When: a front yard without a roof, closed by a fence on at least one side and by a piece of wall with a real door in it, and the front door of the house inside. (A yard with full walls all round is a room for the game, also without a roof; there the yard door itself is the front door.) Somebody of the family outdoors hides it, because the visitor then goes to that Sim. When the game itself picks the yard door as front door, ringing there works already.
- Fix: after the game's own method, a door with open air on both sides (light room 0 and 0, the same test the game uses for a yard) is taken off the ban, on home lots only.
- Stays as it is: doors into the house, electronic gates, closed venues, a ban that another part of the game put on by hand, and every lock. A lock is another rule (`CommonDoor.IsAllowedThrough`), asked by the game for each door.
- Cost: only for a Sim who is not greeted on the home he stands on or walks to. The yard doors of a home are looked up once in 10 game minutes, so a door built a moment ago can take that long.

## doorfallback

- Cause: `VisitLot.Run` walks to the places before the front door. When that fails it ends, although the guest stands on the lot. At a home without any door the same method goes on and the visit begins without a bell. `AskToStayOverDescendantHome.Run` is the same.
- When: something stands before the door, the door is on a balcony without stairs, or the way is closed by walls. Nobody of the family outdoors and no call box.
- Fix: when only the walk failed, the last steps of the game's own method run: the visit begins, without a bell. The guest waits where he stands until somebody lets him in. He is not greeted by this. A Sim met through the Sim Finder counts as met, as at a home without a door.
- Also when somebody of the family is outdoors where the guest cannot reach him: the game then sends the guest to the door as a second try, and that try is covered. A visit that has begun already, with the bell or a call box, is not begun twice.
- Not done: after a cancel, when another order waits, when the door is in use, for a Sim who is leaving or was sent away, for a service, at a party, for the day care's own visit, when the front door or a door in the open is locked for this Sim, and when an electronic gate other than the front door itself is closed, wherever it stands.
- A guest already has a visit as soon as he sets foot on the lot, so a visit alone is no sign that he was let in or announced.
- A guest with a standing invitation is let in by the game on arrival. That is not changed.

`VisitLot.Run` has a hook already (`visitlot`), which only acts before the walk. This one is a second hook on top of it. Both new visit hooks are in the list of hooks that the save cleaner knows: left out after a load, the visit ends as in the game without the mod.

## Test

`yarddoor-force`: a yard without a roof is built beside the house with the game's tools: three walls with a door, and a fence (`fence` in `build_layout`); its door has open air on both sides. The game plans the walk of a visitor into the yard, into the house, and into the yard with the yard door locked. Only the planning is tested, not the whole way to a bell: the house's own front door is not inside that yard.
`doorfallback-force`: the front door of the home is set to a door between two rooms, which a stranger cannot reach, and a visitor gets the game's own visit order. Afterwards the lot's own front door is put back. The Oasis Landing visit (`AskToStayOverDescendantHome`) has no game check, and neither has the second try after a family member outdoors who cannot be reached.

## Result (2027-01-01, runs solo-2402a and solo-2402d)

Sunset Valley, simler90's core installed.

| Switch | Case | Off | On |
|---|---|---|---|
| `yarddoor` | A stranger at the mailbox wants into the fenced front yard | No way | Gets in |
| `yarddoor` | The same stranger wants into the house | No way | No way |
| `yarddoor` | The yard door is locked | No way | No way |
| `yarddoor` | Somebody of the family wants in | Gets in | Gets in |
| `doorfallback` | An invited guest cannot walk to the door | The visit ends | The visit begins and the guest waits to be let in |

The first run of `yarddoor` used a yard with full walls all round. The game takes that for a room, so the case did not apply. The second run has a fence on a part of the edge.

Forced: a built yard, a made visitor, and a planned way instead of a whole walk. Not seen in a natural run.
