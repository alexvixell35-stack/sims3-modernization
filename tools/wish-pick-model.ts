// docs/924 §5.2: offline pick model of EA's wish trees, for trait reactivity. When a wish (or a hidden start node) completes,
// EA draws the next wish among its visible children by advertisement: CalculateWeight x (Max - Min) x lifetime + Min
// (ScoreChildren, CalculateAdvertisement, SelectDreamsToDisplay with GetWeightedRandomObjectFromList). For a Sim with one
// trait T this model gives, per completed node ("parent"), the share of that draw won by a wish that names T (optional or
// required, not excluded). It does not know the other scores (age, mood, skill, career, liking: each counts 0.5 and their
// zero checks pass), does not run check functions, and weighs every parent the same; "hubs" are parents with 8 or more
// visible children (the daily start nodes decide most wishes). Modes: ea (EA's formula) and scale (wishweightscalehh,
// docs/924 §5.1: a wish with no weights that passes its tests gets 1, not 0.01). Nothing from the game is written.
//   node tools/wish-pick-model.ts [--game <install root>] [--traits A,B] [--hubs <n>]
//   node tools/wish-pick-model.ts --trees-dir <dir of tree XML> --defaults <NodeDefaults XML> [--prims <primitives XML>] ...
//   node tools/wish-pick-model.ts --self-check
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { loadGame, parseDefaults, parsePrims, parseTree, type Node, type Prim } from './wish-tree-audit.ts';

const TIMER = '245410120';
const W = ['SkillsWeight', 'AgeWeight', 'CareersWeight', 'TraitsWeight', 'MoodWeight', 'RelationshipWeight'];
const ZC = ['AgeZeroCheck', 'RelationshipZeroCheck', 'MoodZeroCheck', 'SkillsZeroCheck', 'CareersZeroCheck', 'TraitsZeroCheck'];
export type MNode = Node;
export type Mode = 'ea' | 'scale';

export function parseModelTree(key: string, xml: string, defs: Record<string, string>): MNode[] {
  return parseTree(key, xml, defs).nodes;
}

const num = (n: MNode, k: string) => Number(n.f[k] ?? 0);
// EA's DreamNodeInstance.TraitsScore for a Sim with the traits `has`
export function traitsScore(n: MNode, has: Set<string>): number {
  let c = 0;
  for (const t of n.traits) {
    if (t.req && !has.has(t.name)) return -1;
    if (t.exc && has.has(t.name)) return -1;
    if (!t.req && has.has(t.name)) c++;
  }
  const min = num(n, 'MinTraitsMatch');
  return min === 0 ? 1 : Math.min(1, Math.max(0, c / min));
}
// EA's ActiveDreamNode.CalculateWeight with the model's assumptions; -1 = never offered to this Sim
export function weight(n: MNode, has: Set<string>, mode: Mode): number {
  const sum = W.reduce((a, w) => a + num(n, w), 0);
  const hard = n.traits.some((t) => t.req || t.exc), zc = ZC.some((z) => n.f[z] === 'true');
  let v = 0;
  if (sum === 0) { v = 1; if (!zc && !hard) return 1; }
  if (num(n, 'TraitsWeight') > 0 || n.f.TraitsZeroCheck === 'true' || hard) {
    const ts = traitsScore(n, has);
    if (ts < 0 || (ts === 0 && n.f.TraitsZeroCheck === 'true')) return -1;
    v += num(n, 'TraitsWeight') * ts;
  }
  for (const w of W) if (w !== 'TraitsWeight') v += num(n, w) * 0.5;
  if (sum === 0 && mode === 'scale') return 1;
  return v / 100;
}
export const advert = (n: MNode, w: number) => w * (num(n, 'MaxAdvertisement') - num(n, 'MinAdvertisement')) + num(n, 'MinAdvertisement');
const visible = (n: MNode) => n.f.DreamVisible !== 'false' && n.prim !== TIMER;
const namesT = (n: MNode, t: string) => n.traits.some((x) => x.name === t && !x.exc);

