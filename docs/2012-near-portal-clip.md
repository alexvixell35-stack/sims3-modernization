# 2012. Near a door or a stair end: pass and clip at once (`nearportalclip` / `nearportalcliphh`)

2026-12-12, branch `fix/nearportalclip-1212` (off `test/combo-1211n`), default off, **built from code, not yet run in game**.
Player's rule (12-12, "probably our biggest issue atm"): Sims close to a door or a stair end pass or clip past each other and
minor obstacles at once, not only once they are inside the portal. Away from portals the grace stays (2-3 s household,
about 1 s NPCs with `npcclipgrace`). Code: `mods/ts3fixes/src/NearPortalClip.cs`, `NearPortalClipCore.cs`; the calls in
`ShareLanes.cs`, `StandWait.cs`, `StandWaitLane.cs`, `LanePlanClip.cs`, `BlockedUse.cs`. Counters 9770-9789. Self-check
`tools/selftest/nearportalclip` (33 checks, 20 mutants). Repro `nearportalclip-force`. Marks: [verified] = read in the
code or counted in logs; [inferred] = concluded.

## 1. What each existing switch covers today [verified, code of `test/combo-1211n`]

| Switch | Where | Who | What it does near a portal | Gap |
|---|---|---|---|---|
| `simpass` / `simpasshh` | obstacle event, wait begin, wait cycle | walker and every Sim in the way in scope | at once within `kClipPortalNear` (1.5 m) of any portal lane, else after the grace; Sims only | **off in both combo arms**; any object in the way keeps EA's wait (and EA replans around it); a Sim at the route's end keeps the wait |
| `stairstop` / `stairstophh` | obstacle event during the walk to a stair / ladder lane start | NPC (hh off in both arms) | timer when only Sims block and one is within 1.5 m | stair approach only; household not covered |
| `petrelax` | the same sites | pets and Sims round them | small pets | pets only |
| `clipwait` | waits after the grace | NPC / hh | everywhere, after the grace | off in both arms; never at once |
| `sharelanes` / `sharelaneshh` | lane search, portal-locked wait cycles | NPC (hh off in both arms) | a lane held from the other end is shared; a portal-locked wait cycle replans without people | household door lanes still wait (§2) |
| `lanewaitspot` | lane wait with no spot | NPC | waits in place | household exempt (16 cases in the m soaks) |
| `laneplanclip` / `laneplancliphh` | failed plan in DoRoute, result 18 | NPC / hh (all arm) | replans with the door lane-end holders ignored | doors only, holders within 0.5 m |
| `laneholderpush`, `laneidlenudge` | holders that never move | NPC / hh | push / step the holder off | holder side only |
| `standwaitlane(clip)` | blocked wait with a door lane holder | NPC / hh (all arm) | names, pushes, then clips the waiter through the door | at the 3rd held cycle |
| `standwaitfix` family | blocked wait cycles | NPC / hh | push, pass without people at cycle 2, end dead waits | cycles, not at once |
| `crowdport` | elevators, rabbit hole doors | NPC | skips the queue | not doors / stairs |
| `stairadj`, `stairobjpass` | slot by a landing, object on a landing | NPC (hh off) | plan with the keep-clear area ignored; lane obstruction ignored | objects, not Sims |
| `doorbumpdedup` | DoorGen bumps | all | no-op bumps skipped | not a wait |
| `npcclipgrace` | every grace | NPC | 1 sim-min grace | off-portal only |
| `angleentry` | stair / ladder approach | - | point plan | off in both arms; no wait change |
| `blockeduse` | failed plan to an object | NPC | clip / snap to the slot | object use, not passing |

