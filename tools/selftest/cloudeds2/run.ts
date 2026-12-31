// Offline self-check of docs/389 S2 (clouded scans): MtSweep (CloudedMapTag.cs) and CbLotIds (CloudedBorn.cs), pasted from the
// sources into S2Test.cs, must answer as r2j's every-frame sweep / per-index LotObject loop. Plus source shape of the other S2
// parts (fill early-out, data-object note at the replay, service verdict cache, the three LotObjects callers). Windows (.NET csc).
//   node tools/selftest/cloudeds2/run.ts            equivalence + shape
//   node tools/selftest/cloudeds2/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'latin1').replace(/\r\n/g, '\n');
const born = rd('CloudedBorn.cs'), maptag = rd('CloudedMapTag.cs'), census = rd('CloudedCensus.cs'), fp = rd('CloudedFingerprint.cs'), rc = rd('CloudedRecloud.cs');

function pick(src: string, start: RegExp, what: string): string {
  const m = start.exec(src);
  if (!m) throw new Error(`${what} not found`);
  const end = src.indexOf('\n        }\n', m.index);
  if (end < 0) throw new Error(`${what}: no end`);
  return src.slice(m.index, end + 11);
}
const sweep = pick(maptag, /        static int sMtAdds, sMtSwAdds = -1;\n/, 'MtSweep');
const lotIds = pick(born, /        static ulong\[\] CbLotIds\(ulong id, out int n\)\n/, 'CbLotIds');

function run(a: string, b: string, tag: string): boolean {
  const c = join(out, `cloudeds2-host${tag}.cs`), exe = join(out, `cloudeds2-test${tag}.exe`);
  writeFileSync(c, `using System;\nusing System.Collections.Generic;\nnamespace Ts3Fixes {\n    static partial class Host {\n${a}\n${b}\n    }\n}\n`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'S2Test.cs'), c],
    { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill
}

const count = (s: string, re: RegExp) => (s.match(re) || []).length;
const shape: [string, boolean][] = [
  ['maptag: every reattach-list add bumps sMtAdds', count(maptag, /sMt\[t\] = r;/g) === count(maptag, /sMt\[t\] = r; sMtAdds\+\+;/g) && count(maptag, /sMt\[t\] = r;/g) === 3
    && !/sMt\.Add\(/.test(maptag)],
  ['maptag: reset forces the next sweep', /sMtSwAdds = -1; \}/.test(maptag)],
  ['fill: skipped only when the sliced queue would drop the answer, before the scan',
    /if \(sSpiQueue\.Count != 0 \|\| sSpiFlight != 0\) \{ CxSkip\("fill"\); return; \}[^\n]*\n\s*ulong best = 0;/.test(born)
    && /if \(SpiOn\(\) && !CslDeferred\(best\)\) \{ if \(sSpiQueue\.Count == 0 && sSpiFlight == 0\) SpiWantLot\(best/.test(born)],
  ['fill: backoff test equals CbBackedOff', /static bool CbBackedOff\(ulong id\) \{ long t; return sCbBackoff\.TryGetValue\(id, out t\) && CbNowUs\(\) < t \|\| Ga2Held\(id\); \}/.test(born)
    && /long bo; if \(\(sCbBackoff\.TryGetValue\(id, out bo\) && fillNow < bo\) \|\| RcIsOut\(id\) \|\| RcSlicing\(id\) \|\| Ga2Held\(id\)\) continue;/.test(born)],
  ['checks: no per-frame data-object note; noted before a replay and before an unreplayed check leaves',
    !/if \(sCbChecks\.Exists\(c => !c\.Replayed\)\) \{ if \(!GameStates\.IsEditTownState\) CbWbdNote/.test(born)   // N2 renamed the call to CbWbdNoteJ; CbWbdNote prefixes both
    && /if \(lot != null && !k\.Replayed && wbdNote\) \{ wbdNote = false; wbdNotes\+\+; CbWbdNoteJ\(\); \}[^\n]*\n\s*if \(lot != null && !k\.Replayed\)\n\s*\{\n\s*k\.Replayed = true;/.test(born)
    && /if \(!k\.Replayed && wbdNote\) \{[^\n]*CbWbdNoteJ\(\); \}[^\n]*\n\s*sCbChecks\.RemoveAt\(i\);/.test(born)
    && /else if \(GameStates\.IsEditTownState\) wbdNote = false;/.test(born)],
  ['services: verdict per type = ServiceCounts with explicit true, answer false; both reads kept in order',
    /ServiceCounts\(chain\.ToArray\(\), true, false\)/.test(census) && /bool expl = CldExplicitRequest\(s, lot\), answer = s\.IsServiceRequested\(lot\);/.test(census)
    && /if \(ignored \? expl && answer : answer\) return CloudedCore\.kYes;/.test(census)],
  ['services: key lookup only for Dictionary<ulong, non-bool struct>', /sCldLotsReqByKey = ga != null && ga\[0\] == typeof\(ulong\) && ga\[1\]\.IsValueType && ga\[1\] != typeof\(bool\);/.test(census)],
  ['LotObjects callers: CbStateMk, FpPageIn, RcFxOnList use CbLotIds, the per-index loops left elsewhere only',
    /ulong\[\] vids = CbLotIds\(id, out vn\);[^\n]*\n\s*for \(int i = 0; i < vn; i\+\+\)\n\s*\{\n\s*ObjectGuid o = new ObjectGuid\(vids\[i\]\);\n\s*string key; uint kt = 0;/.test(born)
    && /ulong\[\] vids = CbLotIds\(id, out vn\);/.test(fp) && !/CloudedIc\.LotObject\(/.test(fp)
    && /foreach \(ulong o in CbLotIds\(id, out n\)\) on\[o\] = true;/.test(rc)],
];

let bad = 0;
for (const [what, ok] of shape) if (!ok) bad++, console.log(`FAIL shape: ${what}`);
if (!run(sweep, lotIds, '')) bad++;

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string][] = [
    ['sweep gate ignores adds', once(sweep, '&& adds == sMtSwAdds', ''), lotIds],
    ['sweep gate ignores Gen', once(sweep, 'gen == sMtSwGen && ', ''), lotIds],
    ['sweep add count taken after the sweep', once(sweep, 'sMtSwAdds = adds;', 'sMtSwAdds = sMtAdds;'), lotIds],
    ['lotids trusts a moved count', sweep, once(lotIds, 'CloudedIc.LotObjects(Lo(id), Hi(id), a) == n', 'CloudedIc.LotObjects(Lo(id), Hi(id), a) >= 0')],
    ['lotids skips the fallback', sweep, once(lotIds, 'for (int i = 0; i < n; i++) a[i] = CloudedIc.LotObject(Lo(id), Hi(id), i);', '')],
  ];
  let survived = 0;
  muts.forEach(([n, a, b], i) => { if (!isKilled(n, () => run(a, b, `-m${i}`))) survived++; });
  if (survived) bad++;
  else console.log(`cloudeds2: ${muts.length} mutations killed`);
}
console.log(bad ? `cloudeds2: ${bad} FAIL` : `cloudeds2: shape ${shape.length} ok`);
process.exit(bad ? 1 : 0);
