// Maps every TS3W.exe address Apex Radiance source touches (no AI per address) and overlaps it with our native source.
// usage: node tools/apex-address-map.ts --apex <Apex checkout> [--exe <TS3W.exe>] [--functions <csv>|--ghidra] [--native <dir>]
//        [--out docs/data/apex-address-map] [--self-check]
// Output: <out>.json (rows), <out>.md (summary), <out>-overlap.json (Apex x ts3native overlaps). Deterministic; no timestamps.
import { readFileSync, writeFileSync, readdirSync, existsSync, statSync, mkdirSync } from 'node:fs';
import { join, relative, dirname, resolve } from 'node:path';
import { execFileSync } from 'node:child_process';

type Sec = { name: string; rva: number; size: number; exec: boolean };
type Hit = { address: number | null; file: string; line: number; section: string; kind: string; comment: string; ctx: 'code' | 'comment'; form: string; label?: string; pattern?: string };

const EXTS = /\.(c|cc|cpp|cxx|h|hpp|inl|cs|toml|ini|json)$/i;
const SKIP_DIR = /^(\.git|node_modules|third_party|__pycache__|bin|obj|build|out[\w.-]*)$/i;
const CTRL = /^(if|for|while|switch|else|return|catch|do|using|case|try|sizeof|defined)\b/;
const DYN = /\b(FindPattern|ScanPattern|FindSignature|SigScan|PatternScan|SignatureScan)\w*\s*\(([^;]*)/;
const DYN_KEY = /^\s*"?(sig|signature|pattern)\w*"?\s*[=:]\s*(.*)$/i;
const RVA = /\b(?:image[_ ]?base|imagebase|base|kbase|modulebase)\w*\s*\+\s*0x([0-9A-Fa-f]{3,8})\b/gi;
const LIT = /\b0x([0-9A-Fa-f]{5,8})\b/g;

export function parsePE(buf: Buffer) {
  const pe = buf.readUInt32LE(0x3c), ns = buf.readUInt16LE(pe + 6), os = buf.readUInt16LE(pe + 20);
  const base = buf.readUInt32LE(pe + 24 + 28), size = buf.readUInt32LE(pe + 24 + 56);
  const secs: Sec[] = [];
  let o = pe + 24 + os;
  for (let i = 0; i < ns; i++, o += 40)
    secs.push({ name: buf.toString('latin1', o, o + 8).replace(/\0/g, ''), rva: buf.readUInt32LE(o + 12), size: buf.readUInt32LE(o + 8), exec: (buf.readUInt32LE(o + 36) & 0x20000000) !== 0 });
  return { base, size, secs };
}
const hex = (a: number) => '0x' + a.toString(16).toUpperCase().padStart(8, '0');
const trim = (s: string, n = 160) => { s = s.replace(/\s+/g, ' ').trim(); return s.length > n ? s.slice(0, n - 1) + '…' : s; };
const isMask = (h: string) => /^(?:00|FF)+$/i.test(h.padStart(8, '0')) || /^(.)\1{7}$/.test(h);

// Blank strings and comments; returns code part and comment part of a line (block-comment state carried in st).
function split(line: string, st: { blk: boolean }) {
  let code = '', com = '', i = 0;
  while (i < line.length) {
    if (st.blk) { const e = line.indexOf('*/', i); if (e < 0) { com += line.slice(i); i = line.length; } else { com += line.slice(i, e); st.blk = false; i = e + 2; } continue; }
    const c = line[i], d = line[i + 1];
    if (c === '/' && d === '/') { com += line.slice(i + 2); break; }
    if (c === '/' && d === '*') { st.blk = true; i += 2; continue; }
    if (c === '"' || c === "'") {
      let j = i + 1; while (j < line.length && line[j] !== c) j += line[j] === '\\' ? 2 : 1;
      code += c + ' '.repeat(Math.max(0, j - i - 1)) + c; i = j + 1; continue;
    }
    code += c; i++;
  }
  return { code, com };
}

export function scanText(text: string, file: string, img: { base: number; size: number; secs: Sec[] }): Hit[] {
  const out: Hit[] = [];
  const lines = text.split(/\r?\n/);
  const isCfg = /\.(toml|ini|json)$/i.test(file);
  const st = { blk: false };
  type Scope = { name: string; kind: 'fn' | 'class'; depth: number };
  const scopes: Scope[] = [];
  let depth = 0, pending: Scope | null = null, section = '', lastDecl = '', declDepth = 0;
  const comLines: string[] = []; // trailing comment-only lines above, newest last
  const inRange = (a: number) => a >= img.base + 0x1000 && a < img.base + img.size;
  const secOf = (a: number) => img.secs.find(s => a >= img.base + s.rva && a < img.base + s.rva + Math.max(s.size, 1));
  for (let n = 0; n < lines.length; n++) {
    const raw = lines[n];
    let { code, com } = split(raw, st);
    if (isCfg && !/\.json$/i.test(file)) { const i = raw.search(/[#;]/); code = i >= 0 ? raw.slice(0, i) : raw; com = i >= 0 ? raw.slice(i + 1) : ''; }
    const t = code.trim();
    if (isCfg) { const m = /^\s*\[([^\]]+)\]\s*$/.exec(raw); if (m) section = m[1].trim(); }
    else {
      const fnScope = scopes.some(s => s.kind === 'fn');
      let m: RegExpExecArray | null;
      if (pending && t.startsWith('{')) { pending.depth = depth; scopes.push(pending); pending = null; }
      else if (t && !t.startsWith('{')) pending = null;
      if (!fnScope && t && !CTRL.test(t) && !t.includes(';')) {
        if ((m = /\b(?:class|struct|namespace)\s+(\w+)[^;{]*$/.exec(t)) && !/\benum\b/.test(t)) {
          const s: Scope = { name: m[1], kind: 'class', depth };
          if (t.endsWith('{')) scopes.push(s); else pending = s;
        } else if ((m = /([~A-Za-z_][\w:]*)\s*\((?:[^()]|\([^()]*\))*\)\s*(?:const|noexcept|override|final|->[\w:<>\s*&]+)?\s*(\{|\)|)$/.exec(t)) && (t.endsWith('{') || t.endsWith(')'))) {
          const s: Scope = { name: m[1], kind: 'fn', depth };
          if (t.endsWith('{')) scopes.push(s); else pending = s;
        }
      }
      if (!scopes.some(s => s.kind === 'fn') && (m = /^(?:[\w:<>*&,\s]+?)\s+(\w+)\s*(?:\[[^\]]*\])*\s*(?:=|\{)/.exec(t)) && !CTRL.test(t) && !/\)\s*\{?$/.test(t)) { lastDecl = m[1]; declDepth = depth; }
    }
    // hits on this line
    const kindCtx = (t + ' ' + com).slice(0, 400);
    const comment = () => {
      if (com.trim()) return trim(com);
      for (let k = comLines.length - 1, c = 0; k >= 0 && c < 3; k--, c++) if (comLines[k]) return trim(comLines[k]);
      return '';
    };
    const sec = () => {
      if (isCfg) return section || '(file)';
      const fn = [...scopes].reverse().find(s => s.kind === 'fn'); if (fn) return fn.name;
      return lastDecl || [...scopes].reverse().find(s => s.kind === 'class')?.name || '(file)';
    };
    const mk = (a: number, form: string, ctx: 'code' | 'comment'): Hit => {
      const s = secOf(a);
      let kind = 'reference';
      if (/Hook|Detour|Intercept|Trampoline|Install\w*\(|MH_CreateHook|\bjmp\b/i.test(t)) kind = 'hook';
      else if (/Patch|Write\w*\(|Nop|memcpy|WriteBytes|expected|\bbytes\b/i.test(t) || /^patches\./i.test(section)) kind = 'byte patch';
      else if (/CallsTarget|\bCall\w*\(|\bcall\b|E8/i.test(t)) kind = 'call target';
      else if (s && !s.exec) kind = 'data';
      else if (ctx === 'comment' && /\b(call|calls|caller)\b/i.test(com)) kind = 'call target';
      else if (/\bdata\b|\bglobal\b|\btable\b|\bslot\b|\bflag\b/i.test(com) && s && !s.exec) kind = 'data';
      const lab = ctx === 'code' ? /"([A-Za-z_][\w. :-]{1,60})"\s*,\s*0x/.exec(raw) : null;
      if (lab && kind === 'reference' && s?.exec) kind = 'call target'; // named function address table entry
      const h: Hit = { address: a, file, line: n + 1, section: sec(), kind, comment: comment(), ctx, form };
      if (lab) h.label = lab[1];
      return h;
    };
    const seen = new Set<number>();
    const scanRegion = (s: string, ctx: 'code' | 'comment') => {
      let m: RegExpExecArray | null;
      RVA.lastIndex = 0;
      while ((m = RVA.exec(s))) { const a = img.base + parseInt(m[1], 16); if (parseInt(m[1], 16) >= 0x1000 && inRange(a) && !seen.has(a)) { seen.add(a); out.push(mk(a, 'base+rva', ctx)); } }
      LIT.lastIndex = 0;
      while ((m = LIT.exec(s))) {
        if (isMask(m[1])) continue;
        // the digits of a base+rva form were handled above
        if (/(?:base\w*|imagebase\w*)\s*\+\s*$/i.test(s.slice(0, m.index))) continue;
        const a = parseInt(m[1], 16); if (inRange(a) && !seen.has(a)) { seen.add(a); out.push(mk(a, 'literal', ctx)); }
      }
    };
    const dyn = DYN.exec(t) || (isCfg ? null : null);
    if (dyn) {
      const arg = (dyn[2].split(',').pop() ?? '').replace(/[)\s;]+$/, '').trim();
      out.push({ address: null, file, line: n + 1, section: sec(), kind: 'dynamic', comment: comment(), ctx: 'code', form: 'scan', pattern: trim(dyn[1] + (arg ? ' ' + arg : ''), 80) });
    } else if (isCfg) { const m = DYN_KEY.exec(raw); if (m) out.push({ address: null, file, line: n + 1, section: sec(), kind: 'dynamic', comment: comment(), ctx: 'code', form: 'scan', pattern: trim(raw.split(/[=:]/)[0].replace(/["\s]/g, ''), 80) }); }
    scanRegion(isCfg ? raw.replace(/\/\/.*$|#.*$|;.*$/, '') : t, 'code');
    if (com) scanRegion(com, 'comment');
    // bookkeeping: braces, comment history
    if (!isCfg) {
      for (const ch of code) {
        if (ch === '{') depth++;
        else if (ch === '}') { depth--; while (scopes.length && scopes[scopes.length - 1].depth >= depth) scopes.pop(); }
      }
      if (t.endsWith(';') && depth <= declDepth) lastDecl = '';
    }
    if (!t && com.trim()) comLines.push(com); else if (t || !com.trim()) { if (t) comLines.length = 0; }
  }
  return out;
}

function walk(dir: string, root: string, acc: string[] = []) {
  for (const e of readdirSync(dir, { withFileTypes: true })) {
    if (e.isDirectory()) { if (!SKIP_DIR.test(e.name)) walk(join(dir, e.name), root, acc); }
    else if (EXTS.test(e.name) && !/atlas/i.test(e.name)) acc.push(join(dir, e.name));
  }
  return acc.sort();
}
function scanTree(dir: string, img: any): Hit[] {
  const hits: Hit[] = [];
  for (const f of walk(dir, dir)) {
    let txt: string; try { if (statSync(f).size > 6e6) continue; txt = readFileSync(f, 'utf8'); } catch { continue; }
    hits.push(...scanText(txt, relative(dir, f).replace(/\\/g, '/'), img));
  }
  return hits;
}

function loadFunctions(path: string) {
  const fn: { s: number; e: number; name: string }[] = [];
  for (const l of readFileSync(path, 'utf8').split(/\r?\n/).slice(1)) { const p = l.split(','); if (p.length >= 3) fn.push({ s: parseInt(p[0], 16), e: parseInt(p[1], 16), name: p.slice(2).join(',') }); }
  return fn.sort((a, b) => a.s - b.s);
}
function findFn(fn: { s: number; e: number; name: string }[], a: number) {
  let lo = 0, hi = fn.length - 1, r = -1;
  while (lo <= hi) { const m = (lo + hi) >> 1; if (fn[m].s <= a) { r = m; lo = m + 1; } else hi = m - 1; }
  return r >= 0 && a <= fn[r].e ? fn[r] : null;
}
function loadNames(files: string[]) {
  const map = new Map<number, { name: string; status: string }>();
  for (const f of files) {
    if (!existsSync(f)) continue;
    for (const l of readFileSync(f, 'utf8').split(/\r?\n/)) {
      const m = /^(0x[0-9A-Fa-f]+),([^,]*),([^,]*),(.*)$/.exec(l); if (!m) continue;
      const a = parseInt(m[1], 16); if (map.has(a)) continue;
      map.set(a, { name: m[2], status: /unverified|placeholder/i.test(m[4]) ? 'unverified/placeholder' : /\[verified/i.test(m[4]) ? 'verified' : 'named' });
    }
  }
  return map;
}

function selfCheck() {
  const img = { base: 0x400000, size: 0xe5b000, secs: [{ name: '.text', rva: 0x1000, size: 0xb94351, exec: true }, { name: '.data', rva: 0xd47000, size: 0xee384, exec: false }] };
  let bad = 0; const ok = (c: boolean, m: string) => { if (!c) { bad++; console.error('FAIL ' + m); } };
  const c1 = scanText(`namespace ns {\nint Foo::Bar(int x)\n{\n  // the walker\n  Hook(0x006151D0, &Det); // trampoline here\n  uintptr_t m = 0x00FF00FF; int z = 0x1234;\n  MemPatch::ScanPattern(base, size, kPat);\n}\n}\n`, 'a.cpp', img);
  const a = c1.filter(h => h.address !== null);
  ok(a.length === 1 && a[0].address === 0x6151d0, 'literal only, mask/short skipped: ' + a.length);
  ok(a[0].section === 'Foo::Bar' && a[0].kind === 'hook' && a[0].comment === 'trampoline here' && a[0].line === 5, 'section/kind/comment ' + JSON.stringify(a[0]));
  const d = c1.filter(h => h.kind === 'dynamic');
  ok(d.length === 1 && d[0].address === null && d[0].pattern === 'ScanPattern kPat', 'dynamic ' + JSON.stringify(d));
  const c2 = scanText(`[patches.Foo]\naddress = 0x004A8AE1\nsig = "8B 4E"\n[other]\nx = 0x01147100 # a global\n`, 'c.toml', img);
  ok(c2[0].section === 'patches.Foo' && c2[0].kind === 'byte patch', 'toml section ' + JSON.stringify(c2[0]));
  ok(c2.some(h => h.kind === 'dynamic' && h.section === 'patches.Foo'), 'toml sig dynamic');
  const c3 = c2.find(h => h.section === 'other')!;
  ok(c3.kind === 'data' && c3.comment === 'a global', 'data section ' + JSON.stringify(c3));
  const c4 = scanText(`constexpr G kG{{0x011CB864}, 1};\nuintptr_t p = ImageBase + 0x2F5A0; // rva form\nvoid f();\nstatic const T t[] = {\n  {"CellGather", 0x006B5AF0},\n};\n`, 'g.cpp', img);
  ok(c4.some(h => h.address === 0x11cb864 && h.section === 'kG'), 'file-level decl ' + JSON.stringify(c4[0]));
  ok(c4.some(h => h.address === 0x42f5a0 && h.form === 'base+rva'), 'rva form');
  ok(c4.some(h => h.label === 'CellGather' && h.section === 't'), 'table label');
  ok(c4.filter(h => h.address === 0x42f5a0).length === 1, 'no double count rva');
  ok(scanText(`/* 0x006151D0\n 0x006151D8 */ int x;\n`, 'b.h', img).every(h => h.ctx === 'comment') , 'block comment ctx');
  ok(findFn([{ s: 0x401000, e: 0x40103e, name: 'a' }, { s: 0x401040, e: 0x401050, name: 'b' }], 0x401045)?.name === 'b' && !findFn([{ s: 0x401000, e: 0x40103e, name: 'a' }], 0x40103f), 'fn lookup');
  if (bad) process.exit(1);
  console.log('self-check ok');
}

function main() {
  const argv = process.argv.slice(2);
  if (argv.includes('--self-check')) return selfCheck();
  const arg = (k: string, d?: string) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : d; };
  const repo = resolve(dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1')), '..');
  const common = execFileSync('git', ['-C', repo, 'rev-parse', '--git-common-dir'], { windowsHide: true }).toString().trim();
  const mainRepo = resolve(repo, common, '..');
  const gc = existsSync(join(repo, 'game-copy')) ? join(repo, 'game-copy') : join(mainRepo, 'game-copy');
  const apex = arg('--apex'); if (!apex) { console.error('--apex <path> required'); process.exit(2); }
  const exe = arg('--exe', join(gc, 'bin', 'TS3W.exe'))!;
  const img = parsePE(readFileSync(exe));
  let fpath = arg('--functions', join(gc, 'analysis', 'functions.csv'))!;
  if (argv.includes('--ghidra')) {
    fpath = join(process.env.TEMP ?? '/tmp', 'apex-map-functions.csv');
    execFileSync('bash', [join(mainRepo, 'tools/ghidra/run-headless.sh'), 'ExportFunctions.java', fpath], { windowsHide: true, stdio: 'inherit', timeout: 1800000 });
  }
  if (!existsSync(fpath)) { console.error('no function list: ' + fpath + ' (use --ghidra)'); process.exit(2); }
  const fns = loadFunctions(fpath);
  const sym = join(repo, 'tools/ghidra/symbols');
  const names = loadNames([join(sym, 'ts3w-1.67.symbols.csv'), join(sym, 'ts3w-1.67.mainthread.csv')]);
  const native = arg('--native', join(repo, 'native'))!;
  const out = resolve(arg('--out', join(repo, 'docs/data/apex-address-map'))!);
  let commit = ''; try { commit = execFileSync('git', ['-C', apex, 'rev-parse', '--short', 'HEAD'], { windowsHide: true }).toString().trim(); } catch { /* not a git checkout */ }

  const enrich = (h: Hit) => {
    const f = h.address === null ? null : findFn(fns, h.address);
    const nm = f ? names.get(f.s) : undefined;
    return {
      address: h.address === null ? null : hex(h.address), function_start: f ? hex(f.s) : null, function_name: f ? f.name : null,
      our_name: nm ? nm.name : null, our_name_status: f ? (nm ? nm.status : 'none') : null,
      apex_file: h.file, apex_line: h.line, apex_section: h.section, kind: h.kind, comment: h.comment,
      context: h.ctx, form: h.form, ...(h.label ? { label: h.label } : {}), ...(h.pattern ? { pattern: h.pattern } : {}),
      source: 'apex', status: h.address === null ? 'dynamic' : 'verified-by-apex-source',
    };
  };
  const apexHits = scanTree(apex, img);
  const rows = apexHits.map(enrich).sort((a, b) => (a.address ?? '~').localeCompare(b.address ?? '~') || a.apex_file.localeCompare(b.apex_file) || a.apex_line - b.apex_line);
  mkdirSync(dirname(out), { recursive: true });
  writeFileSync(out + '.json', JSON.stringify({ apex_commit: commit, exe_functions_total: fns.length, rows }, null, 1) + '\n');

  // overlap with ts3native
  const ours = scanTree(native, img).filter(h => h.address !== null);
  const byAddr = new Map<number, Hit[]>(), byFn = new Map<number, Hit[]>();
  for (const h of ours) { (byAddr.get(h.address!) ?? byAddr.set(h.address!, []).get(h.address!)!).push(h); const f = findFn(fns, h.address!); if (f) (byFn.get(f.s) ?? byFn.set(f.s, []).get(f.s)!).push(h); }
  const ref = (h: Hit) => `${h.file}:${h.line}`;
  const exact: any[] = [], fnOv = new Map<number, { apex: Set<string>; ours: Set<string>; addrs: Set<string> }>();
  const apexAddr = apexHits.filter(h => h.address !== null);
  for (const h of apexAddr) {
    const o = byAddr.get(h.address!);
    if (o) exact.push({ address: hex(h.address!), apex: `${h.file}:${h.line}`, apex_kind: h.kind, apex_context: h.ctx, ours: o.map(ref).slice(0, 8), our_kinds: [...new Set(o.map(x => x.kind))], our_context: [...new Set(o.map(x => x.ctx))] });
    const f = findFn(fns, h.address!);
    if (f && byFn.has(f.s)) {
      const e = fnOv.get(f.s) ?? fnOv.set(f.s, { apex: new Set(), ours: new Set(), addrs: new Set() }).get(f.s)!;
      e.apex.add(`${h.file}:${h.line}`); e.addrs.add(hex(h.address!));
      for (const x of byFn.get(f.s)!.slice(0, 6)) e.ours.add(ref(x));
    }
  }
  const fnRows = [...fnOv.entries()].sort((a, b) => a[0] - b[0]).map(([s, e]) => ({ function_start: hex(s), function_name: findFn(fns, s)!.name, our_name: names.get(s)?.name ?? null, apex_addresses: [...e.addrs].sort(), apex: [...e.apex].slice(0, 8), ours: [...e.ours].slice(0, 8) }));
  writeFileSync(out + '-overlap.json', JSON.stringify({ exact, same_function: fnRows }, null, 1) + '\n');

  // summary
  const cnt = (xs: string[]) => { const m = new Map<string, number>(); for (const x of xs) m.set(x, (m.get(x) ?? 0) + 1); return [...m.entries()].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0])); };
  const addrRows = rows.filter(r => r.address);
  const uniq = new Set(addrRows.map(r => r.address));
  const uniqFn = new Set(addrRows.map(r => r.function_start).filter(Boolean));
  const dynRows = rows.filter(r => !r.address);
  const code = addrRows.filter(r => r.context === 'code');
  const tbl = (xs: [string, number][]) => xs.map(([k, v]) => `| ${k} | ${v} |`).join('\n');
  const exactCode = exact.filter(e => e.apex_context === 'code' && e.our_context.includes('code'));
  const md = `# Apex Radiance address map (TS3W.exe 1.67)

Generated by \`node tools/apex-address-map.ts --apex <Apex checkout>\` (deterministic, no AI per address). Apex commit: \`${commit || 'unknown'}\`. Rows: \`docs/data/apex-address-map.json\`; overlaps: \`docs/data/apex-address-map-overlap.json\`.
Exe range: base ${hex(img.base)}, size ${hex(img.size)} (${exe.split(/[\\/]/).slice(-2).join('/')}). Status \`verified-by-apex-source\` = Apex source names the address (still our inference about what it means until docs/51 confirms); \`dynamic\` = found by pattern scan, no fixed address. Rows from comments are marked \`context: comment\` (documentation, not a touch).

## Counts
- Exe functions in Ghidra list: **${fns.length}**
- Address rows: **${addrRows.length}** (code context ${code.length}, comment context ${addrRows.length - code.length}); unique addresses **${uniq.size}**; unique containing functions **${uniqFn.size}**
- Addresses outside any Ghidra function (data or unanalysed): ${addrRows.filter(r => !r.function_start).length} rows
- Dynamic (scan) sites: **${dynRows.length}**

| Kind | Rows |
|---|---|
${tbl(cnt(rows.map(r => r.kind)))}

Our name status of the containing function: ${cnt(addrRows.filter(r => r.function_start).map(r => r.our_name_status!)).map(([k, v]) => `${k} ${v}`).join(', ')}.

## Top Apex sections (function, class or [patches.*] section)
| Section | Rows |
|---|---|
${tbl(cnt(addrRows.map(r => r.apex_file.split('/').slice(-1)[0] + ' :: ' + r.apex_section)).slice(0, 25))}

## Dynamic sites (address resolved at runtime)
${dynRows.length ? dynRows.map(r => `- ${r.apex_file}:${r.apex_line} \`${r.apex_section}\` ${r.pattern}`).join('\n') : 'none'}

## Overlap with our ts3native (scanned: ${relative(repo, native).replace(/\\/g, '/')}/, same literal rules)
- Exact same address in both: **${exact.length}** Apex hits (${new Set(exact.map(e => e.address)).size} unique addresses); both sides code context: ${exactCode.length}
- Same containing function (not necessarily same address): **${fnRows.length}** functions
- Our side counts every in-range hex literal, so some overlaps are mentions, not hooks; check \`our_kinds\` and \`our_context\` in the overlap JSON.

### Exact overlaps, both sides code (first 40)
| Address | Apex | Apex kind | Ours (file:line) | Our kinds |
|---|---|---|---|---|
${exactCode.slice(0, 40).map(e => `| ${e.address} | ${e.apex} | ${e.apex_kind} | ${e.ours.slice(0, 3).join(', ')} | ${e.our_kinds.join('/')} |`).join('\n')}

### Same-function overlaps (first 40, full list in the JSON)
| Function | Our name | Apex | Ours |
|---|---|---|---|
${fnRows.slice(0, 40).map(r => `| ${r.function_start} ${r.function_name} | ${r.our_name ?? ''} | ${r.apex.slice(0, 2).join(', ')} | ${r.ours.slice(0, 2).join(', ')} |`).join('\n')}

## Merging into probe-out/local-re/context-map.json
Key by \`address\` (8 digit upper-case hex, \`0x%08X\`; same form as \`function_start\`). For each apex row add to that address entry an \`apex\` array item \`{file, line, section, kind, comment, status}\`; rows with \`function_start\` also attach to the function entry. \`dynamic\` rows have no address: keep them in a separate \`apex_dynamic\` list. Do not overwrite our names or notes; \`our_name_status\` is copied from \`tools/ghidra/symbols/ts3w-1.67.*.csv\` (placeholder/unverified flags kept).
`;
  writeFileSync(out + '.md', md);
  console.log(JSON.stringify({ rows: rows.length, addresses: uniq.size, kinds: cnt(rows.map(r => r.kind)), dynamic: dynRows.length, exact_overlap: exact.length, exact_both_code: exactCode.length, fn_overlap: fnRows.length, exe_functions: fns.length }));
}
main();
