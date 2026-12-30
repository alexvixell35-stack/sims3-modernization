// Pin rules of docs/1011 §2.1: 6 unregistered pin, 16 lane pin without gateBranch, 7 superseded set (lineage), 3 stale version
// read-back regex, 8 ledger fix missing from the pinned build. Moments write, start and register.
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","export const audit = (ctx: AuditCtx) => check(ctx, envFor(ctx));","export const audit = (ctx: AuditCtx) => [];"]
import { type Build, type Env, envFor, finding, folderPin, jobsOf, PIN_KEYS, pinsOf, setTag } from './env.ts';
// self-check: node tools/harness/test-audit.ts --self-check covers this module
// mutant: ["folder pin unresolved", "if (n) res.set(k, n);", ""]
// mutant: ["folder pin without entry quiet", "if (n === null) once(", "if (false) once("]
// mutant: ["setup fixes counted", "fix.kind === 'setup' ||", "false ||"]
// mutant: ["lane gate not enforced", "inBase && !inBase.has(p) && !gate", "false"]
// mutant: ["pinReason ignored for lineage", "b.lineage && !j.pinReason", "b.lineage"]
// mutant: ["stale version ignored", "v !== asi.version", "false"]
// mutant: ["tuning variant counted as a newer set", "&& !sameSet(x, b))", ")"]
// mutant: ["a sibling variant counted as newer", "!siblings(x, b, e.builds) && ", ""]
// mutant: ["proof variants counted as newer", "!proofOf(x, b) && ", ""]
// mutant: ["proof mark of another kind exempt", "&& x.kind === b.kind", ""]
// mutant: ["variant with other source exempt", "!!a.srcDigest && a.srcDigest === b.srcDigest &&", ""]
// mutant: ["newer must be strictly newer", "(x.created ?? '') > (b.created ?? '')", "true"]

export const rules = [
  { id: 'unregistered-pin', n: 6, moments: 'write,start,register', source: 'incident 12-12' },
  { id: 'lane-gate', n: 16, moments: 'write,start', source: 'AGENTS.md' },
  { id: 'superseded', n: 7, moments: 'write,start,register', source: 'memory repin-queued-on-every-fix' },
  { id: 'stale-version', n: 3, moments: 'write,start,register', source: 'memory repin-queued-on-every-fix' },
  { id: 'pending-ledger', n: 8, moments: 'write,start,register', source: 'rules-to-code L4, docs/377' },
  { id: 'fix-missing', n: 8, moments: 'write,start,register', source: 'AGENTS.md 4b, docs/377' },
];
const VER = /^\^?ts3native ((?:\\?[\w.+-])+) /; // `^ts3native 0.36.343-cc1208z ` read-back keys (repin.ts moves them)
// one set, two tunings: <set> and <set>-<variant> built from the same source (srcDigest). Their build times differ by seconds and say
// nothing about which is newer (integration-1212b was built 12 s after integration-1212b-on). A rebuild has another srcDigest.
// Two variants of one registered set (<set>-<v1>, <set>-<v2>, one proof package per fix) are siblings: neither supersedes the other.
const stem = (b: Build) => setTag(b.name).replace(/-[^-]+$/, '');
const siblings = (a: Build, b: Build, all: Build[]) => !!a.srcDigest && a.srcDigest === b.srcDigest && stem(a) === stem(b) && all.some(x => setTag(x.name) === stem(a));
// Proof builds: builds.json marks them `proofOf: "<base set>"` (functionally that set's source, other tunings); they do not supersede that set
// pin of the same kind. Source and tuning digests cannot tell them from a real fix built as <set>-on / <set>-off.
const proofOf = (x: Build, b: Build) => x.proofOf === setTag(b.name) && x.kind === b.kind;
const sameSet = (a: Build, b: Build) => !!a.srcDigest && a.srcDigest === b.srcDigest && (setTag(a.name).startsWith(`${setTag(b.name)}-`) || setTag(b.name).startsWith(`${setTag(a.name)}-`));
const unesc = (s: string) => s.replace(/\\(.)/g, '$1');

