// EA app 1.69.47 ini variants from the shipped Steam ini (build.yml native-ea169; docs/232 §5 rows 6-7):
//   ts3native-ea169.ini     minimal: every integer key 0 except the ALLOW / ALLOW_ON sections (env, space separated)
//   ts3native-ea169-rc.ini  release candidate: shipped values kept for every section that is clean on EA, zeroed otherwise
//   ts3native-ea169-test.ini  player test build: the rc ini plus TEST_SET
// Clean = none of the section's source files (tools/ini-sections.json, plus the cpp files that include a flagged .h) has
// a `// unresolved` row in ts3addr-ea169.h or a `// bytes-bad` row in ts3bytes-ea169.h, it is not on the always-off list, and
// none of its dependencies (DEPENDS, from the "Needs ..." notes in ts3native.ini and the SKIP lines in the cpp files) is zeroed.
//   node tools/ea-ini.ts [--out native/ts3native/out-ea169] [--md table.md] | --self-check
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { parseArgs } from "node:util";
import { eaOnly, generated, rawAsmRows, scanText, sourceFiles } from "./addr-codemod.ts";

const repo = join(dirname(fileURLToPath(import.meta.url)), "..");
const SRC = join(repo, "native", "ts3native");

// the section's file has no EA table row on purpose (raw 1.69.47 addresses, no Steam counterpart): allowed in the minimal ini
export const EA_ONLY = new Set(["EaDiag"]);
// kept off on EA whatever the tables say (diagnostics). SteerRO, FpRebuildLock, Watchpoint, RouteToObjRO and MemDiag left this
// list with docs/238 (struct offsets same on 1.69, every address of theirs checked, §5): shipped Enabled=0, so allowed, not on.
// Verify left it 2026-11-13: its 89 probe prologues are in the bytes table now (patch-bytes-check reads the kVf row macros)
export const ALWAYS_OFF: Record<string, string> = {
    EaDiag: "EA-only diagnostics, log only, minimal ini only",
};
// single keys the rc ini zeroes in a kept section: on in the Steam ini, not yet run on EA
// The other rows came with the merge of main (2026-11-06): on in the Steam ini, off on the port, never run on EA. Each leaves here after its EA smoke.
// [UnseenRootMotion] Mode left 2026-11-13: all 29 unseenrm.cpp addresses compared on the decrypted exe (code 12 instructions,
// the steering slot 0x10445C0 -> 0x108F5D0 holds 0x954C70 = TS3A(0x954580)), every byte expectation ok or ported
// [Diag] ModTimeHz left 2026-12-11 (ea-parity-v034, docs/51 §827): held 0 since 2026-12-03 (docs/369 §6); it only sets the
// sampler rate of [Diag] ModTime, which ships 0 on both builds, so the Steam 10 is inert until a player turns ModTime on
export const RC_ZERO_KEYS: Record<string, string[]> = {};
const rcZeroKey = (sec: string, key: string) => (RC_ZERO_KEYS[sec] ?? []).includes(key);
// One key of a section that is clean otherwise: its unresolved rows zero that key on EA instead of flagging the whole file (eafix.cpp, wastar.cpp,
// rtoro.cpp and idlero.cpp hold other, working features). The key comes back by itself once port-run resolves its addresses.
export const KEY_ADDRS: Record<string, number[]> = {
    "EaCrashFixes.ThumbPoseBones": [0x00D5B708, 0x00D5B768, 0x00D5B7A1, 0x00FC2D30], "EaCrashFixes.LotGridMiss": [0x0082B608, 0x0082B7F4],
    "RouteToObjRO.Tail": [0x00686A90, 0x0082A780, 0x01003D7C],
    // v0.3.1 EA run 2026-11-23: both ON in the EA ini while the asi logged SKIP at 0x00000000 (rows unresolved, docs/293 §6)
    "EaCrashFixes.SavedFrameGuard": [0x00D84360, 0x00E52B90],
    "RouteAsync.TaskServe": [0x00D7F000, 0x00D7FA74, 0x00D7FB53, 0x00D7FE01, 0x00D800FC],
    // [OutfitFirst] (docs/684 §9, master 1123c): its own 3 rows, unresolved on EA (it SKIPs); without this, thumbstall.cpp counts as
    // bad and zeroes [ThumbStall] too
    "OutfitFirst.Enabled": [0x005E4EB0, 0x006DD160, 0x006F4926],
    "IdleCheckRO.SiteC": [0x00620D20, 0x00624F70, 0x00652470, 0x0075598B, 0x00755A12, 0x00755A6D, 0x00755A82, 0x00755A97],
    // master fold 2026-11-15 (docs/232 §8): master code newer than rc1111g, no EA 1.69 rows yet; each feature also SKIPs in the EA
    // asi. RacesBits01 and SatbColdPark name no ini key (RacesBits01 resolved 2026-11-23, kept as a guard; the cold park is not
    // switched): they only keep autraces.cpp and satb.cpp from zeroing the whole [AutShadow]
    "AutShadow.RacesBits01": [0x004D9AD0, 0x007935B0, 0x008A79B0, 0x009B0530, 0x00C88D80, 0x00D79CA0, 0x0114C908, 0x0114CA08, 0x0114CA0C, 0x011AF670, 0x011C7984, 0x011CB928, 0x011CC928, 0x011CC964, 0x011CDD00, 0x011CE2D0, 0x011CF490, 0x011D3E28, 0x011D4068, 0x011D4BC0, 0x011D6A78, 0x011D7518, 0x011D8888, 0x011D9848, 0x011DA058, 0x011E8FA8, 0x011E8FC0, 0x011E8FC4, 0x011E90F8, 0x011E9290, 0x011E92A8, 0x011E94F8, 0x011E96C1, 0x011EB490, 0x011EBAE0, 0x011ECEED, 0x011ED780, 0x011EE140, 0x011EE520, 0x011EE528, 0x011EE54C, 0x011EE550, 0x011EE554, 0x011EE558, 0x011EE55C, 0x011EE560, 0x011EE564, 0x011EE568, 0x011EE56C, 0x011EE570, 0x011EE574, 0x011EE578, 0x011EE57C, 0x011EE580, 0x011EE584, 0x011EE588],
    "AutShadow.SatbColdPark": [0x011F4130, 0x011F43E4, 0x011F4574, 0x011F45A0],
    "MonoThread.QuitStop": [0x00E534D0],
    "MonoJit.BoundCall": [0x00DA4200, 0x00DBFAE0, 0x00DBFBF0, 0x00DDD880, 0x00DDD900],
    "RouteAsync.FbApplyLog": [0x00631A60, 0x00C68960],
    "ResourceCache.TrimAfterCleanup": [0x00FFE2F0],
    "ResourceCache.TrimEveryMin": [0x00FFE2F0],
    "EaCrashFixes.HeightsInfLoop": [0x0064CEBA, 0x0064CEC0, 0x0064CF55, 0x0064D275],
    "EaCrashFixes.BridgeHeightNaN": [0x00B745A0, 0x00C6133B, 0x00C61342, 0x00C6137B, 0x00C6A46B, 0x00C6A472, 0x00C6A4B3, 0x00C6A709, 0x00C6A710, 0x00C6A772],
    "EaCrashFixes.LotLevelPastEnd": [0x00AB70B0, 0x010652D4],
    "EaCrashFixes.FglStaleObject": [0x00B11A95, 0x00B11A9C, 0x00B11ABF],
    // devlist.cpp (docs/51 §847): no EA 1.69 address yet, the asi SKIPs; unkeyed since 2026-12-13, its 2 rows zeroed all of [EaCrashFixes]
    "EaCrashFixes.DeviceListLock": [0x00610500, 0x00610550],
    // taskseam.cpp's 4 rows serve [Diag] TaskSeam only (NonSimSplit needs it and SKIPs by itself); modtime.cpp ([Diag] ModTime) is clean
    "Diag.TaskSeam": [0x00D748C2, 0x00D80D14, 0x00E6F720, 0x00EA1090],
};
// Keys whose code the EA asi compiles out or stands down (#ifdef TS3A_TABLE / ts3a_noaddr): the EA asi logs SKIP, so every EA
// ini writes them 0, never on. Found by eaSkipKeys in the cpp SKIP lines that name "([Section] Key / Key2)" and say
// "no EA 1.69 address" or "Steam 1.67 only" (no key = Enabled); EA_SKIP_KEYS holds the SKIP lines that name no section:
// [SKIP text in the source, why]. A key is zeroed only while its SKIP text is still in a cpp, so mapping the site for EA
// (which removes that SKIP line) turns the key back on without editing this list.
export const EA_SKIP_KEYS: Record<string, [string, string]> = {
    "EaCrashFixes.SlaveUnlink": ["SKIP ea fix SlaveUnlink / DeadSlaveTrip: no EA 1.69 address", "eafix.cpp ApplySlaveLink: ts3a_noaddr return on EA (docs/232 §8)"],
    "EaCrashFixes.DeadSlaveTrip": ["SKIP ea fix SlaveUnlink / DeadSlaveTrip: no EA 1.69 address", "eafix.cpp ApplySlaveLink: ts3a_noaddr return on EA (docs/232 §8)"],
    "EaCrashFixes.VbFreeDelayMs": ["Steam 1.67 only, no EA 1.69 rows", "eafix.cpp ApplyVbFreeDelay: #ifndef TS3A_TABLE (docs/67 §44)"],
    "CrashForensics.VbGuard": ["SKIP crash forensics VB guard: Steam 1.67 only", "crashfx.cpp VbInstall: #ifndef TS3A_TABLE (docs/67 §44)"],
    "WaterGrid.Prof": ["SKIP water grid prof: Steam 1.67 only", "watergrid.cpp ApplyWaterGrid: #ifdef TS3A_TABLE SKIP"],
};
// EA_SKIP_KEYS entries whose SKIP text is in the given source text
export const handSkipKeys = (src: string) => Object.entries(EA_SKIP_KEYS).filter(([, [m]]) => src.includes(m)).map(([k]) => k);
// cpp text without the lines of retail-only blocks (`#ifdef TS3A_RETAIL`, or `#if` with `defined(TS3A_RETAIL)` not negated and no
// `||`) up to their #else / #elif / #endif: a SKIP there is retail 1.67's stand-down, never compiled into the EA asi
export const dropRetailOnly = (cpp: string) => {
    const out: string[] = [];
    let depth = 0, skipAt = 0;  // skipAt: depth of the retail-only block being dropped (0 = none)
    for (const l of cpp.split("\n")) {
        const d = /^\s*#\s*(ifdef|ifndef|if|elif|else|endif)\b(.*)/.exec(l);
        if (d && d[1].startsWith("if")) {
            depth++;
            const retail = d[1] === "ifdef" ? /^\s*TS3A_RETAIL\b/.test(d[2])
                : d[1] === "if" && /(?<!!\s*)defined\s*\(\s*TS3A_RETAIL\s*\)/.test(d[2]) && !d[2].includes("||");
            if (!skipAt && retail) { skipAt = depth; continue; }
        } else if (d && skipAt === depth) { if (d[1] === "endif") depth--; skipAt = 0; continue; }
        else if (d && d[1] === "endif") depth--;
        if (!skipAt) out.push(l);
    }
    return out.join("\n");
};
// "Section.Key" named by EA SKIP lines in one cpp file's text; EA_SET keys are skipped (AutShadow.Races: bits 0-1 SKIP, bit 2 runs)
export const eaSkipKeys = (cpp: string) => new Set([...dropRetailOnly(cpp).matchAll(/Log\("SKIP [^"\n]*?\(\[(\w+)\](?: (\w+(?: \/ \w+)*))?[^)"\n]*\)[^"\n]*(?:no EA 1\.69 address|(?:Steam|TS3W) 1\.67 only)/g)]
    .flatMap((m) => (m[2] ?? "Enabled").split(" / ").map((k) => m[1] + "." + k)).filter((k) => EA_SET[k] === undefined));
