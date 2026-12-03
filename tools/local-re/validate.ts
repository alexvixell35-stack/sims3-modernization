// Free validator for local-LLM RE answers (docs/871). Pure functions, no deps.
export type Answer = {
  name: string; summary: string; params: string[]; returns: string;
  side_effects: string[]; confidence: number; evidence: string[];
};

export const SCHEMA = {
  type: "object",
  properties: {
    name: { type: "string" }, summary: { type: "string" },
    params: { type: "array", items: { type: "string" } }, returns: { type: "string" },
    side_effects: { type: "array", items: { type: "string" } },
    confidence: { type: "number" }, evidence: { type: "array", items: { type: "string" } },
  },
  required: ["name", "summary", "params", "returns", "side_effects", "confidence", "evidence"],
};

const HEX = /\b0x[0-9a-fA-F]+\b/g;
const BAREHEX = /\b[0-9a-fA-F]{6,8}\b/g;
const GHIDRA_NAME = /\b(?:FUN|DAT|PTR|LAB|SUB|thunk_FUN|switchD|caseD)_[0-9a-fA-F]{6,8}\b/g;
const ws = (s: string) => s.replace(/\s+/g, " ").trim().toLowerCase();

/** numeric values of every hex literal, bare 6-8 digit hex and decimal integer in the packet text */
export function packetNumbers(text: string): Set<number> {
  const set = new Set<number>();
  for (const m of text.matchAll(HEX)) set.add(parseInt(m[0], 16));
  for (const m of text.matchAll(BAREHEX)) set.add(parseInt(m[0], 16));
  for (const m of text.matchAll(/\b\d{1,10}\b/g)) set.add(parseInt(m[0], 10));
  for (const m of text.matchAll(/_([0-9a-fA-F]{6,8})\b/g)) set.add(parseInt(m[1], 16));
  return set;
}

const tokCache = new Map<string, Set<string>>();
function packTokens(norm: string): Set<string> {
  let s = tokCache.get(norm); if (!s) { s = new Set(norm.match(/[a-z0-9_]{2,}/g) ?? []); tokCache.clear(); tokCache.set(norm, s); }
  return s;
}

function allStrings(a: Answer): string[] {
  return [a.name, a.summary, a.returns, ...a.params, ...a.side_effects, ...a.evidence];
}

/** returns rejection reasons ([] = accepted). kind "format" = bad JSON/schema, "halluc" = value not in packet */
export function validate(raw: string, packetText: string): { answer?: Answer; reasons: string[]; kinds: string[] } {
  let a: any;
  try { a = JSON.parse(raw); } catch { return { reasons: ["invalid JSON"], kinds: ["format"] }; }
  const reasons: string[] = [], kinds: string[] = [];
  const bad = (k: string, r: string) => { reasons.push(r); kinds.push(k); };
  const isStrArr = (v: any) => Array.isArray(v) && v.every((x: any) => typeof x === "string");
  if (typeof a?.name !== "string" || !/^[A-Za-z_][A-Za-z0-9_:.]*$/.test(a.name)) bad("format", "name missing or not an identifier");
  if (typeof a?.summary !== "string" || !a.summary.trim()) bad("format", "summary missing");
  if (typeof a?.returns !== "string") bad("format", "returns missing");
  if (!isStrArr(a?.params)) bad("format", "params not string array");
  if (!isStrArr(a?.side_effects)) bad("format", "side_effects not string array");
  if (!isStrArr(a?.evidence) || a.evidence.length === 0) bad("format", "evidence missing or empty");
  if (typeof a?.confidence !== "number" || a.confidence < 0 || a.confidence > 1) bad("format", "confidence not in 0..1");
  if (reasons.length) return { reasons, kinds };
  const ans = a as Answer;
  const nums = packetNumbers(packetText);
  const norm = ws(packetText);
  const bag = allStrings(ans);
  const seen = new Set<string>();
  for (const s of bag) {
    for (const m of s.matchAll(HEX)) {
      const v = parseInt(m[0], 16);
      if (v <= 0xf || nums.has(v) || seen.has(m[0])) continue;
      seen.add(m[0]); bad("halluc", `${m[0]} is not in the packet`);
    }
    for (const m of s.matchAll(GHIDRA_NAME)) {
      if (!packetText.toLowerCase().includes(m[0].toLowerCase()) && !seen.has(m[0])) { seen.add(m[0]); bad("halluc", `${m[0]} is not in the packet`); }
    }
  }
  for (const e of ans.evidence) {
    const t = ws(e);
    if (!t) { bad("format", "empty evidence item"); continue; }
    const pure = e.trim().match(/^(?:0x)?[0-9a-fA-F]{3,8}$/);
    if (pure) { if (!nums.has(parseInt(pure[0].replace(/^0x/i, ""), 16))) bad("halluc", `evidence address ${e.trim()} is not in the packet`); continue; }
    if (norm.includes(t)) continue;
    // lenient grounding: a paraphrased or joined quote passes when >= 85% of its identifiers/numbers occur in the packet (addresses were checked above)
    const toks = t.match(/[a-z0-9_]{2,}/g) ?? [];
    const pk = packTokens(norm);
    if (!toks.length || toks.filter((w) => pk.has(w)).length / toks.length < 0.85) bad("halluc", `evidence not grounded in the packet: "${e.slice(0, 60)}"`);
  }
  return { answer: reasons.length ? undefined : ans, reasons, kinds };
}
