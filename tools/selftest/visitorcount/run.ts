// docs/12387 clouded-lot visitor counter: the pure rules (CloudedVisitorCountCore.cs) and the source shape that keeps the
// counter free of side effects. Windows (.NET Framework csc).
//   node tools/selftest/visitorcount/run.ts            rules + source shape
//   node tools/selftest/visitorcount/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const G = 'CloudedVisitorCount.cs', C = 'CloudedVisitorCountCore.cs', S = 'CloudedSpecial.cs', T = 'CloudedRecloudTrigger.cs';
const Z = 'CloudedResort.cs', K = 'CloudedRecloud.cs';
const N = 'CloudedCensus.cs', H = 'CloudedHbSailLive.cs', D = 'HouseholdDeeds.cs', M = 'CloudedHouseholdMade.cs';
type Src = Record<string, string>;
const real: Src = Object.fromEntries([G, C, S, T, Z, K, N, H, D, M, 'Instantiator.cs', 'Fixes.cs'].map(f => [f, rd(f)]));

const rules = (core: string, tag: string): boolean => {
  const c = join(out, `visitorcount-core${tag}.cs`), exe = join(out, `visitorcount-test${tag}.exe`);
  writeFileSync(c, core);
  const stdio = tag ? 'ignore' : 'inherit';
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'VisitorTest.cs'), c], { stdio });
  return testPasses(exe, tag, 60000); // selftest-pure-ok: a hang limit only; a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
};

const SHAPES: [string, string, string][] = [
  ['off: one test, nothing else', G, 'if (!ShortcutOn("cloudedvisitorcount")) return;'],
  ['switch default off', 'Instantiator.cs', 'kCloudedVisitorCensus = false;'],
  ['quiet while it runs', G, 'try { sRvQuiet = true; RvBody(t0); }'],
  ['quiet ends with it', G, 'finally\n            {\n                sRvQuiet = false;\n'],
  ['no link note', S, 'if (!sRvQuiet) sSpLinkSeen[lot.LotId] = own;'],
  ['no warp counter or log line', S, 'if (why == null || sRvQuiet) return why;'],
  ['no link re-read asked', S, 'if (r == CloudedCore.kUnknown && !sRvQuiet) sSpLinkAsked |= kind;'],
  ['no route counter', T, 'if (!sRvQuiet) PatchCounters()[CloudedLimits.kCtrRtDist + stage]++;'],
  ['no NPC pass or cancel', T, 'if (p.Census == null) { string hold = RtNpcHold('],
  ['the holders do not count as Sims on the lot', T, 'finally { sRkScan = null; }\n            if (p.Census != null) f.SimsOn = CloudedCore.kNo;'],
  ['quiet resort: owned venue not counted', Z, '{ if (!sRvQuiet) sRzMarkKept++; return CloudedCore.kYes; }\n                ResortManager'],
  ['quiet resort: unreadable check-ins not counted', Z, 'if (c == null) { if (!sRvQuiet) sRzMarkKept++;'],
  ['quiet resort: mark not counted', Z, 'if (!sRvQuiet) { if (born) sRzMarkYes++; else sRzMarkKept++; }'],
  ['quiet resort: no mark log line', Z, 'if (!sRvQuiet) CbDiag("cloudedresort: mark'],
  ['quiet resort: throw not counted', Z, '(kept)"); if (!sRvQuiet) sRzMarkKept++;'],
  ['quiet task walk: not counted', K, 'if (!sRvQuiet)   // the visitor counter\'s walks are not the job\'s\n                {\n                int[] c = PatchCounters();'],
  ['the lot loop is sliced', G, 'p.Next = CloudedVisitorCountCore.Slice(p.Next, p.Lots.Count, CbNowUs, until, '],
  ['not done: next step', G, 'if (p.Next < p.Lots.Count) return;'],
  ['a dropped sample is not summed, retried soon, counted', G, 'if (!RtGate(now, false)) { sRvRound = null; sRvDropped++; sRvNext = now + kRvRetryUs; return; }'],
  ['a round not started is counted', G, '{ sRvDeferred++; return; }'],
  ['drop counts are printed', G, '" dropped=" + sRvDropped + " deferred=" + sRvDeferred'],
  ['quiet: no distance noted or logged', T, 'if (sRvQuiet) return m;'],
  ['quiet: no lod latch', N, 'catch (Exception) { if (!sRvQuiet) sCldNoLod = true; }'],
  ['quiet: no lod noted or logged', N, 'if (!sRvQuiet && lod != sCldLodSeen)'],
  ['quiet: no sail keep set written', H, 'if (!sRvQuiet) { k.Kept = kept; k.Rh = RkOn(port) ? sRkKeep : null; }'],
  ['quiet resort: no throw log line', Z, 'catch (Exception x) { if (!sRvQuiet) DiagLine('],
  ['quiet: no deed log latch', D, '!known && !sRvQuiet &&'],
  ['quiet: no household record load', M, 'if (sRvQuiet && !sHmLoaded) return true;'],
  ['a world load clears it', G, 'sRvSum = new CloudedVisitorCountCore.Sum(); }'],
];
const missing = (s: Src) => SHAPES.filter(([, f, t]) => !s[f].includes(t)).map(([n]) => n);

