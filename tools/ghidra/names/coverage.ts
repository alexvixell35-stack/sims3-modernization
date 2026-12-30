#!/usr/bin/env node
// How many functions of TS3W.exe 1.67 have a name, over all name lists: meaningful / structural only / none.
//   node tools/ghidra/names/coverage.ts <facts.tsv from NameFacts.java> [address list out, local]
//   node tools/ghidra/names/coverage.ts --selftest
// A list that is not in this checkout is read from its lane branch. Order = precedence; a meaningful name beats a structural one of any list.
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

const LISTS: [string, string?][] = [["symbols"], ["routing", "feature/fn-names-map-1224"], ["render", "feature/fn-names-render-1224"], ["mono-names", "feature/fn-names-mono-1224"], ["mainthread"], ["auto-names"]];
type Class = "meaningful" | "structural" | "none";
// Structural: says where the function sits or what it touches, not what it does or which method it is.
// A slot of a class with a known name (Class::vf_07) counts as meaningful: it is a method of that class.
const STRUCT = /^(vt_|shared_vf_|static_(init|exit)_|thunk_|j_|calls_|uses_|src_\w+::fn_|str_|ret_|(get|set)_(field|global)_|addr_of_field_|lib_)|::writes_vtable/;
const AUTO_STRUCT = /^(trivial-body|returns-string|tag-context|source-path|jump-thunk|import-thunk|import-one-call|crt-init-table|atexit-callback|vtable-shared|vtable-unnamed|.*-unnamed)$/;
// mutant: ["placeholder counts","/__h\\d+$/.test(name)","false"]
// mutant: ["structural name counts","STRUCT.test(name) || AUTO_STRUCT.test(kind)","AUTO_STRUCT.test(kind)"]
// mutant: ["structural kind counts","STRUCT.test(name) || AUTO_STRUCT.test(kind)","STRUCT.test(name)"]
// mutant: ["context note counts",".test(note) ? \"structural\" : \"meaningful\"",".test(\"\") ? \"structural\" : \"meaningful\""]
export function classify(name: string, kind: string, note: string): Class {
    if (/^(FUN|sub)_/.test(name) || /__h\d+$/.test(name) || /placeholder/.test(note)) return "none"; // position in the call tree only
    if (STRUCT.test(name) || AUTO_STRUCT.test(kind)) return "structural";
    return /name from (an? .*(tag|string)|the body pattern)/.test(note) ? "structural" : "meaningful"; // context of the body, not its job
}
if (process.argv[2] === "--selftest") {
    const t: [string, string, string, Class][] = [["A__h3", "function", "", "none"], ["Sim::vf_02", "vtable-slot", "", "meaningful"], ["vt_00F97F88::ctor", "ctor-unnamed", "", "structural"], ["uses_Lot_00401000", "tag-context", "", "structural"],
        ["GC_free", "function", "[verified: body read]", "meaningful"], ["World_Lot", "function", "[unverified: name from an EA heap/config tag in the body; x]", "structural"], ["thunk_GC_free", "icall", "", "structural"], ["ctorless", "ctor", "", "meaningful"], ["AppMain", "crt-init-table", "", "structural"]];
    for (const [n, k, c, want] of t) assert.equal(classify(n, k, c), want, n);
    console.log("PASS coverage classes");
    process.exit(0);
}
const sym = path.join(import.meta.dirname, "..", "symbols"), fns = new Set<number>(), best = new Map<number, { c: Class; list: string; name: string }>();
for (const m of fs.readFileSync(process.argv[2], "utf8").matchAll(/^F\t([0-9a-f]+)\t/gm)) fns.add(parseInt(m[1], 16));
const count = () => ({ meaningful: 0, structural: 0, none: 0 }), table: Record<string, unknown> = {};
for (const [list, branch] of LISTS) {
    const f = `ts3w-1.67.${list}.csv`, own = path.join(sym, f);
    let text = "";
    try { text = fs.existsSync(own) ? fs.readFileSync(own, "utf8") : execFileSync("git", ["-C", sym, "show", `${branch}:tools/ghidra/symbols/${f}`], { encoding: "utf8", maxBuffer: 1 << 26, stdio: ["ignore", "pipe", "ignore"], windowsHide: true }); } catch { console.log("missing: " + f); continue; }
    const n = count(), decided = count();
    let elsewhere = 0;
    for (const l of text.split(/\r?\n/).slice(1)) {
        const m = /^(0x[0-9A-Fa-f]+),([^,]+),([^,]*),?(.*)$/.exec(l);
        if (!m || /^(data|label|type)$/.test(m[3])) continue;
        if (!fns.has(+m[1])) { elsewhere++; continue; }
        const c = classify(m[2], m[3], m[4]), o = best.get(+m[1]);
        n[c]++;
        if (!o || (o.c !== "meaningful" && c === "meaningful") || (o.c === "none" && c !== "none")) best.set(+m[1], { c, list, name: m[2] });
    }
    table[list] = { ...n, elsewhere, decided };
}
const total = count();
for (const { c, list } of best.values()) { total[c]++; (table[list] as { decided: Record<Class, number> }).decided[c]++; }
const placeholder = total.none;
total.none = fns.size - total.meaningful - total.structural;
for (const [k, v] of Object.entries(table)) { const { decided: d, ...n } = v as { decided: Record<Class, number> }; table[k] = { ...n, "wins meaningful": d.meaningful, "wins structural": d.structural }; }
console.table(table); // "elsewhere" = address is not a function entry
const pc = (n: number) => `${n} (${((100 * n) / fns.size).toFixed(1)}%)`;
console.log(`${fns.size} functions: meaningful ${pc(total.meaningful)}, structural only ${pc(total.structural)}, none ${pc(total.none)}, of these ${placeholder} with a call-tree placeholder`);
if (process.argv[3]) fs.writeFileSync(process.argv[3], [...best].filter(([, r]) => r.c !== "none").sort((x, y) => x[0] - y[0]).map(([a, r]) => `0x${a.toString(16).padStart(8, "0")},${r.name},${r.c},${r.list}`).join("\n") + "\n");
