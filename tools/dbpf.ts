// Writes Sims 3 DBPF 2.0 .package files (uncompressed) and wraps assemblies as S3SA resources.
// Port of Sims3-MCP tools/dbpf.py (MIT, Copyright (c) 2026 Critical-Reynolds).
// Self-test: node tools/dbpf.ts (also covers extract-assemblies.ts readIndex, decryptS3SA, peImage)
import assert from 'node:assert/strict';
import { readIndex, decryptS3SA, peImage, refpack } from './extract-assemblies.ts';

export const TYPE_S3SA = 0x073faa07;
export const TYPE_VIDEO = 0xb1cc1af6;

// FNV-1 64-bit of the lowercase name: the instance id the game derives from a resource name.
export function fnv64(text: string): bigint {
  let h = 0xcbf29ce484222325n;
  for (const b of Buffer.from(text.toLowerCase(), 'ascii')) {
    h = (h * 0x100000001b3n) & 0xffffffffffffffffn;
    h ^= BigInt(b);
  }
  return h;
}

// Version-1 S3SA with an all-zero key table: every XOR key is 0, so blocks are the padded cleartext (as s3pe writes).
export function s3saEncode(assembly: Buffer): Buffer {
  const count = Math.ceil(assembly.length / 512);
  const head = Buffer.alloc(1 + 4 + 64 + 2 + count * 8);
  head[0] = 1;
  head.writeUInt32LE(0x2bc4f79f, 1);
  head.writeUInt16LE(count, 69);
  const body = Buffer.alloc(count * 512);
  assembly.copy(body);
  return Buffer.concat([head, body]);
}

// memSize set: data is already RefPack-compressed (copied as is from a game package), memSize = its decompressed size
export type Resource = { type: number; group: number; instance: bigint; data: Buffer; memSize?: number };

export function writePackage(resources: Resource[]): Buffer {
  const HEADER = 96;
  const offsets: number[] = [];
  let pos = HEADER;
  for (const r of resources) { offsets.push(pos); pos += r.data.length; }
  const index = Buffer.alloc(4 + resources.length * 32); // flags 0: no constant fields
  resources.forEach((r, i) => {
    const o = 4 + i * 32;
    index.writeUInt32LE(r.type, o);
    index.writeUInt32LE(r.group, o + 4);
    index.writeUInt32LE(Number(r.instance >> 32n), o + 8);
    index.writeUInt32LE(Number(r.instance & 0xffffffffn), o + 12);
    index.writeUInt32LE(offsets[i], o + 16);
    index.writeUInt32LE((r.data.length | 0x80000000) >>> 0, o + 20);
    index.writeUInt32LE(r.memSize ?? r.data.length, o + 24);
    index.writeUInt16LE(r.memSize === undefined ? 0 : 0xffff, o + 28); // 0xffff = RefPack
    index.writeUInt16LE(1, o + 30); // committed
  });
  const header = Buffer.alloc(HEADER);
  header.write('DBPF', 0, 'latin1');
  header.writeUInt32LE(2, 4);
  header.writeUInt32LE(resources.length, 0x24);
  header.writeUInt32LE(index.length, 0x2c);
  header.writeUInt32LE(3, 0x3c);
  header.writeUInt32LE(pos, 0x40);
  return Buffer.concat([header, ...resources.map(r => r.data), index]);
}

// RefPack, greedy with one match candidate per position. EA's packer compresses a little better; any valid stream loads.
export function refpackPack(src: Buffer): Buffer {
  const n = src.length, out = Buffer.alloc(n + Math.ceil(n / 112) + 16), last = new Int32Array(1 << 16).fill(-1);
  if (n >= 1 << 24) throw new Error('refpackPack: 16 MB or more');
  out[0] = 0x10; out[1] = 0xfb; out.writeUIntBE(n, 2, 3);
  let o = 5, lit = 0, i = 0;
  const flush = (to: number) => { while (to - lit >= 4) { const k = Math.min(112, (to - lit) & ~3); out[o++] = 0xe0 + k / 4 - 1; o += src.copy(out, o, lit, lit + k); lit += k; } };
  while (i + 3 <= n) {
    const h = ((src.readUIntBE(i, 3) * 0x9e3779b1) >>> 16) & 0xffff, c = last[h]; last[h] = i;
    let len = 0; const off = i - c;
    if (c >= 0 && off <= 131072) while (len < 1028 && i + len < n && src[c + len] === src[i + len]) len++;
    if (len < 3 || (len < 4 && off > 1024) || (len < 5 && off > 16384)) { i++; continue; }
    flush(i);
    const p = i - lit, d = off - 1;
    if (len <= 10 && off <= 1024) { out[o++] = ((d >> 8) << 5) | ((len - 3) << 2) | p; out[o++] = d & 255; }
    else if (len <= 67 && off <= 16384) { out[o++] = 0x80 | (len - 4); out[o++] = (p << 6) | (d >> 8); out[o++] = d & 255; }
    else { out[o++] = 0xc0 | ((d >> 16) << 4) | (((len - 5) >> 8) << 2) | p; out[o++] = (d >> 8) & 255; out[o++] = d & 255; out[o++] = (len - 5) & 255; }
    o += src.copy(out, o, lit, i);
    for (let j = i + 1; j < i + len && j + 3 <= n; j++) last[((src.readUIntBE(j, 3) * 0x9e3779b1) >>> 16) & 0xffff] = j;
    i += len; lit = i;
  }
  flush(n);
  out[o++] = 0xfc | (n - lit); o += src.copy(out, o, lit, n);
  return out.subarray(0, o);
}