export function check(ctx: AuditCtx, e: Env): Finding[] {
  const out: Finding[] = [], byName = new Map(e.builds.map(b => [b.name, b])), inBase = e.base && new Set(e.base.map(b => b.name));
  for (const q of ctx.queues) {
    const gate = typeof q.json?.gateBranch === 'string' || typeof q.json?.gateWaived === 'string', seen = new Set<string>();
    const once = (key: string, f: () => Finding) => { if (!seen.has(key)) { seen.add(key); out.push(f()); } };
    const jobs = jobsOf(q.json), missing = new Map<string, { fix: any; jobs: string[] }>();
    for (const j of jobs) {
      // folder pins resolve to the builds.json entry with the same sha256 (docs/1014 #7), then every pin rule reads them like a named pin
      const res = new Map<string, string>();
      for (const k of PIN_KEYS) {
        const f = folderPin(j[k]), n = f && e.folder ? e.folder(f) : undefined;
        if (n === null) once(`6 ${f}`, () => finding('unregistered-pin', 'violation', q.name, `folder pin ${f} matches no docs/data/builds.json entry by sha256 | fix: node tools/builds.ts add ${f} --name <ts3native.asi|ts3fixes.package|ts3agent.package>.<set> (or pin a registered set)`, e, false));
        if (n) res.set(k, n);
      }
      const pins = [...pinsOf(j), ...res.values()];
      for (const p of pins) {
        const b = byName.get(p);
        if (!b) { once(`6 ${p}`, () => finding('unregistered-pin', 'violation', q.name, `${p} is not in docs/data/builds.json | fix: node tools/builds.ts add game-copy/${p} --name ${p} (or repin to a registered set)`, e, false)); continue; }
        if (inBase && !inBase.has(p) && !gate) once(`16 ${p}`, () => finding('lane-gate', 'violation', q.name, `${p} is registered on this branch only (not at ${ctx.base}) and the queue names no gateBranch | fix: add "gateBranch": "<lane branch>" (or "gateWaived": "<reason>")`, e));
        if (b.lineage && !j.pinReason && q.json?.repin !== false) {
          const newer = e.builds.filter(x => x.lineage === b.lineage && x.name.replace(setTag(x.name), '') === p.replace(setTag(p), '') && (x.created ?? '') > (b.created ?? '') && !siblings(x, b, e.builds) && !proofOf(x, b) && !sameSet(x, b)).sort((a, c) => (c.created ?? '').localeCompare(a.created ?? ''))[0];
          if (newer) once(`7 ${p}`, () => finding('superseded', 'violation', q.name, `pins ${setTag(p)}, lineage ${b.lineage} has ${setTag(newer.name)} | fix: node tools/harness/repin.ts ${setTag(newer.name)} --queues ${q.name}`, e));
        }
      }
      const asi = byName.get(pinsOf({ asi: j.asi })[0] ?? res.get('asi') ?? '');
      if (asi?.version) for (const key of Object.keys({ ...j.logRequire, ...j.regexCases })) {
        const m = VER.exec(key), v = m && unesc(m[1]);
        if (v && /^\d+\.\d+\.\d+/.test(v) && v !== asi.version) once(`3 ${key}`, () => finding('stale-version', 'violation', q.name, `job ${j.id}: read-back /${key}/ names ${v}, the pinned ${asi.name} is ${asi.version} | fix: node tools/harness/repin.ts ${setTag(asi.name)} --queues ${q.name}`, e));
      }
      if (j.pinReason) continue;
      const commits = pins.map(p => byName.get(p)?.commit).filter((c): c is string => !!c);
      for (const fix of e.ledger) {
        // only fixes that reached the base ref: a ledger row of an unmerged lane is not owed to this queue yet
        // a ledger row with no sha ("pending") can never propagate: older than 2 h it is a WARNING (proposal) until `propagate.ts fix-pending` or a `dead: true` flag retires the row
        if (!/^[0-9a-f]{7,40}$/i.test(fix.commit ?? '')) { if (!fix.dead && e.now.getTime() - Date.parse(fix.at) > 2 * 3600e3) once(`pend ${fix.branch}`, () => finding('pending-ledger', 'proposal', q.name, `ledger row ${fix.branch} has commit "${fix.commit}" since ${fix.at} | fix: node tools/harness/propagate.ts fix-pending`, e)); continue; }
        if (fix.kind === 'setup' || !fix.commit || typeof fix.scope !== 'string' || e.ancestor(fix.commit, ctx.base) !== true || !fix.scope.split(';')[0].split(',').map(s => s.trim()).some(s => s === 'all' || q.name.includes(s))) continue;
        const has = fix.kind === 'harness' ? (e.head ? [e.ancestor(fix.commit, e.head)] : []) : commits.map(c => e.ancestor(fix.commit, c));
        if (has.length && has.every(h => h === false)) { const m = missing.get(fix.commit) ?? { fix, jobs: [] }; m.jobs.push(j.id); missing.set(fix.commit, m); }
      }
    }
    for (const { fix, jobs: js } of missing.values()) out.push(finding('fix-missing', 'violation', q.name,
      `ledger fix ${fix.commit} (${fix.kind}, scope ${fix.scope}, ${fix.branch}) is not in the ${fix.kind === 'harness' ? 'harness tree' : 'pinned build'} of ${js.length} job(s) (${js.slice(0, 3).join(', ')}) | fix: ${fix.kind === 'harness' ? 'merge master into the queue\'s tree' : 'rebuild + repin, or node tools/harness/propagate.ts run'}`, e));
  }
  return out;
}
export const audit = (ctx: AuditCtx) => check(ctx, envFor(ctx));
export type { Build };
