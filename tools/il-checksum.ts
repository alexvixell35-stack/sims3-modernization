// The game's method checksum (TaskControl.GetMethodChecksum, 0xD83680 in 1.67 [verified]; same in EA 1.69 per the EA laptop):
// FNV-1 over the IL bytes without metadata tokens; the last byte is never read. Locals, max stack and the signature are not in it.
// Shared by tools/selftest/savedlanding and tools/selftest/ssremap.
import { decodeAll, loadStandalone, rva } from './managed-callgraph.ts';

// mutant: ["seed", "let h = 0x50c5d1e;", "let h = 0x50c5d1f;"]
// mutant: ["last byte read", "if (il.length - i.at <= 1) break;", "if (il.length - i.at <= 0) break;"]
// mutant: ["tokens hashed", "const end = i.tok ? i.next - 4 : i.next;", "const end = i.next;"]
export function ilSum(il: Buffer): number {
  let h = 0x50c5d1e;
  for (const i of decodeAll(il, 0, il.length).ins) {
    if (il.length - i.at <= 1) break;
    const end = i.tok ? i.next - 4 : i.next;
    for (let p = i.at; p < end; p++) h = (Math.imul(h, 0x1000193) ^ il[p]) >>> 0;
  }
  return h;
}

// Every method with a body in a built assembly: `Namespace.Type[+Nested]::Method(params)` and its checksum.
export function methodSums(dll: string, name: string): { id: string; type: string; method: string; sum: number }[] {
  const a = loadStandalone(dll, name), out: { id: string; type: string; method: string; sum: number }[] = [];
  for (const m of a.methods) {
    if (!m.rva) continue;
    const p = rva(a, m.rva), tiny = (a.buf[p] & 3) === 2;
    const at = tiny ? p + 1 : p + (a.buf.readUInt16LE(p) >> 12) * 4, len = tiny ? a.buf[p] >> 2 : a.buf.readUInt32LE(p + 4);
    out.push({ id: `${m.type.full}::${m.name}(${m.params})`, type: m.type.full, method: m.name, sum: ilSum(a.buf.subarray(at, at + len)) });
  }
  return out;
}
