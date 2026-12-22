# 10300. Drinks and seats (2026-12-22)

Status: `drinksit` and `tvsip` proven in game (below); `carryseat` seen working in the pictures of r22-d1, its verdict is to be run again. Source `mods/ts3fixes/src/DrinkSeats.cs`, checks in `DrinkSeatsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

The report: a Sim stands in the living room with a juice and watches TV, two metres from an empty sofa.

How EA picks a seat for WatchTV [verified, decompiled code and shipped tuning]:

- All WatchTV and WatchTVAutonomously rows of all TVs: Sitting 1 (MutualFacing, MayCarryChild), Standing 0.5, CarryingChild 0, CarryingObject 0; most WatchTV files also Relaxing 1.5.
- A Sim with empty hands: `StandingPosture.GetTransition` scores all rows. A seat 4 m away gets about 88 points times how well seat and TV face each other, standing about 49. `TV.ObjectFacingMe` wants the same lot and room, the shipped cone and distance, and no bar stool. A seat in use scores 0.
- A Sim with a glass: `CarryingGlassPosture` has no `GetTransition` of its own. The base one returns "nothing to do" as soon as one row fits, and CarryingObject 0 always fits.
- He does not even walk to the TV. With a glass in the hand nothing lies below the glass posture (`Sim.Posture` keeps the last one only when the new one is Compatible with it), so he does not satisfy Standing. `WatchTV.Run` sends only Sims who do to the cone before the TV. He watches from wherever he is: the picture of the report.
- The first taste of a fresh drink is one short animation (`DrinkAndReact`), then the order to watch TV runs. After that a sip comes every 4 to 18 minutes, 4 to 8 in all. The Sim is not held up by a long drink; in the queue the round icon in front of Watch TV is the glass posture, not an action.
- A Sim who already sits with a glass may watch TV and drink there: `Sit`, WatchTV and `Glass.Drink` all have the rows for it, and the Drink machine has poses for chair, sofa, bar stool and pool bar. So the seat was never forbidden, only never looked for.

Other drinks and things in the hand:

- Food, coffee, the bar juice without Late Night: Sitting 1, Standing 0.3. They look for a seat already.
- Book, newspaper: Sitting 1, Standing 0.5; the book is picked up in the standing posture, so the search runs.
- Umbrella, cane, backpack, hoverboard: search every time.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `carryseat` | on | 90000 / 90001 / 90002 | a Sim with a glass in the hand who starts to watch TV takes a free seat with a view, as with empty hands |
| `drinksit` | on | 90003 / 90004 / 90005 | after the first taste of a drink taken standing up a Sim sits down with it when a seat is near |
| `tvsip` | on | 90006 / 90007 / 90008 | a Sim who watches TV with a glass drinks while watching, in his seat, and goes on watching |

90009-90029 are spare.

## carryseat

- Cause: the tuning of WatchTV has a row for a Sim who carries something (CarryingObject, value 0). Posture.GetTransition only asks whether one of the rows fits the Sim as he is, and that one always does: no seat is looked for, and he watches from where he is.
- When: A Sim with a juice watches TV, by order or by himself: he stays on his feet where he is, two metres from an empty sofa. With empty hands StandingPosture compares the rows (sitting 1, standing 0.5) and he sits.
- Fix: the hook on `Posture.GetTransition` acts only for a Sim who stands with such a glass and only for orders whose tuning has a Sitting row with a view (MutualFacing) that is worth more than Standing: WatchTV, WatchTVAutonomously and the Store's movie screen. It runs EA's own search (`FindTransitionInteraction`) over the Sitting and Standing rows. EA's later carrying postures (umbrella, cane, backpack, hoverboard) do the same in their own `GetTransition`. The answer is EA's `Sit`, or nothing. Then a hook on `WatchTV.Run` first sends him to the cone before the TV, with EA's `RouteToCone` and numbers, as every Sim without a glass goes there. During the search the standing posture is put below the glass, so that staying on his feet takes part in the comparison. A seat he did not get to is not asked for twice. During the search the glass's own score factor is left out: for a full glass it is 1 / float.Epsilon, infinity, and all seats would score the same.

## drinksit

- Cause: the rows of the drinks from Late Night on (Glass.DrinkAndReact, Glass.Drink) are all worth 0, so no seat is ever looked for. The juice of the base game's bar, coffee and food have sitting 1, standing 0.3.
- When: With Late Night a Sim takes a juice from his own bar and stands with it until it is empty, next to a free sofa. Without that pack he sits down with the same juice.
- Fix: after `DrinkAndReact.Run` EA's search runs once with the rows of the base game's juice (`EatHeldFood` on `Bar+Glass`, read from the loaded tuning). Where he sits, in this order, each step only when a free seat fits it: (1) in a group (`GroupingSituation`, also a date) a seat from which a member who sits, or is on his way to a seat, can be talked to, by EA's own test for seated chat (same sofa, same table, or within EA's talking distance and facing each other); the first of the group takes a seat with room for the others; (2) on a community lot a stool at a bar, elsewhere a seat with a view of a TV that is on; (3) any seat, as EA scores it (distance, comfort, who sits there); (4) last the own two stools of a professional bar. Guests order only from those two and from three standing places (`BarInteraction.Run`, useExtendedBar false), so they stay free as long as another seat is near. Only seats in the same room and no further than EA's `kMaxDistanceToMoveAwayWhenFinished` of the bar (10 m as shipped). The `Sit` is queued as an autonomous choice, visible and can be cancelled. The first taste stays where it was: its animation knows only standing and a bar stool. He stays on his feet when anything else is in the queue, at a party, on duty (service or role), in distress, or during a fire.

## tvsip

- Cause: Glass.OnDrink puts the next sip into the queue with the rank of an order of the player. That ends a watch the Sim chose himself (HigherPriorityNext); after a watch the player ordered the sip waits until the end. The watchers of darts, arcade machines, the half pipe and the fire walk take their sips inside the loop, WatchTV does not.
- When: A Sim on the sofa with a juice turns the TV off every 4 to 18 minutes, takes a sip and starts again; one who was told to watch holds a full glass all evening.
- Fix: while a watch runs, the alarm of the glass only marks a sip as due. The loop of the watch then runs EA's `Glass.Drink` inside itself, as `Dartboard.Watch`, `ArcadeMachineBase.WatchArcadeMachine`, the half pipe and the fire walk do, and asks for the watching pose again.

## Inferred, to be looked at in the first run

- `tvsip`: the watching pose after a sip. The request with `kNoRedundancyProtection` is EA's way to ask for a state again (standing idle, eating contest); that the TV machine takes it for its loop state is [inferred].
- `carryseat`: the TV pose on a sofa with a glass in the hand: seen in r22-d1, looks right.
- `drinksit`: the stools of a community bar are tested on the second branch (docs/10301, `drinkstools-force`).

Cost: one search per order to watch TV with a glass in the hand, and mostly one per drink taken standing: a step no free seat in the room fits is not searched. EA does one per plate of food and one per watch with empty hands. Nothing per tick but a count of zero in the watch loop.

## Overlap

- simler90's core mod replaces `Glass.OnDrink` (a sip has the lowest rank and none is taken while walking) and `TV.WatchTV.Run` (the remote is not used with something in the hand). The hooks on both call whichever body is there. With that mod a sip no longer ends a watch, but none is taken before the watch ends; `tvsip` helps there too. It does not change `Posture`, `DrinkAndReact` or `WatchTVDelegate`. It also lets guests order at the counters next to the bar; those stools are not kept free.
- `kidstvtimer` (#1623), `tvwatchskill`: other methods of WatchTV. `seateatstand` (#1167), #924 (`cancelkeepseat`, `standdedupe`): Sims who already sit. `doorseat`, `seatreach`, `slotretry` help with the walk to the seat found here.
- Footprint mods ("Sims need less space"): no part of the choice; only EA's `Sit` route sees footprints.

## Looked at and left alone

- A way back to the same seat after an errand: EA has none. The Sim looks for a seat again with his next drink (`drinksit`) or watch (`carryseat`), and the near one usually wins.
- A parent with a toddler or baby in the arms who watches TV stands for the same reason (CarryingChild 0). Sitting with a child and the TV pose together was not checked, so not built.
- Glasses of the Into the Future bar (`FutureBarGlass.DrinkHeldGlass`) and of the juice keg have no posture rows at all: a Sim stands to drink, and leaves a stool for it. Follow-up; at a keg standing looks right.
- Watching darts, arcade machines, fire walk, contests and so on: only standing rows. Stereos have none. EA design.
- Bar stools never have a view of a TV (`TV.ObjectFacingMe`). EA design.
- Hot tub and pool bar: EA has its own places for the glass.
- Single sips (`Glass.Drink`) never start a search: a Sim the player has sent somewhere stays there.
- `sAutonomyScore` of the glass is built from the code's curve before the tuning is read. Known from another review; not touched here.

## Proof

Runs r22-c1 and r22-d1 (2026-12-22, Bridgeport test save), errors 0 in all arms:

| Repro | Off | On |
|---|---|---|
| `drinksit-force` (r22-d1) | stands with the drink in every case; would 3: BROKEN | sits down (dining chair), goes and stands where the player sends him, sits before the running TV (armchair), goes again, stands when there is no seat; fixed 2: FIXED |
| `drinkgroup-force` (r22-d1) | stands in every case; would 3: BROKEN | sits on the loveseat with the group, alone leaves the two order stools free, takes one when nothing else is left; fixed 3: FIXED |
| `tvsip-force` (r22-c1) | sips 50 > 50 in 20 s: BROKEN | sips 43 > 37 on the sofa, the same watch goes on; fixed 6: FIXED |
| `carryseat-force` (r22-d1) | stands and watches: BROKEN | sits on the sofa with the glass, Watch TV stays in the queue until the test cancels it (pictures); then keeps a Go Here; without seats stands before the TV and watches. The step read "watches False" and said NOBUG, see below |

The pose on the sofa with the glass, and the sips there, look right in the pictures.

In r22-d1 `carryseat` and `tvsip` said "the watch goes on: False" in the on arm. The watch had not ended: the step asked for the action that runs at that moment, and that is the sip while the Sim drinks inside the watch (the picture of the same second shows the raised glass and Watch TV in the queue). Both switches work together. The step now looks at the head of the queue, writes one STATE line a second (action, posture, exit reason, TV, sips) and is to run again.

r22-c1 showed a fault of the first version: it asked for a standing posture below the glass, which is never there, so `carryseat` and `drinksit` never acted. Corrected before r22-d1.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, next, read, undo), queues `force-<switch>-1222`. A TV, a sofa, an armchair
and a dining chair are set up on free ground of the home lot. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`drinkgroup-force` (switch `drinksit`), queue `force-drinkgroup-1222`: two Sims in a group; one sits on a loveseat 7 m away, a professional bar with two
free stools stands right beside the other. After his taste he must sit with her. Alone he must take another seat than those stools; with no
other seat left, a stool.

Pictures: the op `look` sets normal speed and holds the camera on the Sim, 20 s with the switch on, 8 s off: from the front, and in the cases with a TV the second half from behind, with the screen in view. It writes
`PICTURE <case> <on|off> start|end <UTC time> <epoch ms>` to ts3native.log; the end line also says where he sits and what he holds.