// A copy of a package with some resources' stored bytes replaced: same header, index order, file layout order and flags.
// shortcut: 32-byte index entries with no constant fields only (what saves have).
export type Stored = { data: Buffer; memSize: number; packed: number };
export function replaceResources(pkg: Buffer, replace: Map<string, Stored | null>): Buffer { // null drops the resource
  const count = pkg.readUInt32LE(36), at = pkg.readUInt32LE(64), size = pkg.readUInt32LE(44);
  if (pkg.readUInt32LE(at) !== 0 || size !== 4 + 32 * count || at + size !== pkg.length) throw new Error('unexpected package index layout');
  const index = Buffer.from(pkg.subarray(at, at + size)), left = new Set(replace.keys()), parts: Buffer[] = [pkg.subarray(0, 96)];
  const entries = Array.from({ length: count }, (_, i) => 4 + 32 * i).sort((a, b) => index.readUInt32LE(a + 16) - index.readUInt32LE(b + 16));
  let from = 96, pos = 96;
  const dropped = new Set<number>();
  for (const e of entries) {
    const off = index.readUInt32LE(e + 16), len = (index.readUInt32LE(e + 20) & 0x7fffffff);
    if (off !== from) throw new Error('package has gaps or overlaps');
    from += len;
    const key = resourceKey(index.readUInt32LE(e), index.readUInt32LE(e + 4), (BigInt(index.readUInt32LE(e + 8)) << 32n) | BigInt(index.readUInt32LE(e + 12)));
    const r = replace.get(key);
    let data = pkg.subarray(off, off + len);
    if (r !== undefined && !left.delete(key)) throw new Error(`resource ${key} twice`);
    if (r === null) { dropped.add(e); continue; }
    if (r) {
      data = r.data; index.writeUInt32LE((data.length | 0x80000000) >>> 0, e + 20); index.writeUInt32LE(r.memSize, e + 24); index.writeUInt16LE(r.packed, e + 28);
    }
    index.writeUInt32LE(pos, e + 16); parts.push(data); pos += data.length;
  }
  if (left.size) throw new Error(`no resource ${[...left].join(', ')}`);
  const header = Buffer.from(parts[0]); header.writeUInt32LE(pos, 64); parts[0] = header;
  const kept = [index.subarray(0, 4)];
  for (let i = 0; i < count; i++) if (!dropped.has(4 + 32 * i)) kept.push(index.subarray(4 + 32 * i, 36 + 32 * i));
  header.writeUInt32LE(count - dropped.size, 36); header.writeUInt32LE(size - 32 * dropped.size, 44);
  return Buffer.concat([...parts, ...kept]);
}
export const resourceKey = (type: number, group: number, inst: bigint) => `${type.toString(16)}-${group.toString(16)}-${inst.toString(16)}`;

if (process.argv[1]?.endsWith('dbpf.ts')) {
  let seed = 1; const noise = Buffer.from({ length: 300000 }, () => (seed = (seed * 48271) % 2147483647) & 255);
  for (const t of [Buffer.alloc(0), Buffer.from('ab'), Buffer.alloc(5000), noise, Buffer.concat([noise, noise.subarray(200000), noise.subarray(0, 70000)])]) assert.ok(refpack(refpackPack(t)).equals(t), `refpack round trip ${t.length}`);
  const two = writePackage([{ type: 1, group: 0, instance: 2n, data: Buffer.from('aaaa') }, { type: 1, group: 0, instance: 3n, data: Buffer.from('bb') }]);
  const got = readIndex(replaceResources(two, new Map([[resourceKey(1, 0, 2n), { data: Buffer.from('cccccc'), memSize: 6, packed: 0 }]])));
  assert.deepEqual(got.map(x => [x.offset, x.fileSize]), [[96, 6], [102, 2]]);
  assert.ok(replaceResources(two, new Map()).equals(two), 'nothing replaced, same bytes');
  const one = replaceResources(two, new Map([[resourceKey(1, 0, 2n), null]]));
  assert.deepEqual([readIndex(one).map(x => [x.inst, x.offset, x.fileSize]), one.readUInt32LE(36), one.readUInt32LE(44), one.length], [[[3n, 96, 2]], 1, 36, 134], 'dropped resource');
  assert.throws(() => replaceResources(two, new Map([['9-0-0', { data: two, memSize: 1, packed: 0 }]])), /no resource/);
  const asm = Buffer.from('MZ fake assembly '.repeat(70));
  const pkg = writePackage([{ type: TYPE_S3SA, group: 0, instance: fnv64('Test'), data: s3saEncode(asm) }]);
  const [e] = readIndex(pkg);
  assert.ok(e.type === TYPE_S3SA && e.inst === fnv64('Test'), 'index round trip');
  const back = decryptS3SA(pkg.subarray(e.offset, e.offset + e.fileSize)).subarray(0, asm.length);
  assert.ok(back.equals(asm), 'S3SA round trip');
  assert.equal(fnv64(''), 0xcbf29ce484222325n, 'fnv64 offset basis');
  // a minimal PE: 'MZ', e_lfanew 0x40 at +0x3C, 'PE\0\0' at +0x40, found behind leading bytes
  const pe = Buffer.alloc(0x48); pe.write('MZ', 0, 'latin1'); pe.writeUInt32LE(0x40, 0x3c); pe.write('PE\0\0', 0x40, 'latin1');
  assert.equal(peImage(Buffer.concat([Buffer.from('xxMZ'), pe]))?.length, pe.length, 'peImage finds the PE after a false MZ');
  assert.equal(peImage(asm), null, 'peImage: no PE header');
  console.log('dbpf self-test done');
}
