// Offline self-check of the N2 create journal (docs/389 §4 N2): mods/ts3fixes/src/CloudedLotJournalCore.cs rules on toy worlds
// (journal == world query every frame), the glue's source shape, the cost-line regex cases. Windows (.NET Framework csc).
//   node tools/selftest/cloudedlotjournal/run.ts            rules + source shape + regex cases
//   node tools/selftest/cloudedlotjournal/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, tag: string): boolean {
  const c = join(out, `cloudedlotjournal-core${tag}.cs`), exe = join(out, `cloudedlotjournal-test${tag}.exe`);
  writeFileSync(c, core);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'JournalTest.cs'), c], { stdio: tag ? 'ignore' : 'inherit' });
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}

const core = readFileSync(join(SRC, 'CloudedLotJournalCore.cs'), 'utf8');
const glue = readFileSync(join(SRC, 'CloudedLotJournal.cs'), 'utf8');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8');
const nat = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded.cpp'), 'utf8');
const inl = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded-journal.inl'), 'utf8');
const stubs = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded-stubs.inl'), 'utf8');
const ini = readFileSync(join(ROOT, 'native', 'ts3native', 'ts3native.ini'), 'utf8');
const shape: [string, boolean][] = [
  ['native switch default 1 (ini) and read as == 1', /\r?\nLotJournal=1\r?\n/.test(ini) && /L"LotJournal", 0, ini\) == 1/.test(nat)],
  ['native gate: clouding live + clouded world open', /if \(!g_clLive \|\| !g_clDrWorld \|\| !obj\) return 1;/.test(inl)],
  ['native node returns 1 (the event walk goes on)', /static char __cdecl ClJnCreate[\s\S]*?ClJnPut\(o\[2\], o\[3\]\);\r?\n\s*return 1;/.test(inl)],
  ['ic version >= 9 and both icalls registered + stubbed', /CL_IC_VERSION = (9|[1-9][0-9]),/.test(nat) && /CloudedNative::LotJournal", \(const void\*\)ClIcLotJournal/.test(nat)
    && /CloudedNative::LotJournalId", \(const void\*\)ClIcLotJournalId/.test(nat) && /CL_STUB\(LotJournal, -1\), CL_STUB\(LotJournalId, 0\)/.test(stubs)],
  ['managed wrappers gated by CbLive + version 9', /public static int LotJournal\(int op, int arg\) \{ return Fixes\.CbLive\(\) && CloudedNative\.Version\(\) >= 9 \? CloudedNative\.LotJournal\(op, arg\) : -1; \}/.test(born)],
  ['ring off = today\'s query', /if \(head < 0\) \{ CbWbdNote\(sCbWbdOurs, sCbWbdForeign\); return; \}/.test(glue)],
  // S2 made the note lazy (before a replay / before an unreplayed check leaves): both sites call the journal note
  ['CbRunChecks calls the journal note, edit town still skipped', /bool wbdNote = sCbChecks\.Exists\(c => !c\.Replayed\);\s*if \(!wbdNote\) CbWbdSweep\(\);\s*else if \(GameStates\.IsEditTownState\) wbdNote = false;/.test(born)
    && (born.match(/ && wbdNote\) \{ wbdNote = false; wbdNotes\+\+; CbWbdNoteJ\(\); \}/g) || []).length === 2 && !/[^J]CbWbdNote\(sCbWbdOurs, sCbWbdForeign\)/.test(born.slice(born.indexOf('static void CbRunChecks'), born.indexOf('CxSkip("checks-wbd-note")')))],
  ['a new window (foreign note) arms the node and restarts with a query', /if \(into == sCbWbdForeign\) \{ sCbJn\.Seq = -1; CloudedIc\.LotJournal\(1, 0\); \}/.test(born)],
  ['world quit resets the journal state', /CbWbdJReset\(\);\s+\/\/ docs\/389 N2/.test(born)],
  ['foreign objects never reach ours', /if \(sCbWbdForeign\.ContainsKey\(o\.ObjectId\)\) continue;\r?\n\s*if \(!sCbWbdOurs\.ContainsKey/.test(glue)],
  ['cost lines capped at 200 per world', /if \(sCbJnLines < 200\)/.test(glue)],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log(`FAIL source shape: ${n}`); bad++; }

