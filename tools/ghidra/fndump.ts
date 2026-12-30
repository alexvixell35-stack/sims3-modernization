// fndump.ts - offline queries over a FnDump.java listing: symbolic register tracking, COM / virtual calls, strings, vtables, call graph.
// The dump and the exe stay local (game-copy/). Usage: node tools/ghidra/fndump.ts <dump.tsv> <TS3W.exe> <names.csv,...> <com|show|tree|callers|vt|selftest> [args]
import fs from 'node:fs'
import { pathToFileURL } from 'node:url'
import assert from 'node:assert'

export type Ins = { a: number; t: string; r: [string, number][] }
export type VCall = { a: number; obj: string; slot: number; com: boolean; args: string[] }
export type Fn = { a: number; size: number; name: string; ins: Ins[]; calls: number[]; tail: number[]; callers: Set<number>; vcalls: VCall[]; strs: string[]; callArgs: { a: number; to: number; ecx: string; args: string[] }[]; vtw: { a: number; vt: number; obj: string }[] }
export const hx = (n: number) => '0x' + n.toString(16).toUpperCase().padStart(6, '0')
const D3D9 = 'QueryInterface AddRef Release TestCooperativeLevel GetAvailableTextureMem EvictManagedResources GetDirect3D GetDeviceCaps GetDisplayMode GetCreationParameters SetCursorProperties SetCursorPosition ShowCursor CreateAdditionalSwapChain GetSwapChain GetNumberOfSwapChains Reset Present GetBackBuffer GetRasterStatus SetDialogBoxMode SetGammaRamp GetGammaRamp CreateTexture CreateVolumeTexture CreateCubeTexture CreateVertexBuffer CreateIndexBuffer CreateRenderTarget CreateDepthStencilSurface UpdateSurface UpdateTexture GetRenderTargetData GetFrontBufferData StretchRect ColorFill CreateOffscreenPlainSurface SetRenderTarget GetRenderTarget SetDepthStencilSurface GetDepthStencilSurface BeginScene EndScene Clear SetTransform GetTransform MultiplyTransform SetViewport GetViewport SetMaterial GetMaterial SetLight GetLight LightEnable GetLightEnable SetClipPlane GetClipPlane SetRenderState GetRenderState CreateStateBlock BeginStateBlock EndStateBlock SetClipStatus GetClipStatus GetTexture SetTexture GetTextureStageState SetTextureStageState GetSamplerState SetSamplerState ValidateDevice SetPaletteEntries GetPaletteEntries SetCurrentTexturePalette GetCurrentTexturePalette SetScissorRect GetScissorRect SetSoftwareVertexProcessing GetSoftwareVertexProcessing SetNPatchMode GetNPatchMode DrawPrimitive DrawIndexedPrimitive DrawPrimitiveUP DrawIndexedPrimitiveUP ProcessVertices CreateVertexDeclaration SetVertexDeclaration GetVertexDeclaration SetFVF GetFVF CreateVertexShader SetVertexShader GetVertexShader SetVertexShaderConstantF GetVertexShaderConstantF SetVertexShaderConstantI GetVertexShaderConstantI SetVertexShaderConstantB GetVertexShaderConstantB SetStreamSource GetStreamSource SetStreamSourceFreq GetStreamSourceFreq SetIndices GetIndices CreatePixelShader SetPixelShader GetPixelShader SetPixelShaderConstantF GetPixelShaderConstantF SetPixelShaderConstantI GetPixelShaderConstantI SetPixelShaderConstantB GetPixelShaderConstantB DrawRectPatch DrawTriPatch DeletePatch CreateQuery'.split(' ')
export const devSlot = (o: number) => D3D9[o / 4] ?? '?' + o.toString(16)

