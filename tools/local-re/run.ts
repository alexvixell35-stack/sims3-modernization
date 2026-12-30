// Local-LLM RE runner (docs/871). Node >= 22.18, no deps. Talks to an Ollama HTTP API.
//   node tools/local-re/run.ts --work probe-out/local-re/work --out probe-out/local-re/results-<label>.jsonl [flags]
//   node tools/local-re/run.ts --merge a.jsonl b.jsonl --out merged.json
//   node tools/local-re/run.ts --selftest
// Env: OLLAMA_HOST (default http://127.0.0.1:11434), LOCAL_RE_MODEL (default auto), LOCAL_RE_CTX, LOCAL_RE_TEMP, LOCAL_RE_LABEL
// Flags: --model <tag|auto> --pull --num-ctx N --temp T --limit N --label name --build id|--exe path
//        --no-game-check --check-every N --exit-on-busy --multi-gpu
// Packets hold EA code: they stay on the machine that built them. Only the result file is shared.
import { readFileSync, writeFileSync, appendFileSync, readdirSync, existsSync } from "node:fs";
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { join, dirname } from "node:path";
import { totalmem } from "node:os";
import { validate, SCHEMA } from "./validate.ts";

const argv = process.argv.slice(2);
const flag = (k: string) => argv.includes(k);
const val = (k: string, d?: string) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : d; };
const HOST = (process.env.OLLAMA_HOST ?? "http://127.0.0.1:11434").replace(/\/$/, "").replace(/^(?!https?:)/, "http://");
import { fileURLToPath } from "node:url";
const here = dirname(fileURLToPath(import.meta.url));

function vramGb(multi: boolean): number | null {
  try {
    const o = execFileSync("nvidia-smi", ["--query-gpu=memory.total", "--format=csv,noheader,nounits"], { windowsHide: true, timeout: 15000, encoding: "utf8" });
    const v = o.split(/\r?\n/).map((x) => Number(x.trim())).filter((x) => x > 0);
    if (!v.length) return null;
    return (multi ? v.reduce((a, b) => a + b, 0) : Math.max(...v)) / 1024;
  } catch { return null; }
}
export function pickModel(vram: number | null, ramGb: number, tiers = JSON.parse(readFileSync(join(here, "models.json"), "utf8"))) {
  if (vram == null) { const t = [...tiers.no_gpu].reverse().find((x: any) => ramGb >= x.min_ram_gb); return { model: t.model, approx_gb: null, why: `no NVIDIA GPU, ${ramGb.toFixed(0)} GB RAM, CPU only` }; }
  const t = tiers.tiers.find((x: any) => vram >= x.min_vram_gb && vram <= x.max_vram_gb);
  return { model: t.model, approx_gb: t.approx_gb, why: `${vram.toFixed(1)} GB VRAM`, alt: t.alt };
}

async function api(path: string, body?: unknown, ms = 600000): Promise<any> {
  const r = await fetch(HOST + path, { method: body ? "POST" : "GET", body: body ? JSON.stringify(body) : undefined, signal: AbortSignal.timeout(ms), headers: { "content-type": "application/json" } });
  if (!r.ok) throw new Error(`${path} ${r.status} ${(await r.text()).slice(0, 200)}`);
  return r.json();
}
async function pull(model: string) {
  const r = await fetch(HOST + "/api/pull", { method: "POST", body: JSON.stringify({ model, stream: true }) });
  const rd = r.body!.getReader(); const dec = new TextDecoder(); let buf = "", last = 0;
  for (;;) {
    const { done, value } = await rd.read(); if (done) break;
    buf += dec.decode(value, { stream: true });
    let i; while ((i = buf.indexOf("\n")) >= 0) {
      const l = buf.slice(0, i); buf = buf.slice(i + 1); if (!l) continue;
      const j = JSON.parse(l);
      if (Date.now() - last > 30000 && j.total) { last = Date.now(); console.log(`[${new Date().toISOString()}] pull ${model} ${(j.completed / 1e9).toFixed(1)}/${(j.total / 1e9).toFixed(1)} GB`); }
      if (j.error) throw new Error(j.error);
    }
  }
}

