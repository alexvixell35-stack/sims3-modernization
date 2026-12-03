// Scores a results file against truth.json (docs/871 rubric) and estimates Opus review cost.
//   node tools/local-re/score.ts <results.jsonl|merged.json> [--truth probe-out/local-re/truth.json] [--judge judgments.json] [--sample 50] [--dump-misses]
// Name rubric: exact = same word list after splitting snake/camel; near = word-set Jaccard >= 0.5;
// otherwise "miss" unless a human judgment (judgments.json: {addr: "same"|"close"|"wrong"}) says same meaning.
// Summary rubric (random sample, judged by hand against the doc comment): 1 = correct, 0.5 = partly, 0 = wrong.
import { readFileSync, writeFileSync, existsSync } from "node:fs";

const argv = process.argv.slice(2);
const val = (k: string, d?: string) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : d; };
export const words = (s: string): string[] => s.replace(/([a-z0-9])([A-Z])/g, "$1 $2").toLowerCase().split(/[^a-z0-9]+/).filter(Boolean);
export function nameMatch(a: string, b: string): "exact" | "near" | "miss" {
  const x = words(a), y = words(b);
  if (x.join(" ") === y.join(" ")) return "exact";
  const sx = new Set(x), sy = new Set(y); const inter = [...sx].filter((w) => sy.has(w)).length;
  return inter / (sx.size + sy.size - inter || 1) >= 0.5 ? "near" : "miss";
}
if (argv.includes("--selftest")) {
  const t: [string, string, string][] = [["Foo_BarBaz", "foo_bar_baz", "exact"], ["Mono_Free_Block", "Mono_Free", "near"], ["zlib_inflate", "decode_stream", "miss"]];
  let bad = 0; for (const [a, b, w] of t) if (nameMatch(a, b) !== w) { bad++; console.log("FAIL", a, b); }
  console.log(bad ? "FAILED" : "score selftest ok"); process.exit(bad);
}

const file = argv[0];
const truth = JSON.parse(readFileSync(val("--truth", "probe-out/local-re/truth.json")!, "utf8"));
const txt = readFileSync(file, "utf8").trim();
const rows: any[] = txt.startsWith("[") ? JSON.parse(txt) : txt.split(/\r?\n/).filter(Boolean).map((l) => JSON.parse(l));
const judgeF = val("--judge"); const judge = judgeF && existsSync(judgeF) ? JSON.parse(readFileSync(judgeF, "utf8")) : { names: {}, summaries: {} };

