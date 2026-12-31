# 733 reachplay: the play and child census leads as ReachAssist policies

Branch post/reachplay-1206 (stacked on post/reachprop-1206, docs/642). Switches `reachplay` (Sims the player does not
control) and `reachplayhh` (household and selected Sims, needs `reachplay`), `reachplay` ON in the v0.3.5 RC (dance leads proven), `reachplayhh` default off. Counters 8070-8089.
Code: `mods/ts3fixes/src/ReachPlay.cs`, `ReachAssistCore.cs` (tasks, policies, rules), `ReachAssist.cs` /
`BlockedUse.cs` (the slot steps), `PutDownPlace.cs` (the household put-down). Offline: `tools/selftest/reachassist`.

## 1. The leads and why they fail [verified, decompiled; census: routefail lines of the ts3native logs]

Census (raw routefail lines / logs, docs/642 §4). Household `routefail:` lines by result (this pass):

| interaction | lines (household) | result | what EA does [decompiled] |
|---|---:|---|---|
| PillowFight (Sim target) | 1,359 | no path 1,052, portal locked 202 (not ours), no destination 105 | first run: `SocialInteractionA.Run`; the partner walks to its jig slot (`SetupTwoPersonSocial`), the starter's slot route is planned from where its approach ended and never checked; a failed walk ends the social |
| PlayTagInteraction | 693 | no path 631 | the hunter plans 0.7 m from the prey's spot, the prey 0-10 m round a random point; a failed plan counts one of 8 failures, then the route-fail balloon and the game ends |
| PlayCatchInteraction / Player2 | 690 / 274 | no path 650 / 212 | `CreateJig` puts the jig on a random outdoor place of the lot (`CreateObjectOnLot`, no roof) and never asks whether the players reach its slots; either failed walk ends the game |
| PlayCatchSocialInteraction | 348 | portal locked 208, no path 66, no destination 46 | `SocialInteractionA` jig social, as PillowFight |
| DanceSolo (stereos) | 317 | no path 274, portal locked 36 | no dance floor: `RouteInFrontOfStereo` (a cone 2-7 m in the stereo's room, checked) then `RouteNearStereo` (2-7 m in the stereo's room, DoRoute unchecked); the dance ends on a failed walk |
| PutCarriedChildInCrib | 74 | replan no destination 40, no path 34 | `RouteToSlotAndCheckInUse` to the crib's routing slot for the child; a failed walk ends it |
| PutDownChild | 1,534 job lines, **1,506 NPC** (putdownplace), 28 household | no path | `ChildUtils+PutDownClass.PutDownChild`: seven places (near, front door, mailbox, four corners), each `FindGoodLocationNearby` + a walk to the jig; all fail: the child stays carried and every posture change queues the search again |

The census's "household PutDownChild 1,616" is almost all NPC parents (1,506 of 1,534 job lines), which putdownplace
already covers; the household share is 28 lines.

## 2. The fixes (one rule each, all through ReachAssist's scope, counters and table)

- **dance** (`kTaskDance`, `Stereo+DanceSolo` itself): the failed `RouteNearStereo` walk goes through RouteReach2:
  the grace, the goal repair, then the doorway and ring places 2-7 m (EA's ring without its room limit, no wall between,
  never a room locked against the Sim); never a clip walk, never a snap. The dance then starts where the Sim stands
  (`RouteToAndPlaceDancingJig`).
- **crib** (`kTaskCrib`) and **meet** (`kTaskMeet`: the starter's jig slot of `Sim+PillowFight` and
  `PlayCatchSocialInteraction`): blockeduse's slot steps with the grace (the route planned again from where the Sim
  stands) and the goal repair (slot obstruction ignored, a normal walk); **never a clip walk** (never into a crib, never
  onto a partner), never a snap, no near spot (the animation needs the slot), no way-out memory. `BlockedUse.cs` now
  honours a policy's `ClipWalk = false` and `SnapMax = 0`.
- **catch** (`kTaskPlay`, swap of `PlayCatchInteraction.CreateJig`, only with `reachplay` on at load): after EA's jig,
  both players' plans to their slots are asked; a jig one of them cannot reach goes to another random place of EA's own
  placement, at most 3 tries; none found: EA's jig. Play partners meet at a place both reach.