function gameBusy(root: string): string | null {
  if (!existsSync(join(root, "tools/harness/track.ts"))) return null;
  try {
    const o = execFileSync("node", ["tools/harness/track.ts", "status"], { windowsHide: true, cwd: root, timeout: 30000, encoding: "utf8" });
    for (const k of ["job", "chains", "queues"]) { const m = o.match(new RegExp(`^${k}:\\s*(.*)$`, "m")); if (m && m[1].trim() && m[1].trim() !== "-") return `${k}: ${m[1].trim()}`; }
    return null;
  } catch (e: any) { return `track.ts status failed: ${String(e.message).slice(0, 80)}`; }
}

const SYSTEM = `You are a reverse engineer reading one function of The Sims 3 (TS3W.exe, 32-bit x86, EA/Maxis engine) from a Ghidra export.
The function's own name has been removed. Infer a short snake_case name in the style of the known names (Subsystem_Action), what it does, parameters, return value and side effects.
Rules: use only facts visible in the packet. Every hex address, offset or FUN_ name you write must appear in the packet. "evidence" must be exact lines or tokens copied from the packet (decompiled or disassembly), or addresses from it. If unsure, lower the confidence. Be terse: summary one or two sentences, at most 5 params, at most 3 side_effects, at most 3 evidence items (short exact quotes). Output only the JSON object.`;

function packetText(p: any): string {
  const nm = (l: any[]) => l.map((x) => `${x.addr}${x.name ? " " + x.name : ""}`).join("\n") || "(none)";
  return [`ADDRESS ${p.addr}  SIZE ${p.size} bytes  INSNS ${p.insn_count}${p.truncated ? "  (TRUNCATED)" : ""}`,
    `CALLERS:\n${nm(p.callers)}`, `CALLEES:\n${nm(p.callees)}`,
    `STRINGS: ${p.strings.map((s: string) => JSON.stringify(s)).join(", ") || "(none)"}`,
    `STRUCT OFFSETS: ${p.struct_offsets.join(" ") || "(none)"}`,
    ...(p.context ? [`NEIGHBOUR CONTEXT (from our docs; own role removed):
${p.context}`] : []), `DECOMPILED:\n${p.decompiled}`, `DISASSEMBLY (first part):\n${p.disassembly.slice(0, 1800)}`].join("\n\n");
}

async function chat(model: string, user: string, ctx: number, temp: number) {
  const t0 = Date.now();
  const r = await api("/api/chat", {
    model, stream: false, think: false, format: SCHEMA, keep_alive: "30m",
    options: { temperature: temp, num_ctx: ctx, num_predict: 900, seed: 871 },
    messages: [{ role: "system", content: SYSTEM }, { role: "user", content: user }],
  });
  return { content: r.message?.content ?? "", pt: r.prompt_eval_count ?? 0, et: r.eval_count ?? 0, ms: Date.now() - t0, eval_ns: r.eval_duration ?? 0 };
}

export function merge(files: string[]) {
  const map = new Map<string, any>();
  for (const f of files) {
    const txt = readFileSync(f, "utf8").trim();
    const rows = txt.startsWith("[") ? JSON.parse(txt) : txt.split(/\r?\n/).filter(Boolean).map((l) => JSON.parse(l));
    for (const r of rows) map.set([r.build, r.addr, r.model, r.quant, r.machine].join("|"), r); // later file wins on an identical key
  }
  return [...map.values()].sort((a, b) => (a.build + a.addr).localeCompare(b.build + b.addr) || a.model.localeCompare(b.model) || a.machine.localeCompare(b.machine));
}

