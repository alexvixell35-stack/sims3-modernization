// Offline self-check of the in-play re-cloud trigger (mods/ts3fixes/src/RecloudTriggerCore.cs + CloudedRecloudTrigger.cs, docs/416).
// Windows (.NET Framework csc).
//   node tools/selftest/recloudtrigger/run.ts            rules + source shape
//   node tools/selftest/recloudtrigger/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, tag: string): boolean {
  const c = join(out, `recloudtrigger-core${tag}.cs`), exe = join(out, `recloudtrigger-test${tag}.exe`);
  writeFileSync(c, core);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'TriggerTest.cs'), c, join(SRC, 'CloudedPreloadCore.cs'), join(SRC, 'CloudedHouseholdCore.cs')], { stdio: tag ? 'ignore' : 'inherit' });
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}

const core = readFileSync(join(SRC, 'RecloudTriggerCore.cs'), 'utf8').replace(/\r\n/g, '\n');
const rt = readFileSync(join(SRC, 'CloudedRecloudTrigger.cs'), 'utf8').replace(/\r\n/g, '\n');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8').replace(/\r\n/g, '\n');
const rcl = readFileSync(join(SRC, 'CloudedRecloud.cs'), 'utf8').replace(/\r\n/g, '\n');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'utf8').replace(/\r\n/g, '\n');
const fx = readFileSync(join(SRC, 'Fixes.cs'), 'utf8').replace(/\r\n/g, '\n');
const fpo = readFileSync(join(SRC, 'CloudedFrozenPageOut.cs'), 'utf8').replace(/\r\n/g, '\n');
const fpoc = readFileSync(join(SRC, 'CloudedFrozenPageOutCore.cs'), 'utf8').replace(/\r\n/g, '\n');
const xml = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8').replace(/\r\n/g, '\n');
const arr = readFileSync(join(SRC, 'CloudedArrive.cs'), 'utf8').replace(/\r\n/g, '\n');
const ven = readFileSync(join(SRC, 'CloudedVenues.cs'), 'utf8').replace(/\r\n/g, '\n');
function shapes(S: Record<string, string>): [string, boolean][] { const { rt, born, rcl, fpo, fpoc, arr, inst, fx, xml } = S; return [
  ['distance settings: defaults 370 / 390 in code and TUNING_XML', /float kCloudedRecloudDistance = 370f;/.test(inst) && /float kCloudedRecloudCamDistance = 390f;/.test(inst) && /<kCloudedRecloudDistance value="370" \/>/.test(xml) && /<kCloudedRecloudCamDistance value="390" \/>/.test(xml)],
  ['distance: household setting with its ring', /RtDistM\(0, Instantiator\.kCloudedRecloudDistance, RecloudTriggerCore\.kOutM, RecloudTriggerCore\.RingM\(kCldFarM\)\)/.test(rt)],
  ['distance: camera setting with the live ring', /RtDistM\(1, Instantiator\.kCloudedRecloudCamDistance, RecloudTriggerCore\.kCamOutM, RecloudTriggerCore\.CamRingM\(kCldFarM, CldCamNearM\(\)\)\)/.test(rt)],
  ['distance: one line per change when the setting is not the value in use', /float m = RecloudTriggerCore\.DistM\(set, def, ring\);\s*\n\s*if \(m != set && m != sRtDist\[i\]\) DiagLine\([^\n]*\n\s*sRtDist\[i\] = m;\s*\n\s*return m;/.test(rt) && /sRtDist\[0\] = sRtDist\[1\] = 0;/.test(rt)],
  ['distance: read at every scan slice', /float outM = RtOutM\(\), camM = RtCamM\(\);\s*\n\s*while \(p\.At < p\.Lots\.Count\)/.test(rt) && /Far\(dA, CldDist\(p\.Cam, lot\), CldDist\(p\.Eye, lot\), outM, camM\)/.test(rt)],
  ['distance: printed on the start, out and status lines', /" tight=" \+ \(p\.Tight \? 1 : 0\) \+ RtDistText\(\);/.test(rt) && /: ans\) \+ \(a == 0 \? RtDistText\(\) : ""\);/.test(rt) && /sRtCapped \+ RtDistText\(\) \+ " round="/.test(rt)],
  ['distance: the stamp uses the same distances', /Near\(CldDist\(s\.Position, lot\), RtOutM\(\)\)/.test(rcl) && /Near\(CldDist\(e, lot\), RtOutM\(\)\)/.test(rcl)],
  ['homes: default off in code and TUNING_XML, own switch', /kCloudedRecloudHomes = false;/.test(inst) && /<kCloudedRecloudHomes value="False" \/>/.test(xml) && /case "cloudedrecloudhomes": return Instantiator\.kCloudedRecloudHomes;/.test(fx)],
  ['homes: needs the trigger and unloaddesim', /static bool RtHomesOn\(\) \{ return RtOn\(\) && ShortcutOn\("cloudedrecloudhomes"\) && UdOn\(\); \}/.test(rt)],
  ['homes: switch off = skipped in the scan and refused in the pre-check', /npcHome = home && !homes;/.test(rt) && /if \(!RtHomesOn\(\)\) return "home: switch off";/.test(rt)],
  ['homes: scan gate, unknown household = skip', /if \(ah == null \|\| Cb2HomeGate\(lot, CloudedCore\.kCloudable, ah\) != CloudedCore\.kCloudable\) v = RecloudTriggerCore\.kSkip;/.test(rt)],
  ['homes: pre-check gate and household-scope resident', /if \(hg != CloudedCore\.kCloudable\) return "home: " \+/.test(rt) && /if \(RkExemptSimOn\(lot\)\) return "home: a household-scope Sim lives there/.test(rt)],
  ['homes: home rules lifted only with a known walk that does not reach the lot', /f\.DesimClear = CldB\(home && p\.RefsKnown && !house\);/.test(rt)],
  ['homes: what the live scan would page back in stays', /r = CloudedCore\.Decide\(f, false, VnOn\(\)\);[^\n]*\n\s*if \(r != CloudedCore\.kCloudable\) return "home: would page back in: "/.test(rt)],
  ['live time: every page-in marks the lot, any cause', /\n\s*RtIn\(id, why\);/.test(born) && /l\.InAt = now;\s*\n\s*if \(!l\.Out\) return;/.test(rt)],
  ['live time and cap hold a lot back like the cooldown', /live = RecloudTriggerCore\.LiveLeftS\(\(now - rl\.InAt\) \/ 1e6, p\.Force\);/.test(rt) && /cap = RecloudTriggerCore\.CapLeftS\(rl\.Outs, now\);/.test(rt) && /Math\.Max\(\(cool - now\) \/ 1e6, Math\.Max\(live, cap\)\)/.test(rt)],
  ['cap: each out is recorded, the last kMaxOutsHour kept; a new world forgets them', /l\.Outs\.Add\(now\);\s*\n\s*if \(l\.Outs\.Count > RecloudTriggerCore\.kMaxOutsHour\) l\.Outs\.RemoveAt\(0\);/.test(rt) && /sRtLots\.Clear\(\);/.test(rt)],
  ['route cross (docs/416 sec. 8): switch, only a non-household near router of our own job, before the tied rule', /RtCrossOn\(\) \{ return RtOn\(\) && ShortcutOn\("cloudedrecloudroutecross"\); \}/.test(rt) && /kRtRefuse\)[^\n]*\n[^\n]*\n\s*if \(RtCrossOn\(\) && RtOurs\(lot\.LotId\) && !x\.Household && !x\.Reach && !RtCrosses\(x\.S, lot\)\) continue;/.test(rcl)],
  ['route cross: the group is decided for the whole scan, before any distance rule', /foreach \(RtMover x in m\.L\) x\.Hh = g\.Household\(x\.Node\);\s*\n(\s*sRtScanUs[^\n]*\n)?\s*return m;/.test(rt) && rt.includes('g.Add(s != null && UdPlayer(s))') && rt.includes('BlindHolds(x.At.x, x.At.z, box, x.Hh, kCldFarM)') && rt.includes('RouteHolds(r, box, x.Hh, out st)')],
  ['route cross: carried, driven and ridden: parent chain, routing parent, posture container', rt.includes('IGameObject up = o.Parent;') && rt.includes('rc.RoutingParent as GameObject') && rt.includes('s.Posture.Container as GameObject') && rt.includes('st != null) up = st.Parent;')],
  ['route cross: a group that cannot be read is household', rt.includes('catch (Exception) { g.Unreadable(x.Node); x.Routing = true; }') && rt.includes('if (o == null || o.HasBeenDestroyed) { g.Unreadable(n); return v; }') && /\n            \}\n            g\.Unreadable\(n\);\n            return v;/.test(rt)],
  ['route cross: a far NPC is answered before its route is read', rt.includes('bool far = r == null && RtFar(x, m.Box);') && rt.includes('if (r == null && !far && RtRouteTo(x, lot, until)) r = "route";')],
  ['route cross: a parked vehicle is not skipped before the far rule, the last check asks the fresh scan', rt.includes('if (box == null || !x.Routing && x.V == null || RecloudTriggerCore.BlindHolds(') && rt.includes('return x == null ? RtHeld("not in the last check") : !RtFar(x, sRtFresh.Box) && RtCrosses(x, sRtFresh.Box);')],
  ['scan time: RtScan time goes into the step max line', rt.includes('sRtScanUs += CbNowUs() - t0;') && rt.includes('" scan-us=" + sRtScanUs')],
  ['last check: fresh scan, at most kMaxMs, over it refused', rt.includes('sRtFresh = RtScan(Sims3.Gameplay.Queries.GetObjects<Sim>());') && rt.includes('CloudedSlicedCore.kMaxMs * 1000), "the Sim check ran out of time (retry)")')],
  ['pre-check: sliced, the same lot goes on', /if \(why == kRtMore\) return;[^\n]*\n\s*p\.Next\+\+;/.test(rt) && rt.includes('CloudedSlicedCore.kMinMs * 1000), kRtMore)')],
  ['a far NPC that arrives on a lot that is out pages it in: lot hook, CaArrive, CbFirst; CaStep retries', /CaArrive\(\(Sim\)\(object\)this, lot,/.test(ven) && /CbFirst\(lot, "arrive " \+ why\);/.test(arr) && /CbFirst\(w\.L, "arrive deferred"\);/.test(arr)],
  ['route cross: the hold (pre-check, facts, commit) asks every routing Sim', /if \(r == null && !far && \(RtCrossOn\(\) \|\| x\.Hh\) && RtCrosses\(x, m\.Box\)\) return/.test(rt)],
  ['route cross: unreadable or blind holds', rt.includes('if (box == null) return RtHeld(') && rt.includes('if (x.Blind != null) return RtHeld(x.Blind);') && rt.includes('x.Blind = "route threw";') && (rt.match(/blind = "segment-unreadable";/g) ?? []).length === 2],
  ['summary: refusals, job answers and outs noted, at most one line per kSumS', /RtSumAdd\(why, id\);/.test(rt) && /RtSumAdd\(a == 0 \? null : ans, id\);/.test(rt) && /now - sRtSumAt < \(long\)\(RecloudTriggerCore\.kSumS \* 1e6\)\) return;/.test(rt) && /RtSumStep\(now\);/.test(rt)],
  ['no Sim on the lot or heading there: pre-check, before the facts act, at the commit', /string hold = RtNpcHold\(lot, p\.Movers, [^\n]*\); if \(hold != null\) return hold;/.test(rt) && /if \(RtOurs\(id\)\) why = RtNpcHold\(lot\);[^\n]*\n\s*if \(why == null && KoOurs\(id\)\) why = KoHold\(lot\);[^\n]*\n\s*if \(why != null\) \{ \}\s*\n\s*else if \([^\n]*!ClearArea\(lot, "recloud"/.test(rcl) && /ans\[0\] = st; yield break; \}\s*\n\s*why = RtNpcHold\(lot\);[^\n]*\n\s*\}\s*\n\s*if \(why == null\) FpoGlobalRelease/.test(rcl)],
  ['hold: on the lot, mid-use or queued target, planned route; threw = hold', /s\.LotCurrent == lot \? "on the lot" : RcSimUses\(s, lot\);\s*\n/.test(rt) && /RtRouteTo\(x, lot, until\)\) r = "route";/.test(rt) && /catch \(Exception x\) \{ return "Sim check threw "/.test(rt)],
  ['our job never cancels an NPC: routes, object users, arrivals', /if \(RtOurs\(lot\.LotId\)\) return "a Sim routes to the lot:"/.test(rcl) && /if \(RtOurs\(lot\.LotId\)\) foreach \(GameObject g in busy\)/.test(fpo) && /if \(!player && !RtOurs\(lot\.LotId\)\) return false;/.test(fpo) && /if \(RtOurs\(lot\.LotId\) && !IsPlayerSim\(sim\) && FpoArriveCancel\(lot, sim\)\) return;/.test(arr)],
  ['household-scope Sims: an object user refuses before the NPC rule, an arrival ends F, as without the trigger', /if \(IsPlayerSim\(u\)\) \{ c\[kFpo \+ 22\]\+\+; return FrozenPageOutCore\.HouseholdUser[\s\S]*?if \(RtOurs\(lot\.LotId\)\) foreach \(GameObject g in busy\)/.test(fpo) && /FpoFCancel\(lot\.LotId, player \? "household" : "npc arrives \(retry\)"\);/.test(fpo)],
  ['an occupied lot is not ready', /v == RecloudTriggerCore\.kReady && lot\.GetSimsCount\(\) != 0\)[^\n]*\n[^]{0,160}if \(RtOccupied\(lot\)\) v = RecloudTriggerCore\.kWait;/.test(rt)],
  ['switch default on (clouding line) and in TUNING_XML', /kCloudedRecloudAuto = true;/.test(inst) && /<kCloudedRecloudAuto value="True" \/>/.test(xml)],
  ['switch gate: switch cloudedrecloudauto + harness off + cloudedrecloud', /ShortcutOn\("cloudedrecloudauto"\) && !sRtHarnessOff && RecloudOn\(\)/.test(rt)],
  ['switch default from the tuning', /case "cloudedrecloudauto": return Instantiator\.kCloudedRecloudAuto;/.test(fx)],
  ['CbStep: RtStep right after RcStep', /\n\s*RcStep\(\);[^\n]*\n\s*if \(rt0 != 0\) RtJobCost\(CbNowUs\(\) - rt0\);\s*\n\s*RtStep\(\);/.test(born)],
  ['ended job read before the switch gate', /if \(sRtPending != 0\) \{ if \(sRcJob != null\) return; RtAfter\(\); \}\s*\n\s*if \(!RtOn\(\)\) \{ sRtRound = null; return; \}/.test(rt)],
  ['unknown scope: no active household or selected Sim = no run', /Household\.ActiveHousehold != null && Sim\.ActiveActor != null/.test(rt)],
  ['busy covers job, slice, F iterator and freeze', /sRcJob != null \|\| sRcSlice != null \|\| sFpoIt != null \|\| sFpoId != 0/.test(rt)],
  ['save gate', /sSaveBarrier \|\| SaveInProgress\(\)/.test(rt)],
  ['shared lot exemption FarLotExempt', /bool exempt = FarLotExempt\(lot\);/.test(rt)],
  ['anchors: household scope only (IsPlayerSim), unreadable route end = unknown', /!IsPlayerSim\(s\)\) continue;/.test(rt) && /out end\)\) return null;/.test(rt)],
  ['no anchor = no candidates', /if \(anchors == null\) return;/.test(rt) && /return l\.Count > 0 \? l : null;/.test(rt)],
  ['an unreadable lot is skipped', /catch \(Exception\) \{ v = RecloudTriggerCore\.kSkip; \}/.test(rt)],
  ['camera seen: exception = seen', /try \{ return UfLotSeen\(lot\); \} catch \(Exception\) \{ return true; \}/.test(rt)],
  ['the job is the existing re-cloud op (frozen sliced page-out)', /sRcJob = "recloud:0x" \+ id\.ToString\("X16"\);/.test(rt)],
  ['job answer read with SaveAllCore.After', /SaveAllCore\.After\(sRcJobAnswer, sRtFirst, now\)/.test(rt)],
  ['harness ops mark the quiet time (not recloud-auto)', /if \(!op\.StartsWith\("recloud-auto:"\)\) sRtHarnessAt = CbNowUs\(\);/.test(rcl)],
  ['harness dispatch', /if \(op\.StartsWith\("recloud-auto:"\)\) return RtHarness\(op\.Substring\(13\)\);/.test(rcl)],
  ['world load resets the clocks', /sRcNative = -1;\s*\n\s*CbWarpWorldReset\(\);[^\n]*\n\s*RtReset\(\);/.test(rcl)],
  // docs/416 §5 stutter: sliced round, sliced job walk, stale abort, 1 ms budget for our jobs
  ['round: one slice per step, the scan reads the clock every 4 lots, after a home gate every lot', /long until = now \+ RecloudTriggerCore\.kSliceUs;/.test(rt) && /if \(\(gated \|\| \(p\.At & 3\) == 0\) && p\.At > 0 && CbNowUs\(\) >= until\) return;/.test(rt) && /\n\s*gated = true;   \/\/ the gate walks/.test(rt)],
  ['round: a household walk past its cap = no lot this round', /if \(!p\.Complete\) \{ c\[kRt2 \+ 2\]\+\+; RtEnd\(/.test(rt) && /if \(st == 0\) p\.Complete = false;/.test(rt)],
  ['round: a routing household Sim without a routing component = unknown', /if \(rc == null\) \{ p\.Complete = false; continue; \}/.test(rt)],
  ['round: dropped when the gate closes', /if \(!RtGate\(now, p\.Force\)\) \{ sRtRound = null; return; \}/.test(rt)],
  ['pre-check: one lot per step, threw = refused', /int i = p\.Order\[p\.Next\];/.test(rt) && /why == kRtMore\) return;[^\n]*\n\s*p\.Next\+\+;/.test(rt) && /catch \(Exception x\) \{ why = "check threw "/.test(rt)],
  ['pre-check: RecloudDecide + HeldGate, then the named-warp hold (docs/370 §234)', /r = CloudedCore\.HeldGate\(r, CldHeld\(lot, hh, false\)\);\s*\n\s*if \(r == CloudedCore\.kCloudable && home\)\s*\n\s*\{[^{}]*\}\s*\n\s*if \(r == CloudedCore\.kCloudable\) return CbWarpRefusal\(lot, false\);[^\n]*\n\s*return \(home \? "home: " : ""\) \+ CloudedCore\.Name\(r\);/.test(rt) && /int r = CloudedCore\.RecloudDecide\(f\);/.test(rt)],
  ['round cost counter 6279 in finally', /finally \{ RtMax\(kRt2, CbNowUs\(\) - t0\); \}/.test(rt)],
  ['job cost counter 6280 around RcStep', /long rt0 = sRtPending != 0 \? CbNowUs\(\) : 0;[^\n]*\n\s*RcStep\(\);[^\n]*\n\s*if \(rt0 != 0\) RtJobCost\(CbNowUs\(\) - rt0\);/.test(born)],
  ['our jobs: 1 ms budget for the F steps and the drop slices', /static long RtBudget\(ulong id, long us\) \{ return RtOurs\(id\) \? RecloudTriggerCore\.kSliceUs : us; \}/.test(rt) && /Drive\(sFpoIt, RtBudget\(id, FrozenPageOutCore\.kFBudgetUs\)/.test(fpo) && /RcSliceTick\(s, RtBudget\(s\.Id, RecloudCore\.kSliceBudgetUs\)\)/.test(rcl)],
  ['job walk: sliced for our stepped jobs, yield false ends the step', /if \(stepped && RtOurs\(id\)\)[\s\S]{0,200}?swGen = RcGen\(id\);[\s\S]{0,120}?while \(\(ws = sw\.Step\(CbNowUs\(\) \+ RecloudTriggerCore\.kSliceUs\)\) < 0\) yield return false;/.test(rcl)],
  ['job walk: threw = refused', /if \(ws != 1\) \{ c\[kRcRefused\]\+\+;/.test(rcl)],
  ['job walk: pre-decide and facts read the walk, sRcOp restored', /if \(sw != null\) sRcOp = sw\.W;\s*\n\s*try \{ pre = RcPreDecide/.test(rcl) && /finally \{ sRcOp = keepF; \}/.test(rcl) && /RcWalk keepF = sRcOp; if \(sw != null\) sRcOp = sw\.W;/.test(rcl)],
  ['stale check before the facts act and at the commit', (rcl.match(/string st = RcStale\(id, vector, swGen\);\s*\n\s*if \(st != null\) \{ ans\[0\] = st; yield break; \}/g) || []).length === 2],
  ['stale: lot ids vs census, unreadable stamp = stale, counter 6284, retry answer', /!FrozenPageOutCore\.SameIds\(census, now\)/.test(rcl) && /g == 0 \|\| g != gen/.test(rcl) && /c\[kRt2 \+ 5\]\+\+;/.test(rcl) && /changed since the walk began \(retry\)"/.test(rcl)],
  ['stamp: household-scope Sims by UdPlayer, other Sims only when on the lot, order-free', /long k = UdPlayer\(s\) \? RcGenSim\(s, lot\) : s\.LotCurrent == lot \? RecloudTriggerCore\.Mix\(2, \(long\)s\.ObjectId\.Value\) : 0;/.test(rcl) && /set \+= k;/.test(rcl)],
  ['stamp: refusal inputs, not positions (camera band, in-use set, Sim bands, lot stamp at start and at the check)', /h = RecloudTriggerCore\.Mix\(h, RecloudTriggerCore\.CamNear\(CldDist\(CameraController\.GetTarget\(\), lot\), CldDist\(CameraController\.GetPosition\(\), lot\), RtCamM\(\)\)/.test(rcl) && /g\.InUse \|\| \(g\.ActorsUsingMe != null && g\.ActorsUsingMe\.Count > 0\)\)\) unchecked \{ used \+= /.test(rcl) && /h = RecloudTriggerCore\.Mix\(h, used\);/.test(rcl) && /bool near = RecloudTriggerCore\.Near\(CldDist\(s\.Position, lot\), RtOutM\(\)\);/.test(rcl) && /RecloudTriggerCore\.Near\(CldDist\(e, lot\), RtOutM\(\)\) \? RecloudTriggerCore\.kEndNear/.test(rcl) && /swGen = RcGen\(id\);/.test(rcl) && /long g = RcGen\(id\);/.test(rcl) && !/RecloudTriggerCore\.Cell\(/.test(rcl)],
  ['stamp: route end unreadable or no routing component = its own band', /if \(rc == null\) end = RecloudTriggerCore\.kEndUnknown;/.test(rcl) && /: RecloudTriggerCore\.kEndUnknown;/.test(rcl)],
  ['stamp: queued target and posture container on the lot', /if \(t != null && t\.LotCurrent == lot\) targets = true;/.test(rcl) && /s\.LotCurrent == lot, targets, pc != null && pc\.LotCurrent == lot\)/.test(rcl)],
  ['sliced walk: refs step alone, route then house walk as RcRouteLots / RcHouseLots', /phase = 1; return -1;/.test(rcl) && /new RcReacher\(r, 5, 5000, true, mine\)/.test(rcl) && /new RcReacher\(roots, 6, 60000, false, W\.House, W\.HouseVia\)/.test(rcl) && /RcReach\(roots, 6, 60000, false, lots, via\)/.test(rcl)],
  ['harness status: hh-out counts re-clouded household-scope lots (FarLotExempt)', /" hh-out=" \+ RtHhOut\(\)/.test(rt) && /RcIsOut\(l\.LotId\) && FarLotExempt\(l\)\) n\+\+;/.test(rt)],
  ['Drive: a step that yields false ends the sim step', /if \(!it\.MoveNext\(\)\) return kRunDone;\s*\n\s*if \(!it\.Current\) return kRunMore;/.test(fpoc)],
]; }
const files: Record<string, string> = { rt, born, rcl, fpo, fpoc, arr, inst, fx, xml };
const shape = shapes(files);
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log(`FAIL source shape: ${n}`); bad++; }

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string][] = [
    ['path: pad dropped', 'kPathPadM = 5f', 'kPathPadM = 0f'],
    ['path: no segments is free', 'if (seg.Length == 0) return "no-segments";', 'if (seg.Length == 0) return null;'],
    ['path: own position ignored', 'if (CloudedHouseholdCore.SegHitsBox(px, pz, px, pz,', 'if (false && CloudedHouseholdCore.SegHitsBox(px, pz, px, pz,'],
    ['path: segments ignored', 'if (CloudedHouseholdCore.SegHitsBox(seg[i], ', 'if (false && CloudedHouseholdCore.SegHitsBox(seg[i], '],
    ['path: gaps ignored', 'if (i > 0 && ', 'if (false && '],
    ['path: undescribed length is free', 'return household || CloudedHouseholdCore.BoxDist(', 'return false && CloudedHouseholdCore.BoxDist('],
    ['path: one long route holds every lot', 'return household || CloudedHouseholdCore.BoxDist(', 'return true || CloudedHouseholdCore.BoxDist('],
    ['path: a household route counts only near', 'return household || CloudedHouseholdCore.BoxDist(', 'return CloudedHouseholdCore.BoxDist('],
    ['path: reach without the pad', '<= len + kPathPadM ?', '<= len ?'],
    ['summary: names kept in the reason', "new char[] { ':', '(' }", "new char[] { '(' }"],
    ['summary: lots not told apart', '"/" + lots.Count', '"/" + e.Value.Count'],
    ['gate switch', 'return on && live', 'return live'],
    ['gate paused', '&& !paused ', '&& true '],
    ['gate saving', '&& !saving ', '&& true '],
    ['gate busy', '&& !jobBusy ', '&& true '],
    ['gate damaged', '&& !damaged ', '&& true '],
    ['gate unknown scope', '&& hhKnown ', '&& true '],
    ['gate harness quiet', 'harnessAgoS >= kHarnessQuietS', 'harnessAgoS >= 0'],
    ['far anchor dropped', 'dAnchor >= outM && ', ''],
    ['far camera uses the household distance', 'dCam >= camM', 'dCam >= outM'],
    ['far eye', ' && dEye >= camM', ''],
    ['far boundary', 'dAnchor >= outM', 'dAnchor > outM'],
    ['far camera boundary', 'dCam >= camM', 'dCam > camM'],
    ['default household distance', 'kOutM = 370f', 'kOutM = 360f'],
    ['default camera distance', 'kCamOutM = 390f', 'kCamOutM = 370f'],
    ['distance NaN accepted', 'float.IsNaN(set) || ', ''],
    ['distance infinite accepted', 'float.IsInfinity(set) || ', ''],
    ['distance zero accepted', 'set <= 0) set = def', 'set < 0) set = def'],
    ['distance negative accepted', 'set <= 0) set = def', 'set == 0) set = def'],
    ['distance bound dropped', 'return Math.Max(set, ringM + kRingGapM);', 'return set;'],
    ['distance setting ignored', 'return Math.Max(set, ringM + kRingGapM);', 'return Math.Max(def, ringM + kRingGapM);'],
    ['distance ring gap dropped', 'ringM + kRingGapM', 'ringM'],
    ['household ring is the camera ring', 'PreloadCore.InM(farM, false)', 'PreloadCore.InM(farM, true)'],
    ['camera ring ignores the Lot LOD distance', 'Math.Max(PreloadCore.InM(farM, true), camNearM)', 'PreloadCore.InM(farM, true)'],
    ['camera ring ignores the preload ring', 'Math.Max(PreloadCore.InM(farM, true), camNearM)', 'camNearM'],
    ['live time value', 'kMinLiveS = 300;', 'kMinLiveS = 30;'],
    ['live time not waived', 'return force ? 0 : kMinLiveS', 'return kMinLiveS'],
    ['live time always waived', 'return force ? 0 : kMinLiveS - sinceInS;', 'return 0;'],
    ['cap value', 'kMaxOutsHour = 3;', 'kMaxOutsHour = 4;'],
    ['cap off by one', 'outs.Count < kMaxOutsHour ? 0', 'outs.Count <= kMaxOutsHour ? 0'],
    ['cap counts from the first out', 'outs[outs.Count - kMaxOutsHour]', 'outs[0]'],
    ['cap window', '? 0 : 3600 -', '? 0 : 360 -'],
    ['hour count boundary', 'now - t < 3600L', 'now - t <= 3600L'],
    ['exempt', 'if (exempt || npcHome || clouded) return kSkip;', 'if (npcHome || clouded) return kSkip;'],
    ['npc home', 'if (exempt || npcHome || clouded)', 'if (exempt || clouded)'],
    ['clouded', 'npcHome || clouded) return kSkip', 'npcHome) return kSkip'],
    ['held', 'if (held || seen || !far)', 'if (seen || !far)'],
    ['seen', 'held || seen || !far', 'held || !far'],
    ['near', 'held || seen || !far', 'held || seen'],
    ['cooldown', 'if (cooldownLeftS > 0) return kWait;', ''],
    ['idle boundary', 'idleS >= (tight', 'idleS > (tight'],
    ['tight idle', '(tight ? kIdleTightS : kIdleS)', 'kIdleS'],
    ['tight idle value', 'kIdleTightS = 30;', 'kIdleTightS = 0;'],
    ['cooldown retry', 'after == 2 ? 3 * kScanS : kCooldownS', 'kCooldownS'],
    ['rank farthest first', 'dAnchor[b].CompareTo(dAnchor[a])', 'dAnchor[a].CompareTo(dAnchor[b])'],
    ['rank ready only', 'if (verdicts[i] == kReady) r.Add(i);', 'if (verdicts[i] != kSkip) r.Add(i);'],
    ['rank ties by index', 'c != 0 ? c : a.CompareTo(b)', 'c != 0 ? c : b.CompareTo(a)'],
    ['tight-early tight', 'return tight && !force &&', 'return !force &&'],
    ['tight-early force', 'tight && !force && idleS', 'tight && idleS'],
    ['tight-early boundary', 'idleS < kIdleS; }', 'idleS <= kIdleS; }'],
    ['mix seed', 'ulong x = (ulong)h ^ 14695981039346656037UL;', 'ulong x = 14695981039346656037UL;'],
    ['mix high bytes', 'i < 8; i++', 'i < 4; i++'],
    ['mix order', 'x ^= (ulong)(v >> (8 * i)) & 0xFF; x *= 1099511628211UL;', 'x += (ulong)(v >> (8 * i)) & 0xFF;'],
    ['stamp margin', 'kStampMarginM = 20;', 'kStampMarginM = 0;'],
    ['near boundary', 'return d < outM - kStampMarginM;', 'return d <= outM - kStampMarginM;'],
    ['near margin dropped', 'return d < outM - kStampMarginM;', 'return d < outM;'],
    ['cam band margin dropped', 'float c = camM - kStampMarginM;', 'float c = camM;'],
    ['cam band eye', 'return dCam < c || dEye < c;', 'return dCam < c;'],
    ['cam band target', 'return dCam < c || dEye < c;', 'return dEye < c;'],
    ['sim word id', 'long k = Mix(1, simId);', 'long k = 1;'],
    ['sim word near', '(near ? 1 : 0) | ', ''],
    ['sim word on lot', '(onLot ? 2 : 0) | ', ''],
    ['sim word target', '(targetsLot ? 4 : 0) | ', ''],
    ['sim word posture', ' | (postureOnLot ? 8 : 0)', ''],
    ['sim word flags overlap', '(postureOnLot ? 8 : 0)', '(postureOnLot ? 4 : 0)'],
    ['sim word route end', 'return Mix(k, routeEnd);', 'return k;'],
    ['route end bands merged', 'kEndNear = 2,', 'kEndNear = 1,'],
  ];
  let survived = 0;
  muts.forEach(([n, a, b], i) => {
    const c2 = core.replace(a, b);
    if (c2 === core) { console.log(`FAIL mutation anchor missing: ${n}`); survived++; return; }
    const ok = run(c2, `-m${i}`);
    console.log(`${ok ? 'SURVIVED' : 'killed'} mutation: ${n}`);
    if (ok) survived++;
  });
  // wiring mutants (docs/416 §5 slicing + stale abort): each must break a source-shape check
  const wire: [string, string, string, string][] = [
    ['rt', 'pre-check skips the Sim hold', 'if (hold != null) return hold;', ''],
    ['rt', 'hold ignores a Sim on the lot', 's.LotCurrent == lot ? "on the lot" : RcSimUses(s, lot);', 'RcSimUses(s, lot);'],
    ['rt', 'hold ignores routes', 'if (r == null && !far && RtRouteTo(x, lot, until)) r = "route";', ''],
    ['rt', 'occupied lot ready', 'if (RtOccupied(lot)) v = RecloudTriggerCore.kWait;', ''],
    ['rt', 'household distance without its ring', 'RecloudTriggerCore.kOutM, RecloudTriggerCore.RingM(kCldFarM))', 'RecloudTriggerCore.kOutM, 0)'],
    ['rt', 'camera distance ignores the live Lot LOD ring', 'RecloudTriggerCore.CamRingM(kCldFarM, CldCamNearM())', 'RecloudTriggerCore.CamRingM(kCldFarM, 0)'],
    ['rt', 'distance line on every read', 'if (m != set && m != sRtDist[i]) DiagLine', 'if (m != set) DiagLine'],
    ['rt', 'distance line missing after a world load', 'sRtDist[0] = sRtDist[1] = 0; ', ''],
    ['rt', 'scan uses a fixed distance', 'CldDist(p.Eye, lot), outM, camM)', 'CldDist(p.Eye, lot), 370f, 390f)'],
    ['rt', 'out line without the distances', ' + (a == 0 ? RtDistText() : "")', ''],
    ['rt', 'status without the distances', 'sRtCapped + RtDistText() + " round="', 'sRtCapped + " round="'],
    ['rcl', 'stamp: camera band from a fixed distance', 'lot), RtCamM()) ? 1 : 0', 'lot), 390f) ? 1 : 0'],
    ['inst', 'default household distance changed', 'kCloudedRecloudDistance = 370f;', 'kCloudedRecloudDistance = 300f;'],
    ['xml', 'default camera distance changed in the tuning', '<kCloudedRecloudCamDistance value="390" />', '<kCloudedRecloudCamDistance value="300" />'],
    ['inst', 'homes on by default', 'kCloudedRecloudHomes = false;', 'kCloudedRecloudHomes = true;'],
    ['xml', 'homes on in the tuning', '<kCloudedRecloudHomes value="False" />', '<kCloudedRecloudHomes value="True" />'],
    ['fx', 'homes switch reads another tuning', 'return Instantiator.kCloudedRecloudHomes;', 'return Instantiator.kCloudedRecloudAuto;'],
    ['rt', 'homes without unloaddesim', 'ShortcutOn("cloudedrecloudhomes") && UdOn()', 'ShortcutOn("cloudedrecloudhomes")'],
    ['rt', 'homes scanned with the switch off', 'npcHome = home && !homes;', 'npcHome = false;'],
    ['rt', 'homes pre-checked with the switch off', 'if (!RtHomesOn()) return "home: switch off";', ''],
    ['rt', 'homes: unknown household accepted in the scan', 'if (ah == null || Cb2HomeGate', 'if (ah != null && Cb2HomeGate'],
    ['rt', 'homes: pre-check gate dropped', 'if (hg != CloudedCore.kCloudable) return', 'if (false) return'],
    ['rt', 'homes: household-scope resident accepted', 'if (RkExemptSimOn(lot)) return', 'if (false) return'],
    ['rt', 'homes: an unknown reference walk lifts the home rules', 'home && p.RefsKnown && !house', 'home && !house'],
    ['rt', 'homes: a household reference does not keep the home', 'home && p.RefsKnown && !house', 'home && p.RefsKnown'],
    ['rt', 'homes: a lot the live scan pages back in goes out', 'if (r != CloudedCore.kCloudable) return "home: would page', 'if (false) return "home: would page'],
    ['born', 'page-in not marked', 'RtIn(id, why);', ''],
    ['rt', 'live time only after a triggered out', 'l.InAt = now;\n            if (!l.Out) return;', 'if (!l.Out) return;\n            l.InAt = now;'],
    ['rt', 'live time ignored', 'Math.Max(live, cap)', 'cap'],
    ['rt', 'cap ignored', 'Math.Max(live, cap)', 'live'],
    ['rt', 'outs not recorded', 'l.Outs.Add(now);', ''],
    ['rt', 'scan clock not read after a home gate', 'gated = true;   // the gate walks', '// the gate walks'],
    ['rt', 'scan clock not read', '>= until) return;\n                Lot lot', '>= long.MaxValue) return;\n                Lot lot'],
    ['rt', 'pre-check without HeldGate', 'if (r == CloudedCore.kCloudable) r = CloudedCore.HeldGate(r, CldHeld(lot, hh, false));', ''],
    ['rt', 'pre-check without RecloudDecide', 'int r = CloudedCore.RecloudDecide(f);', 'int r = CloudedCore.kCloudable;'],
    ['rt', 'home block returns for every lot', 'if (r == CloudedCore.kCloudable && home)', 'if (r == CloudedCore.kCloudable)'],
    ['arr', 'a household arrival skips the flush and retry', 'RtOurs(lot.LotId) && !IsPlayerSim(sim) && FpoArriveCancel', 'RtOurs(lot.LotId) && FpoArriveCancel'],
    ['fpo', 'a household user is not refused first', 'if (IsPlayerSim(u)) { c[kFpo + 22]++; return', 'if (false) { c[kFpo + 22]++; return'],
    ['rcl', 'route cross: household near router passes', '&& !x.Household && !x.Reach && !RtCrosses', '&& !x.Reach && !RtCrosses'],
    ['rcl', 'route cross: a Sim that reaches the lot passes', '&& !x.Reach && !RtCrosses', '&& !RtCrosses'],
    ['rcl', 'route cross: without its switch', 'if (RtCrossOn() && RtOurs(lot.LotId)', 'if (RtOurs(lot.LotId)'],
    ['rt', 'route cross: commit hold dropped', 'if (r == null && !far && (RtCrossOn() || x.Hh) && RtCrosses(x, m.Box)) return', 'if (false) return'],
    ['rt', 'route cross: blind route is free', 'if (x.Blind != null) return RtHeld(x.Blind);', ''],
    ['rt', 'route cross: a route read that threw is free', ' x.Blind = "route threw";', ''],
    ['rt', 'route cross: a far household group is an NPC', 'BlindHolds(x.At.x, x.At.z, box, x.Hh,', 'BlindHolds(x.At.x, x.At.z, box, false,'],
    ['rt', 'far: the limit is not kCldFarM', 'x.Hh, kCldFarM)', 'x.Hh, 25200f)'],
    ['rt', 'far: a parked vehicle is never far', '!x.Routing && x.V == null || RecloudTriggerCore.BlindHolds', '!x.Routing || RecloudTriggerCore.BlindHolds'],
    ['rt', 'far: the last check does not read a near car', ': !RtFar(x, sRtFresh.Box) && RtCrosses(x, sRtFresh.Box);', ': false;'],
    ['rt', 'far: the last check misses a Sim it did not see', 'RtHeld("not in the last check")', 'false'],
    ['rt', 'route cross: household group needs the switch', '(RtCrossOn() || x.Hh) && RtCrosses', 'RtCrossOn() && RtCrosses'],
    ['rt', 'scan time not counted', 'sRtScanUs += CbNowUs() - t0;', ''],
    ['rt', 'route cross: a far NPC still has its route read', 'bool far = r == null && RtFar(x, m.Box);', 'bool far = false;'],
    ['rt', 'group: rider left out', 's.Posture.Container as GameObject', 'null as GameObject'],
    ['rt', 'group: boarding Sim left out', 'rc.RoutingParent as GameObject', 'null as GameObject'],
    ['rt', 'group: carried Sim left out', 'IGameObject up = o.Parent;', 'IGameObject up = null;'],
    ['rt', 'group: unreadable is an NPC', 'catch (Exception) { g.Unreadable(x.Node);', 'catch (Exception) {'],
    ['rt', 'route cross: the scope is not passed on', 'RouteHolds(r, box, x.Hh, out st)', 'RouteHolds(r, box, false, out st)'],
    ['rt', 'group: own scope only', 'x.Hh = g.Household(x.Node);', 'x.Hh = UdPlayer(x.S);'],
    ['rt', 'pre-check: a half asked lot passes', 'if (why == kRtMore) return;', ''],
    ['arr', 'arrival: the lot stays out', 'CbFirst(lot, "arrive " + why);', ''],
    ['rt', 'summary: no ten-minute limit', 'now - sRtSumAt < (long)(RecloudTriggerCore.kSumS * 1e6)) return;', 'false) return;'],
    ['rcl', 'no hold before the facts act', 'if (RtOurs(id)) why = RtNpcHold(lot);', ''],
    ['rcl', 'no hold at the commit', 'why = RtNpcHold(lot);   // an NPC', '   // an NPC'],
    ['rcl', 'our job cancels NPC routes', 'if (RtOurs(lot.LotId)) return "a Sim routes', 'if (false) return "a Sim routes'],
    ['fpo', 'our job cancels object users', 'if (RtOurs(lot.LotId)) foreach (GameObject g in busy)', 'if (false) foreach (GameObject g in busy)'],
    ['fpo', 'an arriving NPC is held', 'if (!player && !RtOurs(lot.LotId)) return false;', 'if (!player) return false;'],
    ['rcl', 'job walk not sliced', 'if (stepped && RtOurs(id))', 'if (false && stepped && RtOurs(id))'],
    ['rcl', 'walk slice does not end the step', ') < 0) yield return false;', ') < 0) yield return true;'],
    ['rcl', 'walk threw accepted', 'if (ws != 1) { c[kRcRefused]++;', 'if (ws == 3) { c[kRcRefused]++;'],
    ['rcl', 'facts ignore the walk', 'RcWalk keepF = sRcOp; if (sw != null) sRcOp = sw.W;', 'RcWalk keepF = sRcOp;'],
    ['rcl', 'sRcOp not restored', 'finally { sRcOp = keepF; }', ''],
    ['rcl', 'no stale check', 'string st = RcStale(id, vector, swGen);', 'string st = null;'],
    ['rcl', 'stale ignores the lot ids', '!FrozenPageOutCore.SameIds(census, now)', 'false'],
    ['rcl', 'unreadable stamp not stale', 'g == 0 || g != gen', 'g != gen'],
    ['rcl', 'stale not counted', 'c[kRt2 + 5]++;', ''],
    ['rcl', 'stale answer not a retry', 'changed since the walk began (retry)"', 'changed since the walk began"'],
    ['rcl', 'stamp skips household Sims', 'UdPlayer(s) ? RcGenSim(s, lot) :', 'false ? RcGenSim(s, lot) :'],
    ['rcl', 'stamp skips Sims on the lot', 's.LotCurrent == lot ? RecloudTriggerCore.Mix(2, (long)s.ObjectId.Value) : 0;', '0;'],
    ['rcl', 'stamp ignores the camera band', 'h = RecloudTriggerCore.Mix(h, RecloudTriggerCore.CamNear(', 'h = RecloudTriggerCore.Mix(h, 0 & RecloudTriggerCore.CamNear('],
    ['rcl', 'stamp ignores the in-use set', 'h = RecloudTriggerCore.Mix(h, used);', ''],
    ['rcl', 'stamp ignores ActorsUsingMe', 'g.InUse || (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0))) unchecked', 'g.InUse)) unchecked'],
    ['rcl', 'stamp: Sim distance band from raw cells', 'bool near = RecloudTriggerCore.Near(CldDist(s.Position, lot), RtOutM());', 'bool near = false;'],
    ['rcl', 'stamp: route end band dropped', 'RecloudTriggerCore.Near(CldDist(e, lot), RtOutM()) ? RecloudTriggerCore.kEndNear', 'false ? RecloudTriggerCore.kEndNear'],
    ['rcl', 'stamp: no routing component counts as no route', 'if (rc == null) end = RecloudTriggerCore.kEndUnknown;', 'if (rc == null) end = RecloudTriggerCore.kEndNone;'],
    ['rcl', 'stamp: queued targets ignored', 'if (t != null && t.LotCurrent == lot) targets = true;', ''],
    ['rcl', 'stamp: posture container ignored', 'pc != null && pc.LotCurrent == lot)', 'false)'],
    ['rcl', 'refs share a step with the walks', 'phase = 1; return -1;', 'phase = 1;'],
    ['rcl', 'drop slices keep 10 ms for our jobs', 'RcSliceTick(s, RtBudget(s.Id, RecloudCore.kSliceBudgetUs))', 'RcSliceTick(s, RecloudCore.kSliceBudgetUs)'],
    ['fpo', 'F steps keep 10 ms for our jobs', 'RtBudget(id, FrozenPageOutCore.kFBudgetUs)', 'FrozenPageOutCore.kFBudgetUs'],
    ['fpoc', 'Drive ignores yield false', 'if (!it.Current) return kRunMore;', ''],
    ['rt', 'budget not 1 ms for our jobs', 'return RtOurs(id) ? RecloudTriggerCore.kSliceUs : us;', 'return us;'],
    ['rt', 'round not sliced', 'long until = now + RecloudTriggerCore.kSliceUs;', 'long until = long.MaxValue;'],
    ['rt', 'household walk cap ignored', 'if (st == 0) p.Complete = false;', ''],
    ['rt', 'hh-out ignores the exemption', 'RcIsOut(l.LotId) && FarLotExempt(l)) n++;', 'RcIsOut(l.LotId)) n++;'],
    ['rt', 'round cost not counted', 'finally { RtMax(kRt2, CbNowUs() - t0); }', 'finally { }'],
  ];
  for (const [f, n, a, b] of wire) {
    const S = { ...files };
    if (!S[f].includes(a)) { console.log(`FAIL wiring mutation anchor missing: ${n}`); survived++; continue; }
    S[f] = S[f].replace(a, b);
    const caught = shapes(S).some(([, ok]) => !ok);
    console.log(`${caught ? 'killed' : 'SURVIVED'} wiring mutation: ${n}`);
    if (!caught) survived++;
  }
  const total = muts.length + wire.length;
  console.log(`mutations: ${total - survived} killed, ${survived} survived`);
  process.exit(survived ? 1 : 0);
}

if (!run(core, '') || bad) process.exit(1);
console.log(`recloudtrigger source shape ok (${shape.length} checks)`);
