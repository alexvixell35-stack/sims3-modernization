// Every fix switch has a forced repro (owner rule: every fix has a repro, docs/169/170). Checks:
// (1) each ts3fixes switch (the `string[] names` list in mods/ts3agent/src/plugin/Handlers/PatchHandlers.cs) and each
//     ts3native switch (tools/harness/native-switches.ts nativeNames + counterSwitches) is exercised by at least one repro:
//     in tools/harness/repros.json a `patches` / `native_set` step arg (plain or loop steps; cleanup does not count) with
//     value "$on", true or a non-zero number, or the repro's `switches` list (fixes the repro runs without a step: on by
//     default or by the job ini, e.g. gohome); or `fixes` / `native` of a tools/harness/feature-repros.json feature that
//     has a repro; or ab / fixesOn of a queue job (tools/harness/queues/*.json) that runs a repro (repro / repros field).
//     Else it must be in EXEMPT below with a reason. A switch only ever set off (a precondition) does not count.
// (2) no repro referenced by a queue (tools/harness/queues/*.json "repro" / "repros") still holds a `<...>` placeholder.
// (3) EXEMPT names exist (no stale entries) and are not also covered (drop the exemption once a repro lands).
//   node tools/harness/fix-repro-check.ts               check the repo; exit 1 on a gap
//   node tools/harness/fix-repro-check.ts --self-check  fixtures, then the repo check
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { counterSwitches, nativeNames } from './native-switches.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
const read = (p: string) => readFileSync(join(ROOT, p), 'utf8');