function selftest() {
  const pk = "FUN_00401400 *(int *)(param_1 + 0x10) = param_2;\n00401410 MOV EAX,dword ptr [ECX + 0x20]\nCALL 0x00401d10 Foo_Bar";
  const good = { name: "Foo_Init", summary: "sets field", params: ["this"], returns: "void", side_effects: ["writes 0x10"], confidence: 0.6, evidence: ["*(int *)(param_1 + 0x10) = param_2;", "0x401d10"] };
  const cases: [string, unknown, string | null][] = [
    ["good answer", good, null],
    ["bad json", "{nope", "invalid JSON"],
    ["bad name", { ...good, name: "1 bad name" }, "name missing"],
    ["confidence range", { ...good, confidence: 1.5 }, "confidence"],
    ["empty evidence", { ...good, evidence: [] }, "evidence missing"],
    ["offset absent", { ...good, side_effects: ["writes 0x7f4"] }, "0x7f4 is not in the packet"],
    ["address absent", { ...good, evidence: ["0x401d99"] }, "0x401d99 is not in the packet"],
    ["FUN_ absent", { ...good, summary: "calls FUN_00499999" }, "FUN_00499999"],
    ["evidence not grounded", { ...good, evidence: ["call to shiny_new_helper writes zork_buffer"] }, "evidence not grounded"],
    ["evidence joined but grounded", { ...good, evidence: ["MOV EAX,dword ptr [ECX + 0x20] ; Foo_Bar"] }, null],
    ["small hex ok", { ...good, summary: "masks with 0x1" }, null],
    ["decimal/hex equivalence", { ...good, params: ["offset 0x20"] }, null],
    ["whitespace-insensitive evidence", { ...good, evidence: ["mov   eax, dword ptr [ecx + 0x20]".replace("eax, ", "eax,")] }, null],
  ];
  let bad = 0;
  for (const [n, a, want] of cases) {
    const v = validate(typeof a === "string" ? a : JSON.stringify(a), pk);
    const ok = want === null ? v.reasons.length === 0 : v.reasons.some((r) => r.includes(want));
    if (!ok) { bad++; console.log("FAIL", n, v.reasons); }
  }
  const m = merge([]).length; if (m !== 0) bad++;
  const pm = pickModel(8, 32, { tiers: [{ min_vram_gb: 0, max_vram_gb: 11.99, model: "a", approx_gb: 1 }, { min_vram_gb: 12, max_vram_gb: 9999, model: "b", approx_gb: 2 }], no_gpu: [{ min_ram_gb: 0, model: "c" }, { min_ram_gb: 32, model: "d" }] });
  const pn = pickModel(null, 32, { tiers: [], no_gpu: [{ min_ram_gb: 0, model: "c" }, { min_ram_gb: 32, model: "d" }] });
  if (pm.model !== "a" || pn.model !== "d") { bad++; console.log("FAIL pickModel", pm.model, pn.model); }
  console.log(bad ? `selftest FAILED ${bad}` : `selftest ok (${cases.length + 2} cases)`);
  process.exit(bad ? 1 : 0);
}

