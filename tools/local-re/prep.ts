// Builds the 200-function ground-truth set, blind work files and mechanical area briefs (docs/871).
// usage (from repo root, game copy + packets on this machine only):
//   node tools/local-re/prep.ts [--n 200] [--packets probe-out/local-re/packets] [--out probe-out/local-re]
// Packets never contain the function's own name (PacketExport.java). Truth is kept in truth.json, never sent to the model.
import { readFileSync, writeFileSync, mkdirSync, readdirSync, existsSync } from "node:fs";
import { join } from "node:path";

const arg = (k: string, d: string) => { const i = process.argv.indexOf(k); return i > 0 ? process.argv[i + 1] : d; };
const N = Number(arg("--n", "200"));
const PK = arg("--packets", "probe-out/local-re/packets");
const OUT = arg("--out", "probe-out/local-re");
const SYM = "tools/ghidra/symbols/ts3w-1.67.symbols.csv";

type Row = { addr: string; name: string; comment: string };
function parseCsv(line: string): string[] {
  const out: string[] = []; let cur = "", q = false;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (q) { if (c === '"' && line[i + 1] === '"') { cur += '"'; i++; } else if (c === '"') q = false; else cur += c; }
    else if (c === '"') q = true; else if (c === ",") { out.push(cur); cur = ""; } else cur += c;
  }
  out.push(cur); return out;
}
const rows: Row[] = [];
for (const l of readFileSync(SYM, "utf8").split(/\r?\n/).slice(1)) {
  if (!l) continue;
  const p = parseCsv(l);
  if (p[2] === "function") rows.push({ addr: p[0].toLowerCase().replace(/^0x0*/, "0x"), name: p[1], comment: p[3] ?? "" });
}
const area = (n: string) => { const m = n.match(/^([A-Za-z0-9]+?)(?:_|$)/); return m ? m[1] : "misc"; };

// seeded shuffle so the set is reproducible
let seed = 871; const rnd = () => (seed = (seed * 1664525 + 1013904223) >>> 0) / 2 ** 32;

const cands: { row: Row; file: string; size: number; area: string }[] = [];
for (const f of readdirSync(PK)) {
  const m = f.match(/^0x0*([0-9A-Fa-f]+)\.json$/); if (!m) continue;
  const addr = "0x" + m[1].toLowerCase();
  const row = rows.find((r) => r.addr === addr);
  if (!row || !/verified: decompil/.test(row.comment)) continue;
  const pk = JSON.parse(readFileSync(join(PK, f), "utf8"));
  if (pk.size < 48 || pk.size > 1600 || row.name.length < 6) continue;
  cands.push({ row, file: f, size: pk.size, area: area(row.name) });
}
// round-robin over areas so one subsystem does not dominate
const byArea = new Map<string, typeof cands>();
for (const c of cands.sort(() => rnd() - 0.5)) (byArea.get(c.area) ?? byArea.set(c.area, []).get(c.area)!).push(c);
const pick: typeof cands = [];
while (pick.length < N && [...byArea.values()].some((v) => v.length)) for (const v of byArea.values()) { const x = v.pop(); if (x && pick.length < N) pick.push(x); }

mkdirSync(join(OUT, "work"), { recursive: true }); mkdirSync(join(OUT, "briefs"), { recursive: true });
const held = pick.map((p) => p.row);
const heldNames = new Set(held.map((h) => h.name.toLowerCase()));
const heldAddrs = new Set(held.map((h) => h.addr.replace(/^0x0*/, "")));
const truth: Record<string, { name: string; comment: string; area: string }> = {};
for (const p of pick) truth[p.row.addr] = { name: p.row.name, comment: p.row.comment, area: p.area };
writeFileSync(join(OUT, "truth.json"), JSON.stringify(truth, null, 1));

const leaks = (line: string) => {
  const l = line.toLowerCase();
  for (const n of heldNames) if (l.includes(n)) return true;
  for (const a of l.matchAll(/(?:0x)?0*([0-9a-f]{5,8})\b/g)) if (heldAddrs.has(a[1])) return true;
  return false;
};
const docFile = (n: string) => { const d = readdirSync("docs").find((x) => x.startsWith(n.padStart(2, "0") + "-") && x.endsWith(".md")); return d ? join("docs", d) : null; };
const briefs = new Map<string, string>();
for (const a of new Set(pick.map((p) => p.area))) {
  const members = rows.filter((r) => area(r.name) === a && !heldNames.has(r.name.toLowerCase()));
  const refs = new Set<string>();
  for (const r of rows.filter((r) => area(r.name) === a)) for (const m of r.comment.matchAll(/docs\/(\d+)/g)) refs.add(m[1]);
  let b = `# Area brief: ${a}\n(MECHANICAL brief built from our docs by tools/local-re/prep.ts, not written by Opus. Lines naming the held-out functions are dropped.)\n\n`;
  b += `Known function names in this area: ${members.slice(0, 30).map((r) => r.name).join(", ") || "(none besides the held-out ones)"}\n\n`;
  for (const n of [...refs].slice(0, 3)) {
    const f = docFile(n); if (!f) continue;
    const lines = readFileSync(f, "utf8").split(/\r?\n/).filter((l) => l.trim() && !leaks(l));
    b += `## ${f.split(/[\\/]/).pop()}\n${lines.slice(0, 9).map((l) => l.slice(0, 220)).join("\n")}\n\n`;
  }
  briefs.set(a, b.slice(0, 4800));
  writeFileSync(join(OUT, "briefs", `${a}.md`), briefs.get(a)!);
}
for (const p of pick) {
  const pk = JSON.parse(readFileSync(join(PK, p.file), "utf8"));
  writeFileSync(join(OUT, "work", p.file), JSON.stringify({ ...pk, area: p.area, brief: briefs.get(p.area) }));
}
console.log(`candidates ${cands.length}, picked ${pick.length}, areas ${byArea.size}, median size ${pick.map((p) => p.size).sort((a, b) => a - b)[pick.length >> 1]} B`);