- **tag** (`kTaskPlay`, BuAfterPlan's plan step): the hunter's failed plan to the prey's spot is planned again to a place
  0.7-2.5 m from it on its level with no wall between, inside EA's 3 m tag reach (`GetDistanceToObject < 3`).
- **child** (`kTaskChild`, `PutDownPlace.cs`): a household parent whose search failed twice in 2 sim-hours
  (`reachplayhh`) puts the toddler or baby down in place, on the **nearest free floor place**: the jig at the parent
  turned to the facing with the least turn whose child slot is clear (`Route.RoutingBlockerCheck2d` parent -> spot for
  the child's age, routable, same level and lot); no free facing: kept (the child stays carried, EA's answer). Never
  EA's `AttemptToPutInSafeLocation` snap for the household. With `reachplay` on, putdownplace's NPC put-down picks the
  free facing first too (propagated; its safe-location fallback stays for NPCs).

Never: a Sim as goal, a locked door, a snap, a clip walk; the player's order and target stay. Locked portals (`portal
locked` rows) keep the game's answer.

## 3. Propagated, siblings, leads

- ReachAssist's per-task arrival counters (cheer, scare, come-and-see, dance, slot, other: 8084-8089) for every policy, so
  one firing can prove several fixes.
- The near-spot doorway rule (docs/642) now serves the dance ring.
- putdownplace (NPC) gets the free facing (behind `reachplay`).
- `repros.json`: `reachprop-fire` sat after the `sweep-*` block (interaction-sweep-report failed); moved.
- Dance siblings (Roslyn rule DANCERING in `tools/static/route-reach`: a method of an `IDanceable` type whose last
  goal is a ring limited to the object's room, handed unchecked to `return x.DoRoute(route)`, with the interactions of
  the file that call it): all five hits now go through the dance policy, each with EA's own ring, from one table
  (`ReachAssistCore.DanceRing`, matched on the interaction's own class so a subclass never takes its base's ring):

  | method (ring) | interactions |
  |---|---|
  | `Stereo.RouteNearStereo` (2-7 m) | `DanceSolo`, `TurnOnInteraction`, `FrugalTurnOff` |
  | `Jukebox.RouteToDance` (0.5-4 m, after the 1-5 m cone) | `Jukebox.Dance` |
  | `KaraokeMachine.RouteToDance` (0.5-4 m, after the cone) | `DanceKaraokeMachine`, `WatchKaraokeMachine` |
  | `WallMountedSpeaker.RouteNearSpeaker` (0.5-4 m) | `WallMountedSpeaker.Dance` |
  | `DJTurntable.RouteNearTable` (2-4 m) | `DJTurntable.DanceSolo`, `RequestMusic` (its `DoRouting`) |

  Same shape outside an `IDanceable` method: `DJTurntable.WatchDJForTips.RouteToWatch` (2-7 m): in the table too.
- Jig slots: the EP7 wand duel and two-person spells (`MagicWand.SpellcastingDuel`, `CastSpell`, `BeTargetOfSpell`)
  place their jig with `FindGoodLocationNearby` at the defender and walk both slots unchecked: meet policy (grace and
  goal repair, no clip, no snap). `PracticeSpellCasting` plans its slot and checks it: not ours.
- pairsnap order (checked, no change): `RouteUse` runs `WhsBegin` (woohoosnap / pairsnap) before blockeduse's
  `BuBegin`, where the meet policy is. A social Sim's jig route goes to `PrsBegin`, whose cover needs both interactions
  to be the plain `SocialInteractionA` / `B` classes (`SrExact`); `Sim.PillowFight` and `PlayCatchSocialInteraction`
  are subclasses (cover "other"), so pairsnap returns null and the chain goes on to the meet policy. The wand
  interactions are no socials. The earlier lead ("with pairsnap on a pillow fight's jig walk is pairsnap's") was wrong.
- Leads: none new from DANCERING. `PlayCatchInteraction`'s and the wand duel's jig placement (no reachable-place check
  for the duel: a moved jig like catch's) stays a lead.

## 4. Proof status

- Offline: `node tools/selftest/reachassist/run.ts` 117/117 (crib, meet, dance, catch, tag, child rules and controls).
  `ReachPlayCheck run|result` in game (rules with controls, the counters).
- In game: repro `reachplay-merged` (one 1x1 closet, off arm then on arm): scare (control, s2418), chat with the target in
  the closet (reachdoor through socialreach), a birthday cheer, a dance at a stereo in the closet and a come-and-see of it.
  Results (s2441, one firing, 0 errors, 0 snaps faded or unseen):
  - dance (the reachplay fix): off case 1 (would up, arrived 0); on: case 1, arrived dance 1 (near spot through the
    door, 1194.6,1177.1). Same in s2440. PROVEN.
  - cheer (control, reachmore): off cases 2, would 2; on arrived cheer 2. Scare (control): off case 1, would 1; on
    arrived scare 2 (the on arm scares Cal: after one scare the game no longer offers Scare on the same pair).
  - chat (reachdoor through socialreach): no case in either arm; the chat ran through the open door. Not proven here.
  - come-and-see: AddComeAndSeeComponent (AddedFromCatalog in s2440, Upgraded in s2441) left no enabled ComeAndSee on
    the stereo; no case. Not proven here (lead: a component the game adds itself, e.g. a fresh Buy purchase).
- crib, meet, catch, tag, child: built from code, not yet run in game (no cheap forced repro: random jig places, a
  tag situation, a carried toddler).
- Repro v2 (`reachplay-merged`, s2442): the come-and-see stereo is bought with the Buy tool (`build_layout` legend:
  `GameObject.OnHandToolPickup` adds EA's AddedFromCatalog component; the reflection call of s2440/s2441 gave no
  interaction), after the off cheer, and the on arm starts with the stereo cases (12 sim hours of advertising). The
  chat starts 6.4 m out: `SocialRouteA` plans its room-limited ring only past `kSocialRouteMinDist` (5 m); from 4 m the
  social starts at once and talks through the open door (s2441). The stereo's `TurnOnInteraction` (RouteNearStereo
  only) is the dance sibling in the run. Jukebox (needs music playing), karaoke, wall speaker, DJ booth and the wand duel
  (witches, wands): built from code, not run (no cheap repro).
  Results: s2442 (repro fixes only: TurnOn and come and see were not in the pie menu, so ReachPlayCheck push was added)
  and s2443 (PASS, one firing, 0 errors, 0 snaps). Off -> on counter steps:
  - turn on (dance sibling through the shared DanceRing table): off cases dance 0 -> 1, arrived 0; on arrived dance 0 -> 1.
    PROVEN.
  - dance (stereo, now through DanceRing): off cases 1 -> 2, arrived 0; on arrived 1 -> 2. PROVEN again.
  - come-and-see (reachprop, Buy-tool stereo, component AddedFromCatalog, Ada not reacted): off ReachAssist would 2 -> 3,
    arrived 0; on arrived come-and-see 0 -> 1. PROVEN.
  - chat (reachdoor through socialreach, 6.4 m out): off reachdoor would 0 -> 1; on socialreach 0 -> 2, near plans to
    doorway places 1 (doorway 1). PROVEN.
  - scare, cheer (controls): on arrived scare 2, cheer 2.
  - jukebox, karaoke, wall speaker, DJ booth rings, the wand duel: built from code, not run (later runs below).
- Repro `reachplay-siblings` (s2500-s2502, one load each; s2500 VOID: jukebox footprint, s2501 VOID: speaker toggled
  off and start_room_fire's old agent, s2502 VOID at the fire's on arm: a dialog locked the speed). The dance and crib
  parts ran to their result steps in s2501 and s2502 (0 errors, 0 snaps faded or unseen). ReachAssist's last line now
  names the interaction and object on the off arm too (`off, would`), so each object is read from its own step answer:
  - jukebox (`Jukebox+Dance`, RouteToDance 0.5-4 m in its room): off `Dance -> JukeboxCheap ... off, would`; on `near
    spot to 1194.4,49.1,1180.0` (through the door), arrived dance up. s2501 and s2502. PROVEN.
  - wall speaker (`WallMountedSpeaker+Dance`, RouteInFrontOfSpeaker / RouteNearSpeaker): off `off, would`; on near spot
    through the door, arrived dance up. s2502. PROVEN.
  - crib (`Crib+PutCarriedChildInCrib`, a fridge on the toddler's RoutingSlot_0, then 0.6 m off it): off case and would
    in both runs; on `blockeduse's steps`, kept 1 (no grace walk, no goal repair: the fridge still covers the slot), Dot
    stays carried, no clip, no snap. Off case shown, on help not shown: not proven.
  - put-down (EA's in-place branch takes the same free floor the
    fix would; only the jig's footprint separates them), meet, catch, tag: not run (no cheap forced repro).
- Repro `reachplay-perform` (s2545, Sunset Valley new game, one load, off arm then on arm; s2541 VOID: the repro's save
  text was not an "any" save). The performers are household Sims: Ben plays a set at the DJ booth and Ada sings alone at
  the karaoke machine out in the open, then the object in use is moved onto the closet's one tile (set_transform, gated
  on tile and level; room 0 -> 1 in each arm). Cal dances to the booth, Eve to the machine. Off -> on counter steps
  (0 errors, 0 snaps faded or unseen):
  - DJ booth (`DJTurntable+DanceSolo`, failsafe cone then RouteNearTable in its room): off `DanceSolo -> DJTurntable at
    1194.6,49.1,1181.6 (dance, FailedBecauseNoDestinationSpecified): off, would`, cases dance 0 -> 1, arrived 0. On: 2
    new dance cases at the booth (Cal's DanceSolo and a `RequestMusic` by Eve, the third DJ ring), near spots 0 -> 2,
    would unchanged, arrived dance 0 -> 1. PROVEN (the step's last line named the RequestMusic, so the repro's Cal
    `near spot` must line missed; the counters show every on-arm case at the booth got a near spot).
  - karaoke (`KaraokeMachine+DanceKaraokeMachine`, RouteToDance 1-5 m then 0.5-4 m in its room): off `DanceKaraokeMachine
    -> KaraokeMachine ... off, would`, would 1 -> 2, arrived 0. On: `near spot to 1194.4,49.1,1180.0` (through the
    door), arrived dance 1 -> 2. PROVEN.
- Not run, with the reason (case check, 12-09):
  - wand duel: needs two witches (Supernatural); the harness makes no occult Sims.
  - pillow fight and the catch social (jig meet): the failing route is the starter's slot route planned from wherever its
    approach ended; EA's jig takes a free place first (FindGoodLocation), so a placed blocker moves the jig instead of
    failing the route: no forced layout makes the off arm fail.
  - catch (jig on a random outdoor place) and tag (the prey keeps running; the 0.7 m goal moves): no fixed place to block.
  - child put-down: EA's in-place branch takes the same free floor the fix would (only the jig's footprint separates
    them).
