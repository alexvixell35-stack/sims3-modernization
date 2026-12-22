# 8700. Motorcycles (Generations) (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MotorcyclePark.cs`, checks in `MotorcycleParkChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `motodeathpark` | on | 74000 / 74001 / 74002 | the motorcycle of a Sim who is gone goes to a parking space at home or to the family |
| `motoresetstay` | on | 74003 / 74004 / 74005 | a parked motorcycle that is reset stays where it stands |
| `motospacekeep` | on | 74006 / 74007 / 74008 | the home space of a motorcycle is held for it, and lent when another household vehicle finds nothing else |
| `motosnow` | on | 74009 / 74010 / 74011 | a motorcycle ride wears the snow off the roads |

74012-74029 are spare.

## motodeathpark

- Cause: Motorcycle inherits Bicycle.OnReservingSimDisposed, which looks for a bike rack; motorcycles stand in parking spaces and a rack refuses them.
- When: A Sim is removed while his motorcycle is out. With no bike rack at home it is sold, although the driveway is empty. With one it is put into the rack, where a player could never place it.
- Fix: EA's own rule for cars: a free or held parking space at home, else the first member of the family who can carry it. A motorcycle that the family already has stays there. Only when nobody can take it does EA's sale with its notice run.

## motoresetstay

- Cause: Bicycle.DoReset leaves only a bike in a bike rack alone; a motorcycle in a parking space is parked at home again.
- When: A parked motorcycle is reset (by the game after an error, or by a mod): it jumps home from the lot where its rider left it, and he has to walk.
- Fix: a motorcycle that stands in a parking space stays there, as `CarOwnable.DoReset` does for cars. One that stands loose is still parked at home.

## motospacekeep

- Cause: ParkingSpace.FadeCarIn keeps the space only for a CarOwnable, although BikeRack keeps its place for every household bike and a motorcycle placed by hand is held too.
- When: After its first trip another vehicle takes the space while the motorcycle is out, and it ends in the pocket of its rider.
- Fix: the space stays held when the motorcycle belongs to that home. So that a held space blocks nobody for good, it is lent when another vehicle of the household finds no other space and the motorcycle is in a pocket or parked on another lot. The other way round, a motorcycle may take a space held for a car that is away. A space held for a vehicle that no longer exists is free for everyone.

## motosnow

- Cause: Motorcycle.OnRouteFinished does not call Vehicle.OnRouteFinished, which adds the length of the trip to the wear of the snow.
- When: With Seasons, every car and bicycle clears the snow from the roads a little, a motorcycle does not. Looks only.
- Fix: the length of the trip is reported with EA's own call before the rest of the method runs.

## Overlap

- `deathcarkeep` (open PR #1361) swaps the same `Bicycle.OnReservingSimDisposed`. It handles Sims without a home and NPCs, and already looks for a parking space there; this one adds the family's own Sims, who go through EA's code. Both can be on; with both on, the off arm of `motodeathpark-force` needs a Sim of the played household (the test takes the first lived-in lot with a free space).
- `homespacelend` (open PR #1379) lends spaces between two cars. This one acts only when one of the two is a motorcycle or the holder no longer exists, so they never answer the same case.
- simler90's core mod replaces `Bicycle.OnReservingSimDisposed`, `Bicycle.TryParkBikeInRack`, `Motorcycle.OnRouteFinished` and `Vehicle.TryParkCarInSpace`. None of its versions parks a motorcycle in a space on this path or reports the snow. The swaps go on top and still call it.

## Looked at and left alone

- `MagicBroom.DoReset` and `CarOwnable.DoReset` test their own holder correctly.
- A homeless Sim's bicycle stays where it stands, because "no lot" counts as parked. Rare, nothing is lost.
- `Bicycle.LotHome` is not updated when a family moves. `motospacekeep` therefore asks for the owner lot, which is.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

Run r22-w1 (2026-12-22): `motosnow-force` got no reply to its trigger, switch off, and the 18 repros behind it were lost. The game did not hang: its log goes on for 98 s,
and the simulation ran. The step planned a route inside the agent's own task. The route wait of `RouteBackoff.cs` polls at most 1000 frames; the first
sign that the plan was over came 18 s later, which fits that limit [inferred]. Why the plan never reported ready is not known. The switch is not involved: it
reads the length of a route that is already driven. The step now plans in a task of its own and is polled. Not run since.
