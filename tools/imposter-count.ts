// Count lots with no stored lot imposter per installed .world file (docs/382 §1). A lot is a lot record 0xD063545B
// (instance = lot id). Its stored imposter images are type 0x00B2D882 with instance = lot id [verified: Sunset Valley
// 381 image keys hit lot ids]; model 0x01661233 instances are not lot ids, so images are the presence test.
// Read-only, index only. node tools/imposter-count.ts [--game <Sims 3 dir>] [--worlds a.world,b.world] [--list] | --self-check (synthetic index, no game)
import { closeSync, existsSync, openSync, readdirSync, readSync } from 'node:fs';
import { basename, join } from 'node:path';
import assert from 'node:assert/strict';
import { parseArgs } from 'node:util';
import { readIndex } from './extract-assemblies.ts';

const T_LOT = 0xd063545b, T_IMG = 0x00b2d882;
const { values: a } = parseArgs({ options: { game: { type: 'string' }, worlds: { type: 'string' }, list: { type: 'boolean' }, 'self-check': { type: 'boolean' } } });
// lots (unique ids) and the ones with no image of the same instance
export function lotsWithoutImposter(e: { type: number; inst: bigint | number }[]) {
  const lots = [...new Set(e.filter(x => x.type === T_LOT).map(x => x.inst))];
  const img = new Set(e.filter(x => x.type === T_IMG).map(x => x.inst));
  return { lots, without: lots.filter(l => !img.has(l)) };
}
if (a['self-check']) {
  const r = lotsWithoutImposter([{ type: T_LOT, inst: 1 }, { type: T_LOT, inst: 1 }, { type: T_LOT, inst: 2 }, { type: T_LOT, inst: 3 }, { type: T_IMG, inst: 2 }, { type: T_IMG, inst: 9 }, { type: 0x01661233, inst: 3 }]);
  assert.deepEqual([r.lots.length, r.without], [3, [1, 3]]);
  console.log('imposter-count self-check PASS');
  process.exit(0);
}
const game = a.game ?? 'C:/Program Files (x86)/Steam/steamapps/common/The Sims 3';
const files: string[] = [];
for (const d of ['', ...readdirSync(game).filter(d => /^(EP|SP)\d+$/.test(d))]) {
  const wd = join(game, d, 'GameData/Shared/NonPackaged/Worlds');
  if (existsSync(wd)) for (const f of readdirSync(wd)) if (f.endsWith('.world') && (!a.worlds || a.worlds.split(',').includes(f))) files.push(join(wd, f));
}
console.log('world,lots,with_imposter,without');
let tl = 0, tw = 0;
for (const p of files) {
  const fd = openSync(p, 'r'), h = Buffer.alloc(96);
  readSync(fd, h, 0, 96, 0);
  const off = h.readUInt32LE(64), size = h.readUInt32LE(44), ib = Buffer.alloc(size);
  readSync(fd, ib, 0, size, off); closeSync(fd);
  const fake = Buffer.concat([h, ib]); fake.writeUInt32LE(96, 64);
  const e = readIndex(fake);
  const { lots, without } = lotsWithoutImposter(e);
  tl += lots.length; tw += without.length;
  console.log([basename(p), lots.length, lots.length - without.length, without.length].join(','));
  if (a.list) for (const l of without) console.log('  without 0x' + l.toString(16).toUpperCase().padStart(16, '0'));
}
console.log(`total,${tl},${tl - tw},${tw}`);
