// Static gate: a raw TS3W.exe image address (hex literal 0x400000..0x1400000) in native/ts3native/*.cpp|h outside TS3A(...) /
// TS3A_R(...) bypasses the edition wrapper (docs/68 §7.1): the EA 1.69 / retail asi would use the Steam address. The 2026-12-08
// save-load bind had seven (CL_HOST_PP = 0x011D4BBC ...); the EA port fixed them by hand. Comments and strings are ignored.
//   node tools/ts3a-raw-addr-check.ts [root]       lists hits not in the baseline, exit 1 on any
//   node tools/ts3a-raw-addr-check.ts --update      rewrite the baseline from the tree (only to shrink it)
//   node tools/ts3a-raw-addr-check.ts --self-check
// Allowed without a wrapper: the address tables and byte tables (ALLOW_FILES), test and selftest files, the image base 0x400000
// itself and round size constants (low 12 bits zero), and a line carrying the marker `ts3a-raw-ok` (reason after it) for data
// that is not an address (a size, a magic, a hash) or is Steam-only by design. Everything else must be TS3A(0x...).
// Runs in selftest-all.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..');
export const LO = 0x400000, HI = 0x1400000;
export const ALLOW_FILES = [/^ts3addr.*\.h$/, /^ts3bytes.*\.h$/, /^vcallsites\d*\.h$/, /^stallnames\.h$/, /^allocsites-owners\.h$/, /-test\.(cpp|h)$/, /^selftest\.cpp$/];
// Raw addresses that existed when the gate landed (2026-12-08): mostly hooks behind a `Matches` byte check, which logs SKIP on
// EA/retail, and comments-adjacent tables. One `file 0xADDR` per line (tools/ts3a-raw-addr-baseline.txt). Only a pair NOT in
// it fails; wrap an entry in TS3A() and delete its line (--update rewrites the file from the tree, shrink only).
export const BASELINE_FILE = join(ROOT, 'tools/ts3a-raw-addr-baseline.txt');
export const key = (f: string, a: number) => `${f} 0x${a.toString(16).toUpperCase().padStart(8, '0')}`;
export const MARKER = 'ts3a-raw-ok';

