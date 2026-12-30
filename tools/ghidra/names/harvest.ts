// Automatic, evidence-based function names for TS3W.exe (Steam 1.67). docs/handoff/fn-names-auto-1224.md has the evidence kinds.
//   node tools/ghidra/names/harvest.ts <TS3W.exe> <facts.tsv from NameFacts.java> <import.csv for ImportSymbols.java, keep it local>
//   node tools/ghidra/names/harvest.ts --check        committed CSV against the verified symbol file (no exe needed)
// Writes tools/ghidra/symbols/ts3w-1.67.auto-names.csv and ts3w-1.67.auto-conflicts.csv. Rows of ts3w-1.67.symbols.csv always win.
import fs from "node:fs";
import path from "node:path";
import { createHash } from "node:crypto";

const SYM = path.join(import.meta.dirname, "..", "symbols"), OUT = path.join(SYM, "ts3w-1.67.auto-names.csv"), CONF = path.join(SYM, "ts3w-1.67.auto-conflicts.csv");
const hx = (v: number) => "0x" + v.toString(16).toUpperCase().padStart(8, "0"), a8 = (v: number) => hx(v).slice(2);
const q = (s: string) => (/[",]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s);
const known = new Map<number, string>(), knownVt = new Map<number, string>();
for (const l of fs.readFileSync(path.join(SYM, "ts3w-1.67.symbols.csv"), "utf8").split("\n")) {
    const m = /^(0x\w+),([^,]+),(\w+)/.exec(l);
    if (!m) continue;
    if (m[3] === "function" || m[3] === "icall") known.set(+m[1], m[2]);
    else if (m[3] === "data" && m[2].startsWith("vt_")) knownVt.set(+m[1], m[2].slice(3));
}
// mutant: ["bad shape accepted","!m || known.has","false && !m || known.has"]
// mutant: ["symbol row overridden","known.has(+m[1]) || ",""]
// mutant: ["duplicate name accepted"," || names.has(m[2])",""]
// mutant: ["duplicate address accepted"," || names.has(m[1])",""]
function checkRows(rows: string[], known: Map<number, string>): number {
    const names = new Set<string>();
    for (const r of rows) {
        const m = /^(0x[0-9A-F]{8}),([\w:~]+),([a-z0-9-]+),(.*),(verified|inferred)$/.exec(r);
        if (!m || known.has(+m[1]) || names.has(m[2]) || names.has(m[1])) throw new Error("bad row: " + r);
        names.add(m[1]).add(m[2]);
    }
    return rows.length;
}
if (process.argv[2] === "--check") {
    const ok = "0x00401000,A::b,tag,note,inferred", taken = new Map([[0x402000, "x"]]);
    if (checkRows([ok], taken) !== 1) throw new Error("good row refused");
    for (const bad of [["junk"], ["0x00402004,C,tag,n,maybe"], ["0x00402000,C,tag,n,verified"], [ok, "0x00401004,A::b,tag,n,verified"], [ok, "0x00401000,C,tag,n,verified"]]) {
        let threw = false;
        try { checkRows(bad, taken); } catch (e) { threw = (e as Error).message.startsWith("bad row: "); } // a crash is not a refusal
        if (!threw) throw new Error("bad rows accepted: " + bad.join(" / "));
    }
    console.log(`PASS ${checkRows(fs.readFileSync(OUT, "utf8").trim().split(/\r?\n/).slice(1), known)} rows`);
    process.exit(0);
}

const b = fs.readFileSync(process.argv[2]), BASE = 0x400000, T0 = 0x401000, T1 = 0xf94971, D0 = 0xf95000, D1 = 0x11b0000; // raw offset = rva in this exe
if (createHash("sha256").update(b).digest("hex") !== "10b2423e2368e161774462b0ef1960231ad0af298d564a7bb6a6e78c5e880609") throw new Error("not the Steam 1.67 TS3W.exe");
const u = (va: number) => b.readUInt32LE(va - BASE), isT = (v: number) => v >= T0 && v < T1, isD = (v: number) => v >= D0 && v < D1;
const str = (va: number): string | null => {
    if (!isD(va)) return null;
    let e = va - BASE;
    while (b[e] >= 0x20 && b[e] < 0x7f) e++;
    return b[e] === 0 && e - (va - BASE) >= 3 ? b.toString("latin1", va - BASE, e) : null;
};
const san = (s: string) => s.replace(/\W+/g, "_").replace(/^_+|_+$/g, "");

type Ev = { k: string; at: number; r: string; d: number; v: number };
type Fn = { s: number; e: number; name: string; src: string; thunk: string; ev: Ev[] };
const fns = new Map<number, Fn>(), refd = new Set<number>();
let cur: Fn | undefined;
for (const l of fs.readFileSync(process.argv[3], "utf8").split("\n")) {
    const p = l.trim().split("\t"), H = (s: string) => parseInt(s, 16);
    if (p[0] === "F") { cur = { s: H(p[1]), e: H(p[2]), name: p[3], src: p[4], thunk: p[5], ev: [] }; fns.set(cur.s, cur); }
    else if (p.length > 1 && cur) {
        const k = p[0], ev: Ev = { k, at: H(p[1]), r: "", d: 0, v: 0 };
        if ("smvet".includes(k)) ev.r = p[2];
        if (k === "s" || k === "v") ev.d = H(p[3]);
        if (k === "e") ev.d = p[3] === "-" ? 0 : H(p[3]);
        if ("psmcji".includes(k)) ev.v = H(p[p.length - 1]);
        if ("psm".includes(k)) refd.add(ev.v);
        cur.ev.push(ev);
    }
}
const entries = [...fns.keys()].sort((x, y) => x - y);
const owner = (va: number) => { let lo = 0, hi = entries.length - 1; while (lo < hi) { const m = (lo + hi + 1) >> 1; if (entries[m] <= va) lo = m; else hi = m - 1; } const f = fns.get(entries[lo])!; return va <= f.e && va >= f.s ? f : undefined; };
const entryOk = (v: number) => isT(v) && (fns.has(v) || (!owner(v) && [0xcc, 0xc3, 0x90, 0x00].includes(b[v - BASE - 1])));

// candidates: first add with the lowest rank wins; known rows only go to the conflict list
type Row = { name: string; kind: string; detail: string; conf: string; rank: number };
const best = new Map<number, Row>();
const add = (rank: number, va: number, name: string, kind: string, detail: string, conf: "verified" | "inferred") => {
    if (!entryOk(va)) return;
    const o = best.get(va);
    if (!o || rank < o.rank) best.set(va, { name, kind, detail: detail.replace(/\s+/g, " ").slice(0, 90), conf, rank });
};

// --- imports
const imp = new Map<number, string>(), pe = u(BASE + 0x3c), idir = BASE + u(BASE + pe + 24 + 96 + 8);
for (let d = idir; u(d + 12); d += 20) {
    const cz = (r: number) => { let e = r; while (b[e]) e++; return b.toString("latin1", r, e); };
    const dll = cz(u(d + 12)).replace(/\.dll$/i, "").toUpperCase();
    for (let i = 0, t = BASE + (u(d) || u(d + 16)); u(t + 4 * i); i++) { const e = u(t + 4 * i); imp.set(BASE + u(d + 16) + 4 * i, e & 0x80000000 ? `${dll}_ord${e & 0xffff}` : cz(e + 2)); }
}
const flow = (f: Fn) => f.ev.filter((e) => "cjiv".includes(e.k));

// --- Mono tables: jit icalls (fn, name pushed to the register function), runtime icalls, ScriptCore bindings, corlib name / function arrays
const tables = new Map<number, Map<string, [string, string]>>(); // one body under several names is a folded stub: no name
const tbl = (fn: number, name: string, kind: string, detail: string) => (tables.get(fn) ?? tables.set(fn, new Map()).get(fn)!).set(name, [kind, detail]);
const REG: Record<number, string> = { 0xe82c70: "mono-jit-icall", 0xe82550: "mono-add-icall" };
for (const f of fns.values()) f.ev.forEach((e, i) => {
    if (e.k !== "c" || !REG[e.v]) return;
    let fn = 0, s = "";
    for (let j = i - 1; j >= 0 && !"civ".includes(f.ev[j].k); j--) { const v = f.ev[j].v; if ("pms".includes(f.ev[j].k)) { if (isT(v)) fn ||= v; else s ||= str(v) ?? ""; } }
    if (fn && s) tbl(fn, s.includes("::") ? "mono_icall_" + san(s) : san(s), REG[e.v], s);
});
for (let va = D0; va + 8 < D1; va += 4) {
    const s = isT(u(va)) ? str(u(va + 4)) : null;
    if (s && /^ScriptCore\.\w+::\w+$/.test(s)) tbl(u(va), "IC_" + s.split("::")[1], "ic-table", s);
}
for (const [f, m] of tables) if (m.size === 1) { const [n, [k, d]] = [...m][0]; add(1, f, n, k, d, "verified"); }
const MF = 0x10b5838, MN = 613; // icall functions; the method-name array of the same length ends one empty dword before it
const mUse = new Map<number, number>(); // one body behind several names is a folded stub
for (let i = 0; i < MN; i++) mUse.set(u(MF + 4 * i), (mUse.get(u(MF + 4 * i)) ?? 0) + 1);
for (let i = 0; i < MN; i++) { const s = str(u(MF - 4 - 4 * MN + 4 * i)); if (s && mUse.get(u(MF + 4 * i)) === 1) add(2, u(MF + 4 * i), "mono_corlib_" + san(s), "mono-corlib-table", `${s} [${i}]`, "verified"); }

// --- static initialisers (_initterm range) and their atexit callbacks
const inits: number[] = [];
for (const f of fns.values()) f.ev.forEach((e, i) => {
    let n = "";
    if (e.k === "i") n = imp.get(e.v) ?? ""; else if (e.k === "c") { const t = fns.get(e.v), x = t && flow(t); if (x?.length === 1 && x[0].k === "i") n = imp.get(x[0].v) ?? ""; }
    if (!/^_initterm(_e)?$/.test(n)) return;
    const [hi, lo] = f.ev.slice(0, i).reverse().filter((x) => x.k === "p" && isD(x.v)).map((x) => x.v).slice(0, 2).sort((x, y) => y - x);
    for (let va = lo; va < hi; va += 4) if (isT(u(va))) { inits.push(u(va)); add(6, u(va), "static_init_" + a8(u(va)), "crt-init-table", `${n} table ${hx(va)}`, "verified"); }
});
const ax = new Map<number, number>();
const exitFn = (f?: Fn) => { const o: [number, number][] = []; f?.ev.forEach((e, i) => { const p = f.ev[i - 1]; if ("cj".includes(e.k) && p?.k === "p" && isT(p.v)) o.push([e.v, p.v]); }); return o; };
for (const s of inits) for (const [c] of exitFn(fns.get(s))) ax.set(c, (ax.get(c) ?? 0) + 1);
const atexit = [...ax].sort((x, y) => y[1] - x[1])[0]?.[0];
for (const f of fns.values()) for (const [c, t] of exitFn(f)) if (c === atexit) add(6, t, "static_exit_" + a8(t), "atexit-callback", `registered by ${hx(f.s)}`, "verified");

// --- vtables: data that code stores into [this + n]
const vts = new Map<number, number[]>();
const vt = (va: number): number[] | undefined => {
    if (!isD(va) || va % 4 || !isT(u(va)) || !entryOk(u(va))) return;
    let s = vts.get(va);
    if (!s) { s = []; for (let p = va; isD(p) && (p === va || !refd.has(p)) && entryOk(u(p)); p += 4) s.push(u(p)); vts.set(va, s); }
    return s;
};
type Obj = { self: string; prim: number[]; sub: [number, number][]; calls: number[] };
const objs = new Map<number, Obj>();
for (const f of fns.values()) {
    const o: Obj = { self: "ECX", prim: [], sub: [], calls: [] }, regs = new Set(["ECX"]);
    let ecx = "this";
    for (const e of f.ev) {
        if (e.k === "t") { if (ecx === "this") { regs.add(e.r); if (o.self === "ECX") o.self = e.r; } }
        else if (e.k === "e") { ecx = regs.has(e.r) && e.r !== "ECX" && !e.d ? "this" : "other"; if (ecx !== "this") regs.delete("ECX"); else regs.add("ECX"); }
        else if ("civ".includes(e.k)) { if (e.k === "c" && ecx === "this") o.calls.push(e.v); regs.delete("ECX"); ecx = "gone"; }
        else if (e.k === "s" && regs.has(e.r) && vt(e.v)) { if (e.d === 0) o.prim.push(e.v); else if (e.d > 0 && e.d < 0x4000) o.sub.push([e.d, e.v]); }
        else if (e.k === "m") regs.delete(e.r);
    }
    objs.set(f.s, o);
}
const sddtor = (f?: Fn) => !!f && f.e - f.s < 0x90 && b.subarray(f.s - BASE, f.e - BASE + 3).includes(Buffer.from([0xf6, 0x44, 0x24, 0x08, 0x01])) && f.ev.some((e) => e.k === "r") && b[f.e - BASE - 2] === 0xc2;
const deleting = new Map<number, number>(); // body dtor -> deleting dtor
for (const f of fns.values()) if (sddtor(f)) { const c = objs.get(f.s)!.calls[0]; if (c && c !== f.s) deleting.set(c, f.s); }
const retThis = (f: Fn) => { if (objs.get(f.s)!.self === "EAX" && !f.ev.some((e) => "civ".includes(e.k))) return true; const r = ({ ESI: 0xc6, EDI: 0xc7, EBX: 0xc3, EBP: 0xc5, ECX: 0xc1 } as Record<string, number>)[objs.get(f.s)!.self]; const R = f.ev.filter((e) => e.k === "r").at(-1); return !!r && !!R && b.subarray(Math.max(f.s, R.at - 26) - BASE, R.at - BASE).includes(Buffer.from([0x8b, r])); };

// --- classes: allocation tag, then constructor call or vtable store on the new block
const ALLOC = new Set([0x4e3f90, 0x4e3fb0, 0x4e41f0, 0x504e70, 0x4e3db0]), TAG = /^[A-Z]\w+(\/[\w: <>,.[\]*]+)+$/;
const ctorTags = new Map<number, Map<string, string>>(), vtTags = new Map<number, Map<string, string>>(), tagsOf = new Map<number, string[]>();
const leafOf = (t: string) => san(t.split("/").at(-1)!.split("::").at(-1)!), above = new Map<string, Set<string>>();
for (const f of fns.values()) for (const e of f.ev) { const s = "psm".includes(e.k) ? str(e.v) : null; if (s && TAG.test(s)) (above.get(leafOf(s)) ?? above.set(leafOf(s), new Set()).get(leafOf(s))!).add(s); }
// a leaf that several tags share, a short one or one that starts like a method name only means something with its owner
const VAGUE = /^(Get|Set|Update|Load|Save|Init|Start|Stop|Create|Creating|Acquire|Run|Process|Read|Write|Add|Make|Request|Register|Clone|Copy|Build|Allocate|New|Temp|On|Is)([A-Z0-9]|$)|^\w{1,7}$/;
const className = (t: string) => { const p = t.split("/"), l = leafOf(t); return p.length > 1 && (above.get(l)!.size > 1 || VAGUE.test(l)) ? san(p.at(-2)!.split("::").at(-1)!) + "_" + l : l; };
const put = (m: Map<number, Map<string, string>>, k: number, tag: string) => { const c = className(tag); if (/^[A-Z]\w{2,}$/.test(c)) (m.get(k) ?? m.set(k, new Map()).get(k)!).set(c, tag); };
for (const f of fns.values()) {
    const tag = f.ev.map((e) => { const s = "psm".includes(e.k) ? str(e.v) : null; return s && TAG.test(s) ? s : null; });
    if (tag.some(Boolean)) tagsOf.set(f.s, [...new Set(tag.filter((x) => x !== null))]);
    f.ev.forEach((e, i) => {
        const t = tag[i - 1] ?? tag[i - 2];
        if (e.k !== "c" || !ALLOC.has(e.v) || !t) return;
        const n = f.ev.slice(i + 1, i + 14), call = n.findIndex((x) => "civ".includes(x.k)), after = n.slice(call + 1);
        const isStore = (x: Ev) => x.k === "s" && x.d === 0 && x.r !== "ESP" && !!vt(x.v);
        const st = (call < 0 ? n : n.slice(0, call)).filter(isStore);
        if (st.length) return put(vtTags, st.at(-1)!.v, t); // inlined constructor
        if (call < 1 || n[call].k !== "c" || n[call - 1].k !== "e" || n[call - 1].r !== "EAX" || n[call - 1].d) return;
        const nx = after.findIndex((x) => "civrj".includes(x.k)), late = after.slice(0, nx < 0 ? undefined : nx).filter(isStore);
        if (late.length) put(vtTags, late.at(-1)!.v, t); // the called constructor belongs to a base class
        else put(ctorTags, n[call].v, t);
    });
}
type Cls = { c: string; conf: "verified" | "inferred"; why: string };
const cls = new Map<number, Cls>();
let ambiguous = 0, bySuffix = 0;
// all classes seen for a vtable and all vtables seen for a class: only a one-to-one pair names the class.
// Several tags on one vtable: base class, folded vtable or a tag that names the purpose. Several vtables on one tag: the tag names the purpose.
const tagsOfVt = new Map<number, Map<string, string>>(), vtsOfTag = new Map<string, Set<number>>(), viaCtor = new Set<number>();
const pair = (v: number, m: Map<string, string>) => { for (const [c, t] of m) { (tagsOfVt.get(v) ?? tagsOfVt.set(v, new Map()).get(v)!).set(c, t); (vtsOfTag.get(c) ?? vtsOfTag.set(c, new Set()).get(c)!).add(v); } };
for (const [v, m] of vtTags) pair(v, m);
for (const [f, m] of ctorTags) { const v = objs.get(f)?.prim.at(-1); if (v) { pair(v, m); viaCtor.add(v); } }
// several tags that end in the same words (LightRig, SecondaryLightRig): the shared words are true for all of them
const shared = (cs: string[]) => { const w = cs.map((c) => c.split("_").at(-1)!.match(/[A-Z]+(?![a-z])|[A-Z][a-z0-9]*|[a-z0-9]+/g) ?? []); let n = 0; while (w.every((x) => x.length > n && x.at(-1 - n) === w[0].at(-1 - n))) n++; const s = n ? w[0].slice(-n).join("") : ""; return n > 1 || s.length > 9 ? s : ""; };
for (const [v, m] of tagsOfVt) {
    const [c, t] = [...m][0];
    if (m.size === 1 && vtsOfTag.get(c)!.size === 1) cls.set(v, { c, conf: viaCtor.has(v) ? "verified" : "inferred", why: "tag " + t });
    else if (m.size > 1 && shared([...m.keys()])) { bySuffix++; cls.set(v, { c: shared([...m.keys()]), conf: "inferred", why: `${m.size} tags end alike: ${[...m.values()].join(" ")}` }); }
    else ambiguous++;
}
for (const [f, m] of ctorTags) {
    const [c, t] = [...m][0], v = objs.get(f)?.prim.at(-1);
    if (m.size === 1 && (vtsOfTag.get(c)?.size ?? 1) === 1) add(2, f, c + "::ctor", "alloc-tag-ctor", "tag " + t, v && cls.has(v) ? "verified" : "inferred");
    else if (!v) ambiguous++;
}
for (const [va, c] of knownVt) if (vt(va) && !cls.has(va)) cls.set(va, { c: san(c), conf: "inferred", why: "vtable named in symbols.csv" });
const retStr = (va: number) => (b[va - BASE] === 0xb8 && b[va - BASE + 5] === 0xc3 ? str(u(va + 1)) : null);
const holders = new Map<number, [number, number][]>();
for (const [va, s] of vts) s.forEach((f, i) => (holders.get(f) ?? holders.set(f, []).get(f)!).push([va, i]));
for (const [f, h] of holders) { const s = retStr(f); if (s && /^[A-Z][a-z]\w{3,}$/.test(s) && h.length === 1 && !cls.has(h[0][0])) cls.set(h[0][0], { c: s, conf: "inferred", why: "slot returns its name " + s }); }

// --- parents: vtables written before the final one, in the same function or in the constructor it calls first
const parent = new Map<number, number>();
for (const f of fns.values()) {
    const o = objs.get(f.s)!;
    if (!o.prim.length || !retThis(f)) continue;
    const chain = [...new Set(o.prim)], c = o.calls.map((x) => objs.get(x)?.prim.at(-1)).find((x) => x);
    if (c && !chain.includes(c)) chain.unshift(c);
    for (let i = 1; i < chain.length; i++) if (!parent.has(chain[i])) parent.set(chain[i], chain[i - 1]);
}
const subOf = new Map<number, [number, number]>(); // vtable of a base or member at this + n
for (const o of objs.values()) if (o.prim.length) for (const [d, v] of o.sub) if (!parent.has(v) && !cls.has(v) && !subOf.has(v)) subOf.set(v, [o.prim.at(-1)!, d]);
const prims = new Set([...objs.values()].flatMap((o) => o.prim));
const label = (va: number): Cls & { sub: string } => {
    const s = !cls.has(va) && !prims.has(va) ? subOf.get(va) : undefined, c = cls.get(s ? s[0] : va);
    return { ...(c ?? { c: "vt_" + a8(s ? s[0] : va), conf: "verified" as const, why: "class name unknown" }), sub: s ? `sub${s[1].toString(16).toUpperCase()}_` : "" };
};
for (const [f, h] of holders) {
    const roots = new Set(h.map(([va, i]) => { for (let p = parent.get(va), n = 0; p && n < 20 && vts.get(p)?.[i] === f; p = parent.get(va), n++) va = p; return va + ":" + i; }));
    if (roots.size > 1) { add(9, f, "shared_vf_" + a8(f), "vtable-shared", `in ${h.length} vtables`, "verified"); continue; }
    const [va, i] = [...roots][0].split(":").map(Number), L = label(va), un = L.c.startsWith("vt_"), nn = String(i).padStart(2, "0");
    add(un ? 8 : 4, f, `${L.c}::${L.sub}vf_${nn}`, un ? "vtable-unnamed" : "vtable-slot", `vtable ${hx(va)} slot ${i}; ${L.why}`, L.conf);
    if (sddtor(fns.get(f)) && !L.sub) add(un ? 7 : 3, f, `${L.c}::deleting_dtor`, un ? "dtor-unnamed" : "dtor", `vtable ${hx(va)} slot ${i}; ${L.why}`, L.conf);
}
for (const f of fns.values()) {
    const o = objs.get(f.s)!;
    if (!o.prim.length || holders.has(f.s)) continue;
    const rt = retThis(f), late = !deleting.has(f.s) && !rt && f.ev.find((e) => e.k === "s" && e.v === o.prim[0])!.at - f.s < 0x18, isD = deleting.has(f.s) || late, v = isD ? o.prim[0] : o.prim.at(-1)!, L = label(v), un = L.c.startsWith("vt_");
    add(un ? 7 : 3, f.s, `${L.c}::${isD ? "dtor" : rt ? "ctor" : "writes_vtable"}`, (isD ? "dtor" : rt ? "ctor" : "vtable-write") + (un ? "-unnamed" : ""), `stores vtable ${hx(v)} at this+0; ${L.why}`, (isD || rt) && !late ? L.conf : "inferred");
}

// --- thunks, functions whose only call is an import, compiler runtime helpers, bodies that say what they do
const RT = /^(__alloca_probe\w*|__a?u?ll\w+|__onexit|___tmainCRTStartup|entry|__security_check_cookie|__SEH_\w+4|__get_sse2_info|__ArrayUnwind|__ValidateImageBase|__FindPESection|__IsNonwritableInCurrentImage|___security_init_cookie|___report_gsfailure)$/;
for (const f of fns.values()) {
    const x = flow(f), n = f.e - f.s + 1, o = f.s - BASE, g = (i: number) => b[o + i];
    if (f.src === "A" && RT.test(f.name)) add(1, f.s, "crt_" + san(f.name), "function-id", "Ghidra Function ID " + f.name, "verified");
    if (f.src === "D" && f.name.startsWith("crt_")) add(1, f.s, f.name, "function-id", "Ghidra Function ID", "verified"); // facts taken after an import
    if (x.length === 1 && x[0].k === "i" && imp.has(x[0].v)) {
        const nm = imp.get(x[0].v)!, pure = n === 6 && g(0) === 0xff;
        if (pure || n <= 64) add(pure ? 1 : 5, f.s, (pure ? "j_" : "calls_") + san(nm), pure ? "import-thunk" : "import-one-call", nm.slice(0, 80), "verified");
    }
    const s = retStr(f.s);
    if (s) add(5, f.s, "ret_str_" + san(s).slice(0, 48), "returns-string", s, "verified");
    const ret = (i: number) => g(i) === 0xc3 || (g(i) === 0xc2 && g(i + 2) === 0), body = (nm: string) => add(5.5, f.s, nm + "_" + a8(f.s), "trivial-body", nm, "verified"), H = (v: number) => v.toString(16).toUpperCase();
    if (ret(0)) body("ret_void");
    else if ((g(0) === 0x33 || g(0) === 0x32) && g(1) === 0xc0 && ret(2)) body("ret_0");
    else if (g(0) === 0xb0 && ret(2)) body("ret_" + g(1));
    else if (g(0) === 0xb8 && ret(5) && !s) body("ret_0x" + H(b.readUInt32LE(o + 1)));
    else if ([0x8b, 0x8a, 0x8d, 0xd9].includes(g(0)) && g(1) === 0x41 && ret(3)) body((g(0) === 0x8d ? "addr_of_field_" : "get_field_") + H(g(2)));
    else if ([0x8b, 0x8a, 0x8d].includes(g(0)) && g(1) === 0x81 && ret(6)) body((g(0) === 0x8d ? "addr_of_field_" : "get_field_") + H(b.readUInt32LE(o + 2)));
    else if (g(0) === 0xa1 && ret(5)) body("get_global_" + H(b.readUInt32LE(o + 1)));
    else if (b.readUInt32LE(o) === 0x0424448b && (g(4) === 0x89 || g(4) === 0x88) && g(5) === 0x41 && ret(7)) body("set_field_" + H(g(6)));
}

// --- context only: the function uses an allocation tag, names itself in a message, or passes its source file
const SRC = /([\w-]+)\.(cpp|c|h|inl)$/, SELF = /^(?:Error in |%s:? ?)?([a-z]\w*_\w+)\(\)|\bin ([a-z]\w*_\w+)\(\)$/;
const self = new Map<string, Set<number>>();
for (const f of fns.values()) {
    const ss = f.ev.filter((e) => "psm".includes(e.k)).map((e) => str(e.v)).filter((s) => s !== null);
    for (const s of ss) { const m = SELF.exec(s); if (m) { const n = m[1] ?? m[2]; (self.get(n) ?? self.set(n, new Set()).get(n)!).add(f.s); } }
    const src = [...new Set(ss.filter((s) => /^(\.|[a-z]:)/i.test(s) && SRC.test(s) && !/EASTL/.test(s)))];
    if (src.length === 1) { const m = SRC.exec(src[0].replace(/\\/g, "/"))!; add(6.5, f.s, `src_${san(m[1])}_${m[2]}::fn_${a8(f.s)}`, "source-path", m[0], "inferred"); }
}
for (const [n, s] of self) if (s.size === 1) add(2, [...s][0], san(n), "own-name-string", n + "()", "inferred");
for (const [f, t] of tagsOf) {
    const part = t.map((x) => x.split("/")).filter((x) => !(x.length === 2 && /^[a-z]/.test(x[1]))), c = new Set(part.map((x) => san(x[1].split("::").at(-1)!)));
    if (c.size === 1 && [...c][0].length > 2) add(6.7, f, `uses_${[...c][0]}_${a8(f)}`, "tag-context", "uses tag " + t[0], "inferred");
}
// jump thunks last: they take the name of their target
for (const f of fns.values()) {
    const x = flow(f);
    if (x.length !== 1 || x[0].k !== "j" || f.e - f.s > 12) continue;
    const t = known.get(x[0].v) ?? best.get(x[0].v)?.name;
    if (t && !/_[0-9A-F]{8}$/.test(t)) add(b[f.s - BASE] === 0xe9 ? 3.5 : 3.6, f.s, "thunk_" + t, "jump-thunk", "jumps to " + hx(x[0].v), best.get(x[0].v)?.conf === "inferred" ? "inferred" : "verified");
}

// --- output
const used = new Map<string, number>();
for (const [a, r] of best) if (!known.has(a)) used.set(r.name, (used.get(r.name) ?? 0) + 1);
const taken = new Set(known.values()), rows: string[] = [], imps = ["address,name,type,comment"], conf: string[] = [], kinds: Record<string, number> = {};
let created = 0;
for (const [a, r] of [...best].sort((x, y) => x[0] - y[0])) {
    if (known.has(a)) {
        const k = known.get(a)!, semantic = r.rank <= 4 && r.name.replace(/^mono_corlib_|^mono_icall_/, "") !== k;
        const lc = (s: string) => s.toLowerCase().replace(/[^a-z0-9]/g, ""), c = lc(r.name.split("::")[0].split("_").at(-1)!);
        // same: one name holds the other's class; slot: the body sits in that class's vtable, the known name says what it does; open: read by hand
        if (semantic && r.kind !== "jump-thunk") conf.push([hx(a), q(k), q(r.name), r.kind, q(r.detail), r.conf, lc(k).includes(c) || c.includes(lc(k.split("_")[0])) ? "same" : r.kind === "vtable-slot" ? "slot" : "open"].join(","));
        continue;
    }
    const n = used.get(r.name)! > 1 || taken.has(r.name) ? `${r.name}_${a8(a)}` : r.name;
    if (!fns.has(a)) created++;
    kinds[`${r.kind} ${r.conf}`] = (kinds[`${r.kind} ${r.conf}`] ?? 0) + 1;
    rows.push([hx(a), n, r.kind, q(r.detail), r.conf].join(","));
    imps.push([hx(a), n, "function", `"[${r.conf}: auto ${r.kind}] ${r.detail.replace(/"/g, "'")}"`].join(","));
}
fs.writeFileSync(OUT, "address,name,evidence,detail,confidence\n" + rows.join("\n") + "\n");
fs.writeFileSync(CONF, "address,existing,auto,evidence,detail,confidence,status\n" + conf.join("\n") + "\n");
fs.writeFileSync(process.argv[4], imps.join("\n") + "\n");
console.log(`functions ${fns.size} + ${created} new; known in symbols.csv ${known.size}; auto ${rows.length}; conflicts ${conf.length}; ambiguous classes ${ambiguous}, named by shared words ${bySuffix}; vtables ${vts.size}, with a class ${cls.size}; atexit ${hx(atexit ?? 0)}`);
for (const [k, v] of Object.entries(kinds).sort((x, y) => y[1] - x[1])) console.log(String(v).padStart(6), k);