const DIAG = 'diagnostic switch (verify / probe / fake upstream): a test aid, not a fix';
const SHADOW = 'diagnostic: shadow mode of a read-only fix (runs both answers and compares); the fix itself has repros';
const OFFLOAD = 'sim-thread offload on the [AutShadow] worker (docs/208): checked by Mode R A0-A5 and the dry checks in offload3-moder.json / offload3-act.json / offload-ranks.json, not a hitch repro';
const MONO ='Mono offload, parked: no Mono game runs allowed now (memory mono-parked, docs/118)';
const DEADSIM = 'opt-in, Dalexlol leak stress (#40, al342-al358)';
// Switches with no repro on purpose. Dead ends: "dead end: <evidence>"; diagnostics; parked work.
export const EXEMPT: Record<string, string> = {
  compostquality: "docs/8001: the Garden Station is a Store object and no Store content is on the test machine; would/fixed count each use of the composter whose result differs",
  donatetext: "docs/9703: text only, and the same in English for all four versions; the counters show it when a man in politics gets a donation from a woman",
  doorlinecancel: "docs/9703: needs a line at a door and an order that is cancelled in it; the would and fixed counters show it in normal play",
  errandtowork: "docs/9703: needs a running job opportunity with a building as its goal during the shift; the would and fixed counters show it when one is handed in",
  bistrolastorder: "docs/12259: needs the store's industrial oven, a hired chef and guests at closing time; the oven is not on the test machine",
  detentionhome: "docs/9702: needs a pupil of the played household who sits through a detention; the would and fixed counters show it when that happens",
  standwaitmutual: 'not forced (docs/12239): with the lift lane held by the test every replan fails, which is another wait; offline check tools/selftest/standwaitmutual',
  toiletorder: 'not forced (docs/12238): the case needs a toilet use that lasts and a planner check inside the one sim-minute EA waits in that line; two set-ups did not reach it',
  selfemployedwish: "docs/9202: needs two dialogs in a row to be answered by hand; the counters show it",
  renoreview: "docs/9202: needs a finished renovation and a client who is interrupted; the counters show it in normal play",
  renodark: "docs/9202: needs a finished renovation with a new dark room; the counters show it when the review is given",
  clienthold: "docs/9202: the gap lies between two looks of EA at a running makeover; the counters show it in normal play",
  baitremember: "docs/10102: needs a Sim who fishes at real water with an empty pocket; the run of the order cannot be called from outside. The counters 88043 and 88044 show it in play",
  stallleader: "docs/8900: needs a horse that a Sim leads into a stall, and no step can set that up yet. Play check: lead a horse, \"Put in Stall\", counter 76016 goes up",
  pregclasskeep: "docs/10601: needs a pregnant student of the played household on a day with a class; the counters 93057 and 93058 show it in play",
  reportcardonce: "docs/10601: needs two students of the played household at the end of a term; the counters 93042 and 93043 show it in play",
  workouttonekeep: "docs/10601: needs a Sim with athletic skill in the middle of a workout with a tone picked in the queue panel; the counters 93039 and 93040 show it in play, and the mechanism is the one of studytonekeep-force",
  firstclassnotice: "docs/10601: EA sets the notice only for a student of the played household; the counters 93030 and 93031 show it in play",
  proprietorjuice: "docs/8605: it needs a venue with a proprietor on duty who serves drinks; the counters show in normal play at every glass a proprietor hands over",
  stageindoorroute: "docs/8604: it needs an indoor stage whose show floors the first route does not reach; the would and fixed counters show in normal play each time an indoor stage meets this case",
  savedstagego: "docs/10600: with the switch off EA opens Buy mode and waits for the player; the counters 93018 and 93019 show it in play",
  singagramdays: "docs/10600: needs a singer of the played household with a gig on a later day and a townie with an occasion; the counters 93006 and 93007 show it in play",
  stalelevel: 'built from code (player log 1210c): the engine pins a Sim\'s level when a route sets it (TS3W FUN_00C8A0E0, flag 0x80) and only a changed position unpins it; no script call reproduces a route leaving the pin on a wrong level, so no forced repro; rule StaleLevelCore.WantsRefresh in tools/selftest/stalelevel, judged by stalelevellog lines in natural play',
  stalelevelhh: 'household scope of stalelevel (same reason; rule in tools/selftest/stalelevel)',
  stalelevellog: DIAG + ' (log only: which copy of a Sim\'s level / room is stale on a no-goal plan, and the last build edit near it)',
  watchdogfailcap: 'PR #584: third route-failing reset refused, pure rule H4Core.WdFailCapRefuses with h4core selftest rows; no forced repro yet',
  watchdogocean: 'PR #584: idle-watchdog ocean-loop skip, judged by Isla Paradiso job counts of [46] resets (13/12/18 before, 0-2 after, local build); no forced repro yet',
  modsubclass: 'needs a third-party mod subclass (NRaas Woohooer EnterRelaxingEx, Shooless UseToiletEx) that no test set installs; offline self-check tools/selftest/modsubclass (docs/948 §2)',
  sandboxtns: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  travelcarnew: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  boatexitbusy: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  sitonsimseat: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  snowcatchnosm: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  careerbeeper: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  chessstage: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  wildstuck: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  wildstucklog: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  petfloor: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  petfloorhh: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  petfloorlog: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  petlock: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  petlockhh: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  petlocklog: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  fakemetaseen: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  fakemetabackoff: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  placeholderunseen: 'exempt in the v0.3.4 RC: the repro that turns it on is not in the RC (not imported), judged by the in-game check of its PR and default-off state',
  autqueuehh: 'built 2026-12-04, default off: order of EA\'s autonomy queue (docs/983), household A/B s2140 queued; rule AutQueueCore in tools/selftest/autqueue',
  autqueuelog: 'census only (autonomy queue wait per kind, docs/983): no repro, read by AutQueueCheck',
  safespotradius: 'docs/960 §4.5: perf, SafeSpot\'s placement searches bounded to kSafeSpotRadius m (unbounded failures scan the whole lot); judged by storm off/on (census max ms, hitches), no forced repro',
  safespotnonestop: 'docs/960 §4.1: exact speedup (a failed fresh SafeSpot search is not repeated from the same start); judged by the s1401 storm off/on (census ms + hitches), no forced repro',
  watchdogactors: 'docs/960 §4.2: perf, the stuck watchdog reads LotManager.Actors instead of a world query; judged by the s1401 storm off/on, no forced repro',
  horseshoeactors: 'docs/960 §4.3: perf, horseshoesolo finds courts from the Sims\' interactions instead of a world query; judged by the s1401 storm off/on, no forced repro',
  paparazziradius: 'docs/960 §4.6: perf + futile re-route loop, the paparazzo spot search stops at the 10 m refollow range; judged by a celebrity storm off/on, not run yet',
  firesvcnull: 'built from code (docs/2367): needs a repoman or burglar inside FireSource+ReactToFire.DoHumanReactions whose service situation ends (timeout CleanUp) during the reaction; the agent cannot end a live service situation at that point of a running reaction without faking the situation\'s end. Judged by tools/selftest/firepool; normal play: firesvcnull_throw_avoided [12790] counts on, firesvcnull_would [16351] off, firepool_errors [12794] stays 0 (repro-1221)',
  reporeschedfire: 'built from code (docs/2367): needs a real repoman visit (RepomanSituation from EA\'s bill-overdue path, with a repoman service Sim) rescheduled by a fire (mbRescheduledVisit) that re-enters RepoWithRegularRouting while the fire burns; start_room_fire makes the fire, but the agent has no step that makes EA schedule and reschedule a repo visit, and reflect_call on a swapped method may be refused (invalid target), so the state is not built from JSON steps. Judged by tools/selftest/firepool; normal play: reporeschedfire_left [12791] on, reporeschedfire_would [12792] off, firepool_errors 0 (repro-1221)',
  poolstraypet: 'built from code (docs/2367): needs a stray pet (no LotHome) swimming in motive distress in a pool where both of EA\'s place searches in GetOutOfPool.Run fail; spawn steps make stray pets, but the agent has no step that puts a pet into a pool swim nor one that makes both place searches fail (that needs a pool walled in on every side). Judged by tools/selftest/firepool; normal play: poolstraypet_rescued [12793] on, poolstraypet_would [16352] off, firepool_errors 0 (repro-1221)',
  carpetfailmemo: 'docs/960 §4.4: perf, a pet\'s repeated failing carpet search (32 of 32 failed in s1401 arm a) is answered from a 10 sim-minute memo; judged by a storm off/on, no forced repro',
  carpetfailmemohh: 'household gate of carpetfailmemo (docs/960 §4.4), same storm off/on',
  hotcallcensus: DIAG + ' (read-only caller census of World_FindGoodLocation / Query_GetObjects, docs/960; swaps only with tuning kHotCallCensus; judged by a storm run, it changes no answer)',
  wwagonexit: 'docs/964 §3.1: stuck-state watch, rule SituWatchCore.Decide in tools/selftest/situwatch; a forced repro needs a welcome wagon whose visits fail (agent step not built yet), spool job s1820 natural',
  burglarreact: 'docs/964 §3.2: same watch (tools/selftest/situwatch); a forced repro needs a burglar plus a deleted alarm or a reset guard pet (agent step not built yet)',
  timetravelleave: 'docs/964 §3.4: same watch (tools/selftest/situwatch); a forced repro needs a time traveler whose leave is cancelled (agent step not built yet)',
  copbreakleave: 'docs/964 §3.3: same watch (tools/selftest/situwatch); a forced repro needs a teen-party / juice-kegger police call with the teen away (agent step not built yet)',
  elevhold: 'docs/952: pure rule ElevHoldCore.Decide with launch / keep / stretch / exempt controls in tools/selftest/elevhold and ElevHoldCheck run; judged by elevtriplog launches (riders per launch, sim-min in the car) in a Bridgeport storm A/B, no forced repro yet',
  elevholdhh: 'household gate of elevhold (docs/952), same rule and selftest (ElevHoldCore.InScope)',
  bathtwin: 'docs/953: pure rule BathTwinCore.Decide in tools/selftest/bathtwin and BathTwinCheck run; acts only at a standwaitlocked give-up (a two-bathroom house with a shower in use), judged by the bathtwin counters in a household storm, no forced repro yet',
  bathtwinhh: 'household gate of bathtwin (docs/953), same rule and selftest',
  tvdisclisten: 'docs/967 §2: TV home-movie disc listener replaced without a remove; needs two home-movie discs picked on one TV and the first deleted; judged by counter 6420 and the docs/918 invariants scan (dead_listener kEventObjectDisposed); rule TvDropOld in tools/selftest/sibhits',
  tvdisclistenhh: 'household gate of tvdisclisten (docs/967 §2); rule SibHitsCore.Gate in tools/selftest/sibhits',
  fryertarget: 'docs/967 §3: store DeepFryerVegas (two in the world) handles the fritter event of another fryer; store content not in the repro saves; judged by counter 6423; rule FryerSkip in tools/selftest/sibhits',
  fryertargethh: 'household gate of fryertarget (docs/967 §3); rule SibHitsCore.Gate in tools/selftest/sibhits',
  weatherstonestuck: 'docs/967 §5: weather stone stuck after a summon when a second forced weather request replaces the pending one; needs a Supernatural stone, a summon and a weather machine request before the weather changes; judged by counter 6427; rule WsStuck in tools/selftest/sibhits',
  weatherstonestuckhh: 'household gate of weatherstonestuck (docs/967 §5); rule SibHitsCore.WsAct in tools/selftest/sibhits',
  fertilitybuff: 'docs/967 §6: store massage table high-fertility buff state on the shared Buff object; store content not in the repro saves; judged by counters 6430-6431; rules FbGrant / FbRemove in tools/selftest/sibhits',
  fertilitybuffhh: 'former household gate of fertilitybuff, not read since 2026-12-20 (docs/967 §6.1: household, selected and unknown-scope Sims keep EA\'s body, IsPlayerSim); checked in tools/selftest/sibhits (sibhitssrc)',
  lineswitchaio: 'docs/967 §4: lineswitch for Into the Future all-in-one bathroom / sonic shower lines; needs two of them on one lot and a line; judged by counters 6426 and 4615 (lineswitch switched) in a spool job; rules SwitchFor / TrackFuture in tools/selftest/sibhits',
  fglcensus: DIAG + ' (docs/931: FindGoodLocationNearby / PlaceAtGoodLocation caller census, read in a storm)',
  fglnmemo: 'docs/931: perf, a repeated FindGoodLocationNearby from the same start tile is answered from a verified spot or a 10 sim-minute failure memo; judged by a storm off/on with fglcensus, no forced repro',
  fglnmemohh: 'household gate of fglnmemo (docs/931), same storm off/on; rule FglFamilyCore.Answer in tools/selftest/fglfamily',
  fglnadjroom: 'docs/931: EA bug, the adjoining-rooms stage of FindGoodLocationNearby uses the placed object room (-1 for a new jig); judged by the storm off/on counters (runs / found), rule FglFamilyCore.AdjFix in tools/selftest/fglfamily',
  fglnsaneany: 'docs/931: relaxed-but-sane fallback, a routable lot spot before EA\'s constraint-free anywhere stage of FindGoodLocationNearby; judged by a storm off/on with fglcensus (runs / found), no forced repro',
  fglnsaneanyhh: 'household gate of fglnsaneany (docs/931), same storm off/on',
  fglsocialmid: 'docs/931: outdoor two-person social jig searched from the Sims\' midpoint (step 1 rescue, before the mailbox); judged by a storm off/on with fglcensus (step runs / midpoint kept), no forced repro',
  fglsocialmidhh: 'household gate of fglsocialmid (docs/931), same storm off/on',
  fglropfloor: 'docs/931: outdoor-only PlaceObjectOnLot (Play Catch jig) starts on floor 0; judged by the POOL census rows and start-level counters off/on, no forced repro',
  fglropfloorhh: 'household gate of fglropfloor (docs/931), same storm off/on',
  fglnadjroomhh: 'household gate of fglnadjroom (docs/931), same storm off/on',
  doorbumpdedup: 'docs/997: exact (a bump is skipped only when the greeted state, membership or role set did not move); pure rule NpcPopCore.Bump / GreetChanged in tools/selftest/npcpop; judged by counters 6800-6806 (skipped vs kept) and door memo x / replanmemo clears in natural play',
  sendhomenull: 'docs/997: crash guard for a null SimDescription.Instantiate in SendSimHome; the engine refusal cannot be forced from the agent; pure rule in tools/selftest/npcpop, npcpopcensus counts null instantiations (6827)',
  sendhomenullhh: 'household gate of sendhomenull (docs/997), same rule and selftest',
  npcpopcensus: DIAG,
  instnullguard: 'docs/997 §5: crash guard after a null SimDescription.Instantiate (engine refusal, cannot be forced from the agent); pure rule NpcPopCore.InstNullGuard in tools/selftest/npcpop, counters 6880-6884 and npcpopcensus 6827',
  servicesloopguard: 'docs/997 §6 (#905 taskloopguard family): needs a throwing Service.Simulate; pure rule NpcPopCore.ServicesLoopSleep in tools/selftest/npcpop, counters 6834 / 6835 and its log line',
  servicerobotnull: 'docs/997 §6: needs an invalid servobot uniform (EP11) or no NPC household; pure rule NpcPopCore.RobotNullRoot in tools/selftest/npcpop, counters 6836 / 6837',
  portalbeamgone: 'docs/982: a Sim reset during the walk to an ancient portal (Al Simhara tombs); no forced repro step yet (needs a reset at that moment). Rule Sib1205Core.Acts in tools/selftest/sib1205; spool job sib-portalbeam queued',
  waterjumpgone: 'docs/982: a Sim reset while drinking at a water jump; no forced repro step yet. Rule Sib1205Core.Acts in tools/selftest/sib1205',
  watchfirefail: 'docs/982: WatchFire cancelled during its walk; no forced fire repro step yet. Rule Sib1205Core.WfRemove in tools/selftest/sib1205',
  emptypick2hh: 'household gate of emptypick2 (docs/957); rule EmptyPick2Core.Acts in tools/selftest/emptypick2',
  oldsibhh: 'household gate of gnomegrabwalk / snoopleak (docs/986); rule OldSib1205Core.Acts in tools/selftest/oldsib1205',
  alarmteardown2: 'docs/907: a meta rabbit-hole visit ended early / a Sim reset while playing in a sprinkler; no forced repro step yet. Rules AlarmSib1205Core.Acts / Stray in tools/selftest/alarmsib1205',
  alarmteardown2hh: 'household gate of alarmteardown2 (docs/907); rule AlarmSib1205Core.Acts in tools/selftest/alarmsib1205',
  beehivealarm: 'docs/907: a beehive filled then harvested; no forced repro step yet. Rule AlarmSib1205Core.Rearmed in tools/selftest/alarmsib1205',
  disposebase3: 'docs/907: deleting a pinball machine or basketball arcade; as disposebase / disposebase2, no forced repro step yet. Harness check AlarmSib1205Check disposebase3 run',
  sibstalehh: 'household gate of portalbeamgone / waterjumpgone / watchfirefail (docs/982); rule Sib1205Core.Acts in tools/selftest/sib1205',
  linestale: 'storm proof (docs/686 §29): a stale line head needs another action to cut in front of the turn-taking one or end it without RemoveFromQueue; judged by storm replays with linestalelog, no forced repro yet',
  linestalehh: 'storm proof (docs/686 §29), as linestale: household heads of the same storms',
  linestalelog: 'log only (one linestale: line per stale head, docs/686 §29); on in the linestale storm replays',
  watchdogfailcap: 'PR #584: third route-failing reset refused, pure rule H4Core.WdFailCapRefuses with h4core selftest rows; no forced repro yet',
  watchdogocean: 'PR #584: idle-watchdog ocean-loop skip, judged by Isla Paradiso job counts of [46] resets (13/12/18 before, 0-2 after, local build); no forced repro yet',
  rhimportcache: 'load-time cache during the world-file character import (docs/130): measured by new-game load A/B on Sims University, not a forced live-mode repro',
  rhimportcacheverify: DIAG,
  outfitwaitsavedcache: 'contributor: default off, cost only (docs/909): the same tasks end as outfitwaitsaved, found without the hourly table walk; queue perf-hourly-1205 (natural play, verify arm); forced repro pending (a saved Magic Mirror makeover wait)',
  outfitwaitsavedcacheverify: 'diagnostic (docs/909): the cached pass also walks and judges the tasks outside its set (docs/909 §8), queue perf-hourly-1205b; nothing to force',
  hourlyspread: 'contributor: default off, cost only (docs/909): the same hourly passes in the same order, one a tick; queue perf-hourly-1205 (natural play); nothing to force',
  partnerpullidle: 'contributor: default off, cost only (docs/909): partnerpull looks every second fire while no wait is open; queue perf-hourly-1205 (natural play); forced repro pending with partnerpull (docs/686 §21)',
  taxiwarm: 'load-time top-up of the taxi driver pool (docs/910): measured by route-storm spool A/B (s1520-s1522, driver build counters 5884-5888), not a forced live-mode repro',
  shorememo: 'docs/910: natural fishing shoreline asks in route-storm spool A/B (s1520-s1522), verify arm compares every kept answer; no forced fishing repro yet',
  shorememoverify: DIAG,
  servicechurnlog: DIAG,
  servicewarm: 'load-time top-up of the service NPC pools (docs/910 §7): measured by new-game load A/B (counters 5900-5908), not a forced live-mode repro',
  lanewaitspot: 'docs/686 §49: stair_trial A/B s716 (docs/871 cases, agent step on post/stairstack-1128, not on main yet); a forced repro needs that step',
  basementgreethh: 'household gate of basementgreet (docs/748): same BgAfter path, only the switch name differs (IsPlayerSim); repro basement-greet drives basementgreet with an NPC, rule BasementSweepCore.DecideGreet in tools/selftest/basementsweep',
  celebwaitreacthh: 'household scope of celebwaitreact (docs/701): the same rule (CelebrityFansCore.WaitStale, tools/selftest/celebrityfans) behind HhSharedCore.Scope; repro celebrity-wait-stale covers the NPC arm',
  celebimpresshh: 'household scope of celebimpress (docs/701 2.3): the same rule (CelebrityFansCore.ImpressScope, tools/selftest/celebrityfans), needs celebimpress on; repro celebrity-impress-seated covers the NPC arm',
  autographfanhh: 'household scope of autographfan (docs/701): the same rule (CelebrityFansCore.AskTest / FollowEnds, tools/selftest/celebrityfans) behind HhSharedCore.Scope; repro autograph-fan-test covers the NPC arm',
  lanewaitspothh: 'household gate of lanewaitspot (docs/686 §49), same stair_trial A/B; rule LaneWaitSpotCore.Decide in tools/selftest/lanewaitspot',
  unloaddesim: 'docs/370 §42: judged by queue clouded-desim-gapf-1205 (repros clouded-desim-bp/ip, needs ts3native [Clouded] Born=1 + reflect_call desimhome), not armed until the §42.1 gaps close',
  cloudedcatchup: 'docs/370 §54: judged by queue clouded-catchup-1205 (repro clouded-catchup-sv: control vs paged-in state lines, needs ts3native [Clouded] Born=1 + reflect_call catchuppick/catchuppage/catchupstate), not armed',
  cloudedborn: 'docs/370 P2: judged by queue clouded-p2-1204 (born load, fill, save mid-fill, vacant move-in via reflect_call Ts3Fixes.Fixes.CloudedBornCheck npcpick); inert without ts3native [Clouded] Born=1',
  cloudedrecloud: 'docs/370 §36 RC1b: judged by queue recloud-rc1-1204 (repro recloud-sv: re-cloud 2 lots, page in census=equal, save pages the changed one in, reload census equal); harness ops only, inert without the ts3native re-cloud calls; RC1c exact rule (§36.10): queue recloud-rc1c-1204, repro recloud-sv-move (moved object kept through save and reload)',
  cloudedcensus: DIAG + ' (docs/370 P1: must-load census lines at world load, changes nothing; set on at startup by the census package variant, queue clouded-census-1204)',
  ladderkeep: 'docs/992: built from code + logs (37 of 147 ladder uses stopped in the approach and walked it again), not yet run in game; needs a second Sim moving at the ladder foot during the approach (spool job s2230-ladderkeep); rule LadderKeepCore in tools/selftest/ladderkeep',
  ladderkeephh: 'household gate of ladderkeep (docs/992), same rule and selftest',
  spiralkeep: 'docs/992: ladderkeep for spiral stairs, same code path; 1 of 36 spiral uses in the logs; not yet run in game; rule LadderKeepCore in tools/selftest/ladderkeep',
  spiralkeephh: 'household gate of spiralkeep (docs/992), same rule and selftest',
  spotwaitattr: DIAG + ' (log and counters only, docs/641: slow lot-edge check waits split frame-bound / job-bound; read in natural play with ufplansplit)',
  gohomespot2: 'docs/802 (Dalexlol PR 481): second SafeSpot search for the GoHome shortcut, judged by his Sunset Valley and Bridgeport GoHome runs gm4 vs gm6; no forced repro',
  petidletrace: DIAG + ' (one log line per pet idle pick, docs/891 §7; swap installed only with kPetIdleTrace True at load; read in play with tools/pet-idle-clips.ts; the fix it found has repro pet-idle-version)',
  seatsnaphh: 'household snap gate of seatsnap (docs/686 §47): pure rule DoorSeatCore.HhSnapOk with the four visibility combinations in tools/selftest/doorseat; the forced seat repro doorseat-force is exempt above',
  unseenfbgohere: 'docs/328 §7.5 (2026-11-23): natural-play switch, no forced GoHere visit repro; judged by compat-switchon-1122g-1123 bp-gohere-ab (--ab unseenfbgohere, eligibility log line)',
  standwaitsocial: 'storm proof (docs/686 §30): the Bridgeport computer-chair receiver of storms s543a / s545a / s549a (seed 152), judged by storm replays with standwaitlog; no forced repro yet',
  standwaitsocialhh: 'storm proof (docs/686 §30), as standwaitsocial: the household receivers of the same storms',
  standwaitnodest: 'built 2026-12-04 from code + logs, not yet run in game (docs/955 §2): judged by standwaitlog lines (no destination: N failed people-free passes) in natural runs; rule in tools/selftest/standwaitnodest',
  standwaitnodesthh: 'household gate of standwaitnodest (docs/955 §2), same hook and rule',
  spiralshare: 'no forced repro yet: judged by the route storms of docs/686 §8.7 (spiral stair waits of 7-12 sim-min gone); its hooks are the ones sharelanes-check reads',
  spiralsharehh: 'as spiralshare (household scope of the same hooks)',
  lanewaitlog: 'log only (one lanewait: line per wait for a portal lane, docs/686 §8): on in both arms of the route storms of docs/686 §8.7 (storm runner, not a repro)',
  makebedbothlog: 'log only (one makebedboth: line per case, docs/686 §13): the forced repro makebedboth-force reads the counters and the check, not this log (results in docs/686 §13.5)',
  queuewake: 'built 2026-11-24, default off: forced repro pending (docs/686 §23)',
  queuewakelog: 'log only (queuewake lines, docs/686 §23): forced repro pending',
  partnerpull: 'built 2026-11-24, default off: forced repro pending (docs/686 §21)',
  partnerpullhh: 'contributor: default off, household variant of partnerpull (same code path, the household gate lifted; docs/686 §21): forced repro pending',
  partnerpulllog: 'log only (partnerpull lines, docs/686 §21): forced repro pending',
  npcstallendlog: 'log only (docs/719 §9): npcstallend cancel step log, no gameplay change; NpcLoopExitCore rules in tools/selftest/npcloopexit; soak pair nle1211off/on reads it',
  posturecastguardhh: 'household scope of posturecastguard (docs/719), same hook and rule (NpcLoopExitCore.Scope, tools/selftest/npcloopexit); posturecastguard-force covers the NPC scope',
  slotretry: 'storm A/B only (docs/686 §24.4, s534/s535): a failed slot-list or part route has no forced trigger yet; judged by counters 4602-4609',
  slotretrylog: 'log only for slotretry (docs/686 §24): one line per case',
  unseenoutfitdefer: 'speed change with no bug to trigger (issue #451, docs/586): counters 2570-2588 per game, natural-play compositor and frame times on 4 worlds; the next test is the in-load --ab unseenoutfitdefer on BP',
  cutonwait: 'no forced repro yet: the waits need many townies routing behind each other (DiscDrain, event-9 flush, +0x918); judged by the native selftest (11b, jobyield step 5) and the Isla Paradiso in-load --ab cutonwait pairs, both orders (docs/850 §4)',
  yieldbodies: 'exact speedup, no hitch to repro (docs/537 §36): [MonoJit] YieldBodies compiles the straight stretches of five yielding methods, every call / ret / Sleep is EA\'s handler; judged by the native selftest, the count queue jit-yieldbodies-correct-1118 (ybrow lines, jitYbYieldExits, reload) and the in-load A/B jit-yieldbodies-time-1118',
  boundcall: 'exact speedup, no hitch to repro (docs/537 §22): the same EA String bodies run, judged by the native selftest, the monohost corpus + c3g replays (MONOHOST_JITBIND=1 MONOHOST_JITBOUNDCALL=3, 0 differ) and boundcall.json (BP/IP correctness, --ab boundcall timing)',
  equalsfast: 'exact speedup, no hitch to repro (docs/258 option C): judged by the native selftest and the monohost exactness corpus (MONOHOST_EQFAST=1, 0 mismatches) and the BP/IP --ab equalsfast timing pair (queues/equalsfast-1112.json)',
  bathroomwait: 'storm proof (#741, 2026-11-24 A/B on the other PC: 79 waits); with facilityplan on it is the planner\'s "go when one frees" step (docs/686 §36.7); no forced repro yet',
  privacyroom: 'EA bug fix (#741): judged by the 11-24 A/B runs\' privacyroom: lines; no forced repro yet',
  fridgeline: 'his harness repro fridge-line-full (#738, his local tree): off 16 balloons in 3 jobs, on 1 (a HigherPriorityNext one left to EA)',
  fridgelinehh: 'as fridgeline (#738), household and selected Sims',
  fridgelinefill: 'stage 2 of fridgeline (#738), judged in the same runs',
  doorfast: 'native [DoorFast] Mode=2 answer switch (dfAnswer, docs/269), next version, exact answers judged by its own shadow compare and 1-in-16 self-check in both arms (dfMisA .. dfMisG must stay 0, dfFail 0; runs df1-df3 and ds3: 0 mismatches); no forced repro yet (docs/269 §8: gain not proven)',
  buyiconleak: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  casrowleak: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  compositorleak: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  genealogycycle: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  spouseunlink: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  relremovesafe: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  familyinvghost: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  sellcursorleak: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  attractionalarm: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  uncleguard: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  mooddrift: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  dnpdisposelistener: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  seasondup: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  dreamrootorphan: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  blogorphan: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  dnpupdateguard: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  buycellrecycle: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  buyclearrecycle: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  buygridsweep: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  moodpending: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  filtergridleak: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  compositorghost: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  caspuckevents: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  famcursorleak: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  casexitsweep: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  seasonlistener: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  casfiltergrid: '2026-11-11 leak fixes (docs/545 §1): off/on in one session by ts3agent phase runs (switch on mid-session via patches, leak_census counters before/after); no harness queue repro yet',
  unseenanim: 'native [UnseenAnim] (UnseenAnim.Mode=1 ini or --ab unseenanim), not a fixesOn name: correctness by the unseen-anim-ab.json bp-ua-snapback job (repro unseen-snapback, ini on) and the stuck pair, gain by its in-load A/Bs (docs/144 §3.4)',
  unseenrm: 'native [UnseenRootMotion] Shortlist=1 Mode=1 (--ab unseenrm, rmMode), not a fixesOn name: correctness by unseen-root-motion.json bp-urm-snapback (repro unseen-snapback) and bp-urm-stuck-on, gain by its in-load A/Bs on rmWalkUs / aaPassUs (docs/228)',
  unseenobj: 'native [UnseenAnim] Objects=1 (--ab unseenobj, aoMode), not a fixesOn name: correctness by unseen-anim-objects.json bp-uao-snapback (repro unseen-snapback, objects in use keep animating) and bp-uao-stuck-on, gain by its in-load A/Bs on aoKindUs/aaUs_2 (docs/144 §3.6)',
  unseentable: 'native [UnseenTable] (UnseenTable.Enabled=1 ini, --ab unseentable), a shared classifier, not a hitch fix: correctness by unseen-table.json bp-utb-check / ip-utb-check (Check=1 mismatch counters, unseen-snapback repro), cost by its in-load A/Bs (docs/227 §6)',
  unseentablettl: 'native [UnseenTable] RefreshTicks arm (--ab unseentablettl, utbTtlMode), a cost knob of the shared classifier: correctness by unseen-table.json bp-utb-ttl-check (Check=1, unseen-snapback repro), cost by bp-utb-ttl-ab (docs/227 §8)',
  unseentablecopy: 'ts3fixes UnseenTable.cs copy path (docs/227 §9), the A/B baseline of the zero-copy Bits(id) reads, default off: correctness by unseen-table.json bp-utb2-check (zero-copy default, repro unseen-snapback; the copy path is the §6 path bp-utb-check tested), cost by bp-utb2-copy-ab (--ab unseentablecopy)',
  unseenghost: 'native [UnseenGhost] ini section (UnseenGhost.Enabled=1), not an ab/fixesOn name: turned on in every unseen-route-relaxed.json / unseen-route-long-ab.json job (docs/202 §3.9.5); acts only for unseenroute holds, which have repros',
  imageshaasync: 'docs/712: AutShadow module content hashes on a ts3native worker (same hashes, later); judged by the stall watch ImageSha lines and counters 8130-8134 in a go-live soak, no forced repro (load-time work, not a gameplay case)',
  autshadowverify: DIAG, autunseencmp: DIAG, ownjobwait: DIAG, gcgrowlog: DIAG, autledger: MONO,
  hhsearchprobe: 'measurement probe (docs/276 §2.3 A, HhSearchProbe.cs): counts household autonomy searches by outcome per Sim, changes no result; run by hhsearch-sv-1116.json, not a fix',
  autt2l0: 'measurement probe (tier-2 L0, AutLocalProbe.cs): times the local phase per actor class, changes no result; run by tier2-local-l0.json, not a fix',
  autt2lcov: 'measurement probe (docs/276 rank 5 piece 1, AutLocalProbe.cs, needs autt2l0): splits local-phase C2 time by the local allow-list, changes no result; run by hhtoo-local-cov-1117.json, not a fix',
  envlistmemo: 'dry probe (docs/274 R1, EnvBcProbes.cs): compares a lot/room list memo with the game env lists, changes no result; run by env-bcast-dry-probe-1116.json, not a fix',
  envlistmemoapply: 'Mono speed, not a hitch fix (docs/274 §9 R1 apply, EnvBcProbes.cs): reuses env lists for unseen NPCs only; correctness by envlistmemo-apply-correct-1118.json (sampled verify, envlistapply_verify_diff 0), timing by envlistmemo-apply-time-1118.json',
  envlistmemoverify: DIAG,
  envlistmemoexact: 'Mono speed, not a hitch fix (docs/274 §11 R1 exact, EnvListExact.cs): the env scan room lists from the memo for every Sim inside the game method, valid by native order print + managed generations; correctness by envlistexact-correct-1118.json (sampled verify, envlistexact_verify_diff 0), timing by envlistexact-time-1118.json',
  envscancost: 'measurement probe (docs/274 §11, EnvListExact.cs): env scan calls and us by scope (household / seen / unseen), changes no result; run by envscancost-measure-1118.json, not a fix',
  bcposdry: 'dry probe (docs/274 R2, EnvBcProbes.cs): compares a per-tick position-table bcast set with the game set, changes no result; run by env-bcast-dry-probe-1116.json, not a fix',
  autofftick: OFFLOAD,
  jit: 'Mono speed, not a hitch fix: no repro makes script calls more frequent than plain play; correctness by jit-verify.json (Mode=2) and the selftest TestMonoJit, timing by jit-ab.json once jit-verify passed (docs/527 §5)',
  mintcall: 'Mono speed, not a hitch fix: no repro makes script calls more frequent than plain play; correctness by mintcall-verify.json (CallPath=2) and the monohost selftests, timing by the plain-play pairs in mintcall-ab.json (docs/139 §8)',
  steerretry: 'transient [SteerRO] fallbacks (a W1-W6 writer holding QL, a tripwire) with no deterministic trigger: measured per site (srrN / srrOk / srrFb / srrFbWaitUs) in the h4-goalvalid natural jobs (--ab watchdogasync,steerretry, docs/250 §8), correctness by the selftest TestSteerRO (retry ok, fallback after 4, State not retried, job ended)',
  ufhostlate: 'diagnostic: [UnseenFallback] HostLate=1 only splits the late-count into host vs work time (docs/202), no behaviour change; checked by the selftest TestUfHostLate (modes 0 and 1)',
  workerwait: 'worker CPU, not a hitch fix: no repro makes the job-start wait more likely than plain play; measured by the off/on plain-play pairs in route-worker-wait.json, correctness by the selftest TestRouteWorkerWait (docs/203 §6)',
  steershadow: SHADOW, lotfdshadow: SHADOW, obstructedshadow: SHADOW, slotenabledshadow: SHADOW, avoidshadow: SHADOW,
  gate0shadow: SHADOW, routetoobjroshadow: SHADOW, placementroshadow: SHADOW, goalvalidroshadow: SHADOW, idlecheckroshadow: SHADOW, idlecheckcshadow: SHADOW,
  routesnapgate: 'dead end for now: P5b ReleaseGates (lends +0x918 to gate reads), with routesnaprel in the P5 path dropped from v0.1.5 and parked (docs/136 §3.8, docs/94 §22.10)',
  spatialcache: 'dead end: kSpatialCache A/B 25.7 vs 27.4 it/s, hitches 5.55 vs 4.75 (2026-10-13 +5% worse), PLAN.md results table',
  stuckcheckbusy: 'dead end: kRoutableCache + kStuckCheckBusy A/B 38.0 vs 44.3 it/s, 0 busy skipped, FAIL (PLAN.md results table); superseded by stuckcheckasync',
  routebudget: 'dead end: [RouteBudget] built 0.4.0, never verified in game ("OFF until verified", ts3native.ini); per-plan caps live on as [RouteAsync] SyncCapMs / PlanDeadlineMs (docs/134, docs/164 §7)',
  fprebuildlock: 'dead end: [FpRebuildLock] "No gain: the same wait, earlier" (ts3native.ini, docs/84 §4.4)',
  asyncreplan: 'dead end: [RouteAsync] Kinds=3 (A10) keyed waits +7.4 ms/s, "Decision: drop" (docs/136 §3.6)',
  locowin: 'dead end: [LocoWindow] no-op, "Decision: drop" (docs/136 §3.7); same field +0x13E8 as h2, which has repros',
  routesnaprel: 'dead end for now: P5b lock lending, part of the P5 snapshot path dropped from v0.1.5 and parked (docs/136 §3.8, docs/94 §22.9)',
  routesnapfree: 'dead end for now: P5c, keyed waits +5.2 BP / +13.8 IP ms/s, "drop from v0.1.5; P5c stays parked" (docs/136 §3.8)',
  cachedreflection: 'dead end: never installs in game ("PersistedClass.Init: already compiled", save matrix 2026-10-20/22, PLAN.md v0.1.4 triage); off as shipped',
  typegrowth: DIAG,
  sqrtheap: 'experiment, not a fix yet: heap policy compared by separate loads (observe vs act, queues/mem-exp.json, docs/199); allocation in natural play drives it, a repro gets added if it becomes a fix',
  gcmarkhelpers: 'GC offload experiment, not a hitch fix: helpers off vs on in one load (queues/gc-markhelpers-time-1118.json, docs/287 §7); natural allocation drives the mark, the GC decides nothing about Sims, correctness in gc-markhelpers-correct-1118.json',
  gcidlegate: 'GC timing experiment, not a hitch fix: on vs off in one load (queues/gc-idle-gate-time-1117.json, docs/281 §8); natural allocation drives it, no Sim decision changes, correctness pairs in gc-idle-gate-correct-1117.json',
  doormirror: 'dead end as built: never run; door answers went through the P5 host-call proxy instead (docs/94 §19.1, docs/116); only comes back with docs/159 H4',
  errortrapsims: DEADSIM, errortraplookup: DEADSIM, errortrapctl: DEADSIM, celebritydeadsim: DEADSIM, seasonsdeadsim: DEADSIM,
  dreamnodedeadsim: DEADSIM, overwatchdeadsim: DEADSIM, casuihandlers: DEADSIM, simrefsdeadsim: DEADSIM,
  outfitwaitsaved: DEADSIM,
  tinyuieventreg: 'opt-in, Dalexlol CAS UI leak stress (#40: the CAS open/close stress runs read its sweep counters)',
  customctlsweep: 'opt-in, Dalexlol CAS UI leak stress (#40: the CAS open/close stress runs read its sweep counters)',
  deadsimcount: 'opt-in diagnostic, read-only counters (#40, PR #332)',
  hudunsub: 'opt-in test, UI memory: leftover HUD model handlers, class census A/B over live-mode entries (#40)',
  deadsimhollow: 'opt-in test, Dalexlol hold_sims A/B (#40, PR #332, al365 off vs al366 on)',
  dnpsubjectcache: 'opt-in test, four 30-minute stress runs with it on cleared 10 of 634, 7 of 658, 17 of 660 and 3 of 656 table entries, all passed (#40)',
  mapviewkeep: 'opt-in test, Dalexlol map view A/B in one load (#40, run mv4: 40 switches per arm)',
  exitcbsweep: 'opt-in test, vehicle route delegate sweep (leak-fixes-1111): check Sim.OnExitReasonsAdded list length per Sim before and after',
  dnppetkeys: 'opt-in test, DnP removal table sweep (leak-fixes-1111): mPotentialRemovalNodes pet nodes, one A/B',
  dnpobjkeys: 'opt-in test, DnP removal table sweep (leak-fixes-1111): mPotentialRemovalNodes destroyed-object keys, one A/B',
  // 2026-11-14 sim-cycle work (docs/546): measured in ts3agent phase soaks, not harness queues
  joyridecostume: 'hitch fix measured by ts3agent aut_census (docs/546 §4): longest GoForJoyride test 618/623 ms off (phase-20261113-2212/-2229), all under ~2 ms on (phase-20261113-2254, 45 tests answered, 0 errors); once per child per save, so no cheap repeatable repro (a fresh child with no ChildImagination outfit is needed each arm)',
  etderefdiag: 'log only, changes nothing (docs/552 §11): names who holds each destroyed object NRaas ErrorTrap cleans up at load; its etderef: lines are the result of any Bridgeport new-game load',
  alarmkilllog: 'log only, changes nothing (docs/546 §7): names a repeating alarm EA removed after its callback threw; nothing to repro but a throwing alarm, and its line is the result',
  petstartleskip: 'no repro yet (docs/656 §4.4, §8.1): needs an NPC pet startled next to a door locked for NPC pets; the case is natural (Bridgeport / Isla Paradiso / Twinbrook sweeps) but no agent step builds it; its petstartleskip: lines and slots 4620-4621 are the measure',
  windowreachmemohh: 'household gate of windowreachmemo (docs/714): same WrmHook path, only the switch read differs (IsPlayerSim); rule in tools/selftest/reachmemo',
  windowreachmemohh: 'household gate of windowreachmemo (docs/714): same WrmHook path, only the switch read differs (IsPlayerSim); rule in tools/selftest/reachmemo',
  portalask: 'no repro yet (docs/987 §2): needs a lot with spiral stairs and an NPC toddler upstairs, or a secret bookcase and a visitor; EA bug fix from the decompiled code, judged by slots 6660-6665',
  portalaskhh: 'no repro yet (docs/987 §2): household variant of portalask (a household toddler upstairs with spiral stairs only); judged by slots 6660-6665',
  portalasklog: DIAG,
  boxstallwait: 'no repro yet (docs/987 §5): needs a horse in a box stall (Appaloosa Plains) whose Enter / Exit waits behind a long interaction, or a horse removed mid-wait; EA bug fix from the decompiled code, judged by slots 6666-6671',
  boxstallwaithh: 'no repro yet (docs/987 §5): household variant of boxstallwait (the player putting their own horse in); judged by slots 6666-6671',
  wildlotskip: 'no repro yet (docs/656 §8.3): needs a wild horse herd or raccoon whose GoToLot lot refuses it (Twinbrook, Appaloosa Plains); natural only, no agent step builds it; its wildlotskip: lines and slots 4626-4630 are the measure',
  failreplanboat: 'no forced repro yet (docs/851 §8): needs an NPC stranded in a boat away from the camera whose Sim route fails through SimRoutingComponent.DoRoute; boat_nopath_repro seats its riders next to the selected Sim (seen, so kept) and plans without DoRoute. Judged by storm counters failreplanboat_* (would / off) and the route candidate split lines (docs/670 §28)',
  unseenboatland: 'no forced repro yet (docs/687): natural Isla Paradiso night traffic (townie boat trips inside one land component); judged by slots 4642-4650 and the unseenboatland: land lines, as in s99',
  unseenboatgenboat: 'no forced repro yet (docs/851 §7): natural Isla Paradiso boat traffic after NPCs got a generated boat; judged by slot 4640 against the unseenboat owned-boat refusals (844), as in phase-20261119-1837',
  unseenboatwide: 'no forced repro yet (docs/248 §12): natural Isla Paradiso traffic; judged by slots 4181-4195 and the unseenboat refusal counters 840-849 in an off / on pair',
  barorderlog: 'log only, changes nothing (docs/578 §1, BarOrderLog.cs): times the bar customer side of a bartender conversation; its barorder: lines in a soak with a bartender are the result',
  socialreplanlog: 'log only, changes nothing (docs/577 §2, SocialReplanLog.cs): names the route builder, ignore list and positions when a social receiver replans against its own partner; its socialreplan: lines in a household social soak are the result',
  synctime: 'test switch, logging only, hooks only with kHitchCauseHooks (docs/546 §9, SyncWaitLog.cs): the measuring tool of socialfinish / socialreceivefail, not a fix',
  socialfinish: 'measured off/on in ts3agent social phase soaks (docs/546 §9): off 9 of 9 ShowVideos waits stood 5.3 min (phase-20261114-0401), on every logged wait ended after 0.5 min, 2310 = 16 signalled, 0 errors (phase-20261114-0430); no forced repro of one of the six masters yet',
  socialreceivefail: 'measured off/on in ts3agent social phase soaks (docs/546 §9): off 5 initiators on a parked receiver ran to the 30 min giveup (phase-20261114-1011), on 37 waits ended at once, 0 of the parked case left, 0 errors (phase-20261114-1113); the receive failure has no deterministic trigger',
  simfestkeep: 'EA bug fix from the decompiled code (docs/546 §11), not yet run: no harness check exists yet (a SimFest needs a ShowStage, an emcee and a winner pulled from the audience); add a SimFestKeepCheck and a repro before turning it on',
  errortrapspreaddiag: 'test-only diagnostic (counters 1941-1942, docs/51 §645): no behaviour change; set by save-reload.ts --fixes-on in jit-lrv-correct-1129 bp-lrv-on-m1-reload',
  unigradkeep: 'EA bug fix from the decompiled code (docs/546 §12), not yet run: needs a University world (Annex), a Sim with a completed degree whose rewards were not granted and the 12:00 ceremony; no check yet, verify in a University save before turning it on',
  bsrefund: 'EA bug fix from the decompiled code (docs/546 §12), not yet run: the pickup needs an enrolment (modal dialog), a night and an NPC car whose drive fails; no forced trigger yet, verify the refund (2351) in a play run before turning it on',
  doorseat: 'the forced repro doorseat-force (docs/686 §39, s682: off 26/36 seated, on 36/36) needs the build_layout doors list of the combo branch (feat/taskserve-1117); exempt here until that lands upstream',
  doorseathh: 'the forced repro doorseat-force (docs/686 §39, s682: off 26/36 seated, on 36/36) needs the build_layout doors list of the combo branch (feat/taskserve-1117); exempt here until that lands upstream',
  seatreach: 'the forced repro doorseat-force (docs/686 §39, s682: off 26/36 seated, on 36/36) needs the build_layout doors list of the combo branch (feat/taskserve-1117); exempt here until that lands upstream',
  seatreachhh: 'the forced repro doorseat-force (docs/686 §39, s682: off 26/36 seated, on 36/36) needs the build_layout doors list of the combo branch (feat/taskserve-1117); exempt here until that lands upstream',
  seatsnap: 'the forced repro doorseat-force (docs/686 §39, s682: off 26/36 seated, on 36/36) needs the build_layout doors list of the combo branch (feat/taskserve-1117); exempt here until that lands upstream',
  // 2026-11-17: these were missing from the agent's names list (so no repro could set them); exempt until a repro lands
  asyncroute: 'async route plans, on since docs/18 (ts3native [RouteAsync]): judged by every timing/correctness job, which runs it on by default; no forced repro',
  autt2local: 'docs/276 rank 5 piece 2: HouseholdToo local exact path (AutShadowLocalCore.cs), nothing reads it before piece 3; needs [Experimental] HouseholdToo=1',
  eventcost: DIAG + ' (docs/545 §5, EventTracker.ProcessEvent timing; ts3agent event_cost turns it on)',
  gm6trace: DIAG + ' (AutShadow.cs IL trace of bad methods)',
  plantroofshelter: 'Dalexlol #740: ON 2026-11-27 on his in-game ABBA (plant-shelter-fix, Sunset Valley, forced frost), his repro is in his harness tree, not in this repo; add it when he sends it',
  safespotdedupe: 'Dalexlol #511: ON 2026-11-20 on his 17-job soak counters (5,854 repeats stopped), a search shortcut for unseen townies, no forced repro',
  rabbitholedirect: 'Dalexlol #507: ON 2026-11-20 on his 17-job soak counters (entered 7,667), unseen townies only, no forced repro',
  rhoutside: 'Dalexlol #507: ON 2026-11-20 on his 17-job soak counters (placed 2,700), unseen townies only, no forced repro',
  unseenlanesnap: 'Dalexlol #509: ON 2026-11-20 on his 17-job soak counters (snapped 3,974), unseen townies only, no forced repro',
  unseenlegsnap: 'Dalexlol #509: ON 2026-11-20 on his 17-job soak counters (snapped 1,439), unseen townies only, no forced repro',
  stagedarrival: 'Dalexlol #505: stays OFF, his 17-job soak asked 1,137 but placed 0 (every candidate refused), unproven: no forced repro',
  icecreamdirect: 'Dalexlol #505: ON 2026-11-20 on his 17-job soak counters (skipped 1,074), unseen trucks only, no forced repro',
  nearvenue: 'Dalexlol #505: ON 2026-11-20 on his 17-job soak counters (lowered 14,417, raised 7,202), townies only, no forced repro',
  unseenoutfitnospin: 'Dalexlol #513: ON 2026-11-20 on his 17-job soak counters (taken 7,251, set ran at once 0), unseen townies only, no forced repro',
  safespotpool: 'SafeSpot never answers a pool or below-ground outdoor cell (docs/74 §13), on by default: no forced repro yet',
  savedstacks: 'on by default (docs/242): a swapped method keeps its saved Sims at load; judged by save/load correctness jobs, no forced repro',
  spotcheck: 'GoHome / lot-trip teleport with an in-view landing spot walks instead (docs/560 §7), on by default: no forced repro yet',
  tagunseen: 'all-unseen-townie Tag games skip the run routes (docs/60 §3), on by default: no forced repro yet',
  tpdoorrights: 'F1 unseen-teleport lot test by the Sim\'s own door rights (docs/584 §7), on by default: judged by the unseen-fallback jobs, no own repro',
  weddingcleanup: 'EA WeddingCeremony.CleanUp throw guard (counters 1058/1059), on by default: no forced repro yet',
// 2026-11-18 merge of Dalexlol #540 / #559: switches his PRs ship without a forced repro (his checks or natural runs are the evidence)
  autlastsearch: 'Dalexlol #540: log, check or measurement switch, changes no game state; no forced repro',
  callcensus: 'Dalexlol #540: log, check or measurement switch, changes no game state; no forced repro',
  dormantprobe: 'Dalexlol #540: log, check or measurement switch, changes no game state; no forced repro',
  buffbufcheck: 'Dalexlol #540: log, check or measurement switch, changes no game state; no forced repro',
  motivebufcheck: 'Dalexlol #540: log, check or measurement switch, changes no game state; no forced repro',
  stcsocialscheck: 'Dalexlol #540: log, check or measurement switch, changes no game state; no forced repro',
  routableasync: 'Dalexlol #469: ON 2026-11-19 with [RouteAsync] Kinds=2 (soak only); judged by the in-load --ab asyncreplan queue routableasync-ab-1119, no forced repro',
  stcsocials: 'Dalexlol #540: default off, not proven in game yet (routableasync held, #469); no forced repro',
  motivebuf: 'Dalexlol #540: default off, not proven in game yet (routableasync held, #469); no forced repro',
  visitcar: 'Dalexlol docs/584 §1 unseen visit trips: judged by his harness evidence, no forced repro',
  visitwalkfinish: 'Dalexlol docs/584 §1 unseen visit trips: judged by his harness evidence, no forced repro',
  // 2026-11-20 merge of Dalexlol #564: switches without a forced repro (his in-game results or never fired yet)
  boatroutenull: 'Dalexlol #564: default off, never fired yet (Boat.RouteBoatToLandOnWayToPosition false); no forced repro',
  unseenfbnosync: 'Dalexlol (docs/202 §3.10): ON (import 2026-11-20); acts only when ts3native refuses the async START of a marked unseen plan (queue state), which no repro can force; natural-play counters only (unseenfbnosync_asked / _recovered)',
  unseenhouseboatview: 'Dalexlol (docs/202 §3.10): default off; a scope-rule change for townies on foreign houseboats (Isla Paradiso), no bug to force; natural-play counters on 31 IP games (unseenhouseboatview_asked / _changed)',
  safespotplanyield: 'Dalexlol (docs/202 §3.10): ON (import 2026-11-20); a one-tick yield after a SafeSpot verdict plan (sim-thread slice split, not an EA bug); natural-play counters only (safespotplanyield_yields / _given_up)',
  overwatchresetgone: 'Dalexlol #564: default off, never fired yet (destroyed Sim with no proxy in SetObjectToReset); no forced repro',
  motivesnohousehold: 'Dalexlol #564: default off, not testable on his PC (Sim with no household); no forced repro',
  overwatchrelretry: 'Dalexlol #564: ON, one natural hit in his play, retry passed; load-time race, no forced repro',
  // boat trips PR (2026-11-19): townie boat routing, judged by his natural-play counters; no forced repro
  boattrip: 'Dalexlol boat trips PR: ON (import 2026-11-20), townie boat trips (BoatTrip.cs), natural Isla Paradiso play only; no forced repro',
  boatplace: 'Dalexlol boat trips PR: ON (import 2026-11-20), townie boat placement off lot water (BoatPlace.cs), natural play only; no forced repro',
  retryscope: 'Dalexlol boat trips PR: ON (import 2026-11-20), scope answer re-sent for boattrip sync plans (RetryScope.cs), natural play only; no forced repro',
  boatlandstuck: 'Dalexlol boat trips PR: ON (import 2026-11-20), EA GetOutOfBoat.Run stuck-seated fix (BoatLandStuck.cs), natural play only; no forced repro',
  jobyieldroad: 'Dalexlol #473: ON, jobyieldroad family (docs/800), judged by his natural games and soaks; no forced repro',
  jobyieldroadow: 'Dalexlol #473: ON, jobyieldroad family (docs/800), judged by his natural games and soaks; no forced repro',
  jobyieldspawn: 'Dalexlol #473: ON, jobyieldroad family (docs/800), judged by his natural games and soaks; no forced repro',
  jobyieldfp: 'Dalexlol #473: ON, jobyieldroad family (docs/800), judged by his natural games and soaks; no forced repro',
  jobyieldready: 'Dalexlol #473: ON, jobyieldroad family (docs/800), judged by his natural games and soaks; no forced repro',
  // alexvixell35-stack autonomy quality PR (2026-11-18): soak counters, no forced trigger yet
  poolnolane: 'EA bug fix (PoolNoLane.cs): needs a pool whose Inside lane slots are all disabled; no forced trigger yet, judged by soak counters 1348-1350',
  autonomyfailcooldown: 'route-failure cooldown for NPC autonomy (AutonomyFailCooldown.cs): needs an NPC whose route to one object keeps failing; judged by soak counters 1360-1369 and its routefail lines, no forced repro',
  venuepicktime: DIAG + ' (VenuePickTime.cs: venue arrival pick timing, logging only)',
  venuepickfast: 'timing only (VenuePickTime.cs): one yield before each venue arrival motive search of an NPC; judged by venuepicktime in soaks, no forced repro',
  // 2026-11-20 import of Dalexlol #503: natural soak runs are the evidence (counters moved, 0 problems); no forced repro
  visitarrive: 'Dalexlol PR #503: his 11-19 17-job soak, 14,274 arrivals without a route, 0 problems',
  visitonlot: 'Dalexlol PR #503: soak: fired 3x, 0 problems',
  gohomeshell: 'Dalexlol PR #503: soak: 6,286 asks, 2,157 placed; off until LotLevelPastEnd (PR #449) is on',
  // 2026-11-20 import of Dalexlol #499: natural soak runs are the evidence (counters moved, 0 problems); no forced repro
  unseentraffic: 'Dalexlol PR #499: his 11-19 17-job soak, 43,118 teleport legs, 0 problems',
  npccarexit: 'Dalexlol PR #499: soak: 1,691 exit asks, 0 problems',
  // 2026-11-20 import of Dalexlol #490: natural soak runs are the evidence (counters moved, 0 problems); no forced repro
  spawnfix: 'Dalexlol PR #490: his 11-19 17-job soak, 8,357 fan-outs skipped, 0 problems',
  spawnoffworld: 'Dalexlol PR #490: soak: 208 off-world spawns skipped; off (gameplay change)',
  // 2026-11-20 import of Dalexlol #501: natural soak runs are the evidence (counters moved, 0 problems); no forced repro
  festivalhidden: 'Dalexlol PR #501: two Starlight Shores runs, 44 and 40 skips, 0 errors',
  // 2026-11-20 import of Dalexlol #478: natural soak runs are the evidence (counters moved, 0 problems); no forced repro
  bouncermemo: 'Dalexlol PR #478: 7 Bridgeport games 11-18, 71-430 loops skipped, all PASS',
  // contributor PR post/ea-guards-skips-1120: natural-play evidence only, no forced repro
  frontstageowner: 'contributor: ON (import 2026-11-20), fired in natural play (3 games, unowned stage kits); no forced repro',
  careerskillnull: 'contributor: ON (import 2026-11-20), fired in natural play (11 games, skills the game could not add); no forced repro',
  stuckhbskip: 'contributor: ON (import 2026-11-20), fired in natural play (Isla Paradiso houseboats, 28 games); no forced repro',
  turnjigskip: 'Dalexlol: ON, performance skip for unseen townies, fired in natural play (91 games); no forced repro',
  unseenrelax: 'Dalexlol unseen route cost PR: ON (import 2026-11-20), route-cost switch for unseen townies, judged by natural games (no off arm); no forced repro',
  iafailmemo: 'Dalexlol unseen route cost PR: default off (his own advice: until a watchdog A/B), route-cost memo for townies, judged by natural games (no off arm); no forced repro',
  // contributor PR post/fglinbound-1121 (docs/682 §9)
  fglinboundhh: 'contributor: default off, household variant of fglinbound (same code path, the household gate lifted); its repro is fglinbound-check, whose live / live:big compares call the path directly; turned on only after fglinbound shadow runs (docs/682 §9.8 step 3)',
  bridgeguard: 'proven by natural play (3 worlds x 60 min, 0 errors on, 8+2 errors off); bridgeguard-check asserts the three hooks are live and the guard decision, with no off/on steps (PR #828, #814 error 3)',
  cleandefer: 'measured by the household storm A/B of docs/686 §45 (8 Sims, one bathroom); no forced repro: the case needs a toilet line and an autonomous clean at the same time, which the storm gives',
  cleandeferhh: 'measured by the household storm A/B of docs/686 §45 (8 Sims, one bathroom); no forced repro: the case needs a toilet line and an autonomous clean at the same time, which the storm gives',
  cleandeferlog: 'measured by the household storm A/B of docs/686 §45 (8 Sims, one bathroom); no forced repro: the case needs a toilet line and an autonomous clean at the same time, which the storm gives',
  seatclash: 'the forced repros seatclash-force / seatclash-force6 (docs/686 §42) need the forced-repro agent tools (add_platter) of the combo branch (feat/taskserve-1117); exempt here until those land upstream',
  seatclashhh: 'the forced repros seatclash-force / seatclash-force6 (docs/686 §42) need the forced-repro agent tools (add_platter) of the combo branch (feat/taskserve-1117); exempt here until those land upstream',
  seatclashlog: 'the forced repros seatclash-force / seatclash-force6 (docs/686 §42) need the forced-repro agent tools (add_platter) of the combo branch (feat/taskserve-1117); exempt here until those land upstream',
  seatclasharrive: 'the taken-on-arrival part of seatclash (docs/686 §42) is not proven in a forced repro (PR #771); default off, exempt here until it is',
  mopclaim: 'the forced repro mopclaim-force (docs/686 §43) needs the forced-repro agent tools (add_puddle) of the combo branch (feat/taskserve-1117); exempt here until those land upstream',
  mopclaimhh: 'the forced repro mopclaim-force (docs/686 §43) needs the forced-repro agent tools (add_puddle) of the combo branch (feat/taskserve-1117); exempt here until those land upstream',
  mopclaimlog: 'the forced repro mopclaim-force (docs/686 §43) needs the forced-repro agent tools (add_puddle) of the combo branch (feat/taskserve-1117); exempt here until those land upstream',
  familybath: 'measured by the household storm A/B of docs/686 §44 (8 Sims, one bathroom); no forced repro: the case needs a bath in progress and a second Sim with a bladder need, which the storm gives',
  familybathhh: 'measured by the household storm A/B of docs/686 §44 (8 Sims, one bathroom); no forced repro: the case needs a bath in progress and a second Sim with a bladder need, which the storm gives',
  familybathlog: 'measured by the household storm A/B of docs/686 §44 (8 Sims, one bathroom); no forced repro: the case needs a bath in progress and a second Sim with a bladder need, which the storm gives',
  dnpsubjzero: 'measured by the lwishlog off/on A/B at a Sims University new-game start (docs/695); a shadow lookup every 64th answer counts any disagreement ([5312]); no forced repro: every wish check that reads a non-Sim subject exercises it',
  lwishlog: 'diagnostics only (docs/695): one log line per new wish manager with its cost and the SimDescription.Find calls in it; changes no game state, nothing to repro',
  levelpin: 'built from code (player log 1210c, docs/699): the route follower pins a Sim\'s engine level to its path\'s level (TS3W 0xC8A0E0, flag 0x80) and nothing unpins it at the route end; no script call sets a wrong path level, so no forced repro; rule LevelPinCore in tools/selftest/levelpin, judged by levelpin lines and counters 8870-8876 on a Platform / foundation-basement lot',
  levelpinhh: 'household scope of levelpin (same reason; rule in tools/selftest/levelpin)',
  beeperend: 'docs/978: needs a Medical / LawEnforcement Sim of beeper level with a pager call-out that ends while the Sim is outside the work interaction (no agent step forces the beeper alarm yet); EA path read in the decompile; rule BeeperEndCore.End offline in tools/selftest/career2, handles and swaps by BeeperEndCheck',
  beeperendhh: 'household gate of beeperend (docs/978), same rule and check',
  skipworkstale: 'docs/978 section 4: needs a teen leaving a part-time job or school in the 30 sim-minutes after the shift start (no agent step drives the quit yet); rule SkipWorkStaleCore.Fire offline in tools/selftest/career2, handle and swap by SkipWorkStaleCheck',
  medalarmnull: 'docs/979: needs a doctor of emergency level (Ambitions) with a rolled emergency alarm whose description is disposed with no Sim object; EA path is a NullReferenceException read in the decompile; rule MedAlarmNullCore.Remove offline in tools/selftest/career2, census by MedAlarmNullCheck',
  moveapplyguard: 'docs/2022: acts only when EA\'s GameplayMovingModel.Apply throws; the throwing statement is not known and no harness step can inject an exception into EA\'s method. move_active_household reports state threw when the guard caught one; format self-test and swap check by MoveApplyGuardCheck; repro move-apartment-bp runs with it on (no change for a move that works)',
};