const keyed = new Set(Object.values(KEY_ADDRS).flat());
// a parenthesised note may sit before the kind: `// unresolved: 0x00869360 (docs/51 ...) no-ea-1.69-address native/ts3native/f.cpp`
const unresolvedRows = (addrHdr: string) => [...addrHdr.matchAll(/^\/\/ unresolved: (\S+) (?:\([^)\n]*\) )?\S+ (?:native\/ts3native\/)?([\w-]+\.(?:cpp|h))/gm)];
// "Section.Key" of every key with an unresolved address
export const keysOff = (addrHdr: string) => { const un = new Set(unresolvedRows(addrHdr).map((m) => parseInt(m[1], 16))); return new Set(Object.keys(KEY_ADDRS).filter((k) => KEY_ADDRS[k].some((a) => un.has(a)))); };
// EA-only shipped defaults: values both EA inis take in place of the Steam ini's (sections that are not zeroed only); the Steam
// ts3native.ini keeps its own value (main ships 1024 too since Run 8q, window mode). BlackListCapKB: docs/232 Run 8n/8o, Run 8p (no leak).
// ThreadStack.Skip: SimulatorThread_Proc, a runtime string the address table cannot rewrite; the Steam value left the EA sim thread capped.
// AutShadow.Races left 2026-11-23 (ea169-parity-a): bits 0-1 have EA 1.69 rows now, the rc ini ships the Steam value
export const EA_SET: Record<string, string> = { "GC.BlackListCapKB": "1024", "ThreadStack.Skip": "0x76C360" };
// EA-port-only keys (TS3N_EA_PORT in ts3addr.h: compiled into the EA asi only, so the Steam ts3native.ini has no line for them):
// appended to the end of their section; a section ts3native.ini lacks goes at the end of the file. Values as the v0.2.10 EA
// rc ini shipped them: ImageGuard off
// (build.yml ALLOW_ON turns it on in the minimal ini, as on v0.2.10 EA).
export const EA_ADD: Record<string, string[]> = {
    ImageGuard: [
        "; EA build only. Size check on the raster buffer of the game's image decode (docs/232 Run 8d, imgguard.cpp). The",
        "; decode (PNG, JPEG, DDS, TGA, BMP, GIF) sizes its pixel buffer as (bits per pixel / 8) * width * height from the image",
        "; header, unchecked: a huge or corrupt image asked for ~1.9 GB at the main menu on the EA app build (run 8c), the",
        "; allocation failed and the game crashed in msvcr80. Every decode of LogMB or more is logged as an \"IMAGEGUARD\" line",
        "; (size, codec, resource key when the caller has one, caller address). Over MaxMB, or a size that wraps in 32 bits:",
        "; \"IMAGEGUARD REJECT\", and the decode returns its normal failure, so the game skips that image instead of crashing.",
        "Enabled=0", "LogMB=64", "MaxMB=512",
    ],
};
// ts3native.ini lines with EA_ADD in place (blank lines before the next section stay after the added keys)
export function addEaKeys(lines: string[], add: Record<string, string[]> = EA_ADD): string[] {
    const out: string[] = [], done = new Set<string>();
    let sec = "", tail: string[] = [];
    const flush = () => { if (add[sec] && !done.has(sec)) out.push(...add[sec]), done.add(sec); out.push(...tail); tail = []; };
    for (const l of lines) {
        const m = /^\[(\w+)\]/.exec(l);
        if (m) { flush(); sec = m[1]; out.push(l); continue; }
        if (l.trim() === "") tail.push(l); else { out.push(...tail, l); tail = []; }
    }
    flush();
    for (const s of Object.keys(add)) if (!done.has(s)) out.push("", "[" + s + "]", ...add[s]);
    return out;
}
// the player test build's settings on top of the rc ini (docs/232 "Test build"): the crash guard ([MemDiag] Blockers and
// [Decompress] RepeatLog are ea169-port only, not in the v0.2.11 tree)
export const TEST_SET: Record<string, string> = { "CrashReport.Enabled": "1" };
// a file that only serves one key group of a section (GC: memexp.cpp reads SqrtHeapLimit, shipped 0) does not count for that section
// Rewind: dxdiagcache.cpp reads only [Rewind] Park (test-only ping-loop skip); its unresolved row is [Startup] DxDiagCache's
export const IGNORE_FILE: Record<string, string[]> = { GC: ["memexp.cpp"], Rewind: ["dxdiagcache.cpp"] };
// ini sections (EA_ADD included) with no tools/ini-sections.json entry: an unmapped section would count as clean and keep its shipped values on EA
export const unmapped = (sections: string[], map: Record<string, string[]>) => sections.filter((s) => !map[s] && !EA_ONLY.has(s));
const RG = ["RouteGate", "RouteAsync"];
export const DEPENDS: Record<string, string[]> = {
    RouteGate: ["RouteAsync"], RouteAsync: ["RouteGate"], Discourage: RG, RouteSnap: RG, Watchpoint: ["RouteSnap"],
    SteerRO: RG, FpRebuildLock: RG, LotFrontDoorRO: RG, ObstructedRO: RG, AvoidRO: RG, RouteToObjRO: [...RG, "SlotEnabledRO"], PlacementRO: RG, PlaceTestRO: RG, EditPathRO: RG, ConnRoomsRO: RG,
    GoalValidRO: RG, IdleCheckRO: RG, SlotEnabledRO: RG, Gate0RO: RG, ProbeP1b: RG, LocoWindow: RG, ProbeP10: RG,
    UnseenProbe: ["RouteAsync"], UnseenThrottle: ["RouteAsync"], UnseenFallback: ["RouteAsync"], HitchAttr: ["RouteAsync"],
    CellMemoProbe: ["RouteJobPhases"], SaveFlush: ["SaveWrite"], Compaction: ["UserDiag", "SaveWrite"], MemDiag: ["UserDiag"], AutShadow: ["MonoThread", "RouteSnap"],
    WorldPrecompute: ["WaterJps"],
};