for (const r of rows) r.addr = r.addr.toLowerCase().replace(/^0x0*/, "0x");
const n = rows.length, ok = rows.filter((r) => r.ok);
const cls: Record<string, number> = { exact: 0, near: 0, same_by_judgment: 0, close_by_judgment: 0, miss: 0, unjudged: 0, no_answer: 0 };
const misses: string[] = [];
for (const r of rows) {
  const t = truth[r.addr]; if (!t) continue;
  if (!r.ok) { cls.no_answer++; continue; }
  const m = nameMatch(t.name, r.answer.name);
  if (m !== "miss") { cls[m]++; continue; }
  const j = judge.names?.[r.addr];
  if (j === "same") cls.same_by_judgment++; else if (j === "close") cls.close_by_judgment++; else if (j === "wrong") cls.miss++; else { cls.unjudged++; misses.push(`${r.addr}|${t.name}|${r.answer.name}`); }
}
const pct = (x: number, d = n) => (100 * x / (d || 1)).toFixed(1) + "%";
const tot = (a: any[], f: (r: any) => number) => a.reduce((s, r) => s + f(r), 0);
const tokEst = (o: unknown) => Math.ceil(JSON.stringify(o).length / 3.5);
const flagged = rows.filter((r) => !r.ok || r.answer.confidence < 0.5);
const packetTok = (r: any) => r.attempts[0].pt;
const directIn = tot(rows, packetTok), directOut = 350 * n;           // Opus writes the same JSON answer (~350 tokens)
const revIn = tot(rows, (r) => (r.ok ? tokEst(r.answer) : 60)) + tot(flagged, packetTok) + 120 * n; // answer JSON + instructions; flagged re-read the packet
const revOut = 60 * n;                                                    // verdict per item
const W = 5;                                                              // output token weight vs input (Opus list-price ratio)
console.log(JSON.stringify({
  rows: n, models: [...new Set(rows.map((r) => `${r.model} ${r.quant} @${r.machine}`))],
  validated_ok: ok.length, ok_pct: pct(ok.length),
  hallucination_first_try: pct(rows.filter((r) => r.halluc_first).length), hallucination_after_validator: pct(n - ok.length),
  retried: pct(rows.filter((r) => r.retries > 0).length),
  name: { ...cls, exact_or_near_pct: pct(cls.exact + cls.near), incl_judged_pct: pct(cls.exact + cls.near + cls.same_by_judgment) },
  wall_min: (tot(rows, (r) => r.wall_ms) / 60000).toFixed(1), s_per_fn: (tot(rows, (r) => r.wall_ms) / 1000 / (n || 1)).toFixed(1),
  tokens_prompt: tot(rows, (r) => r.prompt_tokens), tokens_eval: tot(rows, (r) => r.eval_tokens),
  flagged: flagged.length,
  cost_units: { direct_in: directIn, direct_out: directOut, review_in: revIn, review_out: revOut,
    direct: directIn + W * directOut, review: revIn + W * revOut, review_over_direct: ((revIn + W * revOut) / (directIn + W * directOut)).toFixed(2) },
}, null, 1));
if (argv.includes("--dump-misses")) console.log(misses.join("\n"));
const s = Number(val("--sample", "0"));
if (s) {
  let seed = 50; const rnd = () => (seed = (seed * 1664525 + 1013904223) >>> 0) / 2 ** 32;
  const pick = ok.map((r) => ({ r, k: rnd() })).sort((a, b) => a.k - b.k).slice(0, s).map((x) => x.r);
  for (const r of pick) console.log(`${r.addr}|${truth[r.addr].name}|${(truth[r.addr].comment.replace(/\[verified:[^\]]*\]\s*/, "")).slice(0, 110)}|${r.answer.name}|${r.answer.summary.slice(0, 150)}`);
}

// ---- neighbour-coverage bands (docs/871 "Partial map / phases"): --coverage coverage.json [--annotate rows-with-coverage.jsonl]
const covF = val("--coverage");
if (covF && existsSync(covF)) {
  const cov = JSON.parse(readFileSync(covF, "utf8"));
  const norm = (a: string) => "0x" + a.toLowerCase().replace(/^0x0*/, "");
  for (const r of rows) { const c = cov[norm(r.addr)]; r.neighbor_coverage = c?.cov ?? null; r.neighbor_count = c?.n ?? 0; r.coverage_band = bandOf(r.neighbor_coverage); }
  const annot = val("--annotate"); if (annot) writeFileSync(annot, rows.map((r) => JSON.stringify(r)).join("\n") + "\n");
  const nameOk = (r: any) => r.ok && (nameMatch(truth[r.addr].name, r.answer.name) !== "miss" || judge.names?.[r.addr] === "same");
  const bands: any[] = [];
  for (const b of ["none", "0-30%", "30-70%", "70%+"]) {
    const g = rows.filter((r) => r.coverage_band === b); if (!g.length) continue;
    const sj = g.filter((r) => judge.summaries?.[r.addr] !== undefined);
    bands.push({ band: b, n: g.length, name_acc: pct(g.filter(nameOk).length, g.length), name_unjudged_counted_wrong: true,
      summary_acc: sj.length ? `${pct(sj.reduce((s, r) => s + judge.summaries[r.addr], 0), sj.length)} (n=${sj.length})` : "n/a",
      halluc_after_validator: pct(g.filter((r) => !r.ok).length, g.length), mean_conf: (g.filter((r) => r.ok).reduce((s, r) => s + r.answer.confidence, 0) / (g.filter((r) => r.ok).length || 1)).toFixed(2),
      conf_of_name_correct: (g.filter(nameOk).reduce((s, r) => s + r.answer.confidence, 0) / (g.filter(nameOk).length || 1)).toFixed(2) });
  }
  console.log("coverage bands:\n" + JSON.stringify(bands, null, 1));
}
function bandOf(c: number | null) { return c === null ? "none" : c < 0.3 ? "0-30%" : c < 0.7 ? "30-70%" : "70%+"; }