// Every ts3fixes switch (a ShortcutOn("x") call or a SwDefault case in mods/ts3fixes/src) must be in the agent's names list,
// or `patches` / profile-world --fixes-on reject it (autt2lcov, 2026-11-17).
export function modSwitches(srcs: string[]): string[] {
  const calls = srcs.flatMap(s => [...s.matchAll(/ShortcutOn\("(\w+)"\)/g)].map(m => m[1]));
  const def = srcs.map(s => s.match(/static bool SwDefault\([\s\S]*?\n {8}\}/)?.[0]).find(Boolean) ?? '';
  if (!def) throw new Error('ts3fixes: no SwDefault(name) switch in Fixes.cs');
  return [...new Set([...calls, ...[...def.matchAll(/case "(\w+)":/g)].map(m => m[1])])];
}

export const fixesNames = (cs: string) => {
  const m = cs.match(/string\[\]\s+names\s*=\s*\{([^}]*)\}/);
  if (!m) throw new Error('PatchHandlers.cs: no `string[] names = { ... }` list');
  return [...m[1].matchAll(/"(\w+)"/g)].map(x => x[1]);
};

const onValue = (v: unknown) => v === '$on' || v === true || (typeof v === 'number' && v !== 0);
// switch names turned on by a patches / native_set step of a repro, or in its switches list
export function coveredByRepros(repros: any[]): Map<string, string[]> {
  const out = new Map<string, string[]>();
  for (const r of repros) {
    const steps = [...(r.steps ?? []), ...(r.loop?.steps ?? [])].filter((s: any) => (s.cmd === 'patches' || s.cmd === 'native_set') && s.args && typeof s.args === 'object');
    const on = steps.flatMap((s: any) => Object.entries(s.args).filter(([, v]) => onValue(v)).map(([k]) => k));
    for (const k of [...(r.switches ?? []), ...on]) out.set(k, [...new Set([...(out.get(k) ?? []), r.id])]);
  }
  return out;
}
export function coveredByFeatures(fr: any): Map<string, string[]> {
  const out = new Map<string, string[]>();
  for (const [id, f] of Object.entries<any>(fr.features ?? {})) if (f.repro?.id) for (const k of [...(f.fixes ?? []), ...(f.native ?? [])]) out.set(k, [...(out.get(k) ?? []), `feature ${f.id ?? id}`]);
  return out;
}
export const placeholders = (r: any) => JSON.stringify([r.steps, r.loop, r.cleanup]).match(/"<[^"<>]+>"/g) ?? [];