export class Exe {
  b: Buffer; secs: { va: number; vs: number; raw: number; rs: number }[] = []; base: number
  constructor(p: string) {
    this.b = fs.readFileSync(p); const pe = this.b.readUInt32LE(0x3c); this.base = this.b.readUInt32LE(pe + 52)
    const n = this.b.readUInt16LE(pe + 6), o = pe + 24 + this.b.readUInt16LE(pe + 20)
    for (let i = 0; i < n; i++) { const s = o + i * 40; this.secs.push({ vs: this.b.readUInt32LE(s + 8), va: this.base + this.b.readUInt32LE(s + 12), rs: this.b.readUInt32LE(s + 16), raw: this.b.readUInt32LE(s + 20) }) }
  }
  off(a: number) { const s = this.secs.find(s => a >= s.va && a < s.va + s.rs); return s ? a - s.va + s.raw : -1 }
  u32(a: number) { const o = this.off(a); return o < 0 || o + 4 > this.b.length ? -1 : this.b.readUInt32LE(o) }
  str(a: number) { // printable ASCII or UTF-16, 4+ characters
    const o = this.off(a); if (o < 0) return null
    for (const w of [1, 2]) { let s = ''; for (let i = o; i < o + 160 * w; i += w) { const c = w === 1 ? this.b[i] : this.b.readUInt16LE(i); if (c === 0) { if (s.length >= 4) return s; break } if (c < 32 || c > 126) break; s += String.fromCharCode(c) } }
    return null
  }
}
const REGS = ['EAX', 'EBX', 'ECX', 'EDX', 'ESI', 'EDI', 'EBP']

