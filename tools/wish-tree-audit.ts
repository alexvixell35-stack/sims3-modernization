// docs/924 M6: offline wish tree audit. Reads the installed game's wish trees (DMTR, type 0x0604ABDA), the wish
// primitives (DreamsAndPromisesNodes XML) and the node defaults (NodeDefaults XML) from every package under the install
// root (index and resource reads only), prints the docs/924 §5 structure counts, and lists candidates for EA content
// bugs by pattern. A candidate is not a finding: each one is read in the decompiled code before it becomes a fix
// (docs/923). Nothing from the game is written to the repo: run it and read its report.
//   node tools/wish-tree-audit.ts [--game <install root>] [--code <decompiled C# root>] [--json <file>] [--max <n>]
//   node tools/wish-tree-audit.ts --self-check
// --code: an ILSpy export of Sims3GameplaySystems + Sims3GameplayObjects (+ UI, store); enables the two code patterns.
import assert from 'node:assert/strict';
import { closeSync, existsSync, openSync, readdirSync, readFileSync, readSync, statSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { readIndex, refpack } from './extract-assemblies.ts';

const TYPE_DMTR = 0x0604abda, TYPE_XML = 0x0333406c, TIMER = '245410120';
export type Trait = { name: string; req: boolean; exc: boolean };
export type Node = { tree: string; id: string; parent: string; prim: string; root: boolean; f: Record<string, string>; req: number; traits: Trait[] };
export type Prim = Record<string, string>;
export type Tree = { key: string; name: string; nodes: Node[] };

const tag = (b: string, t: string) => { const m = b.match(new RegExp(`<${t}>([^<]*)</${t}>`)); return m ? m[1].trim() : undefined; };
const tagList = (b: string, t: string) => { const m = b.match(new RegExp(`<${t}>([\\s\\S]*?)</${t}>`)); return m ? m[1] : ''; };

export function parseDefaults(xml: string): Record<string, string> {
  const out: Record<string, string> = {};
  for (const m of xml.matchAll(/<([A-Za-z]+)>([^<]*)<\/\1>/g)) out[m[1]] = m[2].trim();
  return out;
}

export function parseTree(key: string, xml: string, defs: Record<string, string>): Tree {
  const nodes: Node[] = [];
  const blocks = [...xml.matchAll(/<InstanceNode[^>]*>([\s\S]*?)<\/InstanceNode>/g)].map((m) => m[1]);
  for (const b of blocks) {
    const f: Record<string, string> = { ...defs };
    for (const m of b.matchAll(/<([A-Za-z]+)>([^<]*)<\/\1>/g)) f[m[1]] = m[2].trim();
    for (const t of ['MoodFlavors', 'AgeGroups', 'Careers', 'Skills', 'Relationships']) f[t] = (tagList(b, t).match(/<[A-Za-z]+>[^<]*<\/[A-Za-z]+>/g) ?? []).map((x) => x.replace(/<[^>]+>/g, '').trim()).join(' ');
    const traits = [...tagList(b, 'Traits').matchAll(/<SelectedTrait>([\s\S]*?)<\/SelectedTrait>/g)].map((m) => ({ name: tag(m[1], 'Trait') ?? '', req: tag(m[1], 'Required') === 'true', exc: tag(m[1], 'Excluded') === 'true' }));
    const req = traits.filter((t) => t.req || t.exc).length;
    const id = f.Id ?? '', parent = f.ParentId ?? '';
    nodes.push({ tree: key, id, parent, prim: f.PrototypeId ?? '', root: f.IsRoot === 'true', f, req, traits });
  }
  const rest = xml.replace(/<InstanceNode[\s\S]*?<\/InstanceNode>/g, '');
  return { key, name: tag(rest, 'Name') ?? key, nodes };
}

export function parsePrims(xml: string): Map<string, Prim> {
  const out = new Map<string, Prim>();
  for (const m of xml.matchAll(/<Primitives>([\s\S]*?)<\/Primitives>/g)) {
    const p = parseDefaults(m[1]);
    if (p.Id) out.set(p.Id, p);
  }
  return out;
}

const W = ['SkillsWeight', 'AgeWeight', 'CareersWeight', 'TraitsWeight', 'MoodWeight', 'RelationshipWeight'];
const ZC = ['AgeZeroCheck', 'RelationshipZeroCheck', 'MoodZeroCheck', 'SkillsZeroCheck', 'CareersZeroCheck', 'TraitsZeroCheck'];
// EA's ActiveDreamNode.CalculateWeight: all six weights 0 -> 1, returned as is with no zero-check flag and no required or
// excluded trait; otherwise the components add 0 (or exclude) and the result is divided by 100. Undefined = depends on the Sim.
export function fixedWeight(n: Node): number | undefined {
  if (W.some((w) => Number(n.f[w] ?? 0) > 0)) return undefined;
  return ZC.some((z) => n.f[z] === 'true') || n.req > 0 ? 0.01 : 1;
}
const visible = (n: Node) => n.f.DreamVisible !== 'false' && n.prim !== TIMER;
// a liking weight or the zero-relationship check, and no <Relationships> type: EA's RelationshipScore returns 0 (docs/923 §1)
export const likingNoTypes = (n: Node) => (Number(n.f.RelationshipWeight ?? 0) > 0 || n.f.RelationshipZeroCheck === 'true') && !n.f.Relationships;
const TRAIT_ROOT = /^Have (.+) Trait(?: \(EP\d+\))?$/;
// a trait as the root's primitive name and the trait list spell it: "Hates the Outdoors" / HatesOutdoors, "Loves the
// Outdoors" / LovesTheOutdoors, "Mean" / MeanSpirited, "Computer Wiz" / ComputerWhiz, "Cluless Pet" / CluelessPet
export const traitKey = (s: string) => s.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase().replace(/\bthe\b/g, '').replace(/[^a-z]/g, '');
export function sameTrait(a: string, b: string): boolean {
  if (a.startsWith(b) || b.startsWith(a)) return true;
  if (Math.abs(a.length - b.length) > 1) return false;
  let i = 0;
  while (i < a.length && a[i] === b[i]) i++;
  return a.slice(i + 1) === b.slice(i + 1) || a.slice(i + 1) === b.slice(i) || a.slice(i) === b.slice(i + 1);  // one letter off
}
const NEG_MOODS = new Set(['Sad', 'Tense', 'Uncomfortable', 'Angry', 'Depressed', 'Stressed', 'Miserable', 'Furious']);

export type Report = { counts: Record<string, unknown>; candidates: Record<string, string[]> };

export function audit(trees: Tree[], prims: Map<string, Prim>, code?: { sent: (ev: string) => number; fn: (name: string) => string | undefined }, max = 25): Report {
  const all = trees.flatMap((t) => t.nodes), vis = all.filter(visible);
  const name = (n: Node) => `${prims.get(n.prim)?.Name || n.prim} [${trees.find((t) => t.key === n.tree)?.name}, node ${n.id}]`;
  const kids = new Map<string, Node[]>();
  for (const n of all) if (!n.root && n.parent !== n.id) { const k = `${n.tree}/${n.parent}`; (kids.get(k) ?? kids.set(k, []).get(k)!).push(n); }
  const childrenOf = (n: Node) => kids.get(`${n.tree}/${n.id}`) ?? [];
  const trees2 = new Map<string, Set<string>>();
  for (const n of vis) (trees2.get(n.prim) ?? trees2.set(n.prim, new Set()).get(n.prim)!).add(n.tree);
  const top = (m: Map<string, number>, k = 10) => [...m].sort((a, b) => b[1] - a[1]).slice(0, k).map(([a, b]) => `${a} ${b}`);
  const bump = (m: Map<string, number>, k: string) => m.set(k, (m.get(k) ?? 0) + 1);
  const hidTrig = new Map<string, number>(), potFn = new Map<string, number>();
  for (const n of all) {
    const p = prims.get(n.prim);
    if (!visible(n) && n.prim !== TIMER) bump(hidTrig, p?.TriggerEvent || '(none)');
    if (n.f.PotentialStartNode === 'true') bump(potFn, p?.PotentialStartFunction || '(none)');
  }
  // identical non-root subtrees: every field but ids and editor position
  const sig = (n: Node, d = 0): string => {
    const own = Object.entries(n.f).filter(([k]) => !['Id', 'ParentId', 'X', 'Y'].includes(k)).sort().map(([k, v]) => `${k}=${v}`).join(';') + `;req=${n.req}`;
    return d > 12 ? own : `${own}(${childrenOf(n).map((c) => sig(c, d + 1)).sort().join(',')})`;
  };
  const sigs = new Map<string, number>();
  for (const n of all) if (!n.root && childrenOf(n).length) bump(sigs, sig(n));
  const dupSub = [...sigs.values()].filter((v) => v > 1);
  const counts: Record<string, unknown> = {
    trees: trees.length, nodes: all.length, visible_wishes: vis.length, timers: all.filter((n) => n.prim === TIMER).length,
    hidden_logic: all.length - vis.length - all.filter((n) => n.prim === TIMER).length,
    visible_primitives: trees2.size,
    visible_nodes_prim_in_2plus_trees: vis.filter((n) => trees2.get(n.prim)!.size >= 2).length,
    visible_nodes_prim_in_5plus_trees: vis.filter((n) => trees2.get(n.prim)!.size >= 5).length,
    hidden_by_trigger: top(hidTrig, 12), potential_start_by_function: top(potFn, 8),
    visible_satisfy_0: vis.filter((n) => Number(n.f.SatisfactionTime) === 0).length,
    trees_with_null_dream: new Set(all.filter((n) => /^null dream/i.test(prims.get(n.prim)?.Name ?? '')).map((n) => n.tree)).size,
    identical_subtrees: `${dupSub.length} signatures, ${dupSub.reduce((a, b) => a + b, 0)} copies (all fields compared)`,
  };
  const c: Record<string, string[]> = {};
  const add = (k: string, s: string) => (c[k] ??= []).length < max ? c[k].push(s) : (c[k + ' (more)'] = [String(Number(c[k + ' (more)']?.[0] ?? 0) + 1)]);
  // C1: a sibling whose fixed weight is 0.01 (EA's CalculateWeight) and whose best draw (weight x MaxAdvertisement) is under a
  // tenth of a plain sibling's: offered far less often than its siblings, likely not what the tree author meant
  for (const n of all) {
    const ch = childrenOf(n).filter(visible), w = ch.map(fixedWeight), ad = (x: Node) => Number(x.f.MaxAdvertisement ?? 100);
    const plain = Math.max(0, ...ch.filter((_, i) => w[i] === 1).map(ad));
    ch.forEach((x, i) => { if (w[i] === 0.01 && plain > 0 && 0.01 * ad(x) < plain / 10) add('C1 drawn under a tenth as often as a plain sibling (all weights 0 + a zero-check flag or a required/excluded trait: weight 0.01)', `${name(x)} (max ad ${ad(x)} vs ${plain})`); });
  }
  for (const n of vis) {
    const p = prims.get(n.prim);
    if (!p) { add('C0 visible node whose primitive is missing', name(n)); continue; }
    if (Number(n.f.MaxAdvertisement) <= 0) add('C2 visible node with MaxAdvertisement 0 (never drawn)', name(n));
    const moods = (n.f.MoodFlavors || '').split(' ').filter(Boolean);
    if (moods.length && moods.every((m) => NEG_MOODS.has(m)) && Number(n.f.MinMood) === 0 && Number(n.f.MaxMood) === 0 && (Number(n.f.MoodWeight) > 0 || n.f.MoodZeroCheck === 'true'))
      add('C3 negative mood flavors with MinMood = MaxMood = 0 (the mood score may never be above 0)', name(n));
    if ((p.IsEverVisible ?? '').toLowerCase() !== 'true') add('C4 visible node on a primitive without IsEverVisible', name(n));
    if (likingNoTypes(n)) add('C7 liking weight or zero check with no relationship types (EA scores the liking 0: docs/923 §1)', `${name(n)} (weight ${n.f.RelationshipWeight ?? 0}, zero check ${n.f.RelationshipZeroCheck ?? 'false'})`);
  }
  counts.liking_no_types = `${vis.filter(likingNoTypes).length} visible, ${all.filter(likingNoTypes).length} all`;
  // C8, C9: a trait's wishes hang under a hidden "Have <X> Trait" node; its primitive's trigger (kTraitGained) opens the
  // subtree for a Sim who gains the trait after its wish setup (docs/923 §9), and the root already requires the trait
  let traitRoots = 0;
  for (const r of all) {
    const p = prims.get(r.prim), m = (p?.Name ?? '').match(TRAIT_ROOT);
    if (!m) continue;
    traitRoots++;
    if (!p!.TriggerEvent || p!.TriggerEvent === 'kEventNone') add('C8 trait root whose primitive has no trigger (a Sim who gains the trait later never gets its wishes: docs/923 §9)', name(r));
    const own = traitKey(m[1]), seen = new Set<string>(), stack = childrenOf(r).slice();
    while (stack.length) {
      const n = stack.pop()!;
      if (seen.has(n.id)) continue;
      seen.add(n.id); stack.push(...childrenOf(n));
      if (!visible(n)) continue;
      const exc = n.traits.some((t) => t.exc && sameTrait(traitKey(t.name), own)), other = n.traits.filter((t) => t.req && !sameTrait(traitKey(t.name), own)).map((t) => t.name);
      if (exc || other.length) add('C9 visible wish under a trait root that excludes that trait or requires another (never, or only for a two-trait Sim: docs/923 §10)', `${name(n)} under "${p!.Name}": ${exc ? 'excludes it' : ''}${exc && other.length ? ', ' : ''}${other.length ? 'requires ' + other.join(' + ') : ''}`);
    }
  }
  counts.trait_roots = traitRoots;
  if (code) {
    const seen = new Set<string>();
    for (const n of vis) {
      const p = prims.get(n.prim); if (!p) continue;
      const ev = p.TriggerEvent;
      if (ev && ev !== 'kEventNone' && !seen.has('ev:' + ev)) { seen.add('ev:' + ev); if (!code.sent(ev)) add('C5 trigger event no code names outside the enum and the wish code (never sent?)', `${ev}: ${name(n)}`); }
      const chk = p.CheckFunction ? code.fn(p.CheckFunction) : undefined, fb = p.FeedbackFunction ? code.fn(p.FeedbackFunction) : undefined;
      if (chk && fb && !seen.has('fn:' + n.prim) && /\bSubject\b/.test(chk) && !/\bSubject\b|MatchesSubject/.test(fb) && p.SubjectType && p.SubjectType !== 'None') {
        seen.add('fn:' + n.prim); add('C6 check function reads the subject, completion function and its helpers do not (golf pattern)', `${p.CheckFunction} / ${p.FeedbackFunction}: ${name(n)}`);
      }
    }
  }
  return { counts, candidates: c };
}

function* packages(dir: string): Generator<string> {
  for (const e of readdirSync(dir, { withFileTypes: true })) {
    const p = join(dir, e.name);
    if (e.isDirectory()) yield* packages(p); else if (e.name.toLowerCase().endsWith('.package')) yield p;
  }
}

export function loadGame(root: string) {
  const trees = new Map<string, string>(), xmls: string[] = [];
  for (const file of packages(root)) {
    const fd = openSync(file, 'r');
    try {
      const read = (pos: number, len: number) => { const b = Buffer.alloc(len); readSync(fd, b, 0, len, pos); return b; };
      const head = read(0, 96);
      if (head.toString('latin1', 0, 4) !== 'DBPF' || !head.readUInt32LE(36)) continue;
      const syn = Buffer.concat([head, read(head.readUInt32LE(64), head.readUInt32LE(44))]);
      syn.writeUInt32LE(96, 64);
      for (const e of readIndex(syn)) {
        if (e.type !== TYPE_DMTR && !(e.type === TYPE_XML && e.fileSize < 8 << 20)) continue;
        let body = read(e.offset, e.fileSize);
        if (e.compressed === 0xffff) body = refpack(body);
        const s = body.toString('utf8');
        if (e.type === TYPE_DMTR) trees.set(e.inst.toString(16).toUpperCase().padStart(16, '0'), s); // a later package overrides
        else if (/<(DreamsAndPromisesNodes|InstanceDefaults)>/.test(s.slice(0, 400))) xmls.push(s);
      }
    } finally { closeSync(fd); }
  }
  return { trees, xmls };
}

function codeIndex(root: string) {
  const files: string[] = [];
  const walk = (d: string) => { for (const e of readdirSync(d, { withFileTypes: true })) { const p = join(d, e.name); if (e.isDirectory()) walk(p); else if (e.name.endsWith('.cs')) files.push(p); } };
  walk(root);
  const refs = new Map<string, number>(), fns = new Map<string, string>();
  for (const f of files) {
    const s = readFileSync(f, 'utf8');
    const wish = /DreamsAndPromises/.test(f) || /[\\/]EventTypeId\.cs$/.test(f);
    if (!wish) for (const m of s.matchAll(/EventTypeId\.(k[A-Za-z0-9_]+)/g)) refs.set(m[1], (refs.get(m[1]) ?? 0) + 1);
    if (/DreamsAndPromisesDelegateFunctions\.cs$/.test(f)) for (const m of s.matchAll(/static [\w<>.\[\]]+ (\w+)\(/g)) {
      let i = s.indexOf('{', m.index!), d = 0, j = i;
      for (; j < s.length; j++) { if (s[j] === '{') d++; else if (s[j] === '}' && --d === 0) break; }
      fns.set(m[1], s.slice(i, j + 1));
    }
  }
  // a function's body with the bodies of the functions of the same class it calls, 3 levels deep (EA's wish functions hand
  // the subject test to helpers: BaseSocialFunction, SimDescriptionMatchesSubject, ...)
  const deep = (n: string, d = 0, seen = new Set<string>()): string | undefined => {
    const b = fns.get(n); if (b === undefined || seen.has(n)) return b === undefined ? undefined : '';
    seen.add(n);
    if (d >= 3) return b;
    return b + [...b.matchAll(/\b(\w+)\(/g)].map((m) => (fns.has(m[1]) ? deep(m[1], d + 1, seen) ?? '' : '')).join('');
  };
  return { sent: (ev: string) => refs.get(ev) ?? 0, fn: (n: string) => deep(n) };
}

function selfCheck() {
  const defs = parseDefaults('<InstanceDefaults><DreamVisible>true</DreamVisible><MaxAdvertisement>100</MaxAdvertisement><MinMood>0</MinMood><MaxMood>0</MaxMood><IsRoot>false</IsRoot></InstanceDefaults>');
  const node = (id: number, parent: number, prim: number, extra = '') => `<InstanceNode x:type="DreamNodeInstance"><Id>${id}</Id><ParentId>${parent}</ParentId><PrototypeId>${prim}</PrototypeId>${extra}</InstanceNode>`;
  const xml = `<DreamTree><Name>T</Name>${node(1, 1, 9, '<IsRoot>true</IsRoot><DreamVisible>false</DreamVisible>')}${node(2, 1, 10)}${node(3, 1, 11, '<TraitsZeroCheck>true</TraitsZeroCheck>')}` +
    `${node(4, 1, 12, '<MoodFlavors><MoodFlavor>Sad</MoodFlavor></MoodFlavors><MoodWeight>50</MoodWeight>')}${node(5, 1, 10, '<Traits><SelectedTrait><Trait>Evil</Trait><Required>true</Required></SelectedTrait></Traits>')}</DreamTree>`;
  const t = parseTree('A', xml, defs);
  assert.equal(t.nodes.length, 5); assert.equal(t.name, 'T'); assert.ok(t.nodes[0].root);
  assert.equal(t.nodes[3].f.MoodFlavors, 'Sad'); assert.equal(t.nodes[4].req, 1);
  assert.equal(fixedWeight(t.nodes[1]), 1); assert.equal(fixedWeight(t.nodes[2]), 0.01); assert.equal(fixedWeight(t.nodes[3]), undefined); assert.equal(fixedWeight(t.nodes[4]), 0.01);
  const prims = parsePrims('<DreamsAndPromisesNodes><Primitives><Name>Root</Name><Id>9</Id></Primitives><Primitives><Name>A</Name><Id>10</Id><IsEverVisible>True</IsEverVisible><TriggerEvent>kA</TriggerEvent></Primitives>' +
    '<Primitives><Name>B</Name><Id>11</Id><IsEverVisible>True</IsEverVisible><TriggerEvent>kB</TriggerEvent><SubjectType>Object</SubjectType><CheckFunction>BCheck</CheckFunction><FeedbackFunction>BFeed</FeedbackFunction></Primitives>' +
    '<Primitives><Name>C</Name><Id>12</Id></Primitives></DreamsAndPromisesNodes>');
  assert.equal(prims.size, 4);
  const r = audit([t], prims, { sent: (e) => (e === 'kA' ? 1 : 0), fn: (n) => (n === 'BCheck' ? '{ node.Subject.mObject }' : n === 'BFeed' ? '{ e.TargetObject }' : undefined) });
  const keys = Object.keys(r.candidates).join('|');
  assert.match(keys, /C1/); assert.equal(r.candidates[Object.keys(r.candidates).find((k) => k.startsWith('C1'))!].length, 2);
  assert.match(keys, /C3/); assert.match(keys, /C4/); assert.match(keys, /C5/); assert.match(keys, /C6/);
  assert.ok(!r.candidates[Object.keys(r.candidates).find((k) => k.startsWith('C5'))!].some((s) => s.startsWith('kA')));
  assert.equal(r.counts.visible_wishes, 4); assert.equal(r.counts.visible_nodes_prim_in_2plus_trees, 0);
  const lt = parseTree('L', `<DreamTree>${node(1, 1, 10, '<RelationshipWeight>5</RelationshipWeight>')}${node(2, 1, 10, '<RelationshipZeroCheck>true</RelationshipZeroCheck><Relationships><LongTermRelationshipTypes>Friend</LongTermRelationshipTypes></Relationships>')}${node(3, 1, 10, '<RelationshipZeroCheck>true</RelationshipZeroCheck>')}</DreamTree>`, defs);
  assert.deepEqual(lt.nodes.map(likingNoTypes), [true, false, true]); assert.ok(!likingNoTypes(t.nodes[1]));
  // C8 / C9: a trait root with no trigger; under it one wish requires another trait, one excludes the root's, one is fine
  const tp = parsePrims('<DreamsAndPromisesNodes><Primitives><Name>Have Hates the Outdoors Trait</Name><Id>20</Id></Primitives><Primitives><Name>Have Evil Trait</Name><Id>21</Id><TriggerEvent>kTraitGained</TriggerEvent></Primitives>' +
    '<Primitives><Name>W</Name><Id>10</Id><IsEverVisible>True</IsEverVisible></Primitives></DreamsAndPromisesNodes>');
  const sel = (t: string, k: string) => `<SelectedTrait><Trait>${t}</Trait><${k}>true</${k}></SelectedTrait>`;
  const tt = parseTree('R', `<DreamTree>${node(1, 1, 20, '<IsRoot>true</IsRoot><DreamVisible>false</DreamVisible>')}${node(2, 1, 10, `<Traits>${sel('Perceptive', 'Required')}</Traits>`)}` +
    `${node(3, 1, 10, `<Traits>${sel('HatesOutdoors', 'Excluded')}</Traits>`)}${node(4, 1, 10, `<Traits>${sel('HatesOutdoors', 'Required')}</Traits>`)}${node(5, 1, 21, '<DreamVisible>false</DreamVisible>')}${node(6, 5, 10)}</DreamTree>`, defs);
  assert.deepEqual(tt.nodes[1].traits, [{ name: 'Perceptive', req: true, exc: false }]);
  const tr = audit([tt], tp);
  const c8 = Object.keys(tr.candidates).find((k) => k.startsWith('C8'))!, c9 = Object.keys(tr.candidates).find((k) => k.startsWith('C9'))!;
  assert.equal(tr.candidates[c8].length, 1); assert.match(tr.candidates[c8][0], /Have Hates the Outdoors Trait/);
  assert.deepEqual(tr.candidates[c9].map((s) => s.replace(/.*: /, '')), ['excludes it', 'requires Perceptive']);
  assert.equal(tr.counts.trait_roots, 2);
  assert.ok(sameTrait(traitKey('Mean'), traitKey('MeanSpirited')) && sameTrait(traitKey('Computer Wiz'), traitKey('ComputerWhiz')) && sameTrait(traitKey('Cluless Pet'), traitKey('CluelessPet')));
  assert.ok(sameTrait(traitKey('Loves the Outdoors'), traitKey('LovesTheOutdoors')) && !sameTrait(traitKey('Nurturing'), traitKey('Perceptive')) && !sameTrait(traitKey('Diva'), traitKey('Snob')));
  console.log('wish-tree-audit self-check: ok');
}

if (import.meta.main ?? process.argv[1]?.endsWith('wish-tree-audit.ts')) {
  const a = process.argv.slice(2), opt = (k: string) => { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : undefined; };
  if (a.includes('--self-check')) { selfCheck(); process.exit(0); }
  const root = opt('--game') ?? (process.env.TS3_BIN ? join(process.env.TS3_BIN, '..', '..') : 'C:/Program Files (x86)/The Sims 3');
  if (!existsSync(root) || !statSync(root).isDirectory()) { console.error(`no game at ${root} (use --game <install root>)`); process.exit(2); }
  const g = loadGame(root);
  const defsXml = g.xmls.find((s) => s.includes('<InstanceDefaults>')), primXmls = g.xmls.filter((s) => s.includes('<DreamsAndPromisesNodes>'));
  if (!defsXml || !primXmls.length) { console.error(`NodeDefaults found: ${!!defsXml}, DreamsAndPromisesNodes found: ${primXmls.length}`); process.exit(3); }
  const defs = parseDefaults(defsXml), prims = new Map<string, Prim>();
  for (const x of primXmls) for (const [k, v] of parsePrims(x)) prims.set(k, { ...prims.get(k), ...v });
  const trees = [...g.trees].map(([k, x]) => parseTree(k, x, defs)).filter((t) => !/CAS_Major_Dream_Feeder/i.test(t.name));
  const code = opt('--code') ? codeIndex(opt('--code')!) : undefined;
  const r = audit(trees, prims, code, Number(opt('--max') ?? 25));
  console.log(`wish-tree-audit: ${root}: ${g.trees.size} tree resources (${trees.length} after the CAS feeder trees), ${prims.size} primitives, ${primXmls.length} primitive files${code ? ', code patterns on' : ', code patterns off (--code)'}`);
  for (const [k, v] of Object.entries(r.counts)) console.log(`  ${k}: ${Array.isArray(v) ? v.join('; ') : v}`);
  for (const [k, v] of Object.entries(r.candidates)) { console.log(`\n${k}: ${k.endsWith('(more)') ? v[0] + ' more' : v.length}`); if (!k.endsWith('(more)')) for (const s of v) console.log(`  - ${s}`); }
  if (opt('--json')) writeFileSync(opt('--json')!, JSON.stringify(r, null, 1));
}
