# 12801: fireclip's way to a fire and the reach memo (`reachmemofire`)

Built from code, not yet run in game. No new switch: the repair is part of `reachmemofire`, which is off in main; pull request 2232
(docs/12590) turns it on. `reachuse` and `fireclip` are on. So players meet the clash once 2232 is in, or with the switch on. Mutation run: skipped.

## 1. The clash [proven in code]

- `reachmemofire` (docs/721) keeps a failed plan to a fire for the same Sim, start and fires, for up to 30 sim-minutes.
- `fireclip` (docs/629) steps in when every plan of a put-out (`ExtinguishBase.RemoveFire`) failed: it finds a way, lays it ready and
  lets the game's `RemoveFire` ask for that fire once more. `RuFireHook` (ReachUse.cs) hands the way over.
- Both hook `Fire.PlanRouteToExtinguish`, and the memo is the outer one. The first round had just stored the failure, so the second
  question was answered from the memo and the way was never handed over.
- On later put-outs every answer came from the memo and fireclip heard of none. It starts only after at least one plan it saw fail
  (`FireClipCore.IsCase`), so it did not start until the memo entry went stale.
- Not hit: a walk that stopped short (that plan had succeeded, nothing was stored), and a Sim who changed level or room group or
  saw the set of fires change in between (another key or stamp).

## 2. The repair (`RmFireHook.PlanHook`)

- A way of fireclip waits for this Sim and this fire: the remembered failure stands aside and the plan goes on to `RuFireHook`.
- A remembered failure that is used is reported to fireclip (`FcpPlanSeen`) like a planned one.
- With `fireclip` off nothing waits and nobody listens: both do nothing. With `reachmemofire` off no failure is used from the memo.
- fireclip's own limits stay: 20 tries per put-out, 10 sim-minutes of rest per tile after giving up.
- The old body stays as `PlanHook_v037` for saves with a Sim asleep in it (docs/1021).
- Counters: 8238 remembered failures that stood aside, 8239 ways thrown away (test arm `old` only).

## 3. Siblings in the memo

| Target | Other hook of ours on it | Clash |
|---|---|---|
| `Fire.PlanRouteToExtinguish` | `reachuse` / `fireclip` | yes, repaired here |
| `Windows.PlanRouteToExtinguish` (`windowreachmemo`) | none; fireclip lays ways ready for `Fire` only | none |
| `Sink` / `SinkCounter.CanRouteToSink`, `Dishwasher.CanRouteToDishwasher` (`reachmemodish`) | none | none |

## 4. Check in the game

Repro `firememoplan-force` (`FireMemoPlanCheck`): a fire outdoors in a closed ring of 24 chairs and a townsperson 4 m off. Each setup puts
that Sim on the list of Sims the lot's fire source leaves alone (`FireSource.mSimsWatchingFire`), so no fire reaction ends the put-out. A gate
ends the job unless the Sim is on that list, the game's two plans fail and fireclip's walk has a plan. Arm `old` gives the answers as before this change
(expected BROKEN: way thrown away; the fire may still go out later, when another Sim gets there by another way), arm `new` the repaired ones (expected FIXED: handed over, put out), twice each.
All code it needs is in main, but the
hook of `reachmemofire` goes in only when its switch is on at load: build with `--on kReachMemoFire`, or with pull request 2232.
The answer names the parts in the build, and whether fireclip's separate repair for the fire reaction is in too.

Open: whether the ring makes the game's plans fail is not yet measured; the gate says so if not.