**The gap.** A walking Sim within 1.5 m of a door or a stair end in the combo arms gets: EA's stand-and-wait for an
unavoidable Sim (only the standwait family's cycles end it, at cycle 2-3 or the 20 sim-min timeout), EA's forced replan for
any object (the re-route), and nothing at all for household walkers except the hh standwait switches in the all arm. simpass
would answer the Sims-only case at once but is off and refuses any object. Plan failures at a stair landing (a Sim on a stair
lane end, result 18) have no rule (laneplanclip reads doors only). Household door lane waits (lane held from the other end)
wait, since `sharelaneshh` is off.

## 2. Case counts (logs, read-only; script in the scratchpad, not committed)

Player logs (2): standwaitlog, lanewaitlog and routecauselog were off, so only routefail / gohere lines count: 18 results
11 and 114 (the second mostly a fire's work trips), Go Here orders with a portal-locked plan 1 and 3 (up to 54 s).
combo1211m soaks (4 runs: ip / sv x npc / all) and k (3 runs):

| Case | m (4 runs) | k (3 runs) |
|---|---|---|
| lane waits at doors (`lanewait:`), all household, all "got a lane" | 47, 107.2 sim-min (median 2.0, max 9.3) | 23, 44.4 sim-min |
| lane waits at stairs | 1, 4.5 sim-min | 17, 49.4 sim-min |
| obstacle waits held on a door's lane ends (`standwait:`, plan 18), all household | 6, 46.8 sim-min (two timeouts of 21-23 min) | 14, 121.8 sim-min (4 clipped at cycle 3) |
| standwaits away from portals (for scale) | 12, 88.8 sim-min | 5, 38 sim-min |
| laneplanclip cases | 35 (27 kept: a door locked to it) | 33 |
| doorstopstep (stopped in a door portal) | 119 | - |
| routefail 18 lines (retries) | 1116 (678 of one fire event) | - |

Blind spots: stairtimelog was off (no "stopped by" lines), simpass / clipwait were off, sharelanes, stairstop, stairadj and
stairobjpass write no lines, the counter dump held no lane / stair counters, and no NPC lane wait was logged. So the walking
obstacle events themselves (the re-routes the player sees) are not counted in any log: the new counters (§4) are the first
measure.

## 3. Fix (no new hook; armed only when `nearportalclip` is on at load)

1. **Walking.** In `SpsSteerHook.ObstHook` (after stairstop, petrelax and simpass), in the obstacle stand-and-wait's
   `PerformHook` (wait begin) and `CycleHook` (after simpass's grace step, before clipwait): the walker, or one of the Sims in
   its way, within `kClipPortalNear` of a portal lane (simpass's `ShlNearPortal`: doors, gates, stairs, ladders, elevator
   lanes, the stair run included); only Sims (toddler or older, not the walker's followers) and minor objects in the way
   (`Objects.GetBoundingBox`: at most 1.05 m wide on both floor axes and 1.3 m high, not in use, not a portal, not a crib);
   none of them within the game's 0.6 m of the route's end: the game's own `StartIgnoringObstacles` for
   `kNearPortalClipMinutes` (1.5 sim-min, clamped 0.5-5; simpass uses 3, the game 5 after a portal), so the game's handler
   skips them; at the wait it ends with the game's "continue and follow the path". The walk is EA's planned path: no teleport,
   no new goal (a player's order keeps its goal and its way).
2. **Planning at stairs.** laneplanclip's DoRoute rule also reads the Sims standing on the lane ends of the lot's straight and
   spiral stairs (`NpzAddStairs`, before the lot's other doors) and runs with `nearportalclip` on even when `laneplanclip`
   is off. Locks, privacy, "ends on a Sim", cribs and the cool-down stay laneplanclip's. [inferred] The native lane-end cell
   test (docs/686 §7a) reads stair lane ends as it reads door lane ends; not read in the disassembly for stairs.
3. **Door lanes for household Sims.** With `nearportalcliphh`, sharelanes' search shares door and gate lanes for household
   Sims (as `sharelaneshh` would, for doors and gates only).
4. **Held door.** standwaitlaneclip clips the waiter through a door whose lane-end holder the pushes did not move at the 1st
   held cycle instead of the 3rd (the 1st cycle has made EA's push already).

Off at load: one static test per site. On at load and set off later: compare mode (`would` counted, nothing done).

## 4. Rules kept, and where results differ from EA

- Never: a player-set lock or a privacy situation (portal answers are not touched; laneplanclip's lock and privacy reads stay),
  a walk that ends on a Sim or an object (one at the route's end keeps EA's wait, clipwait's business after the grace), a crib,
  a teleport on a walk, a redirected player's order.
- Household and selected walkers, and household Sims walked through, need `nearportalcliphh` (as clipwait: the Sim walked
  through counts for scope). With only `nearportalclip`, an NPC meeting a household Sim at a door keeps EA's wait (counted
  "Sim out of scope").
- Toddler, pet and horse walkers stay EA's (toddlers: the stair queue's own subject; pets: petrelax).
- Results differ from EA: a walker in the zone walks through Sims and small furniture (a chair by a landing, a laundry basket)
  instead of standing or re-routing; the look is a brief clip at the door or the landing (allowed at portals).
- The timer runs on past the zone for at most 1.5 sim-min; a Sim met in that time is walked through too (simpass and stairstop
  have the same property with 3 sim-min).

## 5. Not changed: the stair queue

The modder enabling toddlers on stairs was promised a ping before the stair queue changes. Nothing here touches the stair
lane lock or its wait (`PortalComponent` lane table, `WaitForLaneAndPlantToIt`, `AcquireLaneRouteAction`, `OnPortalStart`),
the spiral staircase's line (`SimQueue`), or sharelanes' stair / spiral / ladder lane decisions (rule 3 is doors and gates
only). Left for that ping: household Sims waiting for a stair lane held from the other end (17 stair lane waits, 49.4 sim-min
in the k soaks; `sharelaneshh` / `spiralsharehh` would share them, which changes how the stair queue admits Sims).

## 6. Counters, check, repro

Counters (docs/registry.md): 9770 cases, 9771 / 9772 / 9773 passes at the obstacle event / wait begin / in a wait, 9774 would,
9775 household exempt, 9776-9779 kept (not near, object, route's end, Sim out of scope), 9780 passes with minor objects, 9781
household passes, 9782 lane clips at cycle 1, 9783 door lanes shared for household, 9784 stair holders read, 9785 errors, 9786
kept walker, 9787 tenths of sim-min waited before a pass in a wait; 9788-9789 spare. Agent keys `nearportalclip_*`.

`NearPortalClipCheck run|result|meet:door:A:B|meet:stairs:A:B|go|where`. Repro `nearportalclip-force` (Isla Paradiso,
Collins): two household Sims set beyond the two lane ends of the nearest inner door, then of the nearest straight stairs,
sent at once to a spot 1.0 / 0.7 m past the other's start (else 0.9 m to a side); arms off (compare) / on in one load. The
package must have `kNearPortalClip` on at load. The first run sent each Sim to the other's start: at the stairs EA's lane lock
lets one Sim use the lane at a time, so the second Sim still stood on the first one's route end and the route's-end keep (§4) held every stairs
meeting (2 at the route's end, 1 object, no pass), while the door meet passed twice. That is the rule working (never end a
route inside a standing Sim) on a staging that could not show a pass, so the goals moved. The second run (all package) passed at the
door (would 0 -> 23 off, 2 household passes on), but the stairs never met: the top goal, 1.0 m past the other's start, lay in
another room past the landing, so the climber's plan failed (no path) and only the other Sim walked. Goals now must share
the start's room and level, and the on arm polls the door's reached_both for up to 45 s (a FAIL if not met): in that run the
child walker was 1.2 m short at the 25 s read, still walking, with no route failure. The third run (89eb467ed) stopped at that poll: Rosemarie's
walk ended 0.0 m from her goal at 4.1 s (both Sims passed at the door), then a later route of her own, with no Go Here plan,
route failure or push line, left her 1.0 m off for the whole poll. `where` now reads each Sim's closest approach (sampled
every 0.1 sim-min from `go`) for `reached_both` and gives the spot at the read as `at_goals_now`; a Sim on another level
reads as its 3D distance marked "other level" (it printed float.MaxValue before). The fourth run (5b79ed6dd, all package) passed
(off: would 0 -> 4 at the door, 4 -> 8 at the stairs; on: passes 22 -> 25 at the door, 25 -> 26 at the stairs; errors 0;
reached_both by closest approach in 3 of 4 meets), but the staged Sims wandered (household autonomy stayed on) and no pass
line named their Go Here. Each meet now turns autonomy off for the pair and back on after it, and `where` gives the passes
with each staged Sim as the walker (`pair_passes`).

Proof plan: spool-hold jobs `nearportalclip1212-{npc,all}-{off,on}` (Isla Paradiso, the combo-1211n arms + the switch, armed at
load in both; off = set off at the start): the repro, then a household-routine soak; summarizer
`nearportalclip1212-sum.py` reports near-portal waits (standwait lines held on lane ends, lane waits) and 18 failures per own
plan job, and the counters.