/** Straight-line symbolic pass. Values: this, in:REG, ret:addr, [v+off], v+off, #imm; joins take the first saved state (approximation). */
// mutant: ["no com detection","com: args[0] === m[1] && r.ECX !== m[1]","com: false"]
// mutant: ["slot read as decimal","parseInt(m[2] ?? '0', 16)","parseInt(m[2] ?? '0', 10)"]
// mutant: ["device slot off by one","D3D9[o / 4]","D3D9[o / 4 + 1]"]
export function track(f: Fn) {
  let r: Record<string, string> = { ECX: 'this', EAX: 'in:EAX', EDX: 'in:EDX', ESI: 'in:ESI', EDI: 'in:EDI', EBX: 'in:EBX', EBP: 'in:EBP' }
  let st: string[] = [], dead = false
  const saved = new Map<number, [typeof r, string[]]>()
  const mem = (x: string) => {
    const m = x.match(/\[(.+?)\]/); if (!m) return null
    const p = m[1].match(/^(E[A-Z]{2})(?: ([+-]) (-?0x[0-9a-f]+))?$/)
    if (p) { if (p[1] === 'ESP') return 'sp'; const o = p[3] ? Number(p[3].replace('-', '')) * (p[2] === '-' || p[3][0] === '-' ? -1 : 1) : 0; return add(r[p[1]], o) }
    const g = m[1].match(/^0x([0-9a-f]+)$/); return g ? 'g' + Number(m[0].slice(1, -1)).toString(16) : 'x' + m[1].replace(/ /g, '')
  }
  const add = (v: string, o: number) => o ? `${v}${o < 0 ? '-' : '+'}${Math.abs(o).toString(16)}` : v
  const val = (x: string, a: number): string => {
    x = x.trim(); if (r[x]) return r[x]
    if (/^-?0x[0-9a-f]+$/.test(x)) return '#' + x.replace('0x', '')
    const m = mem(x); if (m === 'sp') return 's:' + a.toString(16)
    return m && !/byte|qword|float|^word/.test(x) ? `[${m}]` : '?' + a.toString(16)
  }
  for (const i of f.ins) {
    const s = saved.get(i.a)
    if (dead) { if (s) { r = { ...s[0] }; st = [...s[1]] } dead = false }
    const sp = i.t.indexOf(' '), op = sp < 0 ? i.t : i.t.slice(0, sp), ar = sp < 0 ? [] : i.t.slice(sp + 1).split(',')
    if (op === 'MOV') {
      const v = val(ar[1], i.a)
      if (REGS.includes(ar[0])) r[ar[0]] = v
      else if (v[0] === '#' && /^dword ptr \[E/.test(ar[0])) { const n = parseInt(v.slice(1), 16); if (n > 0xf00000 && n < 0x11c0000) f.vtw.push({ a: i.a, vt: n, obj: mem(ar[0])! }) }
    } else if (op === 'LEA') { const m = mem(ar[1]); r[ar[0]] = m === 'sp' ? '&s' : m ?? '?' }
    else if (op === 'PUSH') st.push(val(ar[0], i.a))
    else if (op === 'POP') { const v = st.pop(); if (r[ar[0]]) r[ar[0]] = v && !v.startsWith('s:') ? v : '?' }
    else if (op === 'XOR' && ar[0] === ar[1]) r[ar[0]] = '#0'
    else if (op === 'CALL') {
      const to = i.r.find(x => x[0] === 'C')?.[1], args = st.slice(-6).reverse()
      const m = /^0x/.test(ar[0]) ? null : val(ar[0], i.a).match(/^\[\[(.+)\](?:\+([0-9a-f]+))?\]$/)
      if (m) f.vcalls.push({ a: i.a, obj: m[1], slot: parseInt(m[2] ?? '0', 16), com: args[0] === m[1] && r.ECX !== m[1], args })
      else if (to) f.callArgs.push({ a: i.a, to, ecx: r.ECX, args })
      r.EAX = 'ret:' + (to ? to.toString(16) : 'v' + i.a.toString(16)); r.ECX = '?c'; r.EDX = '?d'
      st = [] // shortcut: callee-cleaned arguments are not modelled, so pushes before a call are forgotten; do real stack depth if argument values matter
    } else if (op[0] === 'J') {
      const t = i.r.find(x => x[0] === 'J')?.[1]; if (t && t > i.a && !saved.has(t)) saved.set(t, [{ ...r }, [...st]])
      if (op === 'JMP') dead = true
    } else if (op.startsWith('RET')) dead = true
    else if (r[ar[0]] && !['CMP', 'TEST', 'FLD', 'PUSH'].includes(op)) r[ar[0]] = op === 'ADD' && /^0x/.test(ar[1]) ? add(r[ar[0]], Number(ar[1])) : '?' + i.a.toString(16)
  }
}

export function load(dump: string, exe: Exe) {
  const fns = new Map<number, Fn>(); let f: Fn | null = null
  for (const l of fs.readFileSync(dump, 'latin1').split('\n')) {
    const p = l.trimEnd().split('\t')
    if (p[0] === 'F') { f = { a: parseInt(p[1], 16), size: +p[2], name: p[3], ins: [], calls: [], tail: [], callers: new Set(), vcalls: [], strs: [], callArgs: [], vtw: [] }; fns.set(f.a, f) }
    else if (f && p.length > 1) f.ins.push({ a: parseInt(p[0], 16), t: p[1], r: p[2] ? p[2].split(',').map(x => [x[0], parseInt(x.slice(1), 16)] as [string, number]) : [] })
  }
  for (const f of fns.values()) {
    for (const i of f.ins) for (const [k, t] of i.r) {
      if (k === 'C') f.calls.push(t)
      else if (k === 'J' && t !== f.a && fns.has(t)) { f.tail.push(t) }
      else if (k === 'D' && t > 0xf00000) { const s = exe.str(t); if (s) f.strs.push(s) }
    }
    track(f)
  }
  for (const f of fns.values()) for (const t of [...f.calls, ...f.tail]) fns.get(t)?.callers.add(f.a)
  return fns
}
/** vtable address -> slots: addresses written into [reg] whose dwords are function entries. */
export function vtables(fns: Map<number, Fn>, exe: Exe) {
  const vts = new Map<number, number[]>(), cand = new Set<number>()
  for (const f of fns.values()) for (const w of f.vtw) cand.add(w.vt)
  for (const v of cand) { const s: number[] = []; for (let i = 0; i < 400; i++) { if (i && cand.has(v + i * 4)) break; const t = exe.u32(v + i * 4); if (!(t >= 0x401000 && t < 0xf60000)) break; if (!fns.has(t) && t % 16) break; s.push(t) } if (s.length) vts.set(v, s) }
  return vts
}
export function names(csvs: string[]) {
  const n = new Map<number, { name: string; type: string; comment: string }>()
  for (const c of csvs) if (fs.existsSync(c)) for (const l of fs.readFileSync(c, 'utf8').split(/\r?\n/).slice(1)) { const m = l.match(/^(0x[0-9A-Fa-f]+),([^,]+),([^,]*),(.*)$/); if (m && !n.has(Number(m[1]))) n.set(Number(m[1]), { name: m[2], type: m[3], comment: m[4] }) }
  return n
}
/** Wrapper-this fixpoint: functions called with ecx = GraphicsDevice, then every raw-device call. */
export function deviceCalls(fns: Map<number, Fn>) {
  const W = new Set<number>(), isW = (e: string, f: Fn) => e === 'ret:60e2c0' || e === '[g11cecc8]' || (e === 'this' && W.has(f.a))
  for (let ch = true; ch;) { ch = false; for (const f of fns.values()) for (const c of f.callArgs) if (!W.has(c.to) && isW(c.ecx, f) && c.to !== 0x60e2c0 && c.to >= 0x60e000 && c.to < 0x612000) { W.add(c.to); ch = true } }
  const out: { f: Fn; c: VCall }[] = []
  for (const f of fns.values()) for (const c of f.vcalls) { const m = c.obj.match(/^\[(.+)\+c\]$/); if (c.obj === '[g11ceccc]' || c.obj === 'ret:60f740' || (m && isW(m[1], f))) out.push({ f, c }) }
  return { W, out }
}

function selftest() {
  const mk = (t: string[]): Fn => ({ a: 1, size: 0, name: '', calls: [], tail: [], callers: new Set(), vcalls: [], strs: [], callArgs: [], vtw: [], ins: t.map((x, i) => ({ a: i + 1, t: x, r: [] })) })
  let f = mk(['MOV EAX,dword ptr [ECX + 0xc]', 'MOV ECX,dword ptr [EAX]', 'PUSH EDX', 'PUSH EAX', 'MOV EDX,dword ptr [ECX + 0x190]', 'CALL EDX']); track(f)
  assert.deepEqual([f.vcalls[0].obj, f.vcalls[0].slot, f.vcalls[0].com], ['[this+c]', 0x190, true]); assert.equal(devSlot(0x190), 'SetStreamSource'); assert.equal(devSlot(0x1d8), 'CreateQuery')
  f = mk(['MOV ECX,dword ptr [ESI + 0x4]', 'MOV EAX,dword ptr [ECX]', 'CALL dword ptr [EAX + 0x8]']); track(f)
  assert.deepEqual([f.vcalls[0].obj, f.vcalls[0].com], ['[in:ESI+4]', false])
  console.log('SELFTEST PASS')
}
if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const [dump, exep, nm, cmd, ...args] = process.argv.slice(2)
  if (dump === '--selftest' || cmd === 'selftest') selftest()
  else {
    const exe = new Exe(exep), fns = load(dump, exe), N = names(nm.split(',')), nn = (a: number) => N.get(a)?.name ?? hx(a)
    if (cmd === 'com') {
      const { W, out } = deviceCalls(fns); console.log('wrapper methods', W.size, 'device calls', out.length, 'in functions', new Set(out.map(x => x.f.a)).size)
      const by = new Map<string, Map<number, number>>(); for (const { f, c } of out) { const k = devSlot(c.slot), m = by.get(k) ?? new Map(); m.set(f.a, (m.get(f.a) ?? 0) + 1); by.set(k, m) }
      for (const [k, m] of by) console.log(k.padEnd(26), [...m].map(([a, n]) => nn(a) + (n > 1 ? '*' + n : '')).join(' '))
      const known = new Set(out.map(x => x.c)), rest = new Map<string, number>(); let n = 0
      for (const f of fns.values()) for (const c of f.vcalls) if (c.com && !known.has(c)) { n++; const k = hx(f.a & ~0xfff); rest.set(k, (rest.get(k) ?? 0) + 1) }
      console.log('other COM-style calls', n, [...rest].map(x => x.join(':')).join(' '))
    } else if (cmd === 'show') for (const a of args.map(Number)) {
      const f = fns.get(a); if (!f) { console.log('no fn', hx(a)); continue }
      console.log(`== ${hx(a)} ${nn(a)} size ${f.size} callers: ${[...f.callers].slice(0, 12).map(nn).join(' ')}${f.callers.size > 12 ? ' ..' + f.callers.size : ''}`)
      console.log('  calls:', [...new Set([...f.calls, ...f.tail])].map(nn).join(' ')); console.log('  virt:', [...new Set(f.vcalls.map(c => (c.com ? 'COM ' : '') + c.obj + '@' + c.slot.toString(16)))].slice(0, 25).join(' ; '))
      if (f.strs.length) console.log('  str:', [...new Set(f.strs)].slice(0, 12).join(' | ')); if (f.vtw.length) console.log('  vt:', [...new Set(f.vtw.map(w => hx(w.vt)))].join(' '))
    }
  }
}
