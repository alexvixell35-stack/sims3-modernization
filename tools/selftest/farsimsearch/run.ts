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
assert.equal(q.split('FqMakeOne((SocialComponent)').length - 1, 1, 'one wake attempt per call');
assert.ok(!/RandomUtil|\bRandom\b/.test(q.replace(/\/\/ .*?(?=using|public|static|case)/g, '')) , 'the search code draws no random number');
has(q, 'return FS.MayWake(IsPlayerDesc(L[i]), L[i].CreatedSim != null, L[i].IsValidDescription);', 'candidate scope = the shared predicate (unknown = player)');
has(q, 'FS.Decide(true, FqAway(), IsPlayerSim(asker), kind,', 'the asker is player scope');
has(src('FarSimShadow.cs'), 'if (FqOppTie(act, s)) return true;', 'a Sim named by a household opportunity is tied');
has(src('FarSimT4.cs'), 'return Ft4HumanAgeOk(d) && FwOccultOk(d);', 'every take asks the occult rule');
has(src('FarSimT4.cs'), 'if (sFt4AsPlaced != id && FrbAt(', 'farrebuildunseen does not move the footpath a search chose');
has(src('FarSimWho.cs'), 'd.OccultManager != null, d.OccultManager != null ? (uint)d.OccultManager.CurrentOccultTypes : 0u, d.IsAlien', 'occult by EA\'s manager');
console.log('farsimsearch: cores and hook lines ok');