export type Row = { section: string; shipped: string; state: "kept" | "zeroed"; reason: string };

// files whose table has a problem: `// unresolved: 0x.. kind native/ts3native/f.cpp:12` and `// bytes-bad: kind 0x.. f.cpp:12`; a flagged .h flags the cpp files including it
export function badFiles(addrHdr: string, bytesHdr: string, includes: Map<string, string[]>): Map<string, string> {
    const bad = new Map<string, string>();
    const add = (f: string, why: string) => { for (const g of [f, ...(includes.get(f) ?? [])]) if (!bad.has(g)) bad.set(g, why); };
    for (const m of unresolvedRows(addrHdr)) if (!keyed.has(parseInt(m[1], 16))) add(m[2], "unresolved row");
    for (const m of bytesHdr.matchAll(/^\/\/ bytes-bad: (\S+) \S+ ([\w-]+\.(?:cpp|h))/gm)) add(m[2], "bytes " + m[1]);
    return bad;
}

export function rcPlan(sections: string[], enabled: Record<string, string>, map: Record<string, string[]>, bad: Map<string, string>): Row[] {
    const why = new Map<string, string>();
    for (const s of sections) {
        if (ALWAYS_OFF[s]) { why.set(s, "always off: " + ALWAYS_OFF[s]); continue; }
        const hit = (map[s] ?? []).filter((f) => bad.has(f) && !(IGNORE_FILE[s] ?? []).includes(f));
        if (hit.length) why.set(s, hit.map((f) => `${f} (${bad.get(f)})`).join(", "));
    }
    for (let changed = true; changed;) {
        changed = false;
        for (const s of sections) {
            const dep = (DEPENDS[s] ?? []).find((d) => why.has(d));
            if (!why.has(s) && dep) { why.set(s, "depends on [" + dep + "], zeroed"); changed = true; }
        }
    }
    return sections.map((s) => ({ section: s, shipped: enabled[s] ?? "-", state: why.has(s) ? "zeroed" : "kept", reason: why.get(s) ?? "files clean" }));
}

