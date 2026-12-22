// Neighbour coverage per function (docs/871): share of its depth-1 callers + callees (target excluded, de-duplicated)
// that have BOTH a name and a one-line role in context-map.json.
//   node tools/local-re/coverage.ts [--graph probe-out/local-re/graph.json] [--map probe-out/local-re/context-map.json] [--out probe-out/local-re/coverage.json]
//   node tools/local-re/coverage.ts --selftest
import { readFileSync, writeFileSync } from "node:fs";

type Ent = { name?: string; role?: string };
const norm = (a: string) => "0x" + a.toLowerCase().replace(/^0x0*/, "");

export function neighborCoverage(g: { callers?: { addr: string }[]; callees?: { addr: string }[] }, map: Record<string, Ent>, self: string): { cov: number | null; n: number; known: number } {
  const seen = new Set<string>();
  for (const x of [...(g.callers ?? []), ...(g.callees ?? [])]) { const a = norm(x.addr); if (a !== norm(self)) seen.add(a); }
  const known = [...seen].filter((a) => map[a]?.name && map[a]?.role).length;
  return { cov: seen.size ? known / seen.size : null, n: seen.size, known }; // null = no neighbours at all
}
export const band = (c: number | null) => (c === null ? "none" : c < 0.3 ? "0-30%" : c < 0.7 ? "30-70%" : "70%+");

function selftest() {
  const map = { "0x401000": { name: "A", role: "does a" }, "0x401010": { name: "B" }, "0x401020": { role: "r" } };
  const t = (g: any, self: string, cov: number | null, n: number) => { const r = neighborCoverage(g, map, self); return r.cov === cov && r.n === n; };
  const ok = [
    t({ callers: [{ addr: "0x401000" }], callees: [{ addr: "0x00401010" }] }, "0x500000", 0.5, 2),   // name without role does not count
    t({ callers: [{ addr: "0x401000" }, { addr: "0x401000" }], callees: [] }, "0x500000", 1, 1),      // duplicates collapse
    t({ callers: [{ addr: "0x401000" }], callees: [{ addr: "0x401000" }] }, "0x401000", null, 0),     // target excluded
    t({ callers: [], callees: [{ addr: "0x401020" }] }, "0x500000", 0, 1),                            // role without name does not count
    band(0.29) === "0-30%", band(0.3) === "30-70%", band(0.7) === "70%+", band(null) === "none",
  ];
  console.log(ok.every(Boolean) ? "coverage selftest ok" : "coverage selftest FAILED " + ok.map((x) => +x).join(""));
  process.exit(ok.every(Boolean) ? 0 : 1);
}
if (process.argv[1]?.endsWith("coverage.ts")) {
  const argv = process.argv.slice(2); const val = (k: string, d: string) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : d; };
  if (argv.includes("--selftest")) selftest();
  const graph = JSON.parse(readFileSync(val("--graph", "probe-out/local-re/graph.json"), "utf8"));
  const map = JSON.parse(readFileSync(val("--map", "probe-out/local-re/context-map.json"), "utf8"));
  const out: Record<string, unknown> = {};
  for (const a of Object.keys(graph)) out[norm(a)] = neighborCoverage(graph[a], map, a);
  writeFileSync(val("--out", "probe-out/local-re/coverage.json"), JSON.stringify(out));
  console.log(`coverage for ${Object.keys(out).length} functions`);
}