// regex cases for the queue fields (the format strings in CloudedLotJournal.cs and clouded-journal.inl)
const reHit = /clouded: cost wbdnote hit world-frames=\d+ world-queries=\d+/;
const reCost = /clouded: cost wbdnote frames=\d+ skipped=\d+ queries=\d+ checks=\d+ creates=\d+ maybes=\d+ misses=0 us=\d+/;
const reMiss = /clouded: lot-journal miss id=0x[0-9A-F]{16}/;
const reOn = /OK   clouded: lot journal LotJournal=1 \(object event 4 node via 0x936BC0/;
const cases: [RegExp, string, boolean][] = [
  [reHit, 'clouded: cost wbdnote hit world-frames=212 world-queries=9', true],
  [reHit, 'clouded: cost wbdnote frames=212 skipped=203 queries=9 checks=3 creates=2944 maybes=4 misses=0 us=5120', false],
  [reCost, 'clouded: cost wbdnote frames=212 skipped=203 queries=9 checks=3 creates=2944 maybes=4 misses=0 us=5120', true],
  [reCost, 'clouded: cost wbdnote frames=212 skipped=203 queries=9 checks=3 creates=2944 maybes=4 misses=1 us=5120', false],
  [reMiss, 'clouded: lot-journal miss id=0x0A3F00000000B12C: a data object no create announced; world query every frame from now', true],
  [reMiss, 'clouded: lot-journal world end creates=31877 arms=1 arm-fails=0 cap=4096', false],
  [reOn, 'OK   clouded: lot journal LotJournal=1 (object event 4 node via 0x936BC0, armed by ts3fixes, ring 4096 creates)', true],
  [reOn, 'OK   clouded: destroy record DestroyRecord=1 (0xD745A0 detoured, ring 4096, ours = sim thread inside the drop window)', false],
];
for (const [re, line, want] of cases) if (re.test(line) !== want) { console.log(`FAIL regex ${re} on "${line}" want ${want}`); bad++; }
const fmt = [glue.includes('"clouded: cost wbdnote hit world-frames="'), glue.includes('"clouded: cost wbdnote" + n'), glue.includes('"clouded: lot-journal miss id=0x"'),
  nat.includes('"OK   clouded: lot journal LotJournal=1 (object event 4 node via 0x936BC0, armed by ts3fixes, ring %d creates)"')];
if (fmt.includes(false)) { console.log(`FAIL a regex case's format string is not in the source: ${fmt}`); bad++; }

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string][] = [
    ['maybe kind ignored', 'if (kind(id) != kNotData) {', 'if (false) {'],
    ['skip despite a data maybe', 'if (k == kData) { data = true; continue; }', 'if (k == kData) continue;'],
    ['no overflow fallback', 'if (Seq < 0 || head - Seq > cap)', 'if (Seq < 0)'],
    ['baseline skips the recent records', 'Seq = Math.Max(0, head - cap); Baseline = true;', 'Seq = head; Baseline = true;'],
    ['no check query', '++mSkipRun < kVerifyEvery', 'true'],
    ['no-proxy maybe dropped at once', 'if (k == kNoProxy && ++mAge[i] < kNullAge) continue;', ''],
    ['miss not sticky', 'Misses++; Miss = true;', 'Misses++;'],
  ];
  let survived = 0;
  muts.forEach(([n, a, b], i) => {
    const c2 = core.replace(a, b);
    if (c2 === core) { console.log(`FAIL mutation anchor missing: ${n}`); survived++; return; }
    const ok = run(c2, `-m${i}`);
    console.log(`${ok ? 'SURVIVED' : 'killed'} mutation: ${n}`);
    if (ok) survived++;
  });
  process.exit(survived ? 1 : 0);
}

if (!run(core, '') || bad) process.exit(1);
console.log(`cloudedlotjournal source shape ok (${shape.length} checks, ${cases.length} regex cases)`);