// integer keys of the listed sections become 0 (TailPad/InitobjFix run independent of Enabled); paths and names stay
function render(lines: string[], zero: (sec: string) => boolean, force: (sec: string) => boolean, zeroKey: (sec: string, key: string) => boolean = () => false, set: Record<string, string> = {}): string {
    let sec = "";
    return lines.map((l) => {
        const m = /^\[(\w+)\]/.exec(l);
        if (m) { sec = m[1]; return l; }
        if (force(sec) && /^Enabled=/.test(l)) return "Enabled=1";
        const k = /^(\w+)=-?\d+\s*$/.exec(l);
        if (k && (zero(sec) || zeroKey(sec, k[1]))) return k[1] + "=0";
        const v = k ?? /^(\w+)=0x[0-9A-Fa-f]+\s*$/.exec(l);  // a hex value is an address: settable, never zeroed
        return v && set[sec + "." + v[1]] !== undefined ? v[1] + "=" + set[sec + "." + v[1]] : l;
    }).join("\r\n");
}

// the ini EA players get (ts3native-ea169-rc.ini); queue.ts compares release queues with it
export function eaRcIni(l = load()): string {
    const zeroed = new Set(rcPlan(l.sections, l.enabled, l.map, l.bad).filter((r) => r.state === "zeroed").map((r) => r.section));
    return render(l.ini, (s) => zeroed.has(s), () => false, (s, k) => rcZeroKey(s, k) || l.off.has(s + "." + k) || l.skip.has(s + "." + k), EA_SET);
}

