// Every [Tunable] bool in mods/ts3fixes needs a TUNING_XML entry (tools/setup/build-fixes.ts) equal to its source default, and
// every XML key needs a source field: a lane that adds a switch without its XML default, or flips one side, fails the build.
//   node tools/setup/tuning-defaults.ts --self-test   (fixture cases + the real build-fixes.ts XML against mods/ts3fixes/src)
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

// default-false switches that predate this check and have no XML entry (absent = source default False; adding them would change the
// tuningDigest pinned in builds.json): never extend this list, add the XML line instead
const NO_XML_FALSE = new Set(['kPetStartleSkip', 'kPetArrivePoint', 'kStrayLeave', 'kLwishLog', 'kCarTrip', 'kCarTripLog', 'kRhImportCacheVerify', 'kFireGreet']);

// Mutants (node tools/harness/run-mutants.ts tools/setup/tuning-defaults.ts --check "node tools/setup/tuning-defaults.ts --self-test"):
// mutant: ["flipped default passes","else if (x[1].toLowerCase() !== m[2]) bad.push","else if (false) bad.push"]
// mutant: ["orphan XML key passes","&& !seen.has(m[1])) bad.push","&& false) bad.push"]
// mutant: ["switch on in the source needs no XML line","if (!(m[2] === 'false' && NO_XML_FALSE.has(m[1]))) bad.push","if (!NO_XML_FALSE.has(m[1])) bad.push"]
// mutant: ["--on accepts a name that is not a False tuning","if (!xml.includes(off)) throw","if (false) throw"]
// mutant: ["--on sets a key the XML does not hold","if (!line.test(xml)) throw","if (false) throw"]
export const tuningDefaultProblems = (xml: string, sources: { f: string; text: string }[]): string[] => {
  const bad: string[] = [], seen = new Set<string>();
  for (const { f, text } of sources)
    for (const m of text.matchAll(/\[Tunable\]\s*public static bool (k\w+)\s*=\s*(true|false)\s*;/g)) {
      seen.add(m[1]);
      const x = new RegExp(`<${m[1]} value="(True|False)" />`).exec(xml);
      if (!x) { if (!(m[2] === 'false' && NO_XML_FALSE.has(m[1]))) bad.push(`${f}: [Tunable] ${m[1]} = ${m[2]} is not in TUNING_XML: add <${m[1]} value="${m[2] === 'true' ? 'True' : 'False'}" />`); }
      else if (x[1].toLowerCase() !== m[2]) bad.push(`${f}: ${m[1]} source default ${m[2]} but TUNING_XML ${x[1]}`);
    }
  for (const m of xml.matchAll(/<(k\w+) value="(?:True|False)" \/>/g)) if (m[1] !== 'kInstantiator' && !seen.has(m[1])) bad.push(`TUNING_XML ${m[1]} has no [Tunable] bool in the sources`);
  return bad;
};

// build-fixes.ts --on: kA = that False tuning True; kA=value = any tuning to that value. Throws on a name TUNING_XML does not hold.
export const applyOn = (xml: string, names: string[]): string => {
  for (const n of names) {
    const [key, value] = n.split('=');
    if (value !== undefined) { // any tuning, e.g. kAutUnseenPacePct=50 or kAutLive=False
      const line = new RegExp(`<${key} value="[^"]*" />`);
      if (!line.test(xml)) throw new Error(`--on: ${key} is not in TUNING_XML`);
      xml = xml.replace(line, `<${key} value="${value}" />`);
      continue;
    }
    const off = `<${n} value="False" />`;
    if (!xml.includes(off)) throw new Error(`--on: ${n} is not a False tuning in TUNING_XML`);
    xml = xml.replace(off, `<${n} value="True" />`);
  }
  return xml;
};

export const readSources = (root: string) => { const d = join(root, 'mods', 'ts3fixes', 'src'); return readdirSync(d).filter(f => f.endsWith('.cs')).map(f => ({ f, text: readFileSync(join(d, f), 'utf8') })); };

if (process.argv[2] === '--self-test') {
  const t = (x: string[], n: number, what: string) => { if (x.length !== n) { console.error(`FAIL ${what}: ${x.length} problems, want ${n}\n${x.join('\n')}`); process.exit(1); } };
  const src = [{ f: 'A.cs', text: '[Tunable] public static bool kOn = true;\n[Tunable] public static bool kOff = false;' }];
  t(tuningDefaultProblems('<kOn value="True" />\n<kOff value="False" />', src), 0, 'match');
  t(tuningDefaultProblems('<kOff value="False" />', src), 1, 'missing true switch');
  t(tuningDefaultProblems('<kOn value="True" />', src), 1, 'missing false switch');
  t(tuningDefaultProblems('<kOn value="False" />\n<kOff value="False" />', src), 1, 'flipped default');
  t(tuningDefaultProblems('<kOn value="True" />\n<kOff value="False" />\n<kGone value="True" />', src), 1, 'orphan XML key');
  t(tuningDefaultProblems('', [{ f: 'B.cs', text: '[Tunable] public static bool kFireGreet = true;' }]), 1, 'grandfathered name flipped to true needs XML');
  t(tuningDefaultProblems('', [{ f: 'B.cs', text: '[Tunable] public static bool kFireGreet = false;' }]), 0, 'grandfathered false needs no XML');
  const on = applyOn('<kA value="False" />\n<kN value="5" />', ['kA', 'kN=7']);
  if (on !== '<kA value="True" />\n<kN value="7" />') { console.error(`FAIL applyOn: ${on}`); process.exit(1); }
  for (const bad of [['kGone'], ['kN'], ['kGone=1']]) { let threw = false; try { applyOn('<kA value="False" />\n<kN value="5" />', bad); } catch { threw = true; } if (!threw) { console.error(`FAIL applyOn accepted ${bad}`); process.exit(1); } }
  const root = resolve(import.meta.dirname, '..', '..');
  const m = /const TUNING_XML = `([^`]*)`;/.exec(readFileSync(join(root, 'tools', 'setup', 'build-fixes.ts'), 'utf8'));
  if (!m) { console.error('FAIL: no TUNING_XML in build-fixes.ts'); process.exit(1); }
  const real = tuningDefaultProblems(m[1], readSources(root));
  t(real, 0, 'real tree');
  console.log('tuning-defaults self-test OK');
}