async function main() {
  if (flag("--selftest")) return selftest();
  if (flag("--merge")) {
    const files = argv.slice(argv.indexOf("--merge") + 1).filter((x) => !x.startsWith("--") && x !== val("--out"));
    const rows = merge(files); writeFileSync(val("--out", "merged.json")!, JSON.stringify(rows, null, 1));
    console.log(`merged ${files.length} files -> ${rows.length} rows`); return;
  }
  const work = val("--work", "probe-out/local-re/work")!;
  const out = val("--out")!; if (!out) throw new Error("--out required");
  const label = val("--label", process.env.LOCAL_RE_LABEL ?? "local")!;
  const ctx = Number(val("--num-ctx", process.env.LOCAL_RE_CTX ?? "16384"));
  const temp = Number(val("--temp", process.env.LOCAL_RE_TEMP ?? "0.1"));
  const vram = vramGb(flag("--multi-gpu"));
  let model = val("--model", process.env.LOCAL_RE_MODEL ?? "auto")!;
  if (model === "auto") {
    const p = pickModel(vram, totalmem() / 2 ** 30); model = p.model;
    console.log(`auto model: ${p.model} (${p.why}${p.approx_gb ? `, ~${p.approx_gb} GB download` : ""}) - guidance table tools/local-re/models.json${p.alt ? "; alternatives: " + p.alt.join(", ") : ""}`);
  }
  const tags = await api("/api/tags");
  const have = tags.models?.find((m: any) => m.name === model || m.name === model + ":latest");
  if (!have) {
    if (!flag("--pull")) { console.error(`model ${model} is not present on ${HOST}. Not downloading silently: rerun with --pull.`); process.exit(2); }
    await pull(model);
  }
  const info = await api("/api/show", { model });
  const tag = (await api("/api/tags")).models.find((m: any) => m.name === model || m.name === model + ":latest");
  let build = val("--build");
  if (!build && val("--exe")) build = "sha256:" + createHash("sha256").update(readFileSync(val("--exe")!)).digest("hex").slice(0, 16);
  build ??= "unknown";
  const meta = { build, model, quant: info.details?.quantization_level ?? "?", digest: (tag?.digest ?? "").slice(0, 12), params: info.details?.parameter_size ?? "?", machine: label, vram_gb: vram ? Number(vram.toFixed(1)) : null, num_ctx: ctx, temperature: temp };
  console.log(JSON.stringify(meta));
  const done = new Set<string>();
  if (existsSync(out)) for (const l of readFileSync(out, "utf8").split(/\r?\n/).filter(Boolean)) done.add(JSON.parse(l).addr);
  const files = readdirSync(work).filter((f) => f.endsWith(".json")).sort().slice(0, Number(val("--limit", "100000")));
  const every = Number(val("--check-every", "5"));
  const root = process.cwd(); const check = !flag("--no-game-check");
  let n = 0; const t00 = Date.now();
  for (const f of files) {
    const p = JSON.parse(readFileSync(join(work, f), "utf8"));
    if (done.has(p.addr)) continue;
    if (check && n % every === 0) for (let b = gameBusy(root); b; b = gameBusy(root)) {
      if (flag("--exit-on-busy")) { console.log(`game busy (${b}); stopping, rerun to resume`); process.exit(75); }
      console.log(`[${new Date().toISOString()}] game busy (${b}); waiting 60 s`); await new Promise((r) => setTimeout(r, 60000));
    }
    const text = packetText(p);
    const user = `AREA BRIEF:\n${p.brief ?? "(none)"}\n\nFUNCTION PACKET:\n${text}`;
    const attempts: any[] = []; let final: any = null, fixed = user;
    for (let a = 0; a < 2; a++) {
      const r = await chat(model, fixed, ctx, temp);
      const v = validate(r.content, text);
      attempts.push({ pt: r.pt, et: r.et, ms: r.ms, reasons: v.reasons, kinds: v.kinds });
      if (!v.reasons.length) { final = v.answer; break; }
      fixed = user + `\n\nYOUR PREVIOUS ANSWER WAS REJECTED:\n${v.reasons.join("\n")}\nAnswer again; only use addresses, offsets and quoted lines present in the packet.`;
    }
    const row = { ...meta, addr: p.addr, arm: p.context ? "B" : "A", ob_context: !!p.ob_context, ok: !!final, answer: final, attempts, retries: attempts.length - 1,
      halluc_first: attempts[0].kinds.includes("halluc"), wall_ms: attempts.reduce((s, x) => s + x.ms, 0),
      prompt_tokens: attempts.reduce((s, x) => s + x.pt, 0), eval_tokens: attempts.reduce((s, x) => s + x.et, 0) };
    appendFileSync(out, JSON.stringify(row) + "\n"); n++;
    if (n % 10 === 0) console.log(`[${new Date().toISOString()}] ${n}/${files.length - done.size} done, ${((Date.now() - t00) / n / 1000).toFixed(1)} s/fn`);
  }
  console.log(`finished ${n} functions in ${((Date.now() - t00) / 60000).toFixed(1)} min -> ${out}`);
}
if (process.argv[1] && import.meta.url.endsWith(process.argv[1].replace(/\\/g, "/").split("/").pop()!)) main().catch((e) => { console.error(e.message); process.exit(1); });