export type Parent = { tree: string; prim: string; kids: MNode[] };
export function parents(trees: MNode[][]): Parent[] {
  const out: Parent[] = [];
  for (const nodes of trees) {
    const byId = new Map(nodes.map((n) => [n.id, n])), kids = new Map<string, MNode[]>();
    for (const n of nodes) if (visible(n)) { if (!kids.has(n.parent)) kids.set(n.parent, []); kids.get(n.parent)!.push(n); }
    for (const [pid, k] of kids) out.push({ tree: nodes[0]?.tree ?? '', prim: byId.get(pid)?.prim ?? '', kids: k });
  }
  return out;
}
// one draw at a parent: the share won by wishes naming T (undefined when nothing can be offered to this Sim), and
// whether a wish naming T can be offered there at all
export function share(p: Parent, T: string, mode: Mode): [number, boolean] | undefined {
  const has = new Set([T]);
  let tot = 0, t = 0, offered = false;
  for (const n of p.kids) {
    const w = weight(n, has, mode);
    const a = w < 0 ? 0 : advert(n, w);
    if (a <= 0) continue;
    tot += a;
    if (namesT(n, T)) { t += a; offered = true; }
  }
  return tot > 0 ? [t / tot, offered] : undefined;
}

export function report(trees: MNode[][], prims: Map<string, Prim>, traits: string[], hubMin: number): string[] {
  const ps = parents(trees), hubs = ps.filter((p) => p.kids.length >= hubMin);
  const lines: string[] = [`${trees.length} trees, ${ps.length} parents with a visible child, ${hubs.length} hubs (${hubMin}+ visible children)`];
  const pct = (x: number) => (100 * x).toFixed(1).padStart(5) + '%';
  lines.push('trait                 parents offering a T-wish   T share there: ea / scale   T share at hubs: ea / scale   T share of all draws: ea / scale');
  for (const T of traits) {
    const r = (['ea', 'scale'] as Mode[]).map((m) => {
      let n = 0, there = 0, all = 0, alln = 0, hub = 0, hubn = 0;
      for (const p of ps) {
        const r = share(p, T, m);
        if (r === undefined) continue;
        const [s, offered] = r;
        all += s; alln++;
        if (offered) { there += s; n++; }
        if (p.kids.length >= hubMin) { hub += s; hubn++; }
      }
      return { n, there: n ? there / n : 0, hub: hubn ? hub / hubn : 0, all: alln ? all / alln : 0 };
    });
    lines.push(`${T.padEnd(22)}${String(r[0].n).padStart(6)}                ${pct(r[0].there)} ${pct(r[1].there)}              ${pct(r[0].hub)} ${pct(r[1].hub)}              ${pct(r[0].all)} ${pct(r[1].all)}`);
  }
  lines.push('', 'largest hubs (visible children; of them: naming a trait, with no weights and a test (0.01 in EA), MinTraitsMatch above the traits listed):');
  for (const h of [...hubs].sort((a, b) => b.kids.length - a.kids.length).slice(0, 15)) {
    const gated = h.kids.filter((n) => W.every((w) => num(n, w) === 0) && (n.traits.some((t) => t.req || t.exc) || ZC.some((z) => n.f[z] === 'true'))).length;
    const over = h.kids.filter((n) => { const o = n.traits.filter((t) => !t.req && !t.exc).length; return o > 0 && num(n, 'MinTraitsMatch') > o; }).length;
    lines.push(`  ${String(h.kids.length).padStart(3)} ${(prims.get(h.prim)?.Name ?? (h.prim || 'tree root')).slice(0, 48).padEnd(49)} ${h.kids.filter((n) => n.traits.length).length} / ${gated} / ${over}`);
  }
  return lines;
}

