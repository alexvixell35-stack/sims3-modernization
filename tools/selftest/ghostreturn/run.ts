// Self-check of the ghost rule (docs/12392, CloudedGhostReturnCore.cs) and of whose ghost it is (CloudedScopeCore.cs Record).
//   node tools/selftest/ghostreturn/run.ts             tests
//   node tools/selftest/ghostreturn/run.ts --mutants   plus one mutation per condition; each must fail the tests
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'ghostreturn');
mkdirSync(out, { recursive: true });
const RULE = 'CloudedGhostReturnCore.cs', SCOPE = 'CloudedScopeCore.cs';

function build(tag: string, swap?: { file: string; text: string }): string {
  const files = [RULE, SCOPE].map(f => {
    if (swap?.file !== f) return join(SRC, f);
    const p = join(out, `${tag}-${f}`);
    writeFileSync(p, swap.text);
    return p;
  });
  const exe = join(out, `ghostreturn-${tag}.exe`);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'GhostReturnTest.cs'), ...files], { stdio: 'inherit' });
  return exe;
}

execFileSync(build('test'), [], { stdio: 'inherit' });

if (process.argv.includes('--mutants')) {
  // marker lines of run-mutants.ts hold code text: mutate the code without them
  const code = (f: string) => readFileSync(join(SRC, f), 'utf8').split('\n').filter(l => !/^\s*\/\/ mutant:/.test(l)).join('\n');
  const rule = code(RULE), scope = code(SCOPE);
  const muts: { file: string; from: string; to: string }[] = [
    ...[...rule.matchAll(/if \((!?\w+)\) return k\w+;/g)].map(m => ({ file: RULE, from: m[0], to: m[0].replace(m[1], 'false') })),
    { file: RULE, from: '(dead || deathStyle)', to: '(deathStyle)' },
    { file: RULE, from: '(dead || deathStyle)', to: '(dead)' },
    { file: RULE, from: ' && !playable', to: '' },
    { file: SCOPE, from: '!graveFound || ', to: '' },
    { file: SCOPE, from: ' || graveMoveable', to: '' },
    { file: SCOPE, from: ' || graveIdOwn', to: '' },
    { file: SCOPE, from: 'if (record) return kRecord;', to: '' },
  ];
  let alive = 0;
  muts.forEach((m, i) => {
    const text = m.file === RULE ? rule : scope;
    if (text.split(m.from).length !== 2) throw new Error(`mutation text not found once: ${m.from}`);
    const exe = build(`m${i}`, { file: m.file, text: text.replace(m.from, m.to) }); // a compile error stops the run
    try { execFileSync(exe, [], { stdio: 'pipe' }); alive++; console.log(`SURVIVED ${m.from}`); }
    catch (e: any) { if (e.status !== 1) throw e; }
  });
  console.log(`mutants: ${muts.length - alive}/${muts.length} killed`);
  if (alive) process.exit(1);
}
