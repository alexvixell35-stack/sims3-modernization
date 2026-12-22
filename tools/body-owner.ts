// docs/11900: the hashes of kBodies in mods/ts3fixes/src/BodyOwner.cs (whose body does the game run in a method we hook: EA's or
// the gameplay core mod's?). Hashes only; needs game-copy/ (local, never committed).
// Usage:
//   node tools/body-owner.ts [--write]          EA Steam 1.67 (game-copy/assemblies) and the core mod (game-copy/simler90-242/dll):
//                                               compare with the table, or write it. Exit 1 when a hash differs or a method is missing.
//   node tools/body-owner.ts --ea <dir>         one more EA build (EA app 1.69: game-copy/assemblies-ea169, docs/235 section 1):
//                                               every row must give the same EA hash. Exit 1 when one does not.
//   node tools/body-owner.ts --self-check       table shape only (no assemblies): keys unique and sorted, no empty hash
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..');
const FILE = join(ROOT, 'mods/ts3fixes/src/BodyOwner.cs');
const argv = process.argv.slice(2);
const val = (n: string) => { const i = argv.indexOf(n); return i >= 0 ? argv[i + 1] : undefined; };
const ROW = /new BodyRow\("([^"]+)", (0x[0-9a-f]+|0)UL, (0x[0-9a-f]+|0)UL\)/g;
let src = readFileSync(FILE, 'utf8');
const rows = [...src.matchAll(ROW)].map((m) => ({ key: m[1], ea: BigInt(m[2]), mod: BigInt(m[3]) }));
const hashes = (dir: string): Record<string, string> =>
  JSON.parse(execFileSync(process.execPath, [join(ROOT, 'tools/autshadow-il-hashes.ts'), '--names', dir, ...rows.map((r) => r.key)], { encoding: 'utf8', maxBuffer: 64 << 20, windowsHide: true }));
let bad = 0;
const fail = (s: string) => { bad++; console.log('FAIL ' + s); };

if (!rows.length) fail('no rows in BodyOwner.cs');
if (argv.includes('--self-check')) {
  rows.forEach((r, i) => { if (i && rows[i - 1].key >= r.key) fail(`not sorted or twice: ${r.key}`); if (!r.ea || !r.mod || r.ea === r.mod) fail(`no usable hash pair: ${r.key}`); });
} else if (val('--ea')) {
  const h = hashes(val('--ea')!);
  for (const r of rows) if (h[r.key] == null) fail(`missing: ${r.key}`); else if (BigInt('0x' + h[r.key]) !== r.ea) fail(`another body: ${r.key} ${h[r.key]}`);
} else {
  const ea = join(ROOT, 'game-copy/assemblies'), mod = join(ROOT, 'game-copy/simler90-242/dll');
  if (!existsSync(ea) || !existsSync(mod)) { console.log('SKIP body-owner: game-copy not here'); process.exit(0); }
  const a = hashes(ea), b = hashes(mod);
  for (const r of rows) {
    if (a[r.key] == null || b[r.key] == null) { fail(`missing: ${r.key}`); continue; }
    if (a[r.key] === b[r.key]) fail(`the core mod does not change it: ${r.key}`);
    if (argv.includes('--write')) src = src.replace(new RegExp(`(new BodyRow\\("${r.key.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}", )[^)]*\\)`), `$10x${a[r.key]}UL, 0x${b[r.key]}UL)`);
    else if (BigInt('0x' + a[r.key]) !== r.ea || BigInt('0x' + b[r.key]) !== r.mod) fail(`table differs: ${r.key}`);
  }
  if (argv.includes('--write')) writeFileSync(FILE, src);
}
console.log(`body-owner: ${rows.length} methods, ${bad ? bad + ' FAIL' : 'PASS'}`);
process.exit(bad ? 1 : 0);
