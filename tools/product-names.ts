// Static product names for the clouded identity diff (docs/370 §145): product instance -> catalog name key and script class, read
// from the game's own packages (OBJD 0x319E4F1D, OBJK 0x02DC343F; same instance). No new deps: the DBPF index reader of
// clouded-world-scan.ts / extract-assemblies.ts. Cached under game-copy/analysis/ (ignored), rebuilt when a package changes.
//   node tools/product-names.ts [--game <TS3 dir>] <instance hex>...     print name + class
//   node tools/product-names.ts --self-check
// Format [verified 2026-12-08, FullBuild0: 1251 of 1296 OBJD hold it, the other 45 an empty name]: the catalog common block holds
// "CatalogObjects/Name:<key>" as big-endian UTF-16 (e.g. Name:UtensilFork, Name:Gem_Spawner_3); the key is the string-table key,
// so it names the product without the language files. OBJK: the "scriptClass" string (clouded-world-scan.ts scriptClassOf).
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, readdirSync, readFileSync, readSync, closeSync, statSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { packageIndex, scriptClassOf, unpack } from './clouded-world-scan.ts';

const ROOT = resolve(import.meta.dirname, '..');
export const DEFAULT_GAME = 'C:/Program Files (x86)/Steam/steamapps/common/The Sims 3';
const T_OBJK = 0x02dc343f, T_OBJD = 0x319e4f1d;
const PAT = Buffer.from('CatalogObjects/Name:', 'utf16le').swap16();
export type Product = { name?: string; cls?: string };

export function objdName(b: Buffer): string | null {
  const i = b.indexOf(PAT); if (i < 0) return null;
  let t = '';
  for (let p = i + PAT.length; p + 1 < b.length && b[p] === 0 && b[p + 1] >= 0x20 && b[p + 1] < 0x7f; p += 2) t += String.fromCharCode(b[p + 1]);
  return t || null;
}

function packages(game: string): string[] {
  const dirs = [join(game, 'GameData/Shared/Packages')];
  if (existsSync(game)) for (const d of readdirSync(game)) if (/^(EP|SP)\d+$/.test(d)) dirs.push(join(game, d, 'GameData/Shared/Packages'));
  const out: string[] = [];
  for (const dir of dirs) if (existsSync(dir)) for (const f of readdirSync(dir).filter(f => /^(FullBuild|DeltaBuild)/i.test(f) && f.endsWith('.package')).sort((a, b) => (a.startsWith('Delta') ? 1 : 0) - (b.startsWith('Delta') ? 1 : 0))) out.push(join(dir, f));
  return out;
}

// instance (16 hex digits, lower case) -> name / class; {} when the game is not installed (the diff still reads, unnamed)
export function productNames(game = DEFAULT_GAME, cacheDir = join(ROOT, 'game-copy', 'analysis')): Map<string, Product> {
  const pk = packages(game);
  const sig = pk.map(p => { const s = statSync(p); return `${p}|${s.size}|${s.mtimeMs}`; }).join('\n');
  const cache = join(cacheDir, 'product-names.json');
  if (existsSync(cache)) { try { const c = JSON.parse(readFileSync(cache, 'utf8')); if (c.sig === sig) return new Map(Object.entries(c.map)); } catch { /* rebuild */ } }
  const map = new Map<string, Product>();
  for (const p of pk) {
    const { fd, e } = packageIndex(p);
    for (const x of e) if (x.type === T_OBJD || x.type === T_OBJK) {
      const raw = Buffer.alloc(x.fileSize); readSync(fd, raw, 0, x.fileSize, x.offset);
      const b = unpack(raw, x), k = x.inst.toString(16).padStart(16, '0'), r = map.get(k) ?? {};
      if (x.type === T_OBJD) { const n = objdName(b); if (n) r.name = n; } else { const c = scriptClassOf(b); if (c) r.cls = c; }
      map.set(k, r);
    }
    closeSync(fd);
  }
  if (pk.length) { try { mkdirSync(cacheDir, { recursive: true }); writeFileSync(cache, JSON.stringify({ sig, map: Object.fromEntries(map) })); } catch { /* read-only: no cache */ } }
  return map;
}

// "0x319E4F1D-0x00000000-0x000000000000000D" or "319e4f1d:00000000:000000000000000d" -> "000000000000000d"
export function instOf(key: string): string | null {
  const m = /^(?:0x)?[0-9A-Fa-f]{8}[-:](?:0x)?[0-9A-Fa-f]{8}[-:](?:0x)?([0-9A-Fa-f]{1,16})$/.exec(key);
  return m ? m[1].toLowerCase().padStart(16, '0') : null;
}

function selfCheck() {
  const enc = (s: string) => Buffer.from(s, 'utf16le').swap16();
  assert.equal(objdName(Buffer.concat([Buffer.from([0x15, 0, 0, 0, 0x3e]), enc('CatalogObjects/Name:UtensilFork'), Buffer.from([0, 0, 0x80, 0x3f])])), 'UtensilFork');
  assert.equal(objdName(Buffer.concat([Buffer.from([1, 2]), enc('CatalogObjects/Name:'), Buffer.from([0, 0])])), null, 'empty name');
  assert.equal(objdName(Buffer.from('CatalogObjects/Name:X', 'latin1')), null, 'only the big-endian UTF-16 form');
  for (const [k, v] of [['0x319E4F1D-0x00000000-0x000000000000000D', '000000000000000d'], ['319e4f1d:00000000:0000000000000b86', '0000000000000b86']] as const) assert.equal(instOf(k), v, k);
  for (const bad of ['-', '0x319E4F1D-0x00000000', 'x319E4F1D-0x00000000-0x1Z']) assert.equal(instOf(bad), null, bad);
  assert.equal(productNames(join(ROOT, 'no-such-game'), join(ROOT, 'no-such-cache')).size, 0, 'no game: empty map, no cache written');
  console.log('product-names self-check: PASS');
}

if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) selfCheck();
  else {
    const gi = a.indexOf('--game'), game = gi >= 0 ? a[gi + 1] : DEFAULT_GAME, ids = a.filter((x, i) => !x.startsWith("--") && (gi < 0 || i !== gi + 1));
    const m = productNames(game);
    console.log(`${m.size} products`);
    for (const id of ids) { const k = (instOf(id) ?? id.replace(/^0x/i, '').toLowerCase().padStart(16, '0')); const p = m.get(k); console.log(`${k} ${p?.name ?? '?'} ${p?.cls ?? '?'}`); }
  }
}