export function check(switches: string[], repros: any[], fr: any, queues: unknown[], exempt = EXEMPT): string[] {
  const cov = coveredByRepros(repros), q = fromQueues(queues), queued = q.ids;
  for (const m of [coveredByFeatures(fr), q.cov]) for (const [k, v] of m) cov.set(k, [...(cov.get(k) ?? []), ...v]);
  const errs: string[] = [];
  for (const n of switches) {
    // mutant: ["covered but exempt passes", "if (cov.has(n) && exempt[n])", "if (false)"]
    // mutant: ["uncovered switch passes", "if (!cov.has(n) && !exempt[n])", "if (false)"]
    if (!cov.has(n) && !exempt[n]) errs.push(`${n}: no repro turns it on and no exemption`);
    if (cov.has(n) && exempt[n]) errs.push(`${n}: exempt but covered by ${cov.get(n)!.join(', ')}: drop the exemption`);
  }
  for (const n of Object.keys(exempt)) if (!switches.includes(n)) errs.push(`${n}: exemption for an unknown switch`);
  for (const r of repros) if (queued.has(r.id) && placeholders(r).length) errs.push(`${r.id}: queued repro holds placeholders ${placeholders(r).join(' ')}`);
  return errs;
}

// queue jobs: every object with repro / repros names those repro ids; its ab / fixesOn (comma lists) turn switches on for them
export function fromQueues(queues: unknown[]): { ids: Set<string>; cov: Map<string, string[]> } {
  const ids = new Set<string>(), cov = new Map<string, string[]>();
  const walk = (o: any): void => {
    if (Array.isArray(o)) return o.forEach(walk);
    if (!o || typeof o !== 'object') return;
    const rs = [o.repro, ...(Array.isArray(o.repros) ? o.repros : [])].filter((x): x is string => typeof x === 'string');
    rs.forEach(r => ids.add(r));
    if (rs.length) for (const k of ['ab', 'fixesOn']) if (typeof o[k] === 'string')
      for (const n of o[k].split(',').map((s: string) => s.trim())) cov.set(n, [...new Set([...(cov.get(n) ?? []), ...rs.map(r => `queue ${r}`)])]);
    Object.values(o).forEach(walk);
  };
  queues.forEach(walk);
  return { ids, cov };
}
const readQueues = () => { const dir = join(ROOT, 'tools', 'harness', 'queues'); return readdirSync(dir).filter(f => f.endsWith('.json')).map(f => JSON.parse(readFileSync(join(dir, f), 'utf8'))); };

