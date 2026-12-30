// Offline self-check of the far opportunity search and the occult rule (mods/ts3fixes/src/FarSimSearchCore.cs, FarSimWhoCore.cs,
// docs/handoff/far-search-1212.md), plus the few source lines that tie the cores to EA's calls. Windows (.NET Framework csc).
//   node tools/selftest/farsimsearch/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import assert from 'node:assert/strict';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimsearch-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimSearchTest.cs'),
  join(SRC, 'FarSimSearchCore.cs'), join(SRC, 'FarSimWhoCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const src = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\s+/g, ' ');
const q = src('FarSimSearch.cs');
const has = (text: string, part: string, why: string) => assert.ok(text.includes(part), why);
has(q, 'List<Sim> r = FindOrig(simType, max, data, targetLTR, disallowedSim); if (sFqBypass || r == null || !ShortcutOn("farsimsearch") || FqAway() == 0) return r;',
  'nobody away or switch off: EA\'s own list, before any other work');
has(q, 'if (made == null) return r;', 'nothing made live: EA\'s own list');
has(q, 'DiagLine(FS.LiveLine(s.SimDescription.SimDescriptionId));', 'proof line with the id, shipped logger');
assert.equal(q.split('FqMakeOne((SocialComponent)').length - 1, 1, 'one wake attempt per call');
assert.ok(!/RandomUtil|\bRandom\b/.test(q.replace(/\/\/ .*?(?=using|public|static|case)/g, '')) , 'the search code draws no random number');
has(q, 'return FS.MayWake(IsPlayerDesc(L[i]), L[i].CreatedSim != null, L[i].IsValidDescription);', 'candidate scope = the shared predicate (unknown = player)');
has(q, 'FS.Decide(true, FqAway(), IsPlayerSim(asker), kind,', 'the asker is player scope');
has(src('FarSimShadow.cs'), 'if (FqOppTie(act, s)) return true;', 'a Sim named by a household opportunity is tied');
has(src('FarSimT4.cs'), 'static bool Ft4AgeOk(SimDescription d) { return (Ft4HumanAgeOk(d) || FchAgeOk(d)) && FwOccultOk(d); }', 'every take asks the occult rule');
has(src('FarSimT4.cs'), 'if (sFt4AsPlaced != id && FrbAt(', 'farrebuildunseen does not move the footpath a search chose');
has(src('FarSimWho.cs'), 'd.OccultManager != null, d.OccultManager != null ? (uint)d.OccultManager.CurrentOccultTypes : 0u, d.IsAlien', 'occult by EA\'s manager');
// far-review-1212, far-search findings 1 and 2
const who = src('FarSimWho.cs');
has(who, 'catch (Exception) { PatchCounters()[kFwhoErrors]++; }', 'a failed refusal count has its own slot');
assert.ok(!who.includes('FqErrors'), 'the refusal count does not touch the search\'s must-be-0 error slot');
const errSlot = Number(/const int kFwhoErrors = (\d+)/.exec(who)![1]);
assert.ok(errSlot >= 9291 && errSlot <= 9299, `refusal-count error slot ${errSlot} is free in the far-search reserve (9256-9265 search, 9290 page-in; reasons 9552-9574, needs-page 9575 moved off buffgrid)`);
has(q, 'if (foot && d.CreatedSim == null && sFt4.Has(id)) { if (had) sFt4Pos[id] = old; else sFt4Pos.Remove(id); }', 'a failed search wake does not leave the footpath as the record\'s place');
// docs/handoff/far-household-1212.md F7: the claims source
has(q, 'static readonly FqSource[] sFqSources = { new FqFar(), new FqClaim() };', 'claims are a source, after the far records');
has(q, 'public override int Count { get { return UdOn() ? sDs.Count : 0; } }', 'claims count only with the unload stub on');
has(q, 'if (d == null || DrFar(r) || !UD.ClaimWakes(d.CreatedSim != null, false, DrReturnable(d), home != null && UdAway(d, home))) continue;',
  'claim candidate: no far take, no Sim that still fades, the claim-wake rule (returnable holds the scope test, away)');
has(src('DesimReturn.cs'), 'return UD.RetDecide(hasSim, IsPlayerDesc(d), clouded,', 'returnable asks the shared scope predicate');
has(q, 'return FS.Place(proxy, false, true, foot, foot && CaOut(LotManager.GetLotAtPoint(at)));',
  'claim place: footpath by the rule, never the clouded home, never a proxy home');
has(q, 'sNoYield++; sDrMaking = d.SimDescriptionId; try { Sim s = d.Instantiate(at); if (s != null) s.AttemptToPutInSafeLocation(false); } finally { sDrMaking = was; sNoYield--; DsKeep(d, had); }',
  'claim make: synchronous, marked as the return\'s');
// docs/handoff/far-sim-1212e.md 5, cand-1212e-ea-1213: Place asks the arrival guard's test, so a Sim is never built on a lot the guard calls out
const code = readFileSync(join(SRC, 'FarSimSearch.cs'), 'utf8').split(/\r?\n/).filter(l => !/^\s*\/\//.test(l)).join(' ').replace(/\s+/g, ' ');
has(code, 'bool spotOut = !known || CaOut(LotManager.GetLotAtPoint(at)), foot = false;', 'far place: the own spot asks the arrival guard\'s test');
has(code, 'int r = FS.Place(proxy, ph, spotOut, foot, foot && CaOut(LotManager.GetLotAtPoint(road)));', 'far place: the footpath lot asks the arrival guard\'s test');
assert.ok(!code.includes('CbOut(LotManager.GetLotAtPoint('), 'no place check is left on the clouded index alone');
const arrive = src('CloudedArrive.cs');
has(arrive, 'static bool CaOut(Lot lot) { return CaState(lot) != CloudedArriveCore.kLoaded; }', 'CaOut is the arrival guard\'s state test');
has(arrive, 'return CloudedArriveCore.State(RcSlicing(id) || FpoFrozen(id) || (sRcJob != null && sRcClearLot == id), SpiLoading(id), CbIndex(id) >= 0 || RcIsOut(id));',
  'the guard\'s state counts a drop in progress, a frozen page-out, a sliced load and a re-cloud in flight');
console.log('farsimsearch: cores and hook lines ok');