let bad = 0;
if (!rules(real[C], '')) { bad++; console.log('FAIL rules'); }
for (const m of missing(real)) { bad++; console.log('FAIL source shape: ' + m); }

if (process.argv.includes('--mutate')) {
  const MUTS: [string, string, string][] = [
    ['deer after role', 'deer ? kDeer : raccoon', 'deer && !role ? kDeer : raccoon'],
    ['raccoon dropped', 'raccoon ? kRaccoon :', ''],
    ['unicorn dropped', 'unicorn ? kUnicorn :', ''],
    ['wild horse dropped', 'wildHorse ? kHorse :', ''],
    ['stray dropped', 'stray ? kStray :', ''],
    ['role dropped', 'role ? kRole :', ''],
    ['service dropped', 'service ? kService :', ''],
    ['household counted', 'return hh ? kHh :', 'return'],
    ['related counted', 'tied ? kTied :', ''],
    ['plain NPC counted', '(mask & (1 << kOther)) != 0 ? kNotVisitor :', ''],
    ['empty lot counted', 'mask != 0 ? kVisitors : kNone', 'kVisitors'],
    ['another reason counted', 'if (free)\n', 'if (true)\n'],
    ['script without service', ' && (mask & (1 << kService)) != 0', ''],
    ['on lot lost', 'if (onLot) s[kOnLot]++;', ''],
    ['passing lost', 'if (crossOnly) s[kPassing]++;', ''],
    ['peak is the last', 'if (s[i] > peak[i]) peak[i] = s[i];', 'peak[i] = s[i];'],
    ['average is the sum', '(double)total[i] / Samples', '(double)total[i]'],
    ['no bound', 'if (now() >= until) break;', ''],
    ['a lot skipped at the bound', 'if (now() >= until) break;', 'if (now() >= until) { next++; break; }'],
    ['late check', 'while (next < count) { visit(next++);', 'while (next < count && now() < until) { visit(next++);'],
  ];
  let killed = 0, total = 0;
  MUTS.forEach(([name, from, to], i) => {
    total++;
    if (isKilled(name, () => rules(once(real[C], from, to), `-m${i}`))) killed++; else bad++;
  });
  for (const [name, f, t] of SHAPES) {
    total++;
    if (missing({ ...real, [f]: real[f].split(t).join('') }).includes(name)) killed++;
    else { bad++; console.log('SURVIVED shape ' + name); }
  }
  total++;   // moved, not removed: the reset still runs, but a throw skips it
  const moved = real[G].replace('sRvQuiet = false;\n', '').replace('finally\n', () => 'sRvQuiet = false;\n            finally\n');
  if (moved !== real[G] && missing({ ...real, [G]: moved }).includes('quiet ends with it')) killed++;
  else { bad++; console.log('SURVIVED quiet reset moved out of finally'); }
  console.log(`visitorcount mutations: ${killed}/${total} killed`);
}
console.log(bad ? `visitorcount: ${bad} FAIL` : 'visitorcount ok');
process.exit(bad ? 1 : 0);
