// Offline self-check of the butler rules (mods/ts3fixes/src/CloudedOtherSimsButlerCore.cs). Windows (.NET Framework csc).
//   node tools/selftest/othersims-butler/run.ts [--mutate]
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedOtherSimsButlerCore.cs'), 'utf8');

const row = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedOtherSimsButlerRow.cs'), 'utf8');

function rules(src: string, tag: string, rowSrc = row): { ok: boolean; text: string } {
  const f = join(out, `othersims-butler-core-${tag}.cs`), exe = join(out, `othersims-butler-${tag}.exe`);
  const g = join(out, `othersims-butler-row-${tag}.cs`);
  writeFileSync(f, src); writeFileSync(g, rowSrc);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'ButlerTest.cs'), join(import.meta.dirname, 'RowStub.cs'), f, g], { stdio: 'inherit' });
  try { return { ok: true, text: execFileSync(exe, [], { encoding: 'utf8' }) }; } catch (e: any) { return { ok: false, text: String(e.stdout ?? e) }; }
}

const base = rules(core, 'base');
if (!base.ok) { console.error(`FAIL ${base.text}`); process.exit(1); }
console.log('othersims-butler: ok');

if (process.argv.includes('--mutate')) {
  const M: [string, string][] = [
    ['if (household)', 'if (false)'], ['if (familyOnLot)', 'if (false)'], ['if (seen)', 'if (false)'], ['if (slot)', 'if (false)'],
    ['if (!arrived)', 'if (false)'], ['if (!rowWritten)', 'if (false)'],
    ['!requestOpen && !assigned', '!assigned'], ['!requestOpen && !assigned', '!requestOpen'],
    ['!leaving && (', '('], ['(!hasRow || loaded)', 'true'], ['(!hasRow || loaded)', 'loaded'],
    ['if (!hasRow) return kNone;', ''], ['if (!sameFamily) return kDrop;', ''], ['if (!loaded) return kWait;', ''],
    ['if (situation) return', 'if (false) return'], ['arrived ? kPair : kWait', 'kPair'], ['requestOpen ? kPass : kRepair', 'kPass'],
    ['today > lastPaid ? today - lastPaid : 0', 'today - lastPaid'], ['today > lastPaid ? today - lastPaid : 0', '0'],
    ['owedDays > 0 ? today - owedDays : today', 'today - owedDays'], ['owedDays > 0 ? today - owedDays : today', 'today'],
    ['System.Math.Min(eaDate, PaidDate(today, owedDays))', 'PaidDate(today, owedDays)'],
    ['System.Math.Min(eaDate, PaidDate(today, owedDays))', 'eaDate'],
  ];
  const R: [string, string][] = [
    ['!RowsReady() || ', ''], [' || RowKeys(kOsBuOwner) == null', ''], ['if (!RowPut(', 'if (false && !RowPut('],
    ['== RowState.Ok;', '!= RowState.NotReady;'], ['v.Length != 4', 'false'],
  ];
  let killed = 0; const alive: string[] = [];
  M.forEach(([a, b], i) => {
    if (!core.includes(a)) throw new Error(`mutant ${i}: text not found: ${a}`);
    if (rules(core.replace(a, () => b), `m${i}`).ok) alive.push(`${a} => ${b}`); else killed++;
  });
  R.forEach(([a, b], i) => {
    if (!row.includes(a)) throw new Error(`row mutant ${i}: text not found: ${a}`);
    if (rules(core, `r${i}`, row.replace(a, () => b)).ok) alive.push(`${a} => ${b}`); else killed++;
  });
  console.log(`mutants: ${killed} killed, ${alive.length} alive ${alive.join(' | ')}`);
  if (alive.length) process.exit(1);
}