// blank comments and string/char literals, keeping line structure; the marker is looked up on the raw line
export function strip(src: string): string[] {
  const out = src.replace(/\r/g, '').replace(/\/\*[\s\S]*?\*\//g, m => m.replace(/[^\n]/g, ' '));
  return out.split('\n').map(l => l.replace(/"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'/g, '""').replace(/\/\/.*$/, ''));
}

export function rawHits(src: string): { line: number; addr: number; text: string }[] {
  const raw = src.replace(/\r/g, '').split('\n'), hits: { line: number; addr: number; text: string }[] = [];
  strip(src).forEach((l, i) => {
    if (raw[i].includes(MARKER)) return;
    for (const m of l.matchAll(/\b0[xX]([0-9A-Fa-f]{6,8})\b/g)) {
      const v = parseInt(m[1], 16);
      if (v < LO || v > HI || v === LO || (v & 0xfff) === 0) continue;
      if (/\bTS3A(?:_R)?\(\s*$/.test(l.slice(0, m.index))) continue;
      hits.push({ line: i + 1, addr: v, text: raw[i].trim() });
    }
  });
  return hits;
}

export function allHits(root = ROOT): Map<string, string> {
  const d = join(root, 'native/ts3native'), out = new Map<string, string>();
  for (const f of readdirSync(d).filter(f => /.(cpp|h)$/.test(f) && !ALLOW_FILES.some(r => r.test(f))).sort())
    for (const h of rawHits(readFileSync(d + '/' + f, 'latin1'))) {
      const k = key(f, h.addr);
      if (!out.has(k)) out.set(k, `native/ts3native/${f}:${h.line}: raw 0x${h.addr.toString(16).toUpperCase().padStart(8, '0')} outside TS3A(): ${h.text.slice(0, 110)}`);
    }
  return out;
}

// hits not in the baseline
export function check(root = ROOT): string[] {
  const bf = join(root, 'tools/ts3a-raw-addr-baseline.txt');
  const base = new Set(existsSync(bf) ? readFileSync(bf, 'utf8').split(/\r?\n/).filter(Boolean) : []);
  return [...allHits(root)].filter(([k]) => !base.has(k)).map(([, v]) => v);
}

function selfCheck() {
  const addrs = (s: string) => rawHits(s).map(h => h.addr);
  // the seven pre-fix literals of the save-load bind (clouded.cpp), real lines
  const pre = [
    'static const DWORD CL_HOST_PP = 0x011D4BBC, CL_OBJMGR_PP = 0x011DC350, CL_OBJ_FIND = 0x00939560, CL_COMP = 0x00935770, CL_COMP_KEY = 0x011E90F8;',
    'static const DWORD CL_BIND_OFF = 0x011E90F4, CL_STACK_ON = 0x011E90F5;',
  ].join('\r\n');
  assert.deepEqual(addrs(pre), [0x11D4BBC, 0x11DC350, 0x939560, 0x935770, 0x11E90F8, 0x11E90F4, 0x11E90F5]);
  // the fixed form passes
  assert.deepEqual(addrs('static const DWORD CL_HOST_PP = TS3A(0x011D4BBC), CL_OBJMGR_PP = TS3A(0x011DC350), CL_COMP = TS3A( 0x00935770 );'), []);
  assert.deepEqual(addrs('static const DWORD GC_IS_INITIALIZED = TS3A(0x011F30D0);  // set at the end of GC_init (0xE4E160)'), []);
  assert.deepEqual(addrs('static const DWORD A = TS3A_R(0x0065BB90);'), []);
  // comments, block comments, strings, out-of-range values, image base, round sizes
  assert.deepEqual(addrs('// 0xACE0D0 at 0xACE19F -> ClThunk\r\n/* 0x01065268\r\n 0x0106528C */ int x;'), []);
  assert.deepEqual(addrs('log("SKIP at 0x0094ED90"); int n = 0x1000000; int b = 0x00400000; if (base == 0x00400000) {}'), []);
  assert.deepEqual(addrs('if (n && n < 0x1000000) {} (e - b) > 0x400000 && x < 0x00F00000'), []);
  assert.deepEqual(addrs('DWORD v = 0x2A43BD44; DWORD k = 0x00F0B54D;'), [0xF0B54D]); // a group id in range is flagged: mark it
  assert.deepEqual(addrs('static const DWORD CL_TABLE_GROUP = 0x00F0B54D;  // ts3a-raw-ok resource group id, not an address'), []);
  // a raw address after a TS3A() on the same line is still caught
  assert.deepEqual(addrs('DWORD a = TS3A(0x00AB5130), b = 0x00C71740;'), [0xC71740]);
  assert.deepEqual(addrs('*(DWORD*)(TS3A(0x011ECBC4) + 0x10) = 0x00AC1130;'), [0xAC1130]);
  assert.ok(ALLOW_FILES.some(r => r.test('ts3addr-ea169.h')) && !ALLOW_FILES.some(r => r.test('clouded.cpp')));
  const tree = check(); // the live tree: a new raw address fails selftest-all
  assert.deepEqual(tree, [], 'new raw TS3W.exe address(es) outside TS3A():\n' + tree.join('\n'));
  console.log('ts3a-raw-addr-check self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv.includes('--update')) { const k = [...allHits().keys()]; writeFileSync(BASELINE_FILE, k.join('\n') + '\n'); console.log('baseline: ' + k.length + ' entries'); }
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  const p = check(process.argv[2] && !process.argv[2].startsWith('--') ? resolve(process.argv[2]) : ROOT);
  if (p.length) { console.error(p.join('\n') + '\nts3a-raw-addr-check: ' + p.length + ' raw address(es) outside TS3A(); wrap them (add rows to both ts3addr tables, 0 if unresolved) or mark non-addresses with // ' + MARKER); process.exit(1); }
  console.log('ts3a-raw-addr-check ok');
}