function selfCheck() {
  const defs = { MaxAdvertisement: '100', MinAdvertisement: '0', MinTraitsMatch: '0', DreamVisible: 'true' };
  const st = (name: string, req: boolean, exc: boolean) => `<SelectedTrait><Trait>${name}</Trait><Required>${req}</Required><Excluded>${exc}</Excluded></SelectedTrait>`;
  const node = (id: number, extra: string, tr: string) => `<InstanceNode><Id>${id}</Id><ParentId>1</ParentId><PrototypeId>${id + 100}</PrototypeId>${extra}<Traits>${tr}</Traits></InstanceNode>`;
  const xml = `<DreamTree>${node(1, '<DreamVisible>false</DreamVisible>', '')}${node(2, '', '')}${node(3, '', st('Evil', true, false))}${node(4, '<TraitsWeight>100</TraitsWeight><MinTraitsMatch>10</MinTraitsMatch>', st('Evil', false, false))}${node(5, '', st('Shy', false, true))}</DreamTree>`;
  const n = parseModelTree('T', xml, defs), evil = new Set(['Evil']);
  assert.deepEqual(n.map((x) => x.traits.length), [0, 0, 1, 1, 1]);
  assert.equal(weight(n[1], evil, 'ea'), 1);                 // no weights, no test: 1
  assert.equal(weight(n[2], evil, 'ea'), 0.01);              // no weights, required trait the Sim has: EA's 1 / 100
  assert.equal(weight(n[2], evil, 'scale'), 1);              // wishweightscalehh
  assert.equal(weight(n[2], new Set(), 'ea'), -1);           // required trait missing
  assert.equal(weight(n[3], evil, 'ea'), 0.1);               // TraitsWeight 100, 1 match of MinTraitsMatch 10
  assert.equal(weight(n[4], new Set(['Shy']), 'scale'), -1); // excluded trait
  const p = parents([n]);
  assert.equal(p.length, 1);
  assert.equal(p[0].kids.length, 4);                         // the hidden node is not a candidate
  // Evil Sim at the parent, EA: ads 100 (plain), 1 (required Evil), 10 (weighted Evil), 1 (not Shy) -> Evil share 11/112
  assert.ok(Math.abs(share(p[0], 'Evil', 'ea')![0] - 11 / 112) < 1e-9);
  assert.ok(Math.abs(share(p[0], 'Evil', 'scale')![0] - 110 / 310) < 1e-9);
  assert.deepEqual(share(p[0], 'Shy', 'ea'), [0, false]);   // a Shy Sim: plain 100 only, no Shy wish offered
  console.log('wish-pick-model self-check ok');
}

if (import.meta.main ?? process.argv[1]?.endsWith('wish-pick-model.ts')) {
  const a = process.argv.slice(2), opt = (k: string) => { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : undefined; };
  if (a.includes('--self-check')) { selfCheck(); process.exit(0); }
  let trees: MNode[][] = [], prims = new Map<string, Prim>();
  if (opt('--trees-dir')) {
    if (!opt('--defaults')) { console.error('--trees-dir needs --defaults <NodeDefaults XML>'); process.exit(2); }
    const defs = parseDefaults(readFileSync(opt('--defaults')!, 'utf8')), dir = opt('--trees-dir')!;
    trees = readdirSync(dir).filter((f) => f.endsWith('.xml')).map((f) => parseModelTree(f, readFileSync(join(dir, f), 'utf8'), defs));
    if (opt('--prims')) prims = parsePrims(readFileSync(opt('--prims')!, 'utf8'));
  } else {
    const root = opt('--game') ?? (process.env.TS3_BIN ? join(process.env.TS3_BIN, '..', '..') : 'C:/Program Files (x86)/The Sims 3');
    if (!existsSync(root)) { console.error(`no game at ${root} (use --game <install root> or --trees-dir)`); process.exit(2); }
    const g = loadGame(root);
    const defsXml = g.xmls.find((s) => s.includes('<InstanceDefaults>'));
    if (!defsXml) { console.error('NodeDefaults not found'); process.exit(3); }
    const defs = parseDefaults(defsXml);
    for (const x of g.xmls.filter((s) => s.includes('<DreamsAndPromisesNodes>'))) for (const [k, v] of parsePrims(x)) prims.set(k, { ...prims.get(k), ...v });
    trees = [...g.trees].map(([k, x]) => parseModelTree(k, x, defs)).filter((t) => t.length);
  }
  let traits = opt('--traits')?.split(',');
  if (!traits) {
    const count = new Map<string, number>();
    for (const nodes of trees) for (const n of nodes) if (visible(n)) for (const t of n.traits) if (!t.exc && !/Hidden|Chip|Pet$/.test(t.name)) count.set(t.name, (count.get(t.name) ?? 0) + 1);
    traits = [...count].sort((x, y) => y[1] - x[1]).slice(0, 30).map(([k]) => k);
  }
  for (const l of report(trees, prims, traits, Number(opt('--hubs') ?? 8))) console.log(l);
}