function repoCheck() {
  const fixes = fixesNames(read('mods/ts3agent/src/plugin/Handlers/PatchHandlers.cs'));
  const native = [...new Set([...nativeNames, ...Object.keys(counterSwitches)])];
  const switches = [...new Set([...fixes, ...native])];
  const errs = check(switches, JSON.parse(read('tools/harness/repros.json')), JSON.parse(read('tools/harness/feature-repros.json')), readQueues());
  const srcDir = 'mods/ts3fixes/src';
  for (const n of modSwitches(readdirSync(join(ROOT, srcDir)).filter(f => f.endsWith('.cs')).map(f => read(`${srcDir}/${f}`))))
    if (!fixes.includes(n)) errs.push(`${n}: ts3fixes switch missing from the agent's names list (PatchHandlers.cs)`);
  if (errs.length) { console.error(`fix-repro-check FAILED (${errs.length}):\n  ${errs.join('\n  ')}`); process.exit(1); }
  console.log(`fix-repro-check ok: ${switches.length} switches (${fixes.length} ts3fixes, ${native.length} native), ${Object.keys(EXEMPT).length} exempt`);
}

if (import.meta.filename === resolve(process.argv[1] ?? '')) {
  if (process.argv.includes('--self-check')) {
    assert.deepEqual(fixesNames('x; string[] names = { "a", "b" }; y'), ['a', 'b']);
    const swd = 'static bool SwDefault(string name)\n        {\n            switch (name) { case "d": return false; }\n        }\n        case "notsw": x';
    assert.deepEqual(modSwitches(['if (ShortcutOn("a")) y; ShortcutOn(n);', swd]), ['a', 'd'], 'ShortcutOn literals + SwDefault cases only');
    const repros = [
      { id: 'r1', steps: [{ cmd: 'patches', args: { a: true, off: false } }], loop: { steps: [{ cmd: 'native_set', args: { n: '$on' } }] } },
      { id: 'r2', loop: { steps: [{ cmd: 'go_to_work', args: { sim: '<child 1>' } }] } },
    ];
    const fr = { features: { f: { repro: { id: 'r1' }, fixes: ['b'] }, g: { needsRepro: 'x', fixes: ['c'] } } };
    assert.deepEqual(check(['a', 'b', 'n'], repros, fr, [], {}), []);
    assert.deepEqual(check(['a', 'off', 'c'], repros, fr, [], {}).map(e => e.split(':')[0]), ['off', 'c'], 'off-only and needsRepro do not count');
    assert.deepEqual(check(['a', 'c'], repros, fr, [], { a: 'x', c: 'y', z: 'w' }).map(e => e.split(':')[0]), ['a', 'z'], 'covered-but-exempt and stale exemption');
    assert.deepEqual(check([], repros, fr, [{ jobs: [{ profile: { repro: 'r2' } }] }], {}), ['r2: queued repro holds placeholders "<child 1>"']);
    assert.deepEqual(check([], repros, fr, [], {}), [], 'unqueued placeholders pass');
    assert.deepEqual(check(['q'], repros, fr, [{ jobs: [{ run: { profile: { repro: 'r1', ab: 'x,q' } } }, { profile: { fixesOn: 'z' } }] }], {}), [], 'queue --ab on a repro job');
    assert.equal(check(['z'], repros, fr, [{ jobs: [{ profile: { fixesOn: 'z' } }] }], {}).length, 1, 'fixesOn without a repro does not count');
    console.log('fix-repro-check self-check ok');
  }
  repoCheck();
}
// mutant: ["uncovered switch passes","if (!cov.has(n) && !exempt[n]) errs.push","if (false) errs.push"]
// mutant: ["covered and exempt passes","if (cov.has(n) && exempt[n]) errs.push","if (false) errs.push"]
// mutant: ["stale exemption passes","if (!switches.includes(n)) errs.push","if (false) errs.push"]
// mutant: ["off value covers a switch",".filter(([, v]) => onValue(v))",""]
// mutant: ["unqueued placeholder fails","if (queued.has(r.id) && placeholders(r).length)","if (placeholders(r).length)"]
// mutant: ["fixesOn without a repro covers","if (rs.length) for","for"]
