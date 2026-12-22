// Arm B of the pilot (docs/871 sect. 5): richer context from what we already have. No model, no Opus.
//   node tools/local-re/buildB.ts --graph probe-out/local-re/graph.json   (graph.json from tools/ghidra/CallGraphExport.java)
// Writes probe-out/local-re/context-map.json (address -> {name, area, role, source, status}) and work-B/*.json
// (= work/*.json + "context": caller/callee one-liners, depth-2 callee names, class/area membership).
// The target's own name, role and every doc line that names its address are removed from the context.
import { readFileSync, writeFileSync, readdirSync, mkdirSync, existsSync } from "node:fs";
import { join } from "node:path";

const argv = process.argv.slice(2);
const val = (k: string, d: string) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : d; };
const OUT = val("--out", "probe-out/local-re");
const graph = JSON.parse(readFileSync(val("--graph", join(OUT, "graph.json")), "utf8"));
const CAP = Number(val("--cap", "4200")); // chars of context per packet (~1.2k tokens)

type Entry = { ob?: string; name?: string; area?: string; role?: string; source: string[]; status: "verified" | "inferred" };
const map: Record<string, Entry> = {};
const norm = (a: string) => "0x" + a.toLowerCase().replace(/^0x0*/, "");
const area = (n: string) => n.match(/^([A-Za-z0-9]+?)(?:_|$)/)?.[1] ?? "misc";
const put = (a: string, e: Partial<Entry> & { source: string }) => {
  const k = norm(a); const cur = map[k] ?? { source: [], status: "inferred" as const };
  if (e.name && !cur.name) { cur.name = e.name; cur.area = area(e.name); }
  if (e.role && (!cur.role || (e.status === "verified" && cur.status !== "verified"))) cur.role = e.role;
  if (e.status === "verified") cur.status = "verified";
  if (!cur.source.includes(e.source)) cur.source.push(e.source);
  map[k] = cur;
};
function csv(line: string) {
  const o: string[] = []; let c = "", q = false;
  for (let i = 0; i < line.length; i++) { const ch = line[i];
    if (q) { if (ch === '"' && line[i + 1] === '"') { c += '"'; i++; } else if (ch === '"') q = false; else c += ch; }
    else if (ch === '"') q = true; else if (ch === ",") { o.push(c); c = ""; } else c += ch; }
  o.push(c); return o;
}
for (const [f, tag] of [["ts3w-1.67.symbols.csv", "symbols"], ["ts3w-1.67.mainthread.csv", "mainthread"]]) {
  for (const l of readFileSync(join("tools/ghidra/symbols", f), "utf8").split(/\r?\n/).slice(1)) {
    if (!l) continue; const p = csv(l); if (p[2] !== "function" && p[2] !== "icall") continue;
    const verified = /\[verified/.test(p[3] ?? "");
    put(p[0], { name: p[1], role: (p[3] ?? "").replace(/^\[[^\]]*\]\s*/, "").replace(/\s*<docs\/[^>]*>\s*$/, "").slice(0, 150) || undefined, source: tag, status: verified ? "verified" : "inferred" });
  }
}
// GPL name sources (local only, game-copy/ is ignored; never committed, docs cite counts + URL only): OpenBarrio and the merged list
let obRows = 0;
for (const [f, tag] of [["game-copy/names/openbarrio-ts3w-1.67.csv", "openbarrio"], ["game-copy/names/merged.csv", "merged"]]) {
  if (!existsSync(f)) continue;
  for (const l of readFileSync(f, "utf8").split(/\r?\n/).slice(1)) {
    if (!l) continue; const p = csv(l); if (!/^0x/i.test(p[0]) || !p[1] || (p[2] !== "function" && p[2] !== "icall")) continue;
    const k = norm(p[0]); const cur = map[k] ?? (map[k] = { source: [], status: "inferred" });
    if (!cur.ob) { cur.ob = p[1]; obRows++; if (!cur.area) cur.area = p[1].replace(/^([a-z]+(?:_m\d+)?)_.*$/i, "$1"); }
    if (!cur.source.includes(tag)) cur.source.push(tag);
  }
}
// doc lines that name an address: docs/04, docs/51 rows, docs/index.md lines
const docLines: { addrs: string[]; text: string; src: string; verified: boolean }[] = [];
for (const [f, src] of [["docs/04-re-findings.md", "docs/04"], ["docs/51-inference-ledger.md", "docs/51"], ["docs/index.md", "docs/index"]]) {
  for (const l of readFileSync(f, "utf8").split(/\r?\n/)) {
    const addrs = [...l.matchAll(/\b0x0*([0-9A-Fa-f]{5,6})\b/g)].map((m) => norm(m[1]));
    if (!addrs.length || addrs.length > 3) continue; // lines naming many addresses say little about each
    docLines.push({ addrs, text: l.replace(/\s+/g, " ").slice(0, 170), src, verified: /verified|confirmed/i.test(l) && !/unverified|inferred/i.test(l) });
  }
}
for (const d of docLines) for (const a of d.addrs) if (map[a]) put(a, { role: map[a].role ? undefined : d.text, source: d.src, status: d.verified ? "verified" : "inferred" });
writeFileSync(join(OUT, "context-map.json"), JSON.stringify(map));

