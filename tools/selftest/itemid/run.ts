// Self-check of the item id comparison (docs/12392 section 14, ItemIdCore.cs).
//   node tools/selftest/itemid/run.ts             tests
//   node tools/selftest/itemid/run.ts --mutants   plus one mutation per condition; each must fail the tests
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), CORE = join(ROOT, 'mods', 'ts3fixes', 'src', 'ItemIdCore.cs');
const out = join(ROOT, 'build', 'selftest', 'itemid');
mkdirSync(out, { recursive: true });

function build(tag: string, core: string): string {
  const exe = join(out, `itemid-${tag}.exe`);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'ItemIdTest.cs'), core], { stdio: 'inherit' });
  return exe;
}

execFileSync(build('test', CORE), [], { stdio: 'inherit' });

if (process.argv.includes('--mutants')) {
  const src = readFileSync(CORE, 'utf8');
  const muts: [string, string][] = [
    ['if (wasClass[at] == nowClass[i]) kept++;', 'kept++;'],
    ['else if (wasClass.Contains(nowClass[i])) fresh++;', 'else fresh++;'],
    ['if (items < kMinItems)', 'if (false)'],
    ['if (!reloaded)', 'if (false)'],
    ['if (control != kControl)', 'if (false)'],
    ['if (kept == items)', 'if (false)'],
    ['if (kept + fresh >= items)', 'if (true)'],
  ];
  let alive = 0;
  muts.forEach(([from, to], i) => {
    if (src.split(from).length !== 2) throw new Error(`mutation text not found once: ${from}`);
    const p = join(out, `m${i}-ItemIdCore.cs`);
    writeFileSync(p, src.replace(from, to));
    const exe = build(`m${i}`, p); // a compile error stops the run
    try { execFileSync(exe, [], { stdio: 'pipe' }); alive++; console.log(`SURVIVED ${from}`); }
    catch (e: any) { if (e.status !== 1) throw e; }
  });
  console.log(`mutants: ${muts.length - alive}/${muts.length} killed`);
  if (alive) process.exit(1);
}
