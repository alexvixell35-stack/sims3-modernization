// Offline self-check of deadrefsweep's holder helpers (mods/ts3fixes/src/DeadRefsCore.cs, issue #91): gone entries
// dropped from lists, arrays and dictionary keys, live ones kept in order, the load-time guard, and the pause gate
// (SimFrozenCore.cs, docs/205 §2.3b).
// Windows (.NET Framework csc).
//   node tools/selftest/deadrefs/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'deadrefs-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'DeadRefsTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'DeadRefsCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'SimFrozenCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'AutShadowCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'DescWriterScan.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// The game side of HeldRefs.cs (docs/519 section 5), by text: each row fails when its line goes or moves.
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
export function shape(dr: string, ds: string, dv: string, ud: string, h: string, dh: string): string[] {
  const at = (s: string, ...parts: string[]) => { let i = -1; return parts.every(p => (i = s.indexOf(p, i + 1)) >= 0); }; // in this order
  const rows: [string, boolean][] = [
    ['father: kept before the drop', at(dr, 'if (HeldGone(dad)) sHeldDads[', 'else if (dad != null && dad.HasBeenDestroyed)')],
    ['giver: kept before the drop', at(dr, 'if (held) HeldOwnerNote(o);', 'if (!held && ownerGone && liveOwner == null && thief == null)')],
    ['one predicate, both holds', h.includes('sDs.ContainsKey(id) || sHeldBack.ContainsKey(id), FcHeld(id))')],
    ['a claim that ends asks for the relink', at(ds, 'static void DsBuilt(', 'sDs.Remove(', 'sHeldBack[d.SimDescriptionId] = d;', 'static bool DsDoomed(')],
    ['relinked once the body is complete', at(ud, 's = PosOrig(', 'DsBuilt(', 'if (s != null) HeldBackTick();', 'return s;')],
    ['relink: givers and fathers', at(h, 'static void HeldRelink(', 'HeldOwnersRetry();', 'HeldDads(d, false);')],
    ['father: the new body replaces the old one', h.includes('if (old != null) sPregDad.SetValue(p, d.CreatedSim); else sPregCheckDad.Invoke(p, null);')],
    ['save: scan, then the direct save, the bodies, the clean', at(ds, 'UhTick();', 'HeldSaveScan();', 'DvBeforeSave(travel', 'UD.SaveMake(', 'if (names.Length == 0 || travel || sCnGo) HeldSaveEnd();')],
    ['save: a needed Sim is never saved without a body', dv.includes('|| sHeldNeeded.ContainsKey(id) ||')],
    ['reset per world', ds.includes('DvReset(); HeldReset(); }')],
    ['season: player scope asked', dh.includes('DeadRefsCore.SeasonDrop(gone, !gone && IsPlayerDesc(s.SimDescription), other,')],
  ];
  return rows.filter(r => !r[1]).map(r => r[0]);
}
const src = ['DeadRefs.cs', 'DesimSave.cs', 'DirectSave.cs', 'UnloadDesim.cs', 'HeldRefs.cs', 'DeadSimHolders.cs'].map(rd) as [string, string, string, string, string, string];
const bad = shape(...src);
if (bad.length) { console.error('held refs: FAIL ' + bad.join('; ')); process.exit(1); }
// source mutants: each must fail
const MUT: [string, number, string, string][] = [
  ['father dropped', 0, 'if (HeldGone(dad)) sHeldDads[', 'if (false) sHeldDads['],
  ['giver dropped', 0, 'if (!held && ownerGone', 'if (ownerGone'],
  ['no relink', 1, 'sHeldBack[d.SimDescriptionId] = d;', ''],
  ['no tick after the body', 3, 'if (s != null) HeldBackTick();', ''],
  ['save scan gone', 1, 'try { HeldSaveScan(); }', 'try { }'],
  ['a refused save cleans', 1, 'if (names.Length == 0 || travel || sCnGo) HeldSaveEnd();', 'HeldSaveEnd();'],
  ['direct save of a giver', 2, ' || sHeldNeeded.ContainsKey(id)', ''],
  ['old father stays', 4, 'sPregDad.SetValue(p, d.CreatedSim); else', '; else'],
  ['household listener dropped', 5, '!gone && IsPlayerDesc(s.SimDescription)', 'false'],
];
for (const [name, i, from, to] of MUT) {
  const m = [...src] as typeof src;
  if (!m[i].includes(from)) { console.error('held refs: mutant text not found: ' + name); process.exit(1); }
  m[i] = m[i].replace(from, () => to);
  if (!shape(...m).length) { console.error('held refs: mutant survived: ' + name); process.exit(1); }
}
console.log(`held refs: OK, ${MUT.length} source mutants killed`);
