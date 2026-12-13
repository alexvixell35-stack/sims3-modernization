// Offline self-check of the clouded arrival guard (docs/391 MP-1 cloudedarrive, mods/ts3fixes/src/CloudedArrive*.cs) and the
// household destination page-in without the venue lever (MP-2, CloudedVenues.cs VnDest). Windows (.NET Framework csc).
//   node tools/selftest/cloudedarrive/run.ts [--mutate]
// --mutate: every exemption branch is broken once (rules and source shape); each mutant must be caught.
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const read = (f: string) => readFileSync(join(SRC, f), 'latin1');

// rules: compile the core with the test; true = all rows pass
function rules(core: string, tag: string): { ok: boolean; text: string } {
  const coreFile = join(out, `cloudedarrive-core-${tag}.cs`);
  writeFileSync(coreFile, core, 'latin1');
  const exe = join(out, `cloudedarrive-test-${tag}.exe`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'CloudedArriveTest.cs'), coreFile], { stdio: 'inherit' });
  try { return { ok: true, text: execFileSync(exe, [], { encoding: 'utf8' }) }; }
  catch (e: any) { return { ok: false, text: String(e.stdout ?? '') }; }
}

// source shape: list of failures
function body(s: string, sig: string): string {
  const i = s.indexOf(sig);
  if (i < 0) return '';
  let d = 0, j = s.indexOf('{', i);
  for (let k = j; k < s.length; k++) { if (s[k] === '{') d++; else if (s[k] === '}' && --d === 0) return s.slice(j, k + 1); }
  return '';
}
function shape(ca: string, vn: string, cb: string): string[] {
  const f: string[] = [];
  const arrive = body(ca, 'static void CaArrive(');
  if (!arrive) f.push('CaArrive missing');
  if (!arrive.includes('bool hh = IsPlayerSim(sim);')) f.push('CaArrive: scope must be IsPlayerSim (household, selected, unknown)');
  if (!arrive.includes('!hh && TownieUnseen(sim, null)')) f.push('CaArrive: only an unseen NPC may reach far');
  if (!arrive.includes('if (st == CloudedArriveCore.kLoaded) return;')) f.push('CaArrive: a Loaded lot must be a no-op');
  if (!arrive.includes('GameStates.IsLiveState')) f.push('CaArrive: live state only');
  if (arrive.includes('VnOn()')) f.push('CaArrive must not depend on the venue lever');
  if (/ClearArea|UdStart|UdHandOff|UdFade|TakeForUnload/.test(arrive)) f.push('CaArrive must never de-sim or take inside the dispatch');
  if (/ClearArea|UdStart|UdHandOff|UdFade/.test(ca)) f.push('CloudedArrive.cs must never call the de-sim stub');
  if (!body(ca, 'static int CaState(').includes('!ShortcutOn("cloudedborn")')) f.push('CaState must be gated by cloudedborn');
  if (!/try \{ CaArrive\(\(Sim\)\(object\)this, lot,[^\n]*\r?\n\s*SetLotOrig\(lot\);/.test(vn)) f.push('SetLotHook must call CaArrive right before SetLotOrig');
  const dest = body(vn, 'static bool VnDestPass(');   // the shared checks of VnDest / VnDestOf (merge clouded-cost-1208)
  if (!body(vn, 'static void VnDest(Lot lot, string why, Sim actor)').includes('VnDestPass(') || !body(vn, 'static void VnDestOf(Lot lot, string pre, object inst, Sim actor)').includes('VnDestPass(')) f.push('VnDest and VnDestOf must share VnDestPass');
  if (!body(ca, 'static int CaState(').includes('SpiLoading(id)')) f.push('CaState: a sliced Loading lot must count (SpiLoading)');
  if (!dest.includes('!on && born && hasActor && IsPlayerSim(actor))')) f.push('VnDest: lever off must page in for household scope only');
  if (!dest.includes('hasActor = actor != null')) f.push('VnDest: no actor = lever rule');
  if (!vn.includes('ii.InstanceActor)')) f.push('H1 must pass the actor');
  if (!vn.includes('entry.InstanceActor)')) f.push('H2 must pass the actor');
  if (!cb.includes('CaStep();')) f.push('CbStep must call CaStep');
  if (!cb.includes('CaReset();')) f.push('CbWorldQuit must call CaReset');
  return f;
}

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
const core = read('CloudedArriveCore.cs'), ca = read('CloudedArrive.cs'), vn = read('CloudedVenues.cs'), cb = read('CloudedBorn.cs');

const r = rules(core, 'base');
process.stdout.write(r.text.split('\n').filter((l) => !l.startsWith('LINE ')).join('\n'));
if (!r.ok) fail('rules');
for (const m of shape(ca, vn, cb)) fail(m);

// queue regexes against the real lines
const lines = r.text.split(/\r?\n/).filter((l) => l.startsWith('LINE ')).map((l) => l.slice(5));
const reArrive = /clouded-arrive: (clouded|unloading|loading) why=\S+ sim=.+ lot=0x[0-9A-F]{16} scope=(household|npc) action=(pagein|far-next-tick|activate) ms=[\d.]+/;
const reHh = /clouded-arrive: \S+ why=\S+ sim=.+ lot=0x[0-9A-F]{16} scope=household action=pagein/;
const cases: [RegExp, string, boolean][] = [
  [reArrive, lines[0] ?? '', true], [reArrive, lines[1] ?? '', true],
  [reHh, lines[0] ?? '', true], [reHh, lines[1] ?? '', false],
  [reArrive, 'clouded-arrive: loaded why=arrival sim=A B lot=0x6C11001C113080A0 scope=npc action=none ms=0.0', false],
];
if (lines.length !== 2) fail('expected 2 LINE outputs, got ' + lines.length);
for (const [re, l, want] of cases) if (re.test(l) !== want) fail(`regex ${re} on "${l}" should be ${want}`);

if (process.argv.includes('--mutate')) {
  const ruleMut: [string, string, string][] = [
    ['household reaches far', 'if (!household && unseen && farOn) return kFarNext;', 'if (unseen && farOn) return kFarNext;'],
    ['seen NPC reaches far', 'if (!household && unseen && farOn) return kFarNext;', 'if (!household && farOn) return kFarNext;'],
    ['far off still takes', 'if (!household && unseen && farOn) return kFarNext;', 'if (!household && unseen) return kFarNext;'],
    ['clouded skipped', 'return state == kLoading ? kActivate : kPageIn;', 'return state == kLoading ? kActivate : kNone;'],
    ['loading not activated', 'return state == kLoading ? kActivate : kPageIn;', 'return kPageIn;'],
    ['retry unbounded', 'return stillOut && ticks < kRetryTicks;', 'return stillOut;'],
  ];
  for (const [n, a, b] of ruleMut) {
    if (!core.includes(a)) { fail('mutant anchor missing: ' + n); continue; }
    if (rules(core.replace(a, b), 'mut').ok) fail('mutant survived: ' + n);
    else console.log('mutant caught: ' + n);
  }
  const srcMut: [string, 'ca' | 'vn', string, string][] = [
    ['household scope by HouseholdExempt (HouseholdToo lifts it)', 'ca', 'bool hh = IsPlayerSim(sim);', 'bool hh = HouseholdExempt(sim);'],
    ['seen NPC to far', 'ca', '!hh && TownieUnseen(sim, null)', '!hh'],
    ['venue lever gates the guard', 'ca', 'if (sCaIn || sim == null', 'if (!VnOn() || sCaIn || sim == null'],
    ['de-sim in the dispatch', 'ca', 'if (act == CloudedArriveCore.kFarNext) CaQueue(sim, lot, true);', 'if (act == CloudedArriveCore.kFarNext) UdHandOff(sim, lot, "born");'],
    ['MP-2 NPC actor pages in', 'vn', '!on && born && hasActor && IsPlayerSim(actor))', '!on && born && hasActor)'],
    ['Loading lot not guarded', 'ca', 'SpiLoading(id), CbIndex', 'false, CbIndex'],
    ['H8 guard dropped', 'vn', 'try { CaArrive((Sim)(object)this, lot,', 'try { CbDiag((Sim)(object)this, lot,'],
  ];
  for (const [n, f, a, b] of srcMut) {
    const t = f === 'ca' ? ca : vn;
    if (!t.includes(a)) { fail('mutant anchor missing: ' + n); continue; }
    const m = f === 'ca' ? shape(t.replace(a, b), vn, cb) : shape(ca, t.replace(a, b), cb);
    if (m.length === 0) fail('mutant survived: ' + n);
    else console.log('mutant caught: ' + n);
  }
}

if (bad) process.exit(1);
console.log('cloudedarrive wiring ok');
