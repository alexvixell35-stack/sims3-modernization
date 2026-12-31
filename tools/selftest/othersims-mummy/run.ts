// Package MU, tomb mummy: take, give-back and row values. Windows (.NET Framework csc).
//   node tools/selftest/othersims-mummy/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedOtherSimsMummyCore.cs'), 'utf8').replace(/\r\n/g, '\n');
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-mummy-core${tag}.cs`), exe = join(out, `othersims-mummy-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'MummyTest.cs'), c], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
check('rules', rules(core, ''));
if (process.argv.includes('--mutate')) {
  const lines = core.split('\n').map((l, i) => ({ l, i })).filter(x => /^ {12}(if \(.*\) (return |g\.|\{ )|finally \{|g\.RemoveRow\(\);)/.test(x.l));
  for (const { l, i } of lines) {   // a finally line cannot be taken out (the try would not compile): its body is emptied
    const less = core.split('\n').flatMap((x, k) => k !== i ? [x] : /^\s*finally \{/.test(x) ? ['finally { }'] : []);
    check('SURVIVED without: ' + l.trim(), !rules(less.join('\n'), '-m'));
  }
  console.log(`othersims-mummy mutations: ${lines.length} tried`);
}
console.log(bad ? `othersims-mummy: ${bad} FAIL` : 'othersims-mummy ok');
process.exit(bad ? 1 : 0);
