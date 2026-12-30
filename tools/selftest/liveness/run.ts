// Offline self-check of the game-independent rules of liveness
// (mods/ts3fixes/src/LivenessCore.cs, docs/1002 §3, §6.1). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/liveness/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'liveness-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'LivenessTest.cs'), src('LivenessCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// game side, pinned by text (far-review-1212 M4): the party put-back leaves a count and a capped line, in a slot no mirror overwrites
import { readFileSync } from 'node:fs';
import assert from 'node:assert/strict';
const lv = readFileSync(src('Liveness.cs'), 'utf8').replace(/\s+/g, ' ');
assert.ok(lv.includes('if (back != null) { candidateHosts.AddRange(back); LgPutBack(back.Count, npcPartyType); }'), 'RiHook counts the hosts it puts back');
assert.ok(lv.includes('if (kLgHostsBack < c.Length) c[kLgHostsBack] += n; if (sLgBackLines++ < kLgBackLogCap) DiagLine("npcparty: far hosts put back "'), 'count and capped line');
const slot = Number(/const int kLgHostsBack = (\d+)/.exec(lv)![1]), mirrorEnd = Number(/const int kLgSlots = (\d+)/.exec(lv)![1]) + 16;
assert.ok(slot >= mirrorEnd + 12 && slot <= 9231, `put-back slot ${slot} is a spare liveness slot, outside the liveness (16) and livecensus (11 + errors) mirrors and 9308-9323`);
assert.ok(lv.includes('// live-swaps: LgPartyHook 3'), 'the live check asks for the three party swaps (M1)');
// return-table F2 (farsimaway): the game side asks the rules, the crowd's list and the hidden spot; no make outside LaBring
assert.ok(lv.includes('return EcCands(at, EventCrowdCore.SRemoved);'), 'candidates are the festival crowd\'s removed source');
assert.ok(lv.includes('if (!LaOn() || DrHeld() || !(stamp ? sLg.AwayDue(us) : sLg.AwayFree(us))) return null;'), 'no list with the switch off, in pause or save, or twice a second');
assert.ok(lv.includes('LivenessCore.AwayMay(LaOn(), DrHeld(), IsPlayerDesc(d), d.CreatedSim != null,'), 'scope and body are asked again at the make');
assert.ok(lv.includes('if (!LivenessCore.AwayMake(may, hasSpot, unseen, budget)) return null;') && lv.includes('bool unseen = may && hasSpot && UfPosUnseen(spot, kUfSimRadiusM);'), 'made only at a hidden spot');
assert.equal(lv.split('EcMake(').length - 1, 1, 'one make site');
assert.ok(lv.includes('if (was && !CbOut(home)) sLg.A[LivenessCore.APaged]++;'), 'a home paged in by a make is counted (must be 0)');
assert.ok(lv.includes('static bool LaOn() { return ShortcutOn("farsimaway") && sFs != null && FsoLive(); }'), 'switch');
const fx = readFileSync(src('Fixes.cs'), 'utf8'), ins = readFileSync(src('Instantiator.cs'), 'utf8');
assert.ok(fx.includes('case "farsimaway": return Instantiator.kFarSimAway;') && /public static bool kFarSimAway = true;/.test(ins), 'farsimaway is ON by default (far-Sim set, clouding release 2026-12-16)');
// far-park-crowd-1213: the floor asks the venue near the viewers before the radius count can stop it
assert.ok(!lv.includes('if (sLg.Need(live, target) == 0) return false;'), 'the radius count alone no longer ends the floor check');
assert.ok(lv.includes('Lot venue = LgVenue(rCm, hour, out gap); if (sLg.Short(live, target, venue != null ? (int)gap : 0) == 0) return false;'), 'venue gap goes into LivenessCore.Short');
assert.ok(lv.indexOf('LgVenue(rCm, hour, out gap)') < lv.indexOf('if (venue == null) return false;'), 'venue first');
assert.ok(lv.includes('IsPlayerSim(s) || World.IsObjectOnScreen(s.ObjectId) || s.SimDescription == null'), 'a parked Sim on screen is no floor candidate (no pop-in), player Sims never');
assert.ok(lv.includes('bool forVenue = sLg.Need(live, target) == 0;') && (lv.match(/if \(forVenue\) sLgForVenue\[x\.Id\] = venue;/g) ?? []).length === 3, 'all three wake paths mark a venue wake (the away bring too: cand-review-1213)');
assert.ok(lv.includes('LivenessCore.IsArrived(gone, !gone && FsDistCm(s.Position) <= rCm, fv, !gone && fv && (s.LotCurrent == v || (v.ReferenceList != null && v.ReferenceList.Contains(s))))'), 'a venue wake stays pending until EA counts it');
assert.ok(lv.includes('sLg.Clear(); sLgForVenue.Clear();'), 'the venue table is dropped at reset');
// cand-review-1213, where far-park-crowd meets farsimaway: residents of homes that are out have no far record, so "nobody is far" must ask farsimaway too
assert.ok(lv.includes('if (forVenue && sFt4.Count == 0 && (!FrOn() || Fp.Count == 0) && !LaOn()) return false;'), 'the venue-first floor still runs when only away Sims can come');
// cand-review-1213 F-E: the host cap counts footpath searches, not found spots (no hidden spot = every candidate searched in one EA call)
assert.ok(!lv.includes('AwayHostMore(sLaHostSpot.Count)') && lv.includes('if (d.CreatedSim != null || !LivenessCore.AwayHostMore(awayTried)) continue;')
  && lv.includes('awayTried++; // counted before the search') && lv.indexOf('awayTried++;') < lv.indexOf('if (!LaSpot(home, out spot)) continue;'), 'away hosts: the cap counts searches');
// gapb-liveness force ops: the pick asks the household / selected / unknown-scope rule
assert.ok(lv.includes('if (LivenessCore.ForceMay(sFt4.Has(id), c != null, IsPlayerDesc(d) || d.Household == act, c != null && c == PlumbBob.SelectedActor, d.Household != null && act != null)) { why = null; return d; }'), 'force ops arm only NPC records of known scope');
console.log('liveness: source pins ok');