const named = (a: string, selfName: string, selfAddr: string, gname: string | null) => {
  const e = map[norm(a)]; const nm = gname ?? e?.name ?? e?.ob ?? null;
  return { nm, role: e?.role, status: e?.status, ob: e?.ob };
};
const truthAll = JSON.parse(readFileSync(join(OUT, "truth.json"), "utf8"));
mkdirSync(join(OUT, "work-B"), { recursive: true });
let withCallee = 0, withCaller = 0, trimmed = 0, n = 0, d2 = 0;
for (const f of readdirSync(join(OUT, "work")).filter((x) => x.endsWith(".json"))) {
  const p = JSON.parse(readFileSync(join(OUT, "work", f), "utf8"));
  const self = norm(p.addr); const g = graph[p.addr] ?? graph["0x" + p.addr.slice(2).toUpperCase().padStart(6, "0")] ?? { callees: [], callers: [] };
  const selfName: string = truthAll[self]?.name ?? ""; const selfOb: string = map[self]?.ob ?? ""; let usedOb = false;
  const leak = (s?: string) => !!s && ((selfOb && s.toLowerCase().includes(selfOb.toLowerCase())) || s.toLowerCase().includes(selfName.toLowerCase()) || s.toLowerCase().replace(/0x0*/g, "").includes(self.slice(2)));
  const line = (x: any, kind: string) => {
    const e = named(x.addr, selfName, self, x.name);
    if (norm(x.addr) === self || (e.nm && selfName && e.nm.toLowerCase() === selfName.toLowerCase()) || (e.nm && selfOb && e.nm.toLowerCase() === selfOb.toLowerCase())) return null;
    const obTxt = e.ob && e.ob !== e.nm && !leak(e.ob) ? ` [OpenBarrio: ${e.ob}]` : ""; if (e.ob && (obTxt || e.nm === e.ob)) usedOb = true;
    const role = leak(e.role) ? undefined : e.role;
    const shown = e.nm && (leak(e.nm) || (e.ob && leak(e.ob) && e.nm === e.ob)) ? null : e.nm; if (e.nm && !shown) return `- ${x.addr} (unnamed)${x.size ? ` [${x.size} B]` : ""}`;
    return `- ${x.addr} ${e.nm ?? "(unnamed)"}${x.size ? ` [${x.size} B]` : ""}${obTxt}${role ? `: ${role}` : ""}${role && e.status ? ` (${e.status})` : ""}`;
  };
  const callees = g.callees.map((x: any) => ({ x, l: line(x, "callee") })).filter((o: any) => o.l);
  const callers = g.callers.map((x: any) => ({ x, l: line(x, "caller") })).filter((o: any) => o.l);
  if (callees.some((o: any) => /: /.test(o.l))) withCallee++;
  if (callers.some((o: any) => /: /.test(o.l))) withCaller++;
  const d2lines = callees.map((o: any) => {
    const names = (o.x.callees2 ?? []).map((y: any) => y.name ?? null).filter(Boolean).filter((nm: string) => nm.toLowerCase() !== selfName.toLowerCase());
    return names.length ? `- ${o.x.addr} calls: ${names.slice(0, 8).join(", ")}` : null;
  }).filter(Boolean);
  if (d2lines.length) d2++;
  const sec = (t: string, ls: string[]) => (ls.length ? `${t}\n${ls.join("\n")}\n` : "");
  let ctx = sec("CALLEES (depth 1, with role when known):", callees.map((o: any) => o.l)) + sec("CALLERS:", callers.map((o: any) => o.l));
  let d2txt = sec("CALLEES OF CALLEES (depth 2, names only):", d2lines as string[]);
  if ((ctx + d2txt).length > CAP) { trimmed++; d2txt = d2txt.slice(0, Math.max(0, CAP - ctx.length)); }
  ctx = (ctx + d2txt).slice(0, CAP) || "(no neighbour information)";
  writeFileSync(join(OUT, "work-B", f), JSON.stringify({ ...p, context: ctx, ob_context: usedOb })); n++;
}
console.log(JSON.stringify({ ob_rows: obRows, packets: n, map_entries: Object.keys(map).length, with_callee_roles: withCallee, with_caller_roles: withCaller, with_depth2: d2, trimmed }));
