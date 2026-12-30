#!/usr/bin/env node
// Lists the TS3W.exe functions our native code uses, grades the evidence for each NAME, and measures call distance.
//
//   node tools/ghidra/names/anchors.ts --facts <game-copy>/ghidra-names-a/work/facts2.tsv   writes anchors.csv, ring1.csv, targets-<lane>.csv and context-<lane>.csv
//                                                                                           (reads <game-copy>/bin/TS3W.exe for the first 30)
//   node tools/ghidra/names/anchors.ts --score <lane csv> [address file]                    scores a lane's names on hidden addresses
//   node tools/ghidra/names/anchors.ts --self-check
//
// Reading guide for the columns:
//   uses       what the source text does with the address (hook, patch, call, unknown); `basis` names the rule that decided.
//              A write at a function entry counts as hook, a write inside a function as patch. Static text rules, no proof.
//   grade      confirmed    two independent kinds of evidence for the name (game data, body read, public source match)
//              single       one kind          address-only   only the address is proven, or the name is inferred
//              conflict     a naming lane reports another name with an open status, or two verified names share no word
//              registered   the game registers the function under this name (native-call table), body not checked
//              A registered name whose argument count or body was checked is confirmed.
//   our_label  the label in our own source. It is no evidence: it usually comes from our symbol file.
// facts2.tsv holds exe data and stays under game-copy/. Its format: header of NameFacts.java (branch fn-names-auto).
import assert from "node:assert";
import { execFileSync } from "node:child_process";
import { readFileSync, readdirSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const TEXT_LO = 0x401000, TEXT_HI = 0xf95000;
/** A function with this many distinct direct callers is no link in the distance search. */
const FAN_IN_CUTOFF = 100;
/** Library, CRT and allocator ranges (subsystem-map-1224.csv of lane B): no links either. */
const LIBRARY: [number, number][] = [[0x430400, 0x4462a2], [0x4df5a0, 0x4e8556], [0xf7ccdc, 0xf9093e]];
/** Sources whose names may not be committed (GPL or no licence). */
const LICENCE = /barrio|performance patch|TS3Patch|S3PP|S3SS|settings ?setter|mono ?patcher|mono ?modder|S3MM/i;
const BLANKED = "row cites a source whose names may not be committed; name left out";
const LANES: [string, string, string][] = [
    ["A", "auto", "auto-names"], ["B", "map", "routing"], ["C", "mono", "mono-names"], ["C", "mono", "mono-read"],
    ["D", "render", "render"], ["E", "lots", "lots"], ["F", "resource", "resource"]];

/** Lane A evidence that is a name table inside the exe. */
const GAME_TABLE = /^(mono-corlib-table|mono-jit-icall|mono-add-icall|ic-table)$/;

/** Main lane per subsystem of lane B's exe map; every other known subsystem goes to lane A. */
const SUBSYSTEM: Record<string, string> = { routing: "B", locomotion: "B", "Mono VM": "C", "memory/threads": "C", CRT: "C",
    renderer: "D", effects: "D", camera: "D", "world/lot": "E", objects: "E", "resource system": "F", "content install": "F", "script/config text": "F" };
const BATCH = 60;
/** One agent's share of the first batch. */
const FIRST = 30;
/** Runs of the native-call table without evidence of their own: only shared stubs, or a single row. */
const WEAK_RUNS = ["11", "19", "21"];
/** Same object, other action: such a pair of names is wrong although most words agree. */
const OPPOSITE = [["get", "set"], ["create", "destroy"], ["add", "remove"], ["start", "stop"], ["load", "save"], ["open", "close"], ["enable", "disable"], ["read", "write"], ["show", "hide"], ["push", "pop"]];

type Use = "hook" | "patch" | "call" | "data" | "unknown";
type Site = { addr: number; where: string; label: string; use: Use | "write"; basis: string; tainted: boolean };
type Name = { name: string; kinds: string[]; evidence: string; source: string };

const hex = (n: number) => "0x" + n.toString(16).toUpperCase().padStart(8, "0");
const csvCell = (s: string | number) => /[",\n]/.test(String(s)) ? `"${String(s).replace(/"/g, '""')}"` : String(s);
const parseCsv = (t: string) => t.trim().split(/\r?\n/).slice(1).map(l =>
    [...l.matchAll(/(?:^|,)(?:"((?:[^"]|"")*)"|([^,]*))/g)].map(m => (m[1] ?? m[2]).replace(/""/g, '"')));

/** Blanks comments, string contents and the code of other game builds; every offset stays the same. */
function strip(src: string): string {
    const blank = (s: string) => s.replace(/[^\n]/g, " ");
    const t = src.replace(/"(?:[^"\\\n]|\\.)*"|\/\/[^\n]*|\/\*[\s\S]*?\*\//g, m =>
        m[0] === '"' ? `"${blank(m.slice(1, -1))}"` : blank(m));
    const other: boolean[] = [];  // per open #if: true while inside a branch for another build
    return t.split("\n").map(l => {
        const d = l.match(/^\s*#\s*(ifdef|ifndef|if|elif|else|endif)\b(.*)/);
        if (d) {
            const forOther = (d[1] === "ifdef" && /\bTS3A_TABLE\b/.test(d[2])) || /(^|[^!])\bdefined\(TS3A_(TABLE|RETAIL)\)/.test(d[2]);
            if (d[1].startsWith("if")) other.push(forOther);
            else if (d[1] === "endif") other.pop();
            else other[other.length - 1] = d[1] === "elif" && forOther;
            return l;
        }
        return other.some(Boolean) ? blank(l) : l;
    }).join("\n");
}

const VALUE = String.raw`(?:TS3A\([^)]*\)|\w+(?:\[\w+\])?)`, STUB = String.raw`(?:\((?:const\s+)?void\s*\*\)|&)`;
/** What the code around offset `at` does with the value there. */
function useAt(t: string, at: number, len: number): [Use | "write", string] {
    const before = t.slice(Math.max(0, at - 400), at), after = t.slice(at + len, at + len + 160);
    const cast = before.match(/\(\s*(\w*Fn\w*|[^();]*\(\s*(?:__\w+\s*)?\*\s*\)\s*\([^()]*\))\s*\)\s*(?:\(\s*uintptr_t\s*\)\s*)?$/);
    if (cast) return ["call", "cast to function pointer"];
    if (/(^|\n|\{|;)\s*(__asm\s+)?(call|jmp)\s+(dword ptr\s*)?\[?$/.test(before)) return ["call", "inline asm"];
    // Names of the enclosing calls, innermost first, inside this statement only.
    let depth = 0, args = 0;
    for (let i = before.length - 1; i >= 0 && !(depth === 0 && /[;{}]/.test(before[i])); i--) {
        if (before[i] === ")") depth++;
        else if (before[i] === "," && !depth) args++;
        else if (before[i] === "(" && depth) depth--;
        else if (before[i] === "(") {
            const f = before.slice(0, i).match(/(\w+)\s*$/)?.[1] ?? "";
            if (/^VF[A-Z]$/.test(f)) return ["write", "value probe table row"];
            if (/^CL_T\d$/.test(f) && args === 0) return ["call", f];
            if (/Detour|Redirect|Retarget|Patch(?!ed)|CreateHook|^Write$|Poke|InstallAt|InstallDoor/.test(f)) return ["write", `${f}()`];
        }
    }
    // Table rows: {site, length, {bytes}...}, {site, length, {}, target...}, {site, target, stub}, {slot, function, "name"}.
    if (/\{\s*("\s*",\s*)?$/.test(before)) {
        if (/^\s*,\s*\d+\s*,\s*(-?\d+\s*,\s*)*\{\s*0x/.test(after) || /^\s*,\s*\{\s*0x/.test(after)) return ["write", "table row with original bytes"];
        if (/^\s*,\s*\d+\s*,\s*\{\s*\}\s*,/.test(after)) return ["write", "table row of a redirected call"];
        if (new RegExp(`^\\s*,\\s*${VALUE}\\s*,\\s*${STUB}`).test(after)) return ["write", "table row of a redirected call"];
    }
    if (/\{\s*TS3A\([^)]*\)\s*,\s*\d+\s*,\s*\{\s*\}\s*,\s*$/.test(before)) return ["call", "original target of a redirected call"];
    if (new RegExp(`\\{\\s*${VALUE}\\s*,\\s*$`).test(before) && new RegExp(`^\\s*,\\s*${STUB}`).test(after)) return ["call", "original target of a redirected call"];
    if (/\{\s*TS3A\(0x01[0-9A-F]{6}\)\s*,\s*$/i.test(before) && /^\s*,\s*"/.test(after)) return ["write", "table row of a redirected script call slot"];
    return ["unknown", ""];
}

export function scan(src: string, file: string): Site[] {
    const t = strip(src), lines = src.split("\n"), out: Site[] = [];
    const starts = [0];
    for (let i = 0; i < t.length; i++) if (t[i] === "\n") starts.push(i + 1);
    // The strongest use of an identifier in this file; follows one assignment to another variable.
    const flow = (id: string, from: number, to: number, hop: number): [Use | "write", string] => {
        let best: [Use | "write", string] = ["unknown", ""];
        for (const m of t.slice(from, to).matchAll(new RegExp(`(?<![\\w.])${id}(?:\\[[^\\]]*\\])?(?!\\w)`, "g"))) {
            const at = from + m.index;
            let u = useAt(t, at, m[0].length);
            if (u[0] === "unknown" && /\(\w*Fn\w*\)/.test(t.slice(Math.max(0, at - 60), at)) === false && hop) {
                const line = t.slice(t.lastIndexOf("\n", at) + 1, at);
                const local = line.match(/(\w+)\s*=\s*(?:\([^()]*\)\s*)*(?:\(\s*\w+\s*\?\s*(?:\w+\[\w+\]\s*:\s*)?)?$/)?.[1];
                const end = t.indexOf("\n}", at), stop = Math.min(end < 0 ? t.length : end, at + 1500);
                if (local && local !== id) u = !/^static\b/.test(line) ? flow(local, at + m[0].length, stop, 0) : local.length > 1 ? flow(local, 0, t.length, 0) : u;
            }
            if (u[0] === "write") return u;
            if (u[0] === "call") best = u;
        }
        return best;
    };
    for (const m of t.matchAll(/\bTS3A\(\s*(0x[0-9A-Fa-f]+)\s*\)|\bPCC_IN\(\s*(0x[0-9A-Fa-f]+)\s*,\s*(0x[0-9A-Fa-f]+)\s*\)|(?<!\w)(0x0[01][0-9A-Fa-f]{6})\b/g)) {
        const raw = m[4] !== undefined, addr = Number(m[1] ?? m[2] ?? m[4]) + Number(m[3] ?? 0);
        if (addr <= TEXT_LO || addr === TEXT_HI || addr > 0x1236000) continue;  // range limits and other constants
        const n = starts.findLastIndex(s => s <= m.index), line = lines[n] ?? "";
        const head = t.slice(Math.max(0, m.index - 600), m.index);
        const id = head.match(/(\w+)\s*(?:\[[^\]]*\]\s*)*=\s*\{?\s*(?:\((?:[^()]|\([^()]*\))*\)\s*)*$/)?.[1] ??
            t.slice(starts[n], m.index).match(/^\s*#define\s+(\w+)\s+$/)?.[1] ??
            head.match(/(\w+)\s*\[[^\]]*\]\s*=\s*\{[^{};]*$/)?.[1];
        // A bare number counts only as a named constant; anything else can be a flag or a hash.
        if (raw && (!id || /ts3a-raw-ok/.test(line))) continue;
        let [use, basis] = useAt(t, m.index, m[0].length);
        if (use === "unknown" && id && id.length > 1) {
            [use, basis] = flow(id, 0, t.length, 1);
            if (basis) basis += ` via ${id}`;
        }
        if (addr > TEXT_HI) [use, basis] = ["data", "outside .text"];
        // The bracket that closes around the address ends its own row: without this a macro row took the string of the next line.
        let end = m.index + m[0].length;
        for (let depth = 0; end < t.length && (depth += t[end] === "(" ? 1 : t[end] === ")" ? -1 : 0) >= 0;) end++;
        const rest = lines.slice(n, n + 2).join("\n").slice(m.index - starts[n], end - starts[n]).split(/;|\}\s*,\s*(?:\{|\/|\n)/)[0];
        const label = rest.match(/"([^"%\\]{3,70})"/)?.[1] ?? line.slice(0, m.index - starts[n]).match(/"([^"%\\]{3,70})"\s*,\s*$/)?.[1] ?? id ?? "";
        out.push({ addr, where: `${file}:${n + 1}`, label, use, basis, tainted: LICENCE.test(line) || LICENCE.test(label) });
    }
    return out;
}

type Graph = { entries: number[]; ends: Map<number, number>; links: Map<number, Set<number>>; callers: Map<number, Set<number>> };
export function parseFacts(t: string): Graph {
    const g: Graph = { entries: [], ends: new Map(), links: new Map(), callers: new Map() }, calls: [number, number][] = [];
    let f = 0;
    for (const l of t.split("\n")) {
        const c = l.charCodeAt(0);
        if (c !== 70 && c !== 99) continue;  // F, c
        const p = l.split("\t"), a = parseInt(p[1], 16), b = parseInt(p[2], 16);
        if (c === 70) { f = a; g.ends.set(a, b); g.entries.push(a); } else calls.push([f, b]);
    }
    g.entries.sort((a, b) => a - b);
    const add = (m: Map<number, Set<number>>, k: number, v: number) => (m.get(k) ?? m.set(k, new Set()).get(k)!).add(v);
    for (const [a, b] of calls) if (g.ends.has(b) && a !== b) { add(g.links, a, b); add(g.links, b, a); add(g.callers, b, a); }
    return g;
}
/** The C string (ASCII or UTF-16, 4 characters or more) at an address of the exe's data sections. */
export function stringAt(exe: Buffer, addr: number): string | undefined {
    const pe = exe.readUInt32LE(60), table = pe + 24 + exe.readUInt16LE(pe + 20);
    for (let i = 0; i < exe.readUInt16LE(pe + 6); i++) {
        const h = table + 40 * i, at = addr - 0x400000 - exe.readUInt32LE(h + 12);
        if (exe.readUInt32LE(h + 36) & 0x20000000 || at < 0 || at >= exe.readUInt32LE(h + 16)) continue;  // code section, or elsewhere
        const from = exe.readUInt32LE(h + 20) + at, t = exe.toString("latin1", from, from + 320);
        return (t.match(/^[\x20-\x7e]{4,}(?=\0)/) ?? t.match(/^(?:[\x20-\x7e]\0){4,}(?=\0)/))?.[0].replace(/\0/g, "");
    }
}
/** Functions whose own instructions load the address of a string (events p, m and s of facts2.tsv). */
function withString(facts: string, text: (a: number) => string | undefined): Set<number> {
    const out = new Set<number>();
    let f = 0;
    for (const l of facts.split("\n")) {
        const p = l.split("\t");
        if (p[0] === "F") f = parseInt(p[1], 16);
        else if (/^[pms]$/.test(p[0]) && !out.has(f) && text(parseInt(p[p.length - 1], 16))) out.add(f);
    }
    return out;
}
/** The first agent's functions: those with an own string first, since they are the likeliest to get a name, then list order. */
const pick = (batch: number[], own: Set<number>, n: number) => new Set([...batch.filter(a => own.has(a)), ...batch.filter(a => !own.has(a))].slice(0, n));
/** Named neighbours of a lane's targets. A target of the lane is never in it, so no target shows its own name. */
function context(links: Graph["links"], targets: number[], graded: Map<number, { grade: string; name: string }>): [number, string, string][] {
    const own = new Set(targets), out = new Set(targets.flatMap(a => [...links.get(a) ?? []]));
    return [...out].filter(a => !own.has(a) && /^(confirmed|registered)$/.test(graded.get(a)?.grade ?? "")).sort((a, b) => a - b).map(a => [a, graded.get(a)!.name, graded.get(a)!.grade]);
}
/** The entry of the function that holds `addr`, or undefined. Ends are inclusive or exclusive by the dump: both work. */
// mutant: ["end inside function","addr < g.ends.get(e)!","addr <= g.ends.get(e)! + 0x1000"]
// mutant: ["hub passes links on","if (blocked(q[i])) continue;",""]
// mutant: ["many names counted","return / \\| /.test(comment) ? [] : [\"game-data\"];","return [\"game-data\"];"]
// mutant: ["structure makes confirmed","filter(k => k !== \"structure\").length","filter(k => k !== \"\").length"]
// mutant: ["clash ignored","openConflict || clash ? \"conflict\"","openConflict ? \"conflict\""]
// mutant: ["shared stub is an anchor","shared !== \"0\" || WEAK_RUNS","WEAK_RUNS"]
// mutant: ["failed row keeps confirmed","return base.grade === \"confirmed\" ? { ...base, grade: \"single\" } : base;","return base;"]
// mutant: ["confirmed stays in the work order","if (confirmed.has(addr)) continue;",""]
// mutant: ["unknown subsystem used","sub !== \"unknown\" && d < far","d < far"]
// mutant: ["opposite verb accepted","return !flip && ","return "]
export function container(g: Graph, addr: number): number | undefined {
    const i = g.entries.findLastIndex(e => e <= addr), e = g.entries[i];
    return e !== undefined && (e === addr || addr < g.ends.get(e)!) ? e : undefined;
}
export function distances(g: Graph, from: Iterable<number>, blocked: (a: number) => boolean): Map<number, number> {
    const d = new Map([...from].map(a => [a, 0] as [number, number])), q = [...d.keys()];
    for (let i = 0; i < q.length; i++) {
        if (blocked(q[i])) continue;
        for (const b of g.links.get(q[i]) ?? []) if (!d.has(b)) { d.set(b, d.get(q[i])! + 1); q.push(b); }
    }
    return d;
}

/** The kind of evidence a comment records for the NAME; empty when it proves only the address or calls the name inferred. */
export function kindsOf(comment: string): string[] {
    const tag = comment.match(/^\[verified: ([^\]]*)\]/)?.[1];
    if (!tag || /function entry|bytes match|address and xrefs|offline run|inferred|^xrefs?\b|^referenced|^callers|^bytes/i.test(tag + (comment.match(/\bname inferred\b/i)?.[0] ?? ""))) return [];
    if (/script binding table/.test(tag)) return / \| /.test(comment) ? [] : ["game-data"];  // one stub, many script names
    if (/source match/.test(tag)) return /[1-9]\d* (calls|constants)/.test(tag) ? ["public-source"] : [];
    if (/decompil|disassembl|body read|body, slot/i.test(tag)) return ["body-read"];
    if (/\bstrings?\b|assert|RTTI|should come before/i.test(tag)) return ["game-data"];
    return ["structure"];  // vtable slot, descriptor, constructor: counts as one kind, never as the second
}
const words = (n: string) => new Set(n.replace(/([a-z0-9])([A-Z])/g, "$1 $2").toLowerCase().split(/[^a-z0-9]+/).filter(w => w.length > 2 && w !== "ctor" && w !== "dtor"));
const norm = (n: string) => n.toLowerCase().replace(/[^a-z0-9]/g, "");
export function grade(rows: Name[], openConflict = false): { grade: string; name: string; used: Name[] } {
    if (!rows.length) return { grade: "address-only", name: "", used: [] };
    const first = rows.find(r => r.source === "symbols.csv") ?? rows.find(r => r.kinds.length) ?? rows[0];
    const proven = rows.filter(r => r.kinds.length), same = proven.filter(r => norm(r.name) === norm(first.name));
    const clash = first.kinds.length > 0 && proven.some(r => ![...words(r.name)].some(w => words(first.name).has(w)));
    const kinds = new Set(same.flatMap(r => r.kinds)), strong = [...kinds].filter(k => k !== "structure").length;
    return { grade: openConflict || clash ? "conflict" : strong >= 2 ? "confirmed" : kinds.size ? "single" : "address-only",
        name: first.name, used: openConflict || clash ? rows : same.length ? same : [first] };
}

export type Native = { name: string; evidence: string; grade: "confirmed" | "registered" | "none" };
/** Rows of native-call-names.csv (address,name,run,shared,args,body) as evidence per address. */
export function natives(rows: string[][]): Map<number, Native> {
    return new Map(rows.map(([a, name, run, shared, args, body]) => [Number(a), {
        name: "IC_" + name.split("::")[1], evidence: `[verified: registered native call] ${name}, run ${run}${args === "match" ? ", argument count matches" : ""}${body === "match" ? ", body read" : ""}`,
        grade: shared !== "0" || WEAK_RUNS.includes(run) || /more|fewer/.test(args) ? "none" : args === "match" || body === "match" ? "confirmed" : "registered" }]));
}
type Graded = ReturnType<typeof grade>;
/** The native-call table on top of the other evidence. A row that failed its check is no anchor, whatever else names it. */
export function withNative(base: Graded, n?: Native): Graded {
    if (!n || base.grade === "conflict") return base;
    if (n.grade === "none") return base.grade === "confirmed" ? { ...base, grade: "single" } : base;
    return { grade: base.grade === "confirmed" ? "confirmed" : n.grade, name: n.name,
        used: [...base.used, { name: n.name, kinds: ["game-data", ...n.grade === "confirmed" ? ["checked against the body"] : []], evidence: n.evidence, source: "native-call-names.csv" }] };
}

type Target = { addr: number; priority: number; anchors: number };
/** Work order: `ours` = every function our code uses, `a` = named anchors, `b` = hooked, patched or called. One entry per function. */
export function workOrder(g: Graph, confirmed: Set<number>, a: Set<number>, b: Set<number>, ours: Set<number>, blocked: (x: number) => boolean): Target[] {
    const out: Target[] = [];
    for (const addr of g.entries) {
        if (confirmed.has(addr)) continue;
        const near = [...g.links.get(addr) ?? []].filter(x => !blocked(x)), byA = near.some(x => a.has(x)), byB = near.some(x => b.has(x));
        const priority = ours.has(addr) ? 1 : a.has(addr) || blocked(addr) ? 0 : byA && byB ? 2 : byB ? 3 : byA ? 4 : 0;
        if (priority) out.push({ addr, priority, anchors: near.filter(x => a.has(x) || b.has(x)).length });
    }
    return out.sort((x, y) => x.priority - y.priority || y.anchors - x.anchors || x.addr - y.addr);
}
/** Lane of a function: the lane B-F that has a row for it, else the subsystem of its map range; no known subsystem there = nearest known range. */
export function laneOf(addr: number, own: Iterable<string>, map: [number, number, string][]): string {
    const l = [...own].filter(x => x !== "A").sort()[0];
    if (l) return l;
    let best = "A", far = Infinity;
    for (const [lo, hi, sub] of map) {
        const d = addr < lo ? lo - addr : addr > hi ? addr - hi : 0;
        if (sub !== "unknown" && d < far) { far = d; best = SUBSYSTEM[sub] ?? "A"; }
    }
    return best;
}

/** Right = more than half of the words of the game's method name are in the lane's name, and no opposite verb. A person checks the wrong ones. */
export function sameName(game: string, lane: string): boolean {
    const want = words(game.replace(/^(IC_)?[^_]*_/, "").replace(/Impl$/, "")), got = words(lane);
    const flip = OPPOSITE.some(([x, y]) => (want.has(x) && got.has(y) && !got.has(x)) || (want.has(y) && got.has(x) && !got.has(y)));
    return !flip && [...want].filter(w => got.has(w)).length * 2 > want.size;
}
/** `rows` = lane csv (address,name,type,comment, optional evidence,confidence: then grouped by those two); `sample` = the hidden addresses of that lane. */
export function score(rows: string[][], sample: number[], truth: Map<number, string>) {
    const by = new Map(rows.map(r => [Number(r[0]), r])), out = new Map<string, { right: number; wrong: number }>(), wrong: string[] = [];
    let unnamed = 0;
    for (const a of sample) {
        const r = by.get(a), game = truth.get(a);
        if (game === undefined) throw new Error(`${hex(a)} is not a confirmed native call`);
        if (!r?.[1] || r[1] === "unnamed") { unnamed++; continue; }
        const kind = r[5] ? `${r[4]}/${r[5]}` : kindsOf(r[3] ?? "").join("+") || "inferred", o = out.get(kind) ?? out.set(kind, { right: 0, wrong: 0 }).get(kind)!;
        if (sameName(game, r[1])) o.right++; else { o.wrong++; wrong.push(`${hex(a)} lane ${r[1]}, game ${game}`); }
    }
    return { by: out, unnamed, wrong };
}

function selfCheck() {
    const g = parseFacts(["F\t401100\t401200", "c\t401110\t401300", "F\t401300\t401380", "c\t401310\t401500", "F\t401500\t401600", "F\t401700\t401710", "c\t401701\t401500", "F\t401800\t401810", "c\t401801\t401700"].join("\n"));
    assert.equal(container(g, 0x401100), 0x401100);
    assert.equal(container(g, 0x4011ff), 0x401100);
    assert.equal(container(g, 0x401250), undefined);
    const open = distances(g, [0x401100], () => false), shut = distances(g, [0x401100], a => a === 0x401500);
    assert.deepEqual([open.get(0x401300), open.get(0x401500), open.get(0x401700), open.get(0x401800)], [1, 2, 3, 4]);
    assert.deepEqual([shut.get(0x401500), shut.get(0x401700)], [2, undefined], "a hub is reached but passes nothing on");

    const row = (name: string, comment: string, source = "symbols.csv"): Name => ({ name, kinds: kindsOf(comment), evidence: comment, source });
    assert.equal(grade([row("A_Run", "[verified: function entry in our Ghidra database] x")]).grade, "address-only");
    assert.equal(grade([row("A_Run", "[unverified: inferred] x")]).grade, "address-only");
    assert.equal(grade([row("A_Run", "[verified: decompile] x")]).grade, "single");
    assert.equal(grade([row("A_Run", "[verified: decompile] x"), row("A_Run", "[verified: disassembly] x", "lane")]).grade, "single", "same kind twice");
    assert.equal(grade([row("A_Run", "[verified: decompile] x"), row("A::run", "[verified: assert string] x", "lane")]).grade, "confirmed");
    assert.equal(grade([row("A_Run", "[verified: decompile] x"), row("A_Run", "[verified: vtable +0x10] x", "lane")]).grade, "single");
    assert.equal(grade([row("A_Run", "[verified: decompile] x"), row("Door_Open", "[verified: assert string] x", "lane")]).grade, "conflict");
    assert.equal(grade([]).grade, "address-only");
    assert.deepEqual(kindsOf("[verified: script binding table] A::x | A::y"), []);

    const s = scan(['static const DWORD A_FN = TS3A(0x00401100), A_SITE = TS3A(0x00401310);  // TS3A(0x00409999)',
        '#if defined(TS3A_TABLE)', '#define ASM_X 0x00408888', '#else', '#define ASM_X 0x00401500', '#endif',
        'InstallDetour("a(b)", A_FN, k, 5, h);', 'Write((u8*)(uintptr_t)A_SITE, b, 5);',
        'static GoFn g_go = (GoFn)(uintptr_t)TS3A(0x00401700);', 'DWORD* p = (DWORD*)TS3A(0x011EE514); x &= 0x00800000;',
        '{TS3A(0x00401800), 6, {0x55, 0x8B}, "Row name"},', '{TS3A(0x00401312), 5, {}, TS3A(0x00401500), "x y z"},',
        'static const DWORD B_AT = TS3A(0x00401314), B_TO = TS3A(0x00401701);', 'const CallSite c = {B_AT, B_TO, (void*)Stub};'].join("\n"), "a.cpp");
    assert.deepEqual(s.map(x => [x.addr, x.use, x.where, x.label]), [
        [0x401100, "write", "a.cpp:1", "A_FN"], [0x401310, "write", "a.cpp:1", "A_SITE"], [0x401500, "unknown", "a.cpp:5", "ASM_X"],
        [0x401700, "call", "a.cpp:9", "g_go"], [0x11ee514, "data", "a.cpp:10", "p"], [0x401800, "write", "a.cpp:11", "Row name"],
        [0x401312, "write", "a.cpp:12", "x y z"], [0x401500, "call", "a.cpp:12", "x y z"],
        [0x401314, "write", "a.cpp:13", "B_AT"], [0x401701, "call", "a.cpp:13", "B_TO"]]);
    const rows = scan(['VFT("first", TS3A(0x00401100), 5, 28, 0x51),  // note', 'VFT("second", TS3A(0x00401300), 6, 29, 0x53),', 'Hook(TS3A(0x00401500),', '    "third");'].join("\n"), "v.cpp");
    assert.deepEqual(rows.map(x => x.label), ["first", "second", "third"], "a macro row keeps its own string");
    const p = scan(["static DWORD g_at[2] = {TS3A(0x00401310), TS3A(0x00401320)};", "bool F() {", "    u8* p = (u8*)(uintptr_t)(s ? g_at[i] : g_no[i]);", "    Write(p, b, 5);", "}",
        "static DWORD g_rd[1] = {TS3A(0x00401330)};", "bool G() {", "    u8* q = (u8*)g_rd[i];", "}", "bool H() {", "    Write(q, b, 5);", "}"].join("\n"), "p.cpp");
    assert.deepEqual(p.map(x => x.use), ["write", "write", "unknown"], "a local pointer counts inside its own function only");

    const nat = natives([["0x401100", "N.A::A_GetZoomImpl", "1", "0", "match", ""], ["0x401101", "N.A::A_X", "1", "0", "", "match"], ["0x401102", "N.A::A_Y", "1", "0", "", ""],
        ["0x401103", "N.A::A_Z", "1", "0", "more", "match"], ["0x401104", "N.A::A_W", "1", "1", "", ""], ["0x401105", "N.A::A_V", "21", "0", "match", ""], ["0x401106", "N.A::A_U", "1", "0", "fewer", ""]]);
    assert.deepEqual([...nat.values()].map(n => n.grade), ["confirmed", "confirmed", "registered", "none", "none", "none", "none"]);
    const none = grade([]), sure = { ...none, grade: "confirmed" };
    assert.deepEqual([0x401100, 0x401102, 0x401103, 0x409999].map(a => withNative(none, nat.get(a)).grade), ["confirmed", "registered", "address-only", "address-only"]);
    assert.deepEqual([withNative(sure, nat.get(0x401102)).grade, withNative(sure, nat.get(0x401103)).grade, withNative({ ...none, grade: "conflict" }, nat.get(0x401100)).grade], ["confirmed", "single", "conflict"]);

    // 1 and 2 are named, 3 and 4 are ours (3 confirmed). 5 touches 1 and 3, 6 touches 4, 7 touches 2, 8 touches only the hub 9, 10 nothing.
    const links = new Map<number, Set<number>>(), E = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
    for (const [x, y] of [[1, 5], [3, 5], [4, 6], [2, 7], [8, 9], [1, 4], [2, 4], [1, 2]]) for (const [u, v] of [[x, y], [y, x]]) (links.get(u) ?? links.set(u, new Set()).get(u)!).add(v);
    const order = workOrder({ entries: E, ends: new Map(), links, callers: new Map() }, new Set([1, 3]), new Set([1, 2, 3, 9]), new Set([3, 4]), new Set([3, 4]), x => x === 9);
    assert.deepEqual(order.map(t => [t.addr, t.priority, t.anchors]), [[4, 1, 2], [5, 2, 2], [6, 3, 1], [7, 4, 1]]);
    assert.equal(new Set(order.map(t => t.addr)).size, order.length);
    const g1 = (grade: string) => ({ name: "N", grade });
    assert.deepEqual(context(links, [5, 2], new Map([[1, g1("confirmed")], [2, g1("registered")], [3, g1("single")], [4, g1("registered")], [6, g1("confirmed")]])),
        [[1, "N", "confirmed"], [4, "N", "registered"]], "no target of the lane, no unproven name, no function that touches no target");
    assert.deepEqual([...pick([1, 2, 3, 4], new Set([3, 9]), 2)], [3, 1]);
    assert.deepEqual([...withString("F\t1\t2\np\t1\t99\nF\t5\t6\nc\t5\t10\nF\t7\t8\ns\t7\tEAX\t0\t10", a => a === 16 ? "text" : undefined)], [7], "a call target is no string");
    const exe = Buffer.alloc(0x200);
    exe.writeUInt32LE(0x40, 60); exe.writeUInt16LE(2, 0x46);  // two section headers at 0x58: code, data
    for (const [h, va, raw, flags] of [[0x58, 0x1000, 0x100, 0x20000000], [0x80, 0x2000, 0x140, 0x40000000]]) { exe.writeUInt32LE(va, h + 12); exe.writeUInt32LE(0x40, h + 16); exe.writeUInt32LE(raw, h + 20); exe.writeUInt32LE(flags, h + 36); }
    exe.write("in code\0", 0x100); exe.write("Lot/Grid\0", 0x140); exe.write("Wide\0", 0x150, "utf16le"); exe.write("abc\0", 0x160);
    assert.deepEqual([0x401000, 0x402000, 0x402010, 0x402020, 0x403000].map(a => stringAt(exe, a)), [undefined, "Lot/Grid", "Wide", undefined, undefined]);
    const map: [number, number, string][] = [[10, 20, "routing"], [30, 40, "unknown"], [50, 60, "renderer"], [70, 80, "UI"]];
    assert.deepEqual([laneOf(15, [], map), laneOf(32, [], map), laneOf(45, ["A"], map), laneOf(75, [], map), laneOf(75, ["A", "F", "E"], map)], ["B", "B", "D", "A", "E"]);

    assert.deepEqual([["IC_Camera_GetZoom", "Camera_GetZoomDistance"], ["IC_Camera_GetZoom", "Camera_SetZoom"], ["IC_Camera_GetZoom", "Camera_GetTarget"], ["IC_World_ObjectSetHiddenFlagsImpl", "Object_WriteHiddenFlags"], ["IC_Camera_GetZoomDistance", "Camera_SetZoomDistance"]]
        .map(([x, y]) => sameName(x, y)), [true, false, false, true, false]);
    const sc = score([["0x1", "Zoom_Get", "function", "[verified: body read] x"], ["0x2", "Door_Open", "function", "[verified: assert string] x"], ["0x3", "unnamed", "", "", "", ""], ["0x5", "X_GetZoom", "function", "[unverified: inferred] x"]],
        [1, 2, 3, 4, 5], new Map([1, 2, 3, 4, 5].map(a => [a, "IC_Camera_GetZoom"])));
    assert.deepEqual([[...sc.by], sc.unnamed, sc.wrong.length], [[["body-read", { right: 1, wrong: 0 }], ["game-data", { right: 0, wrong: 1 }], ["inferred", { right: 1, wrong: 0 }]], 2, 1]);
    assert.throws(() => score([], [1], new Map()));
    console.log("anchors self-check ok");
}

const here = dirname(fileURLToPath(import.meta.url)), repo = join(here, "..", "..", "..");
const nativeTable = () => natives(parseCsv(readFileSync(join(repo, "docs/data/native-call-names.csv"), "utf8")));

function scoreMode(laneCsv: string, sampleFile = join(here, "score-sample.csv")) {
    const at = (f: string) => parseCsv(readFileSync(f, "utf8")).map(r => Number(r[0]));
    const rows = parseCsv(readFileSync(laneCsv, "utf8")), named = new Set(rows.map(r => Number(r[0])));
    // The lane is the one whose target list holds most of the named addresses.
    const list = "ABCDEF".split("").map(l => at(join(here, `targets-${l}.csv`))).map(t => ({ t, n: t.filter(a => named.has(a)).length })).sort((x, y) => y.n - x.n)[0];
    const sample = at(sampleFile).filter(a => !list.n || list.t.includes(a)); // no lane (the blind test): the whole file
    const s = score(rows, sample, new Map([...nativeTable()].filter(([, n]) => n.grade === "confirmed").map(([a, n]) => [a, n.name])));
    console.log(`hidden functions scored ${sample.length}, unnamed ${s.unnamed}`);
    for (const [k, o] of s.by) console.log(`${k}: right ${o.right}, wrong ${o.wrong}`);
    for (const w of s.wrong) console.log(`check by hand: ${w}`);
}

function main() {
    const i = process.argv.indexOf("--facts");
    const factsFile = i > 0 ? process.argv[i + 1] : join(repo, "game-copy/ghidra-names-a/work/facts2.tsv");
    const facts = readFileSync(factsFile, "utf8"), g = parseFacts(facts);
    const exe = readFileSync(join(dirname(factsFile), "../../bin/TS3W.exe")), own = withString(facts, a => stringAt(exe, a));
    const nativeSrc = join(repo, "native", "ts3native");
    const sites = readdirSync(nativeSrc).filter(f => /\.(cpp|h)$/.test(f) && !/test|fake|^ts3(addr|bytes)|-ea169/.test(f))
        .flatMap(f => scan(readFileSync(join(nativeSrc, f), "utf8").replace(/\r/g, ""), f));

    // Names: our symbol file first, then the naming lanes (their branches are not merged yet).
    const names = new Map<number, Name[]>(), banned = new Set<number>(), inLane = new Map<number, Set<string>>(), missing: string[] = [];
    const put = (a: number, n: Name) => (names.get(a) ?? names.set(a, []).get(a)!).push(n);
    const show = (b: string, f: string) => {
        try { return parseCsv(execFileSync("git", ["-C", repo, "show", `feature/fn-names-${b}-1224:${f ? `tools/ghidra/symbols/ts3w-1.67.${f}.csv` : "docs/data/subsystem-map-1224.csv"}`], { encoding: "utf8", maxBuffer: 1 << 26, stdio: ["ignore", "pipe", "ignore"], windowsHide: true })); }
        catch { missing.push(`${b}:${f}`); return []; }
    };
    for (const [a, name, type, comment] of parseCsv(readFileSync(join(here, "../symbols/ts3w-1.67.symbols.csv"), "utf8"))) {
        const at = Number(a);
        if (LICENCE.test(comment + name)) { banned.add(container(g, at) ?? at); continue; }
        if (type === "function" || type === "icall") put(at, { name, kinds: kindsOf(comment), evidence: comment, source: "symbols.csv" });
    }
    for (const [lane, b, f] of LANES) for (const r of show(b, f)) {
        const at = Number(r[0]);
        (inLane.get(at) ?? inLane.set(at, new Set()).get(at)!).add(lane);
        const auto = lane === "A", comment = auto ? `[${r[4]}: ${r[2]}] ${r[3]}` : r[3];
        if (auto && !/^(ctor|dtor|vtable-slot|alloc-tag-ctor|function-id)$/.test(r[2]) && !GAME_TABLE.test(r[2])) continue;
        if (LICENCE.test(comment + r[1])) { banned.add(at); continue; }
        const kinds = auto ? (r[4] !== "verified" ? [] : [GAME_TABLE.test(r[2]) ? "game-data" : r[2] === "function-id" ? "public-source" : "structure"]) : kindsOf(comment);
        put(at, { name: r[1], kinds, evidence: comment, source: `lane ${lane} ${f}.csv` });
    }
    const conflicts = new Set<number>();
    for (const r of show("auto", "auto-conflicts")) {
        if (r[6] === "open") conflicts.add(Number(r[0]));
        if (r[6] === "same" && GAME_TABLE.test(r[3])) put(Number(r[0]), { name: r[2], kinds: ["game-data"], evidence: `[${r[5]}: ${r[3]}] ${r[4]}`, source: "lane A auto-conflicts.csv" });
    }
    for (const f of ["mono-conflicts", "mono-corrections"]) for (const r of show("mono", f)) conflicts.add(Number(r[0]));

    const native = nativeTable();
    const graded = new Map(g.entries.map(a => [a, withNative(banned.has(a) ? grade([]) : grade(names.get(a) ?? [], conflicts.has(a)), native.get(a))]));
    const byFn = new Map<number, Site[]>();
    let data = new Set<number>(), outside = new Set<number>();
    for (const s of sites) {
        if (s.use === "data") { data.add(s.addr); continue; }
        const f = container(g, s.addr);
        if (f === undefined) { outside.add(s.addr); continue; }
        if (s.use === "write") s.use = s.addr === f ? "hook" : "patch";
        (byFn.get(f) ?? byFn.set(f, []).get(f)!).push(s);
    }

    const hub = (a: number) => (g.callers.get(a)?.size ?? 0) >= FAN_IN_CUTOFF;
    const library = (a: number) => LIBRARY.some(([lo, hi]) => a >= lo && a < hi);
    const blocked = (a: number) => hub(a) || library(a);
    const confirmed = g.entries.filter(a => graded.get(a)!.grade === "confirmed");
    const used = [...byFn].filter(([, s]) => s.some(x => x.use !== "unknown")).map(([a]) => a);
    const registered = g.entries.filter(a => graded.get(a)!.grade === "registered"), named = [...confirmed, ...registered];
    const dA = distances(g, named, blocked), dB = distances(g, used, blocked);

    const uniq = (x: string[]) => [...new Set(x.filter(Boolean))].join("; ");
    const anchors = [...byFn].sort((a, b) => a[0] - b[0]).map(([a, s]) => {
        const r = graded.get(a)!, ban = banned.has(a) && !r.name;
        return [hex(a), r.grade, r.name, uniq(r.used.flatMap(n => n.kinds)), ban ? BLANKED : uniq(r.used.map(n => n.evidence)), ban ? "" : uniq(r.used.map(n => n.source)),
            uniq(s.map(x => x.use).sort()), uniq(s.map(x => `${x.where} ${x.addr === a ? "entry" : "+0x" + (x.addr - a).toString(16)} ${x.use}`)), uniq(s.map(x => x.basis)),
            ban ? "" : uniq(s.filter(x => !x.tainted).map(x => x.label)), dA.get(a) ?? "", dB.get(a) ?? "", blocked(a) ? "yes" : ""];
    });
    const write = (f: string, head: string, rows: (string | number)[][]) => writeFileSync(join(here, f), [head, ...rows.map(r => r.map(csvCell).join(","))].join("\n") + "\n");
    write("anchors.csv", "address,grade,name,evidence_kinds,evidence,evidence_source,uses,sites,basis,our_label,dist_named,dist_ours,no_link", anchors);
    const ring = g.entries.filter(a => !blocked(a) && (dA.get(a) === 1 || dB.get(a) === 1));
    write("ring1.csv", "address,dist_named,dist_ours,lane,in_anchors", ring.map(a => [hex(a), dA.get(a) ?? "", dB.get(a) ?? "", [...inLane.get(a) ?? []].sort().join("+"), byFn.has(a) ? "yes" : ""]));

    const map = show("map", "").map(r => [Number(r[0]), Number(r[1]), r[3]] as [number, number, string]);
    const order = workOrder(g, new Set(confirmed), new Set(named), new Set(used), new Set(byFn.keys()), blocked);
    const lists = new Map("ABCDEF".split("").map(l => [l, [] as Target[]]));
    for (const t of order) lists.get(laneOf(t.addr, inLane.get(t.addr) ?? [], map))!.push(t);
    for (const [l, t] of lists) {
        const first = pick(t.slice(0, BATCH).map(x => x.addr), own, FIRST), ctx = context(g.links, t.map(x => x.addr), graded);
        write(`targets-${l}.csv`, "address,first_batch,priority,anchors_touching", t.map((x, i) => [hex(x.addr), first.has(x.addr) ? "first30" : i < BATCH ? "yes" : "", `P${x.priority}`, x.anchors]));
        write(`context-${l}.csv`, "address,name,grade", ctx.map(([a, ...r]) => [hex(a), ...r]));
        console.log(`lane ${l}: context ${ctx.length}; first ${first.size}, with an own string ${[...first].filter(a => own.has(a)).length}`);
    }

    const count = (x: string[]) => Object.entries(x.reduce((o: Record<string, number>, k) => (o[k] = (o[k] ?? 0) + 1, o), {})).sort((a, b) => b[1] - a[1]).map(([k, n]) => `${k} ${n}`).join(", ");
    const per = (d: Map<number, number>) => { const r = ring.filter(a => d.get(a) === 1); return `${r.length} (${count(r.flatMap(a => inLane.has(a) ? [...inLane.get(a)!] : ["none"]))})`; };
    console.log(`sites ${sites.length}: ${count(sites.map(s => s.use === "write" ? "write outside a function" : s.use))}; data addresses ${data.size}; .text outside any function ${outside.size}`);
    console.log(`functions ${byFn.size}; by use (one function can have several): ${count([...byFn.values()].flatMap(s => [...new Set(s.map(x => x.use))]))}`);
    console.log(`grades, our functions: ${count(anchors.map(r => String(r[1])))}; names left out (licence) ${anchors.filter(r => r[4] === BLANKED).length}`);
    for (const u of ["hook", "patch", "call"]) console.log(`  ${u}: ${count([...byFn].filter(([, s]) => s.some(x => x.use === u)).map(([a]) => graded.get(a)!.grade))}`);
    console.log(`sources: (a) confirmed ${confirmed.length} + registered ${registered.length}; (b) hooked, patched or called ${used.length}`);
    console.log(`no link: fan-in >= ${FAN_IN_CUTOFF}: ${g.entries.filter(hub).length}, library ranges ${g.entries.filter(library).length}, together ${g.entries.filter(blocked).length}`);
    console.log(`ring 1 from (a) ${per(dA)}`);
    console.log(`ring 1 from (b) ${per(dB)}`);
    const all = (s: number[]) => [...distances(g, s, () => false).values()].filter(d => d === 1).length;
    console.log(`ring 1 with every link open: (a) ${all(named)}, (b) ${all(used)}; union written ${ring.length}`);
    console.log(`work order: ${count(order.map(t => `P${t.priority}`))}`);
    for (const [l, t] of lists) console.log(`  lane ${l}: ${t.length} (${count(t.map(x => `P${x.priority}`))}); first batch ${count(t.slice(0, BATCH).map(x => `P${x.priority}`))}`);
    if (missing.length) console.log(`lane files not found (lane column incomplete): ${missing.join(", ")}`);
}

const scoreAt = process.argv.indexOf("--score");
if (process.argv.includes("--self-check")) selfCheck(); else if (scoreAt > 0) scoreMode(process.argv[scoreAt + 1], process.argv[scoreAt + 2]); else main();
