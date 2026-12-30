#!/usr/bin/env node
// Turns a work list `address|name|v or i|evidence` into a symbols CSV (`address,name,type,comment`).
// Usage: node tools/ghidra/names-to-csv.ts <names.txt> <out.csv> <doc for the <...> tag> [existing.csv ...]
//        node tools/ghidra/names-to-csv.ts --selftest
// An address or name that an existing CSV already uses is listed and left out, never overwritten.
// Machine placeholders of the main thread list (`Parent__h12`) do not count as names.
import assert from 'node:assert/strict'
import fs from 'node:fs'

const q = (s: string) => (/[",]/.test(s) ? `"${s.replaceAll('"', '""')}"` : s)

// mutant: ["taken address overwritten","if (byAddr.has(a)) {","if (false) {"]
// mutant: ["taken name reused","if (byName.has(m[2])) {","if (false) {"]
// mutant: ["placeholder counts as a name","if (!n || /__h\\d+$/.test(n)) continue","if (!n) continue"]
// mutant: ["verified not counted","verified++","verified"]
// mutant: ["rows unsorted","rows.sort((x, y) => x[0] - y[0])","rows.sort(() => 0)"]
// mutant: ["quote not doubled","s.replaceAll('\"', '\"\"')","s"]
export function convert(text: string, existing: { file: string; text: string }[], doc: string) {
  const byAddr = new Map<number, string>(), byName = new Map<string, number>()
  for (const e of existing)
    for (const l of e.text.split(/\r?\n/).slice(1)) {
      const [a, n] = l.split(',')
      if (!n || /__h\d+$/.test(n)) continue
      byAddr.set(parseInt(a, 16), `${n} (${e.file})`)
      byName.set(n, parseInt(a, 16))
    }
  const conflicts: string[] = [], rows: [number, string][] = []
  let verified = 0
  for (const l of text.split(/\r?\n/)) {
    if (!l.trim()) continue
    const m = /^(?:0x)?([0-9a-f]+)\|(\w+)\|([vi])\|(.+)$/i.exec(l.trim())
    if (!m) throw new Error(`bad line: ${l}`)
    const a = parseInt(m[1], 16), hex = '0x' + m[1].toUpperCase().padStart(8, '0')
    if (byAddr.has(a)) { conflicts.push(`${hex} ${m[2]}: address already named ${byAddr.get(a)}`); continue }
    if (byName.has(m[2])) { conflicts.push(`${hex} ${m[2]}: name already used at 0x${byName.get(m[2])!.toString(16)}`); continue }
    byAddr.set(a, `${m[2]} (this list)`)
    byName.set(m[2], a)
    if (m[3] === 'v') verified++
    const tag = m[3] === 'v' ? '[verified: body, slot or class tag read]' : '[inferred: from callees and callers]'
    rows.push([a, `${hex},${m[2]},function,${q(`${tag} ${m[4]} <${doc}>`)}`])
  }
  rows.sort((x, y) => x[0] - y[0])
  return { csv: ['address,name,type,comment', ...rows.map(r => r[1])].join('\n') + '\n', conflicts, verified, total: rows.length }
}

const args = process.argv.slice(2)
if (args[0] === '--selftest') {
  const ex = [{ file: 'x.csv', text: 'address,name,type,comment\n0x00401000,Old,function,a\n0x00402000,P__h1,function,b\n' }]
  const r = convert('402000|New|v|a, "b"\n401000|Other|i|c\n403000|Old|i|d\n401800|Low|i|e\n', ex, 'docs/x')
  assert.equal(r.conflicts.length, 2)
  assert.deepEqual([r.total, r.verified], [2, 1])
  assert.equal(r.csv.split('\n')[1], '0x00401800,Low,function,[inferred: from callees and callers] e <docs/x>')
  assert.ok(r.csv.includes('0x00402000,New,function,"[verified: body, slot or class tag read] a, ""b"" <docs/x>"'))
  assert.throws(() => convert('zz|New|v|a', [], 'd'))
  console.log('names-to-csv selftest OK')
} else {
  const [src, out, doc, ...ex] = args
  const r = convert(fs.readFileSync(src, 'utf8'), ex.map(f => ({ file: f.split(/[\\/]/).pop()!, text: fs.readFileSync(f, 'utf8') })), doc)
  fs.writeFileSync(out, r.csv)
  console.log(`${r.total} names, ${r.verified} verified, ${r.total - r.verified} inferred, ${r.conflicts.length} conflicts`)
  for (const c of r.conflicts) console.log('CONFLICT', c)
}
