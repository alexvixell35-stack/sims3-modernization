// Offline self-check of the save-load group wait index (mods/ts3fixes/src/CloudedSaveLoad*.cs, docs/389 S4), with a mutation.
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedsaveloadgroups/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const core = join(SRC, 'CloudedSaveLoadCore.cs');
const build = (name: string, coreFile: string) => {
  const exe = join(out, name);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'CloudedSaveLoadGroupsTest.cs'), coreFile], { stdio: 'inherit' });
  return exe;
};
let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
execFileSync(build('cloudedsaveloadgroups-test.exe', core), [], { stdio: 'inherit' });

// mutation: a group becomes ready one waiter early; the test must turn red
const text = readFileSync(core, 'utf8');
const from = '--n <= 0';
if (!text.includes(from)) fail('mutation anchor missing');
else {
  const mut = join(out, 'CloudedSaveLoadCore.mut.cs');
  writeFileSync(mut, text.replace(from, '--n <= 1'));
  let failed = false;
  try { execFileSync(build('cloudedsaveloadgroups-mut.exe', mut), [], { stdio: 'pipe' }); } catch { failed = true; }
  if (!failed) fail('mutation (ready one waiter early) PASSED - the test does not guard it'); else console.log('mutation (ready one waiter early): FAIL as expected');
}

// mutation: the zero-count recheck dropped (a late-attached object no longer holds the group)
{
  const m2 = 'else if (now.Count > 0) Add(g, now, false);';
  if (!text.includes(m2)) fail('recheck mutation anchor missing');
  else {
    const mut = join(out, 'CloudedSaveLoadCore.mut2.cs');
    writeFileSync(mut, text.replace(m2, ''));
    let failed = false;
    try { execFileSync(build('cloudedsaveloadgroups-mut2.exe', mut), [], { stdio: 'pipe' }); } catch { failed = true; }
    if (!failed) fail('mutation (no recheck) PASSED - the test does not guard it'); else console.log('mutation (no recheck): FAIL as expected');
  }
}

// source shape: CslHold builds the index, every held-set removal resolves, the old rescan stays for all=true and Finish
const sl = readFileSync(join(SRC, 'CloudedSaveLoad.cs'), 'utf8');
const between = (s: string, a: string, b: string) => { const i = s.indexOf(a); return i < 0 ? '' : s.slice(i, s.indexOf(b, i + a.length)); };
if (!between(sl, 'static bool CslHold()', 'static bool CslGroupWaits').includes('sCslGi.Add(gi, keys, bad)')) fail('CslHold must build the group index');
if ((sl.match(/sCslHeld\.Remove\(k\); CslGi\(k\);/g) ?? []).length !== 3) fail('every held-set removal (page-in, finish, ready groups) must resolve the index');
if (!between(sl, 'static void CslGroups(', 'static void CslGi(').includes('sCslGi.TakeReady(delegate')) fail('CslGroups(false) must take the ready queue');
if (!between(sl, 'static void CslGroups(', 'static void CslGi(').includes('if (all || sCslGi == null)')) fail('CslGroups(true) must keep the full rescan');
if (!sl.includes('sCslCostLines >= 200')) fail('cost lines must be capped at 200');
process.exit(bad ? 1 : 0);
