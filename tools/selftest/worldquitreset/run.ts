// Offline self-check (source text) of the per-world job and queue state that must end at world quit (docs/405 §10.1):
// a save load after a quit runs no new-game mark, so state reset only in CbMark leaked into the next world (lot-limit
// queued-take-out ms=84234, gapb2-generic-decay 1219).
//   node tools/selftest/worldquitreset/run.ts
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const SRC = join(resolve(import.meta.dirname, '..', '..', '..'), 'mods', 'ts3fixes', 'src');
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8');
const body = (src: string, name: string) => { const i = src.indexOf(name); return i < 0 ? '' : src.slice(i, src.indexOf('\n        }', i)); };
const born = rd('CloudedBorn.cs'), rc = rd('CloudedRecloud.cs'), fs = rd('FarSimShadow.cs');
const quit = body(born, 'static void CbWorldQuit('), evr = (born.match(/static void EvrReset\(\) \{[^\n]*\}/) ?? [''])[0];
const checks: [string, boolean][] = [
  ['CbWorldQuit: EvrReset (EP-venue re-cloud queue)', quit.includes('EvrReset();')],
  ['EvrReset: queue, running op, first-hand time, given-back time', ['sEvrQueue.Clear();', 'sEvrRunning = 0;', 'sEvrDue = 0;', 'sEvrFirst = 0;', 'sEvrGiven = 0;', 'sEvrJob = null;'].every((s) => evr.includes(s))],
  ['CbWorldQuit: Cb2Reset (second-pass feed)', quit.includes('Cb2Reset();')],
  ['CbWorldQuit: twin-slot baselines and movie-set parents', quit.includes('sTsHeld.Clear();') && quit.includes('sCbMsPar.Clear();')],
  ['CbWorldQuit: the resets run before the CbLive() return', quit.indexOf('Cb2Reset();') < quit.indexOf('if (!CbLive()) return;') && quit.indexOf('EvrReset();') < quit.indexOf('if (!CbLive()) return;')],
  ['RcWorldQuit: hold start of the take-out wait', body(rc, 'static void RcWorldQuit(').includes('sRcHeldSince = 0;')],
  ['far-shadow quit: T4 due wakes', /sFsQuit = delegate \{ FsReset\(\); sFt4Due\.Clear\(\); sFt4DueCb\.Clear\(\);/.test(fs)],
];
// audit-1222 J3: quit a world, then nothing of the four tables below may reach the next one. Each anchor is also a mutant.
const J3: [string, string, string, string][] = [
  ['J3-1 pending lot-type cleanup cleared at quit', 'CloudedBorn.cs', 'static void CbWorldQuit(', 'sSmPend.Clear();'],
  ['J3-1 pending lot-type cleanup cleared at load', 'CloudedSeasonMutations.cs', 'static void SmWorldLoaded(', 'sSmPend.Clear();'],
  ['J3-2 released career refs cleared', 'CloudedIdentityUrn.cs', 'static void CiUrnsWorldQuit(', 'sCiOut.Clear();'],
  ['J3-2 wiring: RcWorldQuit', 'CloudedRecloud.cs', 'static void RcWorldQuit(', 'CiUrnsWorldQuit();'],
  ['J3-3 damaged flag reset, kept after a native fault', 'CloudedRecloud.cs', 'static void RcWorldQuit(', 'sRcDamaged = sRcNativeFault;'],
  ['J3-4 commute trips cleared', 'CloudedRabbitHoleHousehold.cs', 'static void RhHhReset(', 'sRhHhTrips.Clear();'],
  ['J3 wiring: CbWorldQuit runs RhReset and RcWorldQuit', 'CloudedBorn.cs', 'static void CbWorldQuit(', 'RcWorldQuit();'],
  ['J3-4 wiring: RhReset', 'CloudedProxy.cs', 'static void RhReset(', 'RhHhReset();'],
];
// the whole body: up to the closing brace on the method's indent, or the end of its one line
const fn = (src: string, name: string) => { const i = src.indexOf(name); if (i < 0) return ''; const line = src.slice(i, src.indexOf('\n', i)); return line.trimEnd().endsWith('}') ? line : body(src, name); };
for (const [n, f, m, a] of J3) {
  const b = fn(rd(f), m);
  checks.push([n, b.includes(a)], [n + ' (mutant caught)', b.length > 0 && !b.replace(a, '').includes(a)]);
}
const rcSrc = rd('CloudedRecloud.cs'), native = /if \(rc == [^\n]*?(-99|-20)[^\n]*?sRcDamaged = (?!sRcNativeFault = true)/;
checks.push(['J3-3 every native-fault site marks sRcNativeFault', !native.test(rcSrc) && rcSrc.split('sRcDamaged = sRcNativeFault = true').length === 5 && !rcSrc.includes('sRcNativeFault = false')]);
checks.push(['J3-3 native-fault mutant caught', native.test(rcSrc.replace('sRcDamaged = sRcNativeFault = true', 'sRcDamaged = true'))]);
let bad = 0;
for (const [n, ok] of checks) if (!ok) { console.log('FAIL ' + n); bad++; }
console.log(`worldquitreset ${checks.length - bad}/${checks.length} ok`);
process.exit(bad ? 1 : 0);
