# 624. ReachMore: the next layer of stuck-Sim walks after ReachAssist (`reachmore`, `reachmorehh`)

Status: built 2026-12-06, branch `post/reachmore-1206` (stacked on `post/reachuse2-1206`), default off, **built from code,
not yet run in game**. Offline self-check `tools/selftest/reachassist` (65 checks, 13 new). Forced repro
`reachmore-scare-force` (spool job `s2390-reachmore-scare`). Counters 8020-8039 (`kCounterSlots` 8040). Code: two
policies in `mods/ts3fixes/src/ReachAssistCore.cs`, the Sim-ring case in `ReachAssist.cs` (no new hook: the point routes
ride `RouteReach2` in blockeduse's DoRoute hook, which is always installed).

Player's wish (2026-12-06): "find the things that also, like this, need more smoothing": tasks where a Sim gets stuck,
retries or gives up because its spot is blocked, beyond what docs/626 (ReachAssist) and fireclip cover.

## 1. Census (ts3native logs) [verified]

Source: 1,580 distinct ts3native logs (by content hash) under the run folder; read-only pass, not committed (it reads
private run logs). "Episodes" = one household Sim failing the same interaction 3+ times in one log (`routefail:` lines);
for all Sims, the same on `routefail job:` lines by follower. Other signatures are one line each.

Route failures not in docs/626 §1, by household episodes:

| interaction | failed plans | episodes | logs | covered by |
|---|---:|---:|---:|---|
| UseToilet (+ TakeBath 112, TakeShower 66, BrushTeeth 41 episodes) | 5,714 | 608 | 323 | blockeduse / blockedusehh (slot routes), bathroomwait, facilityplan; 1,510 are locked doors (privacy, EA's) |
| SocialInteractionA / B | 4,292 / 6,465 | 466 / 538 | 309 / 378 | socialreach, standwaitsocial, socialreplan |
| AutonomousSplashInPuddle | 1,437 | 278 | 141 | puddlereach, splashroof |
| PillowFight (Sim target) | 1,320 | 94 | 92 | **no** (socialreach takes the plain social classes only) |
| Bed_ReadToSleep | 729 | 94 | 77 | readwalk, partnerpull |
| **Scare** (Sim target) | 771 (+ 488 NPC) | 93 (+ 61 NPC) | 76 (+176) | **no: built here** |
| GetInCarpool | 1,157 | 76 | 63 | 522 of 953 no-path lines are one test lot's door crowd (portal rules) |
| Contemplate | 652 | 66 | 66 | viewlenient |
| **ParticipateInBirthdayCelebration** (guest's cheer) | 794 | 52 | 35 | **no: built here** |
| PlayCatchInteraction / PlayCatchSocialInteraction | 477 / 330 | 50 / 41 | 49 / 41 | no (jig games; lead) |
| PlayTagInteraction | 176 | 46 | 44 | tagunseen (unseen only; lead) |
| PlayWithMirror | 149 | 37 | 27 | no (lead) |

Other signatures (lines / logs): `npcstallend` 9,600+ (an NPC held hours in WorkOut, Jam, games: covered by npcstallend, not a
blocked spot); `standwait` (SocialInteractionB 75 waits of 10+ sim-min in 47 logs, GoHere 69 / 25: a player's order and
locked doors, standwait's own switches); `socialreceivefail` 547 / 95 and `socialreplan` 188 / 28 (social switches);
`unstuck` "kept, it can walk 3 m away" 942 / 133 and "walled in" 343 / 66 (unstuck); `inusesweep` orphaned use lists 1,122 /
~60 (inusesweep); `objfailmemo` 260 (ViewObjects 62 / 47, ReactToFire 82 / 6: objfailmemo, viewlenient); `clipwait` 415
(clipwait). Carry legs and children: PutDownChild 985 failed plans / 147 episodes / 129 logs, **971 of them NPC parents**
(putdownplace covers NPCs; household 14 lines); PutCarriedChildInCrib 59 / 12 episodes; GetMailEx 1,406 (NRaas, not ours);
EA's GoToMailbox 3. Vehicles: GetInCarpool above; DriveToLotInServiceCar 53 / 10; boats (boattrip, failreplanboat). ErrorTrap
resets of stuck Sims: none in these logs (the 33 ScriptError files hold no reset).

## 2. Root causes [verified, decompiled]

- **Sim+BaseScare.Run** (Scare, StaticShock): plans a ring 1-2.5 m *behind* the target (70 degrees round its back), only in
  the target's room; a failed plan falls back to `RouteToDynamicObjectRadius(Target, 1, 2.5)`. When objects close both, the
  scarer gets the route-fail balloon and, being autonomous and mean, tries again; the target's linked BeScared waits for the
  sync and ends. Route-reach's PREPLAN rule lists the site; of the 34 PREPLAN sites left after docs/626 only this one and
  DanceSolo (10 episodes in 10 logs) show in the logs; the rest (jigs, wands, jetpack, boats, pet greet, comedy show,
  werewolf hunt) have no failed plans there.
- **ParticipateInBirthdayCelebration.Run**: plans a ring 2-3.5 m round the celebrant (`AgingManager.kCheerForBirthday*`),
  only in the celebrant's room, and ends at once on a failed plan. In a small or furnished room the ring is full of furniture
  ("no destination" 304, no path 50 + 28 by objects); 161 more are crowds (a Sim as blocker: kept).

Fix (one mechanism, ReachAssist): two policies with `SimRing` (the target may be a Sim, the goal is the ring's centre:
the celebrant's parent object or the scare target): the shared grace and replan, the goal repair, the clip walk to EA's own
ring spot (walls and locked doors count; never a walk that ends on a Sim), then the nearest place `MinDist..Reach` without
EA's room and angle limits (cheer 2-4.5 m: EA's ring plus one tile; scare 1-2.5 m), same level, no wall between. **Never a
snap** (watching or sneaking up has no reason to jump). A Sim as blocker, a locked door, another lot keep the game's answer;
a kept case cools down 30 sim-min. Scope as every ReachAssist policy: `reachmore` = Sims the player does not control,
`reachmorehh` = household and selected Sims (needs `reachmore`). The Sim keeps its target and order (nothing redirected).

Siblings (ast-grep `$R.PlanToPointRadialRange($$$A, new int[1] { Target.RoomId })` over the decompiled gameplay code: 40+
sites): in the logs only `Sim+DeathReaction` (23 failed plans in 4 logs) and `WatchTippablePerformance` (viewlenient's
performer kind) show; leads, not built.

Near ring (every policy, s2406): the near step asked the planner once per pass (goal's room, then any room) and tested only
its one nearest place, which for a Sim in a closet lies behind the closet's wall; the step kept the case. Now, when that
fails, places on rings `MinDist..Reach` round the goal (12 per ring, nearest to the Sim first, at most 8 plans) are tried:
no wall between (a door portal is no wall, as fireclip's place test already counts it), and a place in another room than the
goal's only when that room is not locked against the Sim. Fire, food, kitchen, carry and the rings all get it. s2410: every ring place round the
closet was "behind a wall" (48 of 48): the straight-line wall test counts the closet's door. So the doorways of the goal's
room (doors not locked against the Sim) and the tiles just outside them come first, and a line through an unlocked door
counts as no wall. s2414: the door's forward may run along its wall; s2416: every leg that touched the door line still hit the
door (the wall test counts it), and the door's Position is not its opening. Now the opening comes from the door's routing
slots (front and rear slot of each lane face each other across the wall line), and no ray crosses the door: a place counts
when it is on the far side, in one of the door's rooms, the straight line from the goal crosses the wall line inside the
opening, the door is not locked against the Sim, and the legs that stop 0.3 m short of the wall line on each side are clear
(`ReachAssistCore.DoorCross` / `DoorPlace`, also used for the arrival test). The kept line names each door place's reason.

Counters [8020-8039]: cheer cases, scare cases, ring cases with a Sim as blocker (kept); steps count in ReachAssist's shared
8000-8019. `ReachMoreCheck run|result`; lines through `reachuse2log`.

## 3. Leads (not built)

- PillowFight (94 episodes): `CreateAndPlaceJig` / base `SocialInteractionA.Run`; a paired social with a jig, needs its own
  rule next to socialreach (no clipping onto the partner).
- PlayCatch (91 episodes together), PlayTag seen (46): game jigs; PlayWithMirror (37): mirror slot (check blockeduse).
- PutDownChild for household parents (14 lines) and PutCarriedChildInCrib (12 episodes): small; putdownplace's hh variant
  and a crib policy without clipping into the crib.
- GetInCarpool: the bulk is a door crowd on one test lot (portal rules); 26 + 12 lines with the car 3-9 m below the Sim are
  worth a look on a real lot.
- DeathReaction ring (23 lines), DanceSolo PREPLAN (10 episodes).

## 4. Proof status

Built from code, not yet run in game. Offline: `tools/selftest/reachassist` 65/65; ts3fixes builds. Game: spool job
`s2390-reachmore-scare` (repro `reachmore-scare-force`, ABBA in one firing; report rule, read the counters).
