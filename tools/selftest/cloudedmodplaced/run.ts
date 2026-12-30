// Offline self-check of GC-11, the mod placed-in-lot replay after a clouded page-in (mods/ts3fixes/src/CloudedModPlaced*.cs,
// docs/376 §11.12). Windows (.NET Framework csc).
//   node tools/selftest/cloudedmodplaced/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cloudedmodplaced-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CloudedModPlacedTest.cs'), join(SRC, 'CloudedModPlacedCore.cs')], { stdio: 'inherit' });
const text = execFileSync(exe, [], { encoding: 'utf8' });
process.stdout.write(text.split('\n').filter((l) => !l.startsWith('LINE ')).join('\n'));
const lines = text.split(/\r?\n/).filter((l) => l.startsWith('LINE ')).map((l) => l.slice(5));

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
const src = (f: string) => readFileSync(join(SRC, f), 'latin1');

// switch: default on, needs cloudedborn, in the tuning XML
if (!src('Instantiator.cs').includes('[Tunable] public static bool kCloudedModPlaced = true;')) fail('kCloudedModPlaced must exist, default on');
if (!readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes('<kCloudedModPlaced value="True" />')) fail('kCloudedModPlaced must be in the tuning XML, True');
const mp = src('CloudedModPlaced.cs');
if (!mp.includes('static bool MpOn() { return Instantiator.kCloudedModPlaced && ShortcutOn("cloudedborn"); }')) fail('MpOn must need the switch and cloudedborn');
if (!mp.includes('if (!MpOn() || lot == null) return;')) fail('MpQueue must do nothing when off');
if (!mp.includes('g is Sim')) fail('MpQueue must leave Sims out');
if (!mp.includes('IsPlayerSim(s)')) fail('household Sims on the lot must force at-once');

// hooks: queued after each finished check, stepped once a tick, cleared at world quit
const cb = src('CloudedBorn.cs');
if (!/try \{ judged = CbFinish\(k, lot\); \} catch \(Exception x\) \{ SgFinishThrew\(k, x\); \}\r?\n\s*if \(!judged\) continue;\r?\n\s*MpQueue\(k\.Id, lot\);/.test(cb) || !/CbJudge\(k, lot, t, t\); \} catch \(Exception x\) \{ SgFinishThrew\(k, x\); \}\r?\n\s*MpQueue\(k\.Id, lot\);/.test(cb)) fail('MpQueue must follow CbFinish in CbRunChecks and the late judge (rc1219 C2)');
if (!cb.includes('MpStep();')) fail('CbStep must call MpStep');
if (!/sCbPlaced\.Clear\(\);[^\n]*\r?\n\s*MpReset\(\);/.test(cb)) fail('CbWorldQuit must call MpReset');

// EA list = AutShadow's kGameModules
const ea = (s: string, name: string) => {
  const m = new RegExp(name + '\\s*=\\s*\\{([^}]*)\\}').exec(s);
  return m ? m[1].split(',').map((x) => x.trim().replace(/"/g, '')).filter(Boolean).sort().join(',') : '';
};
if (ea(src('CloudedModPlacedCore.cs'), 'kEa') !== ea(src('AutShadow.cs'), 'kGameModules')) fail('kEa must equal AutShadow kGameModules');

// queue regexes (tools/harness/queues/clouded-modplaced-1207.json) against the real lines
const reQueued = /cloudedmodplaced: queued lot=0x[0-9A-F]{16} objects=[1-9]\d* handlers=[1-9]\d* mode=pending/;
const reDone = /cloudedmodplaced: done lot=0x[0-9A-F]{16} objects=[1-9]\d* handlers=[1-9]\d* mode=(spread|at-once:\S+) ticks=\d+ ms-max=[\d.]+ throws=0(?! cut)/;
if (lines.length !== 3) fail('expected 3 LINE outputs, got ' + lines.length);
const cases: [RegExp, string, boolean][] = [
  [reQueued, lines[0] ?? '', true],
  [reDone, lines[1] ?? '', true],
  [reDone, lines[2] ?? '', false],   // throws=2 and cut
  [reQueued, 'cloudedmodplaced: queued lot=0x6C11001C113080A0 objects=12 handlers=0 mode=pending', false],
  [reDone, 'cloudedmodplaced: done lot=0x6C11001C113080A0 objects=5 handlers=2 mode=at-once:household-lot ticks=1 ms-max=0.40 throws=0', true],
];
for (const [re, l, want] of cases) if (re.test(l) !== want) fail(`regex ${re} on "${l}" should be ${want}`);
const q = readFileSync(join(ROOT, 'tools', 'harness', 'queues', 'archive', 'clouded-modplaced-1207.json'), 'utf8');
for (const re of [reQueued, reDone]) if (!q.includes(JSON.stringify(re.source).slice(1, -1))) fail('queue clouded-modplaced-1207 must check ' + re.source);

if (bad) process.exit(1);
console.log('cloudedmodplaced wiring ok');