function load() {
    const ini = addEaKeys(readFileSync(join(SRC, "ts3native.ini"), "utf8").split(/\r?\n/));
    const sections: string[] = [], enabled: Record<string, string> = {};
    let sec = "";
    for (const l of ini) { const m = /^\[(\w+)\]/.exec(l); if (m) { sec = m[1]; sections.push(sec); } const e = /^Enabled=(-?\d+)/.exec(l); if (e && sec) enabled[sec] = e[1]; }
    const includes = new Map<string, string[]>(), skip = new Set<string>();
    let all = "";
    for (const f of readdirSync(SRC).filter((f) => f.endsWith(".cpp"))) {
        const t = readFileSync(join(SRC, f), "utf8");
        for (const m of t.matchAll(/^#include "([\w-]+\.h)"/gm)) includes.set(m[1], [...(includes.get(m[1]) ?? []), f]);
        for (const k of eaSkipKeys(t)) skip.add(k);
        all += t;
    }
    for (const k of handSkipKeys(all)) skip.add(k);
    const map = JSON.parse(readFileSync(join(repo, "tools", "ini-sections.json"), "utf8"));
    const miss = unmapped(sections, map);
    if (miss.length) throw new Error("ini sections missing from tools/ini-sections.json (rebuild it, see its _how): " + miss.join(" "));
    const addrHdr = readFileSync(join(SRC, "ts3addr-ea169.h"), "utf8"), bad = badFiles(addrHdr, readFileSync(join(SRC, "ts3bytes-ea169.h"), "utf8"), includes);
    return { ini, sections, enabled, map, bad, off: keysOff(addrHdr), skip };
}

function selfCheck() {
    const ok = (c: boolean, w: string) => { if (!c) { console.error("ea-ini self-check FAILED: " + w); process.exit(1); } };
    const bad = badFiles("// unresolved: 0x00000001 missing native/ts3native/a.cpp:3\n// unresolved: 0x2 xref-none native/ts3native/h.h:1\n", "// bytes-bad: mismatch 0x3 b.cpp:9\n", new Map([["h.h", ["c.cpp"]]]));
    ok([...bad.keys()].sort().join() === "a.cpp,b.cpp,c.cpp,h.h", "badFiles " + [...bad.keys()]);
    const kh = "// unresolved: 0x0082B608 no-ea-evidence native/ts3native/wastar.cpp:197\n";
    ok(badFiles(kh, "", new Map()).size === 0 && [...keysOff(kh)].join() === "EaCrashFixes.LotGridMiss" && keysOff("").size === 0, "keyed row");
    const map = { A: ["a.cpp"], B: ["ok.cpp"], E: ["b.cpp", "ok.cpp"], RouteGate: ["ok.cpp"], RouteAsync: ["a.cpp"], AvoidRO: ["ok.cpp"], GC: ["memexp.cpp", "ok.cpp"] };
    const r = rcPlan(["A", "B", "EaDiag", "E", "RouteGate", "RouteAsync", "AvoidRO", "GC"], { A: "1", B: "1" }, map, new Map([...bad, ["memexp.cpp", "unresolved row"]]));
    const st = Object.fromEntries(r.map((x) => [x.section, x.state]));
    ok(st.A === "zeroed" && st.B === "kept" && st.EaDiag === "zeroed" && !ALWAYS_OFF.Verify && st.E === "zeroed" && st.RouteGate === "zeroed" && st.AvoidRO === "zeroed" && st.GC === "kept", "plan " + JSON.stringify(st));
    ok(render(["[A]", "Enabled=1", "Path=x", "[B]", "Enabled=0"], (s) => s === "A", (s) => s === "B") === "[A]\r\nEnabled=0\r\nPath=x\r\n[B]\r\nEnabled=1", "render");
    ok(!["SteerRO", "FpRebuildLock", "Watchpoint", "RouteToObjRO", "MemDiag"].some((s) => ALWAYS_OFF[s]), "docs/238 sections allowed");
    ok(render(["[GC]", "Enabled=1", "BlackListCapKB=0", "[Z]", "BlackListCapKB=0"], () => false, () => false, undefined, EA_SET) === "[GC]\r\nEnabled=1\r\nBlackListCapKB=1024\r\n[Z]\r\nBlackListCapKB=0", "render set");
    ok(/^BlackListCapKB=1024\s*$/m.test(render(readFileSync(join(SRC, "ts3native.ini"), "utf8").split(/\r?\n/), () => false, () => false, rcZeroKey, EA_SET)), "EA rc ini must carry BlackListCapKB=1024");
    ok(/^Skip=0x76C360\s*$/m.test(render(readFileSync(join(SRC, "ts3native.ini"), "utf8").split(/\r?\n/), () => false, () => false, rcZeroKey, EA_SET)), "EA rc ini exempts the EA sim thread");
    const rc = render(readFileSync(join(SRC, "ts3native.ini"), "utf8").split(/\r?\n/), () => false, () => false, rcZeroKey, EA_SET);
    ok(/^Light=(\d)/m.exec(rc.slice(rc.indexOf("\r\n[MemDiag]\r\n")))?.[1] === "1", "EA rc ini keeps [MemDiag] Light=1");
    const test = render(readFileSync(join(SRC, "ts3native.ini"), "utf8").split(/\r?\n/), () => false, () => false, rcZeroKey, { ...EA_SET, ...TEST_SET }).split("\r\n");
    const base = rc.split("\r\n"), changed = test.filter((l, i) => l !== base[i]);
    ok(test.length === base.length && [...changed].sort().join() === Object.entries(TEST_SET).map(([k, v]) => k.split(".")[1] + "=" + v).sort().join(), "test ini differs from rc only by TEST_SET: " + changed);
    ok(addEaKeys(["[A]", "x=1", "", "[B]", "y=1"], { A: ["k=2"], C: ["z=3"] }).join() === "[A],x=1,k=2,,[B],y=1,,[C],z=3", "addEaKeys");
    const eaRc = render(addEaKeys(readFileSync(join(SRC, "ts3native.ini"), "utf8").split(/\r?\n/)), () => false, () => false, rcZeroKey, EA_SET);
    ok(/^SimNoTexture=1\s*$/m.test(eaRc) && /\r\n\[ImageGuard\]\r\n(;[^\r]*\r\n)*Enabled=0\r\n/.test(eaRc), "EA rc ini: SimNoTexture=1, [ImageGuard] Enabled=0");
    const sk = eaSkipKeys('Log("SKIP a ([A] X / Y): no EA 1.69 address");\nLog("SKIP b ([B]): Steam 1.67 only");\nLog("SKIP d ([D]): bytes checked on TS3W 1.67 only");\nLog("SKIP c ([C] Z): bytes differ");\nLog("SKIP r ([GC] BlackListCapKB, cap): no EA 1.69 address");');
    ok([...sk].sort().join() === "A.X,A.Y,B.Enabled,D.Enabled", "eaSkipKeys " + [...sk]);
    const rs = eaSkipKeys(['#if defined(TS3A_TABLE) && defined(TS3A_RETAIL)', 'Log("SKIP r ([R]): TS3W 1.67 only");', '#ifdef X', '#endif', '#else',
        'Log("SKIP e ([E]): no EA 1.69 address");', '#endif', '#ifdef TS3A_RETAIL', 'Log("SKIP q ([Q]): Steam 1.67 only");', '#endif',
        '#if defined(TS3A_TABLE) && !defined(TS3A_RETAIL)', 'Log("SKIP n ([N]): no EA 1.69 address");', '#endif',
        '#if defined(TS3N_EA_PORT) || defined(TS3A_RETAIL)', 'Log("SKIP o ([O]): no EA 1.69 address");', '#endif', 'Log("SKIP t ([T]): Steam 1.67 only");'].join("\n"));
    ok([...rs].sort().join() === "E.Enabled,N.Enabled,O.Enabled,T.Enabled", "eaSkipKeys ignores retail-only blocks " + [...rs]);
    // the real sources: keys the EA asi SKIPs come out 0 in the rc ini (they were on until 2026-11-23)
    const L = load(), z = (s: string, k: string) => L.off.has(s + "." + k) || L.skip.has(s + "." + k);
    ok(L.skip.has("Startup.DxDiagCache") && L.skip.has("ResourceCache.TrimEveryMin"), "scan finds the named SKIP keys");
    const eaFix = render(L.ini, () => false, () => false, (s, k) => rcZeroKey(s, k) || z(s, k), EA_SET).split("\r\n[EaCrashFixes]\r\n")[1].split("\r\n[")[0];
    ok(handSkipKeys('Log("SKIP crash forensics VB guard: Steam 1.67 only");').join() === "CrashForensics.VbGuard", "hand list follows its SKIP text");
    ok(handSkipKeys("mapped now, no SKIP line").length === 0, "hand list retires once the SKIP line is gone");
    for (const k of ["SlaveUnlink", "DeadSlaveTrip", "VbFreeDelayMs"]) if (L.skip.has("EaCrashFixes." + k)) ok(new RegExp("^" + k + "=0\\s*$", "m").test(eaFix), "EA rc ini [EaCrashFixes] " + k + " must be 0");
    ok(badFiles("// unresolved: 0x00869360 (docs/51 I-604-8: EA 0x8680B0 likely, inferred) no-ea-1.69-address native/ts3native/n.cpp (docs/670)\n", "", new Map()).has("n.cpp"), "trailer with a note before the kind");
    ok(/^ModTimeHz=10\s*$/m.test(render(L.ini, () => false, () => false, rcZeroKey, EA_SET)), "EA rc ini ships the Steam [Diag] ModTimeHz=10");
    // a whole section may go 0 on EA only when it is named here: one new unresolved row must not turn working fixes off unseen
    const zeroedOk = ["RouteSpeed", "Crash2Diag", "FglProf", "FglFacing", "FglMemo", "FglInside", "WaterGrid", "CreateSplit", "MonoDiag", "Startup"];
    const lost = rcPlan(L.sections, L.enabled, L.map, L.bad).filter((x) => x.state === "zeroed" && !zeroedOk.includes(x.section));
    ok(lost.length === 0, "whole section 0 on EA (give the row its key in KEY_ADDRS, or name the section in zeroedOk): " + lost.map((x) => `[${x.section}] ${x.reason}`).join("; "));
    ok(unmapped(["A", "EaDiag", "B"], { B: ["b.cpp"] }).join() === "A", "unmapped section guard");
    console.log("ea-ini self-check: ok");
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
    const { values: v } = parseArgs({ options: { out: { type: "string" }, md: { type: "string" }, "self-check": { type: "boolean" } } });
    if (v["self-check"]) selfCheck();
    else {
        const { ini, sections, enabled, map, bad, off, skip } = load();
        // a raw TS3W address in __asm keeps its Steam value on EA (ThumbStall 0xD5A9D2 crash): no EA ini until it is per-build
        const asm = rawAsmRows(sourceFiles().flatMap((f) => { const t = readFileSync(join(SRC, f), "utf8"); return generated(t) || eaOnly(t) ? [] : scanText(t, f); }));
        if (asm.length) throw new Error("raw TS3W address in inline asm (per-build literal under #ifdef TS3A_TABLE + static_assert, as mintcall.cpp): " + asm.map((r) => `${r.file}:${r.line} ${r.lit}`).join(", "));
        const zeroKey = (s: string, k: string) => off.has(s + "." + k) || skip.has(s + "." + k);
        const on = (process.env.ALLOW_ON ?? "").split(" ").filter(Boolean), allow = (process.env.ALLOW ?? "").split(" ").filter(Boolean).concat(on);
        for (const s of allow) {
            if (!map[s]) throw new Error(`[${s}] is not in tools/ini-sections.json`);
            const hit = EA_ONLY.has(s) ? [] : map[s].filter((f: string) => bad.has(f));
            if (hit.length) throw new Error(`[${s}] reads ${hit.join(", ")}, which has unresolved (0) or bytes-bad rows in the EA tables: it cannot be on for EA`);
        }
        const out = v.out ?? join(SRC, "out-ea169");
        mkdirSync(out, { recursive: true });
        writeFileSync(join(out, "ts3native-ea169.ini"), render(ini, (s) => !allow.includes(s), (s) => on.includes(s), zeroKey, EA_SET));
        console.log(`minimal ini: on = ${allow.map((s) => "[" + s + "]").join(" ")}; ${bad.size} source files have unresolved or bytes-bad rows`);
        const plan = rcPlan(sections, enabled, map, bad), zeroed = new Set(plan.filter((r) => r.state === "zeroed").map((r) => r.section));
        writeFileSync(join(out, "ts3native-ea169-rc.ini"), eaRcIni());
        writeFileSync(join(out, "ts3native-ea169-test.ini"), render(ini, (s) => zeroed.has(s), () => false, (s, k) => rcZeroKey(s, k) || zeroKey(s, k), { ...EA_SET, ...TEST_SET }));
        for (const r of plan) console.log(`rc [${r.section}] shipped Enabled=${r.shipped}: ${r.state}${r.state === "zeroed" ? " (" + r.reason + ")" : ""}`);
        console.log(`keys off for unresolved rows: ${[...off].join(" ") || "none"}`);
        console.log(`keys off for EA SKIP code paths: ${[...skip].join(" ")}`);
        console.log(`rc ini: ${plan.length - zeroed.size} sections kept as shipped (Enabled=1: ${plan.filter((r) => r.state === "kept" && r.shipped === "1").map((r) => r.section).join(" ")}), ${zeroed.size} zeroed`);
        if (v.md) writeFileSync(v.md, "| section | shipped Enabled | rc state | reason |\n|---|---|---|---|\n" + plan.map((r) => `| [${r.section}] | ${r.shipped} | ${r.state} | ${r.reason} |`).join("\n") + "\n");
    }
}
// mutant: ["dependent section kept","if (!why.has(s) && dep)","if (false && dep)"]
// mutant: ["flagged header does not flag its includers","for (const g of [f, ...(includes.get(f) ?? [])])","for (const g of [f])"]
// mutant: ["always-off list ignored","if (ALWAYS_OFF[s]) {","if (false) {"]
// mutant: ["ignored file zeroes its section"," && !(IGNORE_FILE[s] ?? []).includes(f)",""]
// mutant: ["unmapped section counts as clean","sections.filter((s) => !map[s] && !EA_ONLY.has(s))","sections.filter((s) => false)"]
// mutant: ["keyed row flags the whole file","if (!keyed.has(parseInt(m[1], 16))) add(m[2]","add(m[2]"]
// mutant: ["one unresolved row zeroes [EaCrashFixes]","\"EaCrashFixes.DeviceListLock\": [0x00610500, 0x00610550],",""]
