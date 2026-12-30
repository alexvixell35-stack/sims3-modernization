// Offline self-check of the far call surface core (mods/ts3fixes/src/FarSurfaceCore.cs, docs/900 §11, §15.1):
// golden vectors read out of tools/selftest/farsim/FarSimTest.cs (Q20: they stay source literals there; this run
// prints that file's sha256), EvalSim against Machine.F, the "not available" gate, the scope rows, the review changes
// of 2026-12-03 (lot never Other, mirror key and pause, description scope, recorded inputs, seed rules), three mutants
// that must fail, and a static check of FarSurface.cs (no Find, no household-lifting predicate, no park). Windows csc.
//   node tools/selftest/farsurface/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { createHash } from 'node:crypto';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const CORE = join(SRC, 'FarSurfaceCore.cs'), MODEL = join(SRC, 'FarSimModel.cs'), TEST = join(import.meta.dirname, 'FarSurfaceTest.cs');
const GOLD = join(ROOT, 'tools', 'selftest', 'farsim', 'FarSimTest.cs');
let bad = 0;
const fail = (s: string) => { bad++; console.log(`FAIL ${s}`); };

// Golden literals: one regex each, tested against the real line and a line it must not take.
const gold: [string, RegExp, string, string][] = [
  ['M(0)', /Check\(FM\.M\(0\) == 0x([0-9a-f]{16})UL, "M\(0\)"\);/,
    '        Check(FM.M(0) == 0xe220a8397b1dcdafUL, "M(0)");', '        Check(FM.Range(draw, 90) == 56, "range(90) = 56");'],
  ['seed', /Check\(seed == 0x([0-9a-f]{16})UL, "seed vector: /,
    '        Check(seed == 0x2aebc8589dd9f080UL, "seed vector: " + seed.ToString("x16"));', '        Check(FM.Seed(0x9c41d2e07b53a611UL, 7215113988226514UL, 2) != seed, "version bump: seed differs");'],
  ['draw', /Check\(draw == 0x([0-9a-f]{16})UL, "draw vector: /,
    '        Check(draw == 0xa0fea6b83f171b02UL, "draw vector: " + draw.ToString("x16"));', '        ulong draw = FM.Draw(seed, 0, 12, 0, 3);'],
  ['hash', /Check\(FM\.HashLine\(0, one\) == 0x([0-9a-f]{16})UL, "trace hash example: /,
    '        Check(FM.HashLine(0, one) == 0x5b19bf2ce8828ce4UL, "trace hash example: " + FM.HashLine(0, one).ToString("x16"));', '        Check(h1 == h2, "D2 same seed twice: " + h1.ToString("x16") + " " + h2.ToString("x16"));'],
];
const goldSrc = readFileSync(GOLD);
const goldText = goldSrc.toString('utf8');
const vectors: string[] = [];
for (const [name, re, yes, no] of gold) {
  if (!re.test(yes)) fail(`golden regex ${name} must match its line`);
  if (re.test(no)) fail(`golden regex ${name} must not match: ${no.trim()}`);
  const m = re.exec(goldText);
  if (!m) { fail(`golden vector ${name} not found in FarSimTest.cs`); vectors.push('0'); } else vectors.push(m[1]);
}
console.log(`farsurface: golden vectors ${vectors.join(' ')} from FarSimTest.cs sha256 ${createHash('sha256').update(goldSrc).digest('hex')}`);

// Static check of the game-side file: it forwards and adds no rule. Comments are not code.
const FORBID = /SimDescription\.Find\s*\(|\b(HouseholdExempt|HhExempt|HouseholdTooOn|HouseholdLift)\s*\(|FarHoldCore\.|FarParkLot\s*\([^()]*,|FarReleaseLot\s*\(\s*\w+\s*\)\s*;|\.Instantiate\w*\s*\(/;
const forbidCases = {
  match: [
    '                SimDescription game = SimDescription.Find(id);',
    '            return IsPlayerSim(s) && !HouseholdLift(s);  // HouseholdTooCore.Exempt is its offline model',
    '            if (HouseholdExempt(s)) return;',
    '                    r = best == null ? "no lot" : "lot 0x" + best.LotId.ToString("X") + " at " + (int)bestD + " m, parked " + FarParkLot(best.LotId, FarHoldCore.OwnerFO);',
    '            return FarHoldCore.ParkLot(lotId, owner) && sFhOn && !sFhShadow;',
    '                else if (what != null) { FarReleaseLot(id); r = "released"; }',
    '            Sim s = d.Instantiate(pos);',
  ],
  noMatch: [
    '        public static bool FarParkLot(ulong lotId) { return Fixes.FxNotBuilt(true); }',
    '        public static bool FarReleaseLot(ulong lotId) { return Fixes.FxNotBuilt(true); }',
    '                bool r = kind == FarSurfaceCore.RowLotParked ? FarIsLotParked(id) : FarIsSimHeld(id);',
    '            return s == FarScope.Other && (IsPlayerDesc(d) || (c != null && IsPlayerSim(c))) ? FarScope.Unknown : s;',
    '                    + ", park home " + FarSurface.FarParkLot(home) + ", release " + FarSurface.FarReleaseLot(home) + ", parked " + FarSurface.FarIsLotParked(home)',
    '            return FarSurfaceCore.LotScope(known, FxStale(), known && FarLotExempt(lot));',
  ],
};
for (const l of forbidCases.match) if (!FORBID.test(l)) fail(`static regex must match: ${l.trim()}`);
for (const l of forbidCases.noMatch) if (FORBID.test(l)) fail(`static regex must not match: ${l.trim()}`);
const code = (l: string) => l.replace(/\/\/.*$/, '');
const hits = readFileSync(join(SRC, 'FarSurface.cs'), 'utf8').split(/\r?\n/).map((l, i) => [i + 1, code(l)] as const).filter(([, l]) => FORBID.test(l));
for (const [n, l] of hits) fail(`FarSurface.cs:${n} must only forward: ${l.trim()}`);
console.log(`farsurface static: ${forbidCases.match.length + forbidCases.noMatch.length} regex cases, ${hits.length} hits in FarSurface.cs`);

const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const build = (exe: string, core: string) => execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, TEST, core, MODEL], { stdio: 'inherit' });
const exe = join(out, 'farsurface-test.exe');
build(exe, CORE);
try { execFileSync(exe, vectors, { stdio: 'inherit' }); } catch { fail('farsurface-test.exe'); }

// Mutants: each removes one rule of the review; the test must fail on every one.
const coreText = readFileSync(CORE, 'utf8');
const mutants: [string, string, string][] = [
  ['a lot that is not exempt answers Other', 'return known && !stale && exempt ? FarScope.Household : FarScope.Unknown;', 'return known && !stale ? (exempt ? FarScope.Household : FarScope.Other) : FarScope.Unknown;'],
  ['the mirror is pushed while paused', 'if (paused) { Drop(send); return false; }', ''],
  ['seed 0 is accepted', 'if (worldSeed == 0) return EvSeedZero;', ''],
  ['live inputs run off the sim thread', 'if (!onSim && rec == null) return EvLiveOffThread;', ''],
];
let killed = 0;
mutants.forEach(([name, from, to], i) => {
  if (coreText.split(from).length !== 2) { fail(`mutant "${name}": its source line is not in FarSurfaceCore.cs exactly once`); return; }
  const src = join(out, `farsurface-mutant${i}.cs`), mexe = join(out, `farsurface-mutant${i}.exe`);
  writeFileSync(src, coreText.replace(from, to));
  if (kill(name, () => { build(mexe, src); return testPasses(mexe, name, 120_000, vectors); })) killed++; else fail(`mutant "${name}" not killed`);
});
console.log(`farsurface mutants: ${killed} of ${mutants.length} fail the test`);
if (bad) process.exit(1);
console.log('farsurface: ok');
