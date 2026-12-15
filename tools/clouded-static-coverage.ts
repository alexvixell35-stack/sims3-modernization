// Static diff coverage of clouded load (docs/370 §150): for every object kind each lot holds in the world file, does the page-out ->
// page-in path and its census / diff cover it, and how. Offline: world files, the install's product OBJKs, the decompiled scripts and
// our own clouded sources (the rules are read from CloudedCore.cs, RecloudCore.cs, CloudedSpawnGateCore.cs, CloudedRecloud.cs,
// CloudedBornScript.cs, so a rule change shows here without editing this tool). No game run.
//
//   node tools/clouded-static-coverage.ts [--worlds-dir game-copy/worlds/ea] [--game <TS3 install, product OBJKs only, read-only>]
//        [--decomp game-copy/decompiled] [--decomp-extra game-copy/decompiled-cc] [--atlas <boundless-atlas dir>] [--rv-save <Rivervue .nhd>] [--rv-cc <Mods\Packages\Rivervue>]
//        [--csv docs/data/clouded-static-coverage-1208.csv] [--md docs/data/clouded-static-coverage-1208.md] [--houseboats]   (count houseboat units: kCloudedHouseboats on, docs/370 §174)
//   node tools/clouded-static-coverage.ts --self-check        synthetic fixtures, no game data
//
// Lever set: every clouded integration lever the scan models is on (houseboats, world types + 3b, de-sim + apartments, ownables,
// tombs, festivals, reader proxy, future / small replays, spawners, time portal, urns, time statue), as the integration builds test.
// Status per kind (first match, CloudedCore.ClassifyHooks order where it applies):
//   kept         lot held by a pin / rule (nothing pages), a per-object keep (§56), or inventory contents kept live (RecloudCore)
//   remade       native create path rebuilds it from the world file; OnStartup / lot managers / EnsureLotObjects remake its state
//   replayed     an RP rule: our page-in replays EA's world-start fixup for it (CloudedReplay / Cb*Replay)
//   WBD replay   IHasWorldBuilderData: the page-in replays the world-builder step (H2)
//   spawner rule spawner kinds (H6): spawner replayed / kept, spawns cleared and blocked while clouded (spawn gate §106)
//   restored fx  owner of a persisted VisualEffect field created only while the field is null: RcRestoreFx (§121) on re-cloud
//   excluded     a census rule leaves its difference out on purpose (RecloudCore kStateFxOwners / kStartupFxOwners, §117)
//   missing-content  the product or script class is in nothing the game reads (absent store item, empty key, class gone from the assembly):
//                the game drops / cannot script it at world load and page-in alike; listed apart and kept as live cover items
//   NOT COVERED  no rule reaches it (class or product unknown offline, foreign-assembly class decided only live)
// Script-less OBJK products (no scriptClass key) count as native objects, remade like a native-only entry (§151).
import assert from 'node:assert/strict';
import { closeSync, existsSync, readdirSync, readFileSync, readSync, statSync, writeFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { readIndex, refpack, type Entry } from './extract-assemblies.ts';
import {
  CC_OVERRIDES, DS, FR, HB, HB_EXCL, Hierarchy, NOSCRIPT_OBJK, OWN, RP, SP, SPW, SR, TP, TS, UR, WBFORCE, hookTables, hooksOf, keyTable, objectKeyStarts,
  packageIndex, productClasses, scanWorld, type LotRow, type Script, type Tuning,
} from './clouded-world-scan.ts';

const ROOT = resolve(import.meta.dirname, '..');
const T_OBJLIST = 0x4d1a5589, T_REFS = 0x05ed1226, G_REFS = 0xf0b54d, T_LOT = 0xd063545b, T_OBJS = 0x06b981ed, T_OBJK = 0x02dc343f, T_OBJD = 0x319e4f1d;
const last = (c: string) => c.split(/[.+]/).pop()!;
const unpack = (raw: Buffer, e: Entry) => e.compressed === 0xffff ? refpack(raw) : raw;

// ---- our rules, read from the sources --------------------------------------------------------------------------------------------
export type Rules = { h3: Map<string, string>; h7: Set<string>; h1: string[]; h9: string[]; stateFx: string[]; startupFx: string[];
  gateExclude: string[]; gateOneShot: string[]; fxRestore: boolean; bornBind: boolean; cite: Map<string, string> };
// `name = { "A", "B" }` (C# array initialiser) -> its strings
export function strArray(src: string, name: string): string[] {
  const m = new RegExp(`\\b${name}\\s*=\\s*\\{([^}]*)\\}`).exec(src);
  return m ? [...m[1].matchAll(/"(\w+)"/g)].map(x => x[1]) : [];
}
const lineOf = (src: string, needle: string) => { const i = src.indexOf(needle); return i < 0 ? 0 : src.slice(0, i).split('\n').length; };
export function readRules(srcDir: string): Rules {
  const rd = (f: string) => existsSync(join(srcDir, f)) ? readFileSync(join(srcDir, f), 'utf8') : '';
  const core = rd('CloudedCore.cs'), rc = rd('RecloudCore.cs'), gate = rd('CloudedSpawnGateCore.cs'), rcl = rd('CloudedRecloud.cs'), bs = rd('CloudedBornScript.cs');
  const ht = hookTables(core), RULE: Record<string, string> = { PIN: 'PIN', RP: 'RP', WF: 'WF', WHOLE: 'WHOLE', REC: 'REC', ENSURE: 'ENSURE', ENG: 'ENG' };
  const h3 = new Map([...ht.h3].map(([k, v]) => [k, RULE[v] ?? v]));
  const r: Rules = { h3, h7: ht.h7, h1: strArray(core, 'kH1Rec'), h9: strArray(core, 'kH9'), stateFx: strArray(rc, 'kStateFxOwners'), startupFx: strArray(rc, 'kStartupFxOwners'),
    gateExclude: strArray(gate, 'kExclude'), gateOneShot: strArray(gate, 'kOneShot'), fxRestore: /\bRcRestoreFx\b/.test(rcl), bornBind: /\bBsBind\b/.test(bs), cite: new Map() };
  const c = (k: string, f: string, s: string, n: string) => r.cite.set(k, `mods/ts3fixes/src/${f}:${lineOf(s, n)}`);
  c('h3', 'CloudedCore.cs', core, 'H3(kRulePin'); c('h7', 'CloudedCore.cs', core, 'sH7[c] = true'); c('h1', 'CloudedCore.cs', core, 'kH1Rec ='); c('h9', 'CloudedCore.cs', core, 'kH9 =');
  c('classify', 'CloudedCore.cs', core, 'public static HookResult ClassifyHooks(HookLevel[] chain, string[] ifaces, bool lifts, bool wbKnown, bool spawnerQuiet, bool aptUnit');
  c('stateFx', 'RecloudCore.cs', rc, 'kStateFxOwners ='); c('startupFx', 'RecloudCore.cs', rc, 'kStartupFxOwners ='); c('keptLive', 'RecloudCore.cs', rc, 'kNames =');
  c('gate', 'CloudedSpawnGateCore.cs', gate, 'kExclude ='); c('fxRestore', 'CloudedRecloud.cs', rcl, 'RcRestoreFx'); c('bornBind', 'CloudedBornScript.cs', bs, 'BsBind');
  if (!r.h1.length || !r.h9.length || !r.stateFx.length || !r.gateOneShot.length) throw new Error('clouded sources: a rule list did not parse (kH1Rec / kH9 / kStateFxOwners / kOneShot)');
  return r;
}

// ---- effects of a class, from its decompiled source ------------------------------------------------------------------------------
// Top-level (one tab) instance fields of type VisualEffect, VisualEffect[] or List<VisualEffect>. persisted = no [Persistable(false)]
// right above. guarded = a creation of the field (= VisualEffect.Create / = new List<VisualEffect> / = new VisualEffect[]) has a null
// guard on that field earlier in the same method (`F == null`, or `F != null ...` then return): §121's lost-effect shape
// (LoveTesterMachine.StartIdleFX, FishingSpot.StartActiveEffects). [inferred] text rule; RcRestoreFx itself reads fields by reflection.
// startup = that maker is OnStartup / OnLoad / OnCreation / OnLoadFixup (what a page-in runs; not ImportContent) or called from one (two call levels, same file):
// the effect exists in the idle state, so every page-out holds it (§121). Not startup = a state effect (broken, burning, in use) that is
// lost only when that state is on at the page-out.
export type Fx = { field: string; persisted: boolean; guarded: boolean; created: boolean; startup: boolean };
const FIELD = /^\t(?:private|protected|public|internal)(?: (?:readonly|new))* (VisualEffect(?:\[\])?|List<VisualEffect>) (\w+)(?: = [^;]*)?;/;
const METHOD = /^\t(?:public|private|protected|internal|override|static|virtual|\[)/;
export function fxFields(src: string): Fx[] {
  const L = src.replace(/\r/g, '').split('\n'), out: Fx[] = [], methods: { name: string; body: string }[] = [];
  L.forEach((l, i) => { if (METHOD.test(l)) methods.push({ name: /\b(\w+)\s*\(/.exec(l)?.[1] ?? '', body: '' }); else if (methods.length && i) methods[methods.length - 1].body += l + '\n'; });
  const reach = new Set(['OnStartup', 'OnLoad', 'OnCreation', 'OnLoadFixup']), names = new Set(methods.map(m => m.name));
  for (let d = 0; d < 2; d++) for (const m of methods.filter(m => reach.has(m.name))) for (const c of m.body.matchAll(/\b(\w+)\s*\(/g)) if (names.has(c[1])) reach.add(c[1]);
  L.forEach((l, i) => {
    const m = FIELD.exec(l); if (!m) return;
    const f = m[2], persisted = !/^\t\[Persistable\(false\)\]/.test(L[i - 1] ?? '');
    const make = new RegExp(`\\b${f}(?:\\[[^\\]]*\\])?\\s*=\\s*(?:VisualEffect\\.Create|new List<VisualEffect>|new VisualEffect\\[)`);
    const guard = new RegExp(`\\b${f}\\s*==\\s*null|\\b${f}\\s*!=\\s*null[^\\n]*\\)\\s*\\{?\\s*return\\b`);
    let created = false, guarded = false, startup = false;
    const nullers = methods.filter(m => new RegExp(`\\b${f}\\s*=\\s*null\\s*;`).test(m.body)).map(m => m.name);
    L.forEach((x, j) => {
      if (!make.test(x)) return;
      created = true;
      let k = j - 1; const body: string[] = [];
      while (k >= 0 && j - k < 40 && !METHOD.test(L[k])) body.unshift(L[k--]);
      const maker = /\b(\w+)\s*\(/.exec(L[k] ?? '')?.[1] ?? '';
      // stop-then-create: some method calls a nuller of F and then the maker (Fountain.RefreshSoundAndEffects): EA remakes it
      const restarts = !!maker && methods.some(m => reach.has(m.name) && nullers.some(n => n !== maker && new RegExp(`\\b${n}\\s*\\([\\s\\S]*\\b${maker}\\s*\\(`).test(m.body)));
      if (guard.test(body.join('\n')) && !restarts) { guarded = true; if (reach.has(maker)) startup = true; }
    });
    out.push({ field: f, persisted, guarded, created, startup });
  });
  return out;
}
const fxMemo = new Map<string, Fx[]>();
export function fxOf(h: Hierarchy, cls: string): Fx[] {
  if (!fxMemo.has(cls)) fxMemo.set(cls, h.chain(cls).flatMap(c => c.path && existsSync(c.path) ? fxFields(readFileSync(c.path, 'utf8')) : []));
  return fxMemo.get(cls)!;
}
export const fxKind = (fx: Fx[]) => fx.some(f => f.persisted && f.guarded && f.startup) ? 'guarded' : fx.some(f => f.persisted && f.guarded) ? 'guarded-state' : fx.some(f => f.created) ? 'remade' : '';

// ---- classification --------------------------------------------------------------------------------------------------------------
export type Verdict = { status: string; how: string; fx: string; runtime: string[]; risk: string; cite: string };
const GAMEPLAY = new Set(['Sims3GameplaySystems', 'Sims3GameplayObjects', 'Sims3StoreObjects']);
export const NOSCRIPT = '<no script OBJK>';   // product whose OBJK has no scriptClass key (NOSCRIPT_OBJK)
// cls: script class, null = no product key (native-only), '?product x' = product without a script class in the read packages
// lot: held = the lot's reason when it does not page (empty = it pages); keep = the class is a per-object keep kind on a paging lot
export function classify(h: Hierarchy, r: Rules, cls: string | null, lot: { held: string; keep: boolean }): Verdict {
  const v = (status: string, how: string, cite: string, runtime: string[] = [], risk = '', fx = ''): Verdict => ({ status, how, fx, runtime, risk, cite });
  if (cls === null) return v('remade', 'native-only entry (no product key): native create path, census compares native-only keys', 'docs/370 §104', [], 'census reds seen on native-only entries (§22, §144)');
  if (cls === NOSCRIPT) return v('remade', 'script-less OBJK (no scriptClass): a native object with no script proxy; the lot stream reader 0xC70320 (page-in = lot vtable +0x24) creates it like any record, census counts it by key as a native-only entry', 'docs/370 §41.1 Gap D, §104 point 2 + R3, §151', [], 'census reds seen on native-only entries (§22, §144)');
  if (cls.startsWith('?product')) return v('missing-content', 'product in no package the game reads (install, Mods/Packages incl. store merges, world CC dir): the reader 0xC70320 flags it unresolved and its tail 0xC71206 destroys it at world load and page-in alike', 'docs/370 §107 (e), §151', ['unresolved product']);
  const ch = h.chain(cls), nm = (s: string) => ch.some(c => last(c.full) === s), ifs = new Set(ch.flatMap(c => c.ifaces));
  if (!ch.length) return v('missing-content', 'script class in no read assembly (install decompile, --decomp-extra): an OBJK / script record names a class the game cannot load; the object has no script half at world load and page-in alike', 'tools/clouded-world-scan.ts hooksOf "unknown"', ['unknown class']);
  const fx = fxOf(h, cls), fk = fxKind(fx), hooks = hooksOf(h, cls);
  const rt: string[] = [], risks: string[] = [];
  if (fk === 'guarded') rt.push('effects'); else if (fk === 'guarded-state') rt.push('state effects');
  if (hooks.includes('H6')) rt.push('spawned objects');
  if (r.h9.some(i => ifs.has(i)) || nm('SeasonalLotMarker') || r.h1.some(nm)) rt.push('EA load-script objects');
  if (fk === 'guarded-state') risks.push('state effect (made only while its field is null): lost if active at the page-out; §121 restore, not run yet');
  if (fk === 'guarded') risks.push(r.fxRestore ? 'fx made only while its field is null: §121 restore on re-cloud, not run yet' : 'fx made only while its field is null and no restore rule');
  const gi = ch.findIndex(c => /[.](GameObject|ScriptObject)$/.test(c.full)), own = gi >= 0 ? ch.slice(0, gi) : ch;
  if (own.some(c => c.h5 && GAMEPLAY.has(c.asm))) risks.push('world-load subscriber (H5): ClassifyHooks has no rule for it');
  if (own.some(c => c.h3 && GAMEPLAY.has(c.asm) && !r.h3.has(last(c.full)))) risks.push('static world-start fixup not in the H3 table');
  const fxv = fk;
  const out = (status: string, how: string, cite: string) => ({ ...v(status, how, cite, rt, risks.join('; ')), fx: fxv });
  if (lot.held) return out('kept', `lot held (${lot.held}): never pages`, r.cite.get('classify')!);
  if (lot.keep) return out('kept', 'per-object keep: stays loaded on the born lot (§56)', 'docs/370 §56');
  if (own.some(c => !GAMEPLAY.has(c.asm) && (c.h3 || c.h4 || c.h5))) return out('NOT COVERED', 'foreign-assembly class with hooks: decided live by the behaviour classifier (docs/376 §3)', r.cite.get('classify')!);
  if (r.startupFx.includes(last(cls)) || r.stateFx.includes(last(cls))) return out('excluded', 'census leaves its restated / startup effect out (§117)', r.cite.get(r.stateFx.includes(last(cls)) ? 'stateFx' : 'startupFx')!);
  if (fk.startsWith('guarded') && r.fxRestore) return out('restored fx', 'persisted effect handle: RcRestoreFx runs EA PersistPostLoad for each lost census line (re-cloud); born lots bind the world-file record (BornScript)', r.cite.get('fxRestore')!);
  if (fk.startsWith('guarded')) return out('NOT COVERED', 'persisted effect handle created only while null, no restore rule', 'docs/370 §121');
  if (hooks.includes('H6') || r.gateOneShot.includes(last(cls)) || r.gateExclude.includes(last(cls))) return out('spawner rule', 'spawner kind: spawns cleared before the cloud and blocked while clouded (spawn gate), spawner replayed at page-in', r.cite.get('gate')!);
  if (ifs.has('IHasWorldBuilderData')) return out('WBD replay', 'world-builder data: the page-in replays the world-builder step (H2)', r.cite.get('classify')!);
  for (const c of own) { const k = r.h3.get(last(c.full)); if (k === 'RP') return out('replayed', `RP: page-in replays ${last(c.full)}'s world-start fixup`, r.cite.get('h3')!); }
  if (r.h1.some(nm) || nm('LotPond')) return out('remade', 'lot managers / terrain rebuild it at page-in (H1)', r.cite.get('h1')!);
  if (r.h9.some(i => ifs.has(i)) || nm('SeasonalLotMarker')) return out('remade', 'EnsureLotObjects kind (H9): EA makes it when missing, the page-in brings the world-file one', r.cite.get('h9')!);
  for (const c of own) { const k = r.h3.get(last(c.full)); if (k) return out('remade', `${k}: world-start fixup not needed per object (${last(c.full)})`, r.cite.get('h3')!); }
  if (own.some(c => c.h4)) return out('remade', 'OnStartup / OnLoad run at page-in (H4, self-replaying)', r.cite.get('classify')!);
  return out('remade', 'world file is the source (native create path)', r.cite.get('classify')!);
}

// ---- script stream: inventories and effect records per lot -------------------------------------------------------------------------
export type StreamLot = { inv: Map<string, number>; fx: Map<string, number> };
// s: the Atlas lot-census Stream (n, refStart, refs) + className. Inventory children: game objects reached from a lot object through
// inventory / list / array records (depth 8). Effect records: ScriptCore.VisualEffect reached from a lot object the same way.
export function streamLots(n: number, refStart: ArrayLike<number>, refs: ArrayLike<number>, cls: (r: number) => string, lotOf: (r: number) => bigint | undefined, isObj: (c: string) => boolean): Map<bigint, StreamLot> {
  const out = new Map<bigint, StreamLot>(), via = /Inventory|List`1|<array>|Dictionary`2/;
  for (let r = 0; r < n; r++) {
    const lot = lotOf(r); if (lot === undefined || !isObj(cls(r))) continue;
    const L = out.get(lot) ?? { inv: new Map(), fx: new Map() }; out.set(lot, L);
    const seen = new Set([r]); let q = [r], inInv = new Set<number>();
    for (let d = 0; d < 8 && q.length; d++) {
      const nq: number[] = [];
      for (const x of q) for (let k = refStart[x]; k < refStart[x + 1]; k++) {
        const t = refs[k]; if (t < 0 || seen.has(t)) continue; seen.add(t);
        const c = cls(t);
        if (c === 'ScriptCore.VisualEffect') { const o = last(cls(r)); L.fx.set(o, (L.fx.get(o) ?? 0) + 1); }
        else if (via.test(c)) { nq.push(t); if (/Inventory/.test(c)) inInv.add(t); }
        else if (inInv.size && isObj(c) && lotOf(t) === undefined) { const k2 = `${last(cls(r))}>${last(c)}`; L.inv.set(k2, (L.inv.get(k2) ?? 0) + 1); }
      }
      q = nq;
    }
  }
  return out;
}

// ---- live jobs: smallest set of (world, lot) that holds every runtime-only kind once (greedy set cover) ------------------------------
export function coverJobs(lots: { world: string; lot: string; items: string[] }[]): { world: string; lot: string; covers: string[] }[] {
  const left = new Set(lots.flatMap(l => l.items)), out: { world: string; lot: string; covers: string[] }[] = [];
  while (left.size) {
    let best = lots[0], bn = -1;
    for (const l of lots) { const k = new Set(l.items.filter(i => left.has(i))).size; if (k > bn) { bn = k; best = l; } }
    if (bn <= 0) break;
    const covers = [...new Set(best.items.filter(i => left.has(i)))]; covers.forEach(i => left.delete(i));
    out.push({ world: best.world, lot: best.lot, covers });
  }
  return out;
}
// world files first (a new-game sweep reaches them), then save lots only for the items no world file holds
export function coverWorldsFirst(lots: { world: string; lot: string; items: string[] }[]) {
  const file = (w: string) => w.endsWith('.world'), jw = coverJobs(lots.filter(l => file(l.world))), got = new Set(jw.flatMap(j => j.covers));
  return jw.concat(coverJobs(lots.filter(l => !file(l.world)).map(l => ({ ...l, items: l.items.filter(i => !got.has(i)) })).filter(l => l.items.length)));
}

// ---- product key per object (instance of its first OBJK / OBJD) -----------------------------------------------------------------------
// a native-only entry (no OBJK / OBJD in its block) returns its block's first key type instead
export function objectProducts(list: Buffer, refs: Buffer): (bigint | number)[] {
  const starts = objectKeyStarts(list), keys = keyTable(refs), sorted = [...new Set(starts)].sort((a, b) => a - b);
  return starts.map(s => {
    const end = sorted.find(x => x > s) ?? keys.length; let p: bigint | number = s < keys.length ? keys[s].type : 0;
    for (let i = s; i < end && i < keys.length; i++) if (keys[i].type === T_OBJK || keys[i].type === T_OBJD) { p = keys[i].inst; if (keys[i].type === T_OBJK) break; }
    return p;
  });
}

// ---- knowledge from runs (docs/data/clouded-kind-knowledge.json) -----------------------------------------------------------------------
// Records: curated (docs/370), ledger (fix-ledger.jsonl rows with scope clouded, one per game class the note names) and log (census lines).
// Log lines read: the identity objdiff row of bugfix/census-objdiff-identity-1208 (CloudedCore.ObjRow, read only: `cloudedborn: objdiff
// lot=0x.. kind=missing|extra|changed class=C key=0xT-0xG-0xI|- id=.. pos=.. owner=.. [fields=..]`, also the older class-only rows) and
// `recloud fx-restore lot= lost= restored= failed=` with failed > 0.
export type Know = { id: string; match: { class?: string; product?: string; world?: string }; problem: string; status: 'open' | 'fixed' | 'excluded'; commit?: string; evidence: string[]; source: 'curated' | 'ledger' | 'log'; n?: number };
export const OBJDIFF = /cloudedborn: objdiff lot=0x([0-9A-Fa-f]+)(?: via=\w+)? kind=(missing|extra|changed|moved|nativeonly) class=(\S+)(?: key=(\S+))?(?: id=\S+)?(?: pos=\S+)?(?: owner=(\S+))?(?: fields=(\S+))?/;
export const IDENTITY = /cloudedborn: objdiff lot=(0x[0-9A-F]{16}) via=\w+ basis=identity total=\d+ shown=\d+ missing=\d+\[(.*?)\] extra=\d+\[(.*?)\] moved=\d+\[(.*?)\] nativeonly=\d+\[(.*?)\]\s*$/;
export const FXRESTORE =/recloud fx-restore lot=0x([0-9A-Fa-f]+) lost=(\d+) restored=(\d+) failed=(\d+)/;
export function learnLines(text: string, file: string): Know[] {
  const out: Know[] = [];
  text.split(/\r?\n/).forEach((l, i) => {
    const m = OBJDIFF.exec(l);
    if (m) {
      // re-cloud rows (RecloudCore.DiffRow) write the full class, `<no_script>`, `key=fx:<instance>` and `owner=<id>/<class>`
      const cls = m[3] === 'NoScript' || m[3] === '<no_script>' ? '<no script>' : last(m[3]), ki = /^0x[0-9A-F]+-0x[0-9A-F]+-0x([0-9A-F]+)$/i.exec(m[4] ?? '')?.[1] ?? /^fx:([0-9A-F]+)$/i.exec(m[4] ?? '')?.[1];
      const product = ki ? BigInt('0x' + ki).toString(16).toUpperCase() : undefined, ow = m[5]?.includes('/') ? m[5].split('/').pop() : m[5]?.split(':')[0];
      out.push({ id: `log:${m[2]}:${cls}:${product ?? '-'}`, match: { class: cls, ...(product ? { product } : {}) }, problem: `objdiff ${m[2]}${m[6] ? ' fields=' + m[6] : ''}${ow && ow !== '-' ? ' owner=' + ow : ''}`, status: 'open', evidence: [`${file}:${i + 1}`], source: 'log', n: 1 });
    }
    // the per-lot identity line (docs/370 §145 schema, writer CloudedCore.IdentityDiff, parser tools/harness/clouded-objdiff.ts IDENT):
    // one record per listed entry, kind from its list; fields kept: class, key instance, parent / inv owner class, spawn, side
    const g = IDENTITY.exec(l);
    if (g) for (const [kind, list] of [['missing', g[2]], ['extra', g[3]], ['moved', g[4]], ['nativeonly', g[5]]] as const) for (const e of list ? list.split('; ') : []) {
      const kv = Object.fromEntries(e.split(' ').map(x => { const j = x.indexOf('='); return [x.slice(0, j), x.slice(j + 1)]; }));
      if (!kv.class) continue;
      const cls = kv.class === 'NoScript' ? '<no script>' : kv.class, ki = /^0x[0-9A-F]+-0x[0-9A-F]+-0x([0-9A-F]+)$/i.exec(kv.key ?? '')?.[1];
      const product = ki ? BigInt('0x' + ki).toString(16).toUpperCase() : undefined;
      const ctx = [kv.parent && 'parent=' + kv.parent.split(':')[0], kv.inv && 'inv=' + kv.inv.split(':').slice(0, 2).join(':'), kv.spawn && 'spawn=' + kv.spawn, kv.side && 'side=' + kv.side, kv.src && 'src=' + kv.src].filter(Boolean).join(' ');
      out.push({ id: `log:${kind}:${cls}:${product ?? '-'}`, match: { class: cls, ...(product ? { product } : {}) }, problem: `objdiff ${kind} (identity) ${ctx}`.trim(), status: 'open', evidence: [`${file}:${i + 1} lot=${g[1]}`], source: 'log', n: 1 });
    }
    const f = FXRESTORE.exec(l);
    if (f && Number(f[4]) > 0) out.push({ id: `log:fx-restore-failed:lot${f[1].toUpperCase()}`, match: { class: 'fx record' }, problem: `fx-restore failed ${f[4]} of ${f[2]} lost on lot 0x${f[1].toUpperCase()}`, status: 'open', evidence: [`${file}:${i + 1}`], source: 'log', n: 1 });
  });
  return out;
}
// isClass: keeps the words of a note that are game classes (the scan matches kinds by short class)
export function learnLedger(jsonl: string, isClass: (s: string) => boolean): Know[] {
  const out: Know[] = [];
  for (const l of jsonl.split(/\r?\n/).filter(Boolean)) {
    let r: { scope?: string; note?: string; commit?: string; branch?: string };
    try { r = JSON.parse(l); } catch { continue; }
    if (!/clouded/.test(r.scope ?? '') || !r.note) continue;
    for (const w of new Set(r.note.match(/\b[A-Z][a-z0-9]+(?:[A-Z][a-z0-9]*)+\b/g) ?? [])) if (isClass(w))
      out.push({ id: `ledger:${(r.commit ?? '').slice(0, 9)}:${w}`, match: { class: w }, problem: r.note.length > 200 ? r.note.slice(0, 197) + '...' : r.note, status: 'fixed', commit: (r.commit ?? '').slice(0, 9), evidence: [`docs/data/fix-ledger.jsonl ${r.branch ?? ''}`.trim()], source: 'ledger' });
  }
  return out;
}
// same id: evidence joined (5 kept), counts added; curated records are never replaced
export function mergeKnow(base: Know[], add: Know[]): Know[] {
  const by = new Map(base.map(k => [k.id, { ...k, evidence: [...k.evidence] }]));
  for (const k of add) {
    const o = by.get(k.id);
    if (!o) { by.set(k.id, { ...k, evidence: [...k.evidence] }); continue; }
    if (o.source === 'curated') continue;
    for (const e of k.evidence) if (!o.evidence.includes(e) && o.evidence.length < 5) o.evidence.push(e);
    o.n = (o.n ?? 1) + (k.n ?? 1);
  }
  return [...by.values()];
}
export function knowFor(kb: Know[], kind: string, products: Iterable<string>, world: string): Know[] {
  const short = kind.startsWith('<') || kind.startsWith('fx record') ? kind.replace(/^fx record .*/, 'fx record') : last(kind.replace(/^CC /, '')), ps = new Set(products);
  return kb.filter(k => (!k.match.world || k.match.world === world) && ((k.match.product && ps.has(k.match.product)) || (k.match.class && k.match.class === short && (!k.match.product || ps.size === 0))));
}
export function learn(kbFile: string, paths: string[], ledger: string, isClass: (s: string) => boolean): { added: number; total: number } {
  const doc = existsSync(kbFile) ? JSON.parse(readFileSync(kbFile, 'utf8')) : { about: '', records: [] };
  const files: string[] = [], walk = (p: string) => { if (statSync(p).isDirectory()) for (const f of readdirSync(p)) walk(join(p, f)); else if (/\.(log|md|txt|out)$/i.test(p)) files.push(p); };
  paths.forEach(walk);
  const rel = (p: string) => { const q = p.replace(/\\/g, '/'), j = q.indexOf('probe-out/'); return j >= 0 ? q.slice(j) : q.replace(ROOT.replace(/\\/g, '/') + '/', ''); };   // no machine path in the knowledge file
  const add = [...(existsSync(ledger) ? learnLedger(readFileSync(ledger, 'utf8'), isClass) : []), ...files.flatMap(f => learnLines(readFileSync(f, 'utf8'), rel(f)))];
  const before = doc.records.length;
  doc.records = mergeKnow(doc.records.filter((k: Know) => k.source !== 'ledger'), add);   // ledger records are rebuilt each time
  writeFileSync(kbFile, `{\n "about": ${JSON.stringify(doc.about)},\n "records": [\n${doc.records.map((k: Know) => '  ' + JSON.stringify(k)).join(',\n')}\n ]\n}\n`);   // one record per line: small diffs
  return { added: doc.records.length - before, total: doc.records.length };
}

// ---- self-check -------------------------------------------------------------------------------------------------------------------
export function selfCheck() {
  // regex cases: strArray, FIELD, guard shapes of §121 (lost) and the owners that came back (stop-then-create)
  assert.deepEqual(strArray('static readonly string[] kH9 = { "IMailbox", "IHelm" };', 'kH9'), ['IMailbox', 'IHelm']);
  assert.deepEqual(strArray('kH9x = { "A" }', 'kH9'), []);
  const love = ['public class LoveTesterMachine : GameObject', '{', '\tprivate VisualEffect mIdleFX;', '\tpublic override void OnStartup()', '\t{', '\t\tStartIdleFX();', '\t}',
    '\tprivate void StartIdleFX()', '\t{', '\t\tif (mIdleFX == null)', '\t\t{', '\t\t\tmIdleFX = VisualEffect.Create("ep8LoveTesterInactive");', '\t\t}', '\t}', '\tpublic sealed class Inner', '\t{', '\t\tprivate VisualEffect mActiveFX;', '\t}', '}'].join('\n');
  assert.deepEqual(fxFields(love), [{ field: 'mIdleFX', persisted: true, guarded: true, created: true, startup: true }]);   // nested class field (two tabs) not read
  const fish = ['\tprivate List<VisualEffect> mActiveEffects;', '', '\t[Persistable(false)]', '\tprivate List<VisualEffect> mInactiveEffects;', '\tinternal void StartActiveEffects()', '\t{',
    '\t\tif (mActiveEffects != null || !CanSpawnEffects())', '\t\t{', '\t\t\treturn;', '\t\t}', '\t\tmActiveEffects = new List<VisualEffect>();', '\t}',
    '\tpublic void StartInactive()', '\t{', '\t\tif (mInactiveEffects != null)', '\t\t{', '\t\t\treturn;', '\t\t}', '\t\tmInactiveEffects = new List<VisualEffect>();', '\t}'].join('\n');
  assert.deepEqual(fxFields(fish).map(f => [f.field, f.persisted, f.guarded]), [['mActiveEffects', true, true], ['mInactiveEffects', false, true]]);
  assert.equal(fxKind(fxFields(fish)), 'guarded-state');   // active effects start from the daily alarm, not OnStartup
  assert.equal(fxKind(fxFields(love)), 'guarded');
  const fountain = ['\tprivate VisualEffect mVfxHandle;', '\tpublic override void OnStartup()', '\t{', '\t\tRefreshSoundAndEffects();', '\t}', '\tprivate void RefreshSoundAndEffects()', '\t{', '\t\tStopSoundAndEffects();', '\t\tStartSoundAndEffects();', '\t}',
    '\tprivate void StopSoundAndEffects()', '\t{', '\t\tif (mVfxHandle != null)', '\t\t{', '\t\t\tmVfxHandle.Stop();', '\t\t\tmVfxHandle = null;', '\t\t}', '\t}',
    '\tprivate void StartSoundAndEffects()', '\t{', '\t\tif (mVfxHandle == null)', '\t\t{', '\t\t\tmVfxHandle = VisualEffect.Create(VfxName);', '\t\t}', '\t}'].join('\n');
  assert.deepEqual(fxFields(fountain), [{ field: 'mVfxHandle', persisted: true, guarded: false, created: true, startup: false }]);
  assert.equal(fxKind(fxFields(fountain)), 'remade');   // guarded, but Refresh stops (nulls) then starts: EA remakes it
  assert.equal(fxKind(fxFields(fountain.replace('\t\tStopSoundAndEffects();\n', ''))), 'guarded');   // mutation: no stop before the start
  assert.deepEqual(fxFields('\tprivate static VisualEffect sFx;\n\tprivate VisualEffectX mNot;'), []);   // static and look-alike types skipped
  // classification on a synthetic hierarchy
  const h = new Hierarchy(), add = (full: string, base: string | null, ifaces: string[] = [], o: Partial<{ h3: boolean; h4: boolean; h5: boolean; asm: string }> = {}) =>
    h.add({ full, asm: o.asm ?? 'Sims3GameplayObjects', base, ifaces, hook: false, h3: !!o.h3, h4: !!o.h4, h5: !!o.h5 });
  add('Sims3.Gameplay.Abstracts.GameObject', 'ScriptObject'); add('Sims3.Gameplay.Abstracts.ScriptObject', null);
  add('Sims3.Gameplay.Objects.Bed', 'GameObject', [], { h3: true }); add('Sims3.Gameplay.Objects.Lamp', 'GameObject');
  add('Sims3.Gameplay.Objects.Chair', 'GameObject', [], { h4: true }); add('Sims3.Gameplay.Objects.Fishing.FishingSpawner6', 'GameObject');
  add('Sims3.Gameplay.Objects.Box', 'GameObject', ['IHasWorldBuilderData']); add('Mod.Thing', 'GameObject', [], { asm: 'ModAsm', h4: true });
  add('Sims3.Gameplay.Objects.MoonDial', 'GameObject'); add('Sims3.Gameplay.Objects.Mail', 'GameObject', ['IMailbox']);
  const r: Rules = { h3: new Map([['Bed', 'RP']]), h7: new Set(), h1: ['Stairs'], h9: ['IMailbox'], stateFx: ['MoonDial'], startupFx: ['AlchemyStation'], gateExclude: [], gateOneShot: ['TrashPile'],
    fxRestore: true, bornBind: true, cite: new Map([['classify', 'c'], ['h3', 'h'], ['gate', 'g'], ['stateFx', 's'], ['startupFx', 's'], ['fxRestore', 'f'], ['h1', 'h1'], ['h9', 'h9']]) };
  const free = { held: '', keep: false }, st = (c: string | null, l = free) => classify(h, r, c, l).status;
  assert.equal(st('Sims3.Gameplay.Objects.Lamp'), 'remade');
  assert.equal(st('Sims3.Gameplay.Objects.Chair'), 'remade');
  assert.equal(st('Sims3.Gameplay.Objects.Bed'), 'replayed');
  assert.equal(st('Sims3.Gameplay.Objects.Bed', { held: 'pins: Bed', keep: false }), 'kept');
  assert.equal(st('Sims3.Gameplay.Objects.Lamp', { held: '', keep: true }), 'kept');
  assert.equal(st('Sims3.Gameplay.Objects.Fishing.FishingSpawner6'), 'spawner rule');
  assert.equal(st('Sims3.Gameplay.Objects.Box'), 'WBD replay');
  assert.equal(st('Mod.Thing'), 'NOT COVERED');
  assert.equal(st('Sims3.Gameplay.Objects.MoonDial'), 'excluded');
  assert.equal(st('Sims3.Gameplay.Objects.Mail'), 'remade');
  assert.ok(classify(h, r, 'Sims3.Gameplay.Objects.Mail', free).runtime.includes('EA load-script objects'));
  assert.equal(st('Nowhere.Unknown'), 'missing-content');
  assert.equal(st('?product abc'), 'missing-content'); assert.deepEqual(classify(h, r, '?product abc', free).runtime, ['unresolved product']);
  assert.equal(st(NOSCRIPT), 'remade'); assert.match(classify(h, r, NOSCRIPT, free).how, /no script proxy/);
  assert.deepEqual(classify(h, r, 'Nowhere.Unknown', free).runtime, ['unknown class']);
  assert.equal(st(null), 'remade');
  assert.match(classify(h, r, null, free).risk, /§144/);
  // guarded fx owner via a class file on disk is covered by the live run (--check-reds); here the order: guarded fx beats spawner
  fxMemo.set('Sims3.Gameplay.Objects.Fishing.FishingSpawner6', fxFields(fish));
  const fv = classify(h, r, 'Sims3.Gameplay.Objects.Fishing.FishingSpawner6', free);
  assert.deepEqual([fv.status, fv.fx], ['restored fx', 'guarded-state']); assert.match(fv.risk, /§121/); assert.ok(fv.runtime.includes('spawned objects') && fv.runtime.includes('state effects'));
  assert.equal(classify(h, { ...r, fxRestore: false }, 'Sims3.Gameplay.Objects.Fishing.FishingSpawner6', free).status, 'NOT COVERED');
  // stream walk: lot object 0 -> InventoryComponent 1 -> Inventory 2 -> List 3 -> item 4; object 0 -> VisualEffect 5
  const C = ['Sims3.Gameplay.Objects.Fridge', 'Sims3.Gameplay.ObjectComponents.InventoryComponent', 'Sims3.Gameplay.Inventory', 'System.Collections.Generic.List`1<X>', 'Sims3.Gameplay.Objects.Food', 'ScriptCore.VisualEffect'];
  const sl = streamLots(6, [0, 2, 3, 4, 5, 5, 5], [1, 5, 2, 3, 4], i => C[i], i => i === 0 ? 7n : undefined, c => /Objects\./.test(c));
  assert.deepEqual([...sl.get(7n)!.inv], [['Fridge>Food', 1]]); assert.deepEqual([...sl.get(7n)!.fx], [['Fridge', 1]]);
  // set cover: two lots cover three items; the third lot adds nothing
  const j = coverJobs([{ world: 'A', lot: '1', items: ['x', 'y'] }, { world: 'A', lot: '2', items: ['x'] }, { world: 'B', lot: '3', items: ['z', 'x'] }]);
  assert.deepEqual(j.map(x => x.lot), ['1', '3']);
  // world files first: the save lot covering x and z loses to the world lots; it is kept only for w
  assert.deepEqual(coverWorldsFirst([{ world: 'S (save)', lot: 's', items: ['x', 'z', 'w'] }, { world: 'A.world', lot: '1', items: ['x'] }, { world: 'B.world', lot: '2', items: ['z'] }]).map(x => `${x.lot}:${x.covers}`), ['1:x', '2:z', 's:w']);
  // knowledge: regex cases for the identity objdiff row (CloudedCore.ObjRow), the class-only row and fx-restore
  const idRow = 'x cloudedborn: objdiff lot=0x0908001F397A8970 kind=missing class=LoveTesterMachine key=0x319E4F1D-0x00000000-0x00000000000A1B2C id=0x1 pos=1.5,0,-2 owner=- fields=pos';
  const lk = learnLines([idRow, 'cloudedborn: objdiff lot=0xAB kind=extra class=NoScript key=- id=? pos=- owner=lot:0x00000000000000CD',
    'cloudedborn: objdiff lot=0xAB via=pagein none identity-equal basis=identity', 'cloudedborn: objdiff-sum lot=0xAB via=pagein basis=identity missing=1',
    'recloud fx-restore lot=0x7D6F001A00D62480 lost=15 restored=15 failed=0', 'recloud fx-restore lot=0x7D6F001A00D62480 lost=15 restored=13 failed=2'].join('\n'), 'f.log');
  assert.deepEqual(lk.map(k => [k.id, k.match.class, k.match.product ?? '', k.evidence[0]]), [['log:missing:LoveTesterMachine:A1B2C', 'LoveTesterMachine', 'A1B2C', 'f.log:1'],
    ['log:extra:<no script>:-', '<no script>', '', 'f.log:2'], ['log:fx-restore-failed:lot7D6F001A00D62480', 'fx record', '', 'f.log:6']]);
  // the per-lot identity line (§145 schema): one record per entry; a line that misses a list is not read
  const idLine = 'x cloudedborn: objdiff lot=0x0908001F397A8970 via=pagein basis=identity total=3 shown=3 missing=1[id=0x0000000000000003 class=FirewalkPit key=0x319E4F1D-0x00000000-0x000000000098A17F src=native+script lot=this level=0 pos=1,0,2] extra=1[id=0x0000000000000009 class=NoScript key=0x2DA18F83-0x00000000-0x00000000B119EAEF src=native parent=Stereo:0x0000000000000004 slot=0x0000ABCD lot=this level=0 pos=0,0,0] moved=0[] nativeonly=1[id=? class=NoScript key=0x319E4F1D-0x00000000-0x0000000000000E4C src=native lot=this level=0 pos=5,0,5 side=-]';
  const li = learnLines([idLine, idLine.replace(/ nativeonly=.*$/, '')].join('\n'), 'g.log');
  assert.deepEqual(li.map(k => [k.id, k.problem]), [['log:missing:FirewalkPit:98A17F', 'objdiff missing (identity) src=native+script'],
    ['log:extra:<no script>:B119EAEF', 'objdiff extra (identity) parent=Stereo src=native'], ['log:nativeonly:<no script>:E4C', 'objdiff nativeonly (identity) side=- src=native']]);
  assert.match(li[0].evidence[0], /^g\.log:1 lot=0x0908001F397A8970$/);
  assert.match(lk[0].problem, /fields=pos/); assert.match(lk[1].problem, /owner=lot/);
  // re-cloud rows of spawngate-repro-sv-1207 r1f (real lines): short class, `<no_script>`, fx instance, owner class; the sum row is not read
  const rr = learnLines(['ts3fixes: cloudedborn: objdiff lot=0x6C11001C113080A0 kind=extra class=Sims3.Gameplay.Core.SocialJigOnePerson key=- id=F87500F619DCCE50 pos=- owner=-',
    'ts3fixes: cloudedborn: objdiff lot=0x6C11001C94514660 kind=extra class=<no_script> key=fx:0F5AC523 id=- pos=- owner=F87500F619DCB6E0/JunkPileSmall',
    'ts3fixes: cloudedborn: objdiff-sum lot=0x6C11001C94514660 via=recloud missing=0 extra=1 changed=0 rows=1'].join('\n'), 'r.log');
  assert.deepEqual(rr.map(k => [k.id, k.problem]), [['log:extra:SocialJigOnePerson:-', 'objdiff extra'], ['log:extra:<no script>:F5AC523', 'objdiff extra owner=JunkPileSmall']]);
  const led = learnLedger(['{"scope":"clouded","commit":"0286e0c65abc","branch":"b","note":"census: MoonDial phase and AlchemyStation; RecloudCore rule"}', '{"scope":"all","note":"MoonDial"}', 'not json'].join('\n'), w => ['MoonDial', 'AlchemyStation'].includes(w));
  assert.deepEqual(led.map(k => k.id), ['ledger:0286e0c65:MoonDial', 'ledger:0286e0c65:AlchemyStation']);
  const kb = mergeKnow([{ id: 'cur:x', match: { class: 'LoveTesterMachine' }, problem: 'p', status: 'fixed', evidence: ['a'], source: 'curated' }], [...lk, lk[0]]);
  assert.equal(kb.find(k => k.id === 'log:missing:LoveTesterMachine:A1B2C')!.n, 2);
  assert.deepEqual(knowFor(kb, 'Sims3.Gameplay.Objects.Miscellaneous.LoveTesterMachine', ['A1B2C'], 'X.world').map(k => k.id), ['cur:x', 'log:missing:LoveTesterMachine:A1B2C']);
  assert.deepEqual(knowFor(kb, 'Sims3.Gameplay.Objects.Miscellaneous.LoveTesterMachine', ['FFFF'], 'X.world').map(k => k.id), ['cur:x']);   // other product: class-only records
  assert.deepEqual(knowFor([{ id: 'w', match: { class: '<no script>', world: 'Bridgeport.world' }, problem: '', status: 'open', evidence: [], source: 'curated' }], '<no script>', [], 'Twinbrook.world'), []);
  console.log('clouded-static-coverage self-check ok');
}

// ---- main -------------------------------------------------------------------------------------------------------------------------
type Agg = { world: string; kind: string; products: Set<string>; lots: Set<string>; paging: Set<string>; objects: number; pagingObjects: number; v: Verdict; where: string };
async function main() {
  const { values: a, positionals: pos } = parseArgs({ allowPositionals: true, options: { 'self-check': { type: 'boolean' }, 'worlds-dir': { type: 'string' }, game: { type: 'string' }, decomp: { type: 'string' }, 'decomp-extra': { type: 'string' }, atlas: { type: 'string' },
    'rv-save': { type: 'string' }, 'rv-cc': { type: 'string' }, csv: { type: 'string' }, md: { type: 'string' }, kb: { type: 'string' }, ledger: { type: 'string' }, 'known-lots': { type: 'string' }, houseboats: { type: 'boolean' } } });
  if (a['self-check']) { selfCheck(); return; }
  const kbFile = a.kb ?? join(ROOT, 'docs/data/clouded-kind-knowledge.json');
  if (pos[0] === 'learn') {   // learn <log files or dirs>: ledger + census lines into the knowledge file
    const hl = Hierarchy.load(a.decomp ?? join(ROOT, 'game-copy/decompiled')), isClass = (w: string) => { const c = hl.bySimple.get(w); return !!c && w !== 'GameObject' && hl.is(c.full, 'GameObject'); };
    const r = learn(kbFile, pos.slice(1), a.ledger ?? join(ROOT, 'docs/data/fix-ledger.jsonl'), isClass);
    console.log(`learn: ${r.total} records (${r.added >= 0 ? '+' : ''}${r.added}) in ${kbFile}`); return;
  }
  const kb: Know[] = existsSync(kbFile) ? JSON.parse(readFileSync(kbFile, 'utf8')).records : [];
  // houseboats parked for the next RC (Rodney 12-08): their lots and docks print as excluded, not as holders; --houseboats
  // (docs/370 §174) counts them, for a build with kCloudedHouseboats on
  HB.on = !!a.houseboats;
  OWN.on = SP.tombs = SP.festivals = FR.on = SPW.on = SR.on = TP.on = UR.on = TS.on = RP.on = DS.desim = DS.apt = true;
  const wdir = a['worlds-dir'] ?? join(ROOT, 'game-copy/worlds/ea'), game = a.game ?? 'C:/Program Files (x86)/Steam/steamapps/common/The Sims 3';
  const decomp = a.decomp ?? join(ROOT, 'game-copy/decompiled');
  const atlas = a.atlas ?? [join(ROOT, '../boundless-atlas'), join(ROOT, '../../../../boundless-atlas')].find(d => existsSync(join(d, 'tools/lot-census.ts'))) ?? null;
  if (!atlas) throw new Error('--atlas: boundless-atlas checkout not found (its lot-census parseStream reads the script stream)');
  const { parseStream, className } = await import(new URL('file:///' + join(atlas, 'tools/lot-census.ts').replaceAll('\\', '/')).href);
  const rvSave = a['rv-save'] ?? join(wdir, 'rivervue-save/Rivervue_0x00000000.nhd'), rvCc = a['rv-cc'] ?? '';
  // --decomp-extra: decompiled CC / store script assemblies (extract-assemblies.ts + ilspycmd -p, one folder per assembly), comma list
  const t0 = Date.now(), h = Hierarchy.load(decomp, (a['decomp-extra'] ?? '').split(',').filter(d => d && existsSync(d))), rules = readRules(join(ROOT, 'mods/ts3fixes/src'));
  const ccDirs = rvCc.split(',').filter(d => d && existsSync(d)), product = productClasses(game, ccDirs), ccInst = new Set<bigint>();
  for (const d of ccDirs) for (const f of readdirSync(d).filter(f => f.endsWith('.package'))) { const { fd, e } = packageIndex(join(d, f)); e.filter(x => x.type === T_OBJK).forEach(x => ccInst.add(x.inst)); closeSync(fd); }
  const tn: Tuning = { commercial: enumNames(decomp, 'CommercialLotSubType'), residential: enumNames(decomp, 'ResidentialLotSubType') };
  const ht = hookTables(readFileSync(join(ROOT, 'mods/ts3fixes/src/CloudedCore.cs'), 'utf8'));
  const files = readdirSync(wdir).filter(f => f.endsWith('.world')).map(f => join(wdir, f));
  if (existsSync(rvSave)) files.push(rvSave);
  console.log(`classes ${h.byFull.size}, products ${product.size} (cc ${ccInst.size}, overrides ${CC_OVERRIDES.length}), files ${files.length}, rules h3 ${rules.h3.size} fxRestore ${rules.fxRestore} bornBind ${rules.bornBind} (${Date.now() - t0} ms)`);
  const agg = new Map<string, Agg>(), rtLots: { world: string; lot: string; items: string[] }[] = [], lotSum: { world: string; lots: number; paging: number }[] = [];
  for (const f of files) {
    const world = f === rvSave ? 'Rivervue.sims3 (save)' : basename(f), w = readFileSync(f), e = readIndex(w), body = (x: Entry) => unpack(w.subarray(x.offset, x.offset + x.fileSize), x);
    // script stream: occupied homes, script-only objects (as scanWorld's scriptFacts), inventories and effect records
    const o = e.find(x => x.type === T_OBJS), ids = new Set(e.filter(x => x.type === T_LOT).map(x => x.inst));
    const sf: Script = { occupied: new Set(), objects: new Map(), wb: false, standalone: new Map() };
    let stream = new Map<bigint, StreamLot>();
    if (o) {
      const s = parseStream(body(o)), lotRec = new Map<number, bigint>(), recLot = new Map<number, bigint>();
      for (const [r, v] of s.lotRefs as Map<number, bigint[]>) if (className(s, r) === 'Sims3.Gameplay.Core.Lot') { const id = v.find(x => ids.has(x)); if (id !== undefined) lotRec.set(r, id); }
      for (let r = 0; r < s.n; r++) {
        const c = className(s, r);
        if (/[.]WorldBuilder/.test(c)) sf.wb = true;
        if (c === 'Sims3.Gameplay.CAS.Household') { for (let k = 8; k <= 64; k++) { const v = s.u64(r, k); if (ids.has(v)) sf.occupied.add(v); } continue; }
        if (c.startsWith('<') || c.startsWith('System.')) continue;
        for (let k = s.refStart[r]; k < s.refStart[r + 1]; k++) { const id = lotRec.get(s.refs[k]); if (id !== undefined) { recLot.set(r, id); const l = sf.objects.get(id) ?? []; l.push(c); sf.objects.set(id, l); break; } }
      }
      stream = streamLots(s.n, s.refStart, s.refs, r => className(s, r), r => recLot.get(r), c => h.is(c, 'GameObject') && !h.is(c, 'Sim'));
    }
    WBFORCE.on = f === rvSave;   // the save holds no WorldBuilderDataObject, the world file does (docs/387 §1)
    const scanned: LotRow[] = scanWorld(f, product, h, new Set(), sf, tn, ht, true, true, true);
    const rows = scanned.filter(r => !r.excluded), hbEx = scanned.length - rows.length;   // houseboats parked for the next RC: out of the counts
    // product key per file object, by lot
    const lists = new Map(e.filter(x => x.type === T_OBJLIST).map(x => [x.inst, x])), refs = new Map(e.filter(x => x.type === T_REFS && x.group === G_REFS).map(x => [x.inst, x]));
    let paging = 0;
    for (const row of rows) {
      const inst = BigInt(row.lot), held = row.bornProxy === 'no' ? row.reasonProxy ?? row.reasonHooks ?? row.reason : '';
      if (!held) paging++;
      let prods: (bigint | number)[] = [];
      try { const l = lists.get(inst), rf = refs.get(inst); if (l && rf) prods = objectProducts(body(l), body(rf)); } catch { /* object list not decoded: scanWorld says so */ }
      // kind per (class, product); a native-only entry (no product key) is named by its block's first key type
      const kindsHere = new Map<string, { cls: string | null; name: string; prod: Set<string>; where: string; n: number }>(), fileCount = new Set<string>();
      for (const p of prods) {
        const nat = typeof p === 'number', cls = nat ? null : product.get(p) ?? (NOSCRIPT_OBJK.has(p) ? NOSCRIPT : `?product ${p.toString(16)}`);
        // shortcut: the block's first key type does not name a native-only entry (images, models), so they are one kind
        const name = nat ? '<no script>' : cls!, cc = !nat && ccInst.has(p), k = `${name}|${cc}`;
        const x = kindsHere.get(k) ?? { cls, name: cc ? `CC ${name}` : name, prod: new Set<string>(), where: cc ? 'CC' : 'file', n: 0 };
        x.n++; if (!nat) x.prod.add(p.toString(16).toUpperCase()); kindsHere.set(k, x); if (cls) fileCount.add(cls);
      }
      // script-only objects (not in the lot object list): rabbit holes, vehicles, houseboats ...
      // a block whose OBJD names a script-less product reads '?product x' in scanWorld's class list: the same native object (§151)
      const extra = new Map<string, number>(); for (const c0 of row.classes ?? []) { const m = /^\?product ([0-9a-f]+)$/.exec(c0), c = m && NOSCRIPT_OBJK.has(BigInt('0x' + m[1])) ? NOSCRIPT : c0; if (!fileCount.has(c)) extra.set(c, (extra.get(c) ?? 0) + 1); }
      const st = stream.get(inst);
      const items: string[] = [];
      const put = (kind: string, n: number, prod: Iterable<string>, where: string, v: Verdict) => {
        const k = `${world}|${kind}`, g = agg.get(k) ?? { world, kind, products: new Set(), lots: new Set(), paging: new Set(), objects: 0, pagingObjects: 0, v, where };
        for (const x of prod) g.products.add(x); g.lots.add(row.lot); g.objects += n;
        if (!held) { g.paging.add(row.lot); g.pagingObjects += n; g.v = v; v.runtime.filter(x => x !== 'state effects').forEach(x => items.push(`${x}: ${kind}`)); }
        agg.set(k, g);
      };
      const keepOf = (c: string | null) => !!c && !held && ['RabbitHole', 'IRoleGiver'].some(x => h.is(c, x));
      for (const x of kindsHere.values()) put(x.name, x.n, x.prod, x.where, classify(h, rules, x.cls, { held, keep: keepOf(x.cls) }));
      for (const [c, n] of extra) put(c, n, [], 'script-only', classify(h, rules, c, { held, keep: keepOf(c) }));
      for (const [k2, n] of st?.inv ?? []) put(`inventory ${k2}`, n, [], 'inventory', { status: 'kept', how: held ? `lot held (${held}): never pages` : 'container contents kept live at re-cloud (RecloudCore "kept inventory"); born: BornScript binds the world-file inventory', fx: '', runtime: ['save state'], risk: '', cite: rules.cite.get('keptLive')! });
      for (const [k2, n] of st?.fx ?? []) { const own = h.bySimple.get(k2)?.full ?? k2, fk = fxKind(fxOf(h, own));
        put(`fx record ${k2}`, n, [], 'effect record', { status: held ? 'kept' : fk === 'guarded' ? 'restored fx' : 'remade', how: held ? `lot held (${held}): never pages` : fk === 'guarded' ? 'persisted handle in the world file: born = BornScript bind runs PersistPostLoad; re-cloud = RcRestoreFx' : 'owner remakes its effect at OnStartup (stop-then-create)', fx: fk, runtime: ['effects'], risk: fk === 'guarded' ? 'fx made only while its field is null (§121)' : '', cite: rules.cite.get(fk === 'guarded' ? 'fxRestore' : 'classify')! }); }
      if (!held && sf.occupied.has(inst)) items.push('Sim inventories: NPC home');
      if (!held && (row.objects > 0)) items.push('slotted children: any paging lot with objects');
      if (items.length) rtLots.push({ world, lot: row.lot, items });
    }
    lotSum.push({ world, lots: rows.length, paging });
    if (hbEx) console.log(`EXCLUDED ${world} | ${HB_EXCL} | lots ${hbEx} | not a failure, not a holder`);
    console.log(`WORLD ${world} | lots ${rows.length} | paging ${paging} | kinds ${[...agg.values()].filter(g => g.world === world).length}`);
  }
  report([...agg.values()], rtLots, lotSum, a.csv, a.md, h, rules, kb, a['known-lots']);
}
function enumNames(decomp: string, name: string): string[] {
  const src = readFileSync(join(decomp, 'SimIFace/Sims3.SimIFace', name + '.cs'), 'utf8');
  return (/\{([^}]*)\}/.exec(src)?.[1] ?? '').split(',').map(s => s.trim()).filter(Boolean);
}

const esc = (s: string) => /[",\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
function report(all: Agg[], rtLots: { world: string; lot: string; items: string[] }[], lotSum: { world: string; lots: number; paging: number }[], csv: string | undefined, md: string | undefined, h: Hierarchy, rules: Rules, kb: Know[] = [], knownLots?: string) {
  const rows = all.sort((x, y) => x.world.localeCompare(y.world) || y.pagingObjects - x.pagingObjects || x.kind.localeCompare(y.kind));
  // per-kind matrix over all worlds, paging occurrences only (kinds only on held lots never page); how / cite as ids into the md legend
  const how: string[] = [], hid = (s: string) => { let i = how.indexOf(s); if (i < 0) { i = how.length; how.push(s); } return i; };
  const kinds = new Map<string, { k: string; v: Verdict; where: string; objs: number; lots: number; prods: Set<string>; worlds: Map<string, number> }>();
  for (const g of rows.filter(g => g.paging.size)) {
    const key = `${g.kind}|${g.v.status}`, x = kinds.get(key) ?? { k: g.kind, v: g.v, where: g.where, objs: 0, lots: 0, prods: new Set(), worlds: new Map() };
    x.objs += g.pagingObjects; x.lots += g.paging.size; g.products.forEach(p => x.prods.add(p)); x.worlds.set(g.world.replace(/\.world$/, ''), g.pagingObjects); kinds.set(key, x);
  }
  const krows = [...kinds.values()].sort((a, b) => b.objs - a.objs || a.k.localeCompare(b.k));
  if (csv) writeFileSync(csv, ['kind,where,status,fx,runtime_only,at_risk,how_id,paging_objects,paging_lots,products,worlds']
    .concat(krows.filter(x => !(x.v.status === 'remade' && !x.v.risk && !x.v.runtime.length && !x.v.fx)).map(x => [x.k, x.where, x.v.status, x.v.fx, x.v.runtime.join(';'), x.v.risk, hid(`${x.v.how} [${x.v.cite}]`), x.objs, x.lots,
      [...x.prods].slice(0, 3).join(';') + (x.prods.size > 3 ? `;+${x.prods.size - 3}` : ''), [...x.worlds].map(([w, n]) => `${w} ${n}`).join(';')].map(v => esc(String(v))).join(','))).join('\n') + '\n');
  const L: string[] = ['# Clouded static diff coverage (generated by `tools/clouded-static-coverage.ts`, docs/370 §150)', '',
    'Kinds that page (on at least one lot the current levers let page out) and how the page-out -> page-in path and its census cover them.',
    'Objects counted on paging lots only. Rules read from our sources at generation time; `[inferred]` text rules for effect guards.', '',
    '| world | lots | paging | kinds paging | objects paging | covered % (objects) | covered % (kinds) | NOT COVERED kinds | at-risk kinds |', '|---|---|---|---|---|---|---|---|---|'];
  const pct = (a: number, b: number) => b ? (100 * a / b).toFixed(1) : '-';
  let TO = 0, TC = 0, TK = 0, TKC = 0;
  for (const s of lotSum) {
    const ks = rows.filter(g => g.world === s.world && g.paging.size), obj = ks.reduce((n, g) => n + g.pagingObjects, 0), cov = ks.filter(g => g.v.status !== 'NOT COVERED');
    const co = cov.reduce((n, g) => n + g.pagingObjects, 0); TO += obj; TC += co; TK += ks.length; TKC += cov.length;
    L.push(`| ${s.world} | ${s.lots} | ${s.paging} | ${ks.length} | ${obj} | ${pct(co, obj)} | ${pct(cov.length, ks.length)} | ${ks.length - cov.length} | ${ks.filter(g => g.v.risk).length} |`);
  }
  L.push(`| **all** | | | ${TK} | ${TO} | ${pct(TC, TO)} | ${pct(TKC, TK)} | ${TK - TKC} | |`, '');
  const st = new Map<string, number>(); rows.filter(g => g.paging.size).forEach(g => st.set(g.v.status, (st.get(g.v.status) ?? 0) + g.pagingObjects));
  L.push('Objects on paging lots by status: ' + [...st].sort((x, y) => y[1] - x[1]).map(([k, n]) => `${k} ${n}`).join(', '), '',
    `The csv lists the ${krows.filter(x => !(x.v.status === 'remade' && !x.v.risk && !x.v.runtime.length && !x.v.fx)).length} kinds with a rule, an effect, a runtime part or a risk; the other ${krows.filter(x => x.v.status === 'remade' && !x.v.risk && !x.v.runtime.length && !x.v.fx).length} kinds are plain world-file objects (remade by the native create path, OnStartup only).`, '');
  const nc = krows.filter(x => x.v.status === 'NOT COVERED'), ncBy = new Map<string, { kinds: number; objs: number }>();
  nc.forEach(x => { const r = ncBy.get(x.v.how) ?? { kinds: 0, objs: 0 }; r.kinds++; r.objs += x.objs; ncBy.set(x.v.how, r); });
  L.push('## NOT COVERED (paging lots)', '', ...[...ncBy].map(([k, r]) => `- ${r.kinds} kinds, ${r.objs} objects: ${k}`), '', `Top kinds (of ${nc.length}; all in the csv, status NOT COVERED):`, '', '| kind | where | paging lots | objects | worlds |', '|---|---|---|---|---|');
  for (const x of nc.slice(0, 40)) L.push(`| ${x.k} | ${x.where} | ${x.lots} | ${x.objs} | ${[...x.worlds.keys()].join(', ')} |`);
  const mc = krows.filter(x => x.v.status === 'missing-content');
  L.push('', '## Missing content (paging lots; not NOT COVERED: the game reads nothing for them; live sample items)', '', '| kind | where | paging lots | objects | worlds | how |', '|---|---|---|---|---|---|');
  for (const x of mc) L.push(`| ${x.k} | ${x.where} | ${x.lots} | ${x.objs} | ${[...x.worlds].map(([w, n]) => `${w} ${n}`).join(', ')} | ${x.v.how} |`);
  const risky = new Map<string, { worlds: Set<string>; objs: number; risk: string; status: string }>();
  for (const g of rows.filter(g => g.paging.size && g.v.risk)) { const r = risky.get(g.kind) ?? { worlds: new Set(), objs: 0, risk: g.v.risk, status: g.v.status }; r.worlds.add(g.world.replace(/\.world$/, '')); r.objs += g.pagingObjects; risky.set(g.kind, r); }
  L.push('', '## At risk (covered by a rule not proven live, or a hook no rule reads)', '', '| kind | status | objects | worlds | risk |', '|---|---|---|---|---|');
  for (const [k, r] of [...risky].sort((x, y) => y[1].objs - x[1].objs).slice(0, 80)) L.push(`| ${k} | ${r.status} | ${r.objs} | ${[...r.worlds].join(', ')} | ${r.risk} |`);
  if (risky.size > 80) L.push('', `... ${risky.size - 80} more at-risk kinds in the csv (column at_risk).`);
  // knowledge from runs: every paging lot holding a kind with a record (open first)
  const hits = new Map<string, { k: Know; worlds: Map<string, Set<string>>; kinds: Set<string> }>(), lotRows: string[] = ['record,status,world,lot,kind,paging_objects'];
  for (const g of rows.filter(g => g.paging.size)) for (const k of knowFor(kb, g.kind, g.products, g.world)) {
    const x = hits.get(k.id) ?? { k, worlds: new Map(), kinds: new Set() }; x.kinds.add(g.kind);
    const ws = x.worlds.get(g.world) ?? new Set(); g.paging.forEach(l => ws.add(l)); x.worlds.set(g.world, ws); hits.set(k.id, x);
    if (k.status === 'open') g.paging.forEach(l => lotRows.push([k.id, k.status, g.world, l, g.kind, g.pagingObjects].map(v => esc(String(v))).join(',')));
  }
  if (knownLots) writeFileSync(knownLots, lotRows.join('\n') + '\n');
  const ord = { open: 0, fixed: 1, excluded: 2 } as Record<string, number>;
  L.push('', '## Known from runs (docs/data/clouded-kind-knowledge.json)', '', `${kb.length} records; ${hits.size} match a paging kind. Open records flag their lots (all lots: the known-lots csv).`, '',
    '| record | status | kinds | worlds (paging lots) | problem | evidence |', '|---|---|---|---|---|---|');
  for (const x of [...hits.values()].sort((a, b) => ord[a.k.status] - ord[b.k.status] || a.k.id.localeCompare(b.k.id)))
    L.push(`| ${x.k.id} | ${x.k.status}${x.k.commit ? ' @' + x.k.commit : ''} | ${[...x.kinds].map(last).slice(0, 3).join(', ')} | ${[...x.worlds].map(([w, l]) => `${w.replace(/\.world$/, '')} ${l.size}`).join(', ')} | ${x.k.problem.replace(/\|/g, '/')} | ${x.k.evidence.slice(0, 2).join('; ')} |`);
  const unseen = kb.filter(k => !hits.has(k.id));
  if (unseen.length) L.push('', 'Records with no paging kind in the files (runtime-made kinds or held lots only): ' + unseen.map(k => `${k.id} (${k.status})`).join(', ') + '.');
  // known reds (§121 Central Park, §144 Bridgeport): class-level, whether or not the world file holds them (festival objects are runtime)
  L.push('', '## Known reds check', '');
  for (const c of ['LoveTesterMachine', 'AppleBobbingContestTank', 'FishingSpawner6', 'FishingSpawner7', 'FirewalkPit', 'Fountain', 'StereoCheap']) {
    const full = h.bySimple.get(c)?.full; const v = full ? classify(h, rules, full, { held: '', keep: false }) : null;
    const inFiles = rows.filter(g => last(g.kind) === c).map(g => `${g.world.replace(/\.world$/, '')} ${g.pagingObjects}/${g.objects}`);
    L.push(`- ${c}: ${v ? `${v.status}, fx ${v.fx || 'none'}${v.risk ? ', at risk: ' + v.risk : ''}` : 'class not found'}; in world files (paging/all objects): ${inFiles.join('; ') || 'none (runtime-made)'}`);
  }
  const bp = rows.filter(g => /^Bridgeport/.test(g.world) && g.kind === '<no script>');
  L.push(`- Bridgeport native-only entries (no product key) in the world file: ${bp.map(g => `${g.pagingObjects} on ${g.paging.size} paging lots, ${g.objects} on ${g.lots.size} lots`).join('') || 'none'}`);
  // runtime-only kinds and the smallest (world, lot) set that holds each once
  const jobs = coverWorldsFirst(rtLots), cats = new Map<string, number>();
  for (const i of new Set(rtLots.flatMap(l => l.items))) { const c = i.split(':')[0]; cats.set(c, (cats.get(c) ?? 0) + 1); }
  L.push('', '## Runtime-only kinds (need a live run)', '', 'Spawned objects, effects, Sim inventories, objects EA load scripts make, save state (inventory binding) and slotted children cannot be checked from the file alone.',
    'Distinct runtime items on paging lots: ' + [...cats].map(([k, n]) => `${k} ${n}`).join(', ') + '.', '',
    `Smallest set of (world, lot) holding every runtime item once (greedy set cover, world files first, then the save for the items only it holds): ${jobs.length} lots on ${new Set(jobs.map(j => j.world)).size} worlds. One clouded sweep or round-trip job per world covers its lots (queue clouded-static-sample-1208: the world-file lots; the save lots need a save-load set).`, '',
    '| world | lot | items covered | sample |', '|---|---|---|---|');
  for (const j of jobs) L.push(`| ${j.world} | ${j.lot} | ${j.covers.length} | ${j.covers.slice(0, 4).join('; ')} |`);
  L.push('', '## Legend: how_id (csv) -> how [source]', '', ...how.map((x, i) => `${i}. ${x}`));
  if (md) writeFileSync(md, L.join('\n') + '\n');
  console.log(L.slice(4, 6 + lotSum.length + 2).join('\n'));
}

if (import.meta.main) await main();
