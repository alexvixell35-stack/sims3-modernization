// Shared inputs of the test-audit rule modules (no audit() here, so test-audit.ts does not load it as a plugin): builds.json of
// this tree and of the base ref, the fix ledger, git ancestry, repros.json. Each rule module has a pure check(ctx, env) for the
// self-check fixtures and an audit(ctx) that builds the real Env with envFor(ctx).
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import type { AuditCtx, Finding } from './types.ts';
// self-check: node tools/harness/test-audit.ts --self-check covers this module
// mutant: ["promote date ignored", "e.now < PROMOTE_AT ?", "false ?"]
// mutant: ["promote flag ignored", "promote && e.now", "e.now"]
// mutant: ["jobsOf drops agentPackage", "json?.agentPackage && !j.agentPackage ?", "false ?"]
// mutant: ["pinKeys missing fixesBuild", "'fixesPackage', 'fixesBuild', 'agentPackage'", "'fixesPackage', 'agentPackage'"]
// mutant: ["folder pin not matched", "export const folderPin = (v: unknown): string | undefined => typeof v === 'string' && FOLDER.test(v)", "export const folderPin = (v: unknown): string | undefined => false"]
// mutant: ["folder pin sha not compared", "(b as any).sha256 === createHash", "(b as any).sha256 !== createHash"]
// mutant: ["pin name strips game-copy not", "(?:game-copy\\/)?(ts3", "(ts3"]

export type Build = { name: string; kind?: string; version?: string; commit?: string; created?: string; lineage?: string; srcDigest?: string };
export type Fix = { at: string; branch: string; commit: string; kind: string; scope: string; note?: string };
export type Env = {
  builds: Build[];                 // docs/data/builds.json of the queue's tree
  base: Build[] | null;            // builds.json at the base ref (null: unreadable, rules that need it stay quiet)
  ledger: Fix[];                   // docs/data/fix-ledger.jsonl
  ancestor: (commit: string, of: string) => boolean | undefined; // undefined: a commit git does not know (never a finding)
  head: string;                    // HEAD of the queue's tree (harness fixes must be in it)
  repros: Map<string, { id: string; steps: any[] }>;
  now: Date;
  coverage?: (q: { name: string; path: string }) => string[] | null; // world-coverage.ts lines; null = tool not on this tree
  folder?: (path: string) => string | null | undefined; // folder pin -> builds.json name by sha256; null = no entry has that sha; undefined = file not here
};

// New V rules print as P until this time (docs/1011 §3.4: one day of chains as print-only first)
// moved from 2026-12-13 12:00 until all docs/1014 §6 must-fix items are merged (docs/1014 pre-mortem stopgap)
export const PROMOTE_AT = new Date('2026-12-15T12:00:00+08:00');
export const finding = (rule: string, kind: Finding['kind'], queue: string, msg: string, e: Pick<Env, 'now'>, promote = true): Finding =>
  kind === 'violation' && promote && e.now < PROMOTE_AT ? { rule, kind: 'proposal', queue, msg: `${msg} (violation from ${PROMOTE_AT.toISOString().slice(0, 16)}Z)` } : { rule, kind, queue, msg };

export const PIN_KEYS = ['asi', 'iniBase', 'fixesPackage', 'fixesBuild', 'agentPackage'] as const;
const PIN = /^(?:game-copy\/)?(ts3(?:native|fixes|agent)\.[\w.+-]+)$/;
export const pinName = (v: unknown): string | undefined => typeof v === 'string' ? PIN.exec(v)?.[1] : undefined;
// folder pins (docs/1014 #7): game-copy/<dir>/ts3native.asi (EA, release-verify, perf queues) name no set; Env.folder resolves them by sha256
const FOLDER = /^game-copy\/[^/\\]+\/ts3(?:native|fixes|agent)[\w.-]*\.(?:asi|package)$/;
export const folderPin = (v: unknown): string | undefined => typeof v === 'string' && FOLDER.test(v) ? v : undefined;
// build set tag of a build name: ts3native.asi.<set>, ts3fixes.package.<set>, a lane's ts3fixes.<set> ...
export const setTag = (n: string) => n.replace(/^ts3(?:native\.(?:asi|ini)|fixes\.package|fixes|agent\.package|agent)\./, '');
export const jobsOf = (json: any): any[] => (Array.isArray(json) ? json : json?.jobs ?? []).map((j: any) => ({ ...j, ...(json?.agentPackage && !j.agentPackage ? { agentPackage: json.agentPackage } : {}) }));
export const pinsOf = (j: any): string[] => PIN_KEYS.map(k => pinName(j[k])).filter((x): x is string => !!x);
export const reproIds = (j: any): string[] => { const r = j.run ?? {}, p = r.profile ?? {}; return [r.repro, p.repro, ...(p.repros ?? []).map((x: any) => typeof x === 'string' ? x : x?.id)].filter((x): x is string => typeof x === 'string'); };

const git = (cwd: string, args: string[]) => execFileSync('git', args, { cwd, encoding: 'utf8', windowsHide: true, timeout: 60000, maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'] });
const cache = new Map<string, Env>();
export function envFor(ctx: AuditCtx): Env {
  const k = `${ctx.repo}|${ctx.base}`; if (cache.has(k)) return cache.get(k)!;
  const rd = (p: string) => readFileSync(join(ctx.repo, p), 'utf8');
  const builds = (JSON.parse(rd('docs/data/builds.json')).builds ?? []) as Build[];
  let base: Build[] | null = null; try { base = JSON.parse(git(ctx.repo, ['show', `${ctx.base}:docs/data/builds.json`])).builds ?? null; } catch { /* no base ref */ }
  const lf = join(ctx.repo, 'docs/data/fix-ledger.jsonl');
  const ledger = existsSync(lf) ? readFileSync(lf, 'utf8').split('\n').filter(l => l.trim()).flatMap(l => { try { return [JSON.parse(l)]; } catch { return []; } }) : [];
  const revs = new Map<string, Set<string> | null>(), known = new Map<string, boolean>();
  const ancestry = (of: string) => { if (!revs.has(of)) { try { revs.set(of, new Set(git(ctx.repo, ['rev-list', of]).split('\n').map(s => s.slice(0, 7)))); } catch { revs.set(of, null); } } return revs.get(of)!; };
  // one `git cat-file --batch-check` for every ledger commit instead of a rev-parse per commit (register moment took ~25 s)
  const prefill = () => {
    const cs = [...new Set(ledger.map((r: any) => r.commit).filter((c: any) => typeof c === 'string' && /^[0-9a-f]{7,40}$/.test(c)))] as string[];
    if (!cs.length) return;
    try {
      const out = execFileSync('git', ['cat-file', '--batch-check'], { cwd: ctx.repo, input: cs.map(c => `${c}^{commit}`).join('\n') + '\n', encoding: 'utf8', windowsHide: true, timeout: 60000, maxBuffer: 64 << 20, stdio: ['pipe', 'pipe', 'ignore'] }).split('\n');
      cs.forEach((c, i) => known.set(c, / commit /.test(out[i] ?? '')));
    } catch { /* fall back to rev-parse per commit */ }
  };
  let filled = false;
  const isKnown = (c: string) => { if (!filled) { filled = true; prefill(); } if (!known.has(c)) { try { git(ctx.repo, ['rev-parse', '--verify', '-q', `${c}^{commit}`]); known.set(c, true); } catch { known.set(c, false); } } return known.get(c)!; };
  const ancestor = (c: string, of: string) => { if (!/^[0-9a-f]{7,40}$/.test(c)) return undefined; const s = ancestry(of); if (!s) return undefined; return s.has(c.slice(0, 7)) ? true : isKnown(c) ? false : undefined; };
  let head = ''; try { head = git(ctx.repo, ['rev-parse', 'HEAD']).trim(); } catch { /* not a git tree */ }
  const rp = join(ctx.repo, 'tools/harness/repros.json');
  const repros = new Map<string, any>(existsSync(rp) ? (JSON.parse(readFileSync(rp, 'utf8')) as any[]).map(r => [r.id, r]) : []);
  const wc = join(ctx.repo, 'tools/harness/world-coverage.ts');
  const coverage = (q: { name: string }) => {
    if (!existsSync(wc)) return null;
    try { execFileSync(process.execPath, [wc, '--quiet', '--queues', q.name, '--root', ctx.repo], { encoding: 'utf8', windowsHide: true, timeout: 120000, stdio: ['ignore', 'pipe', 'pipe'] }); return []; }
    catch (e: any) { return String(e.stdout ?? '').split('\n').map(s => s.trim()).filter(Boolean).slice(0, 5); }
  };
  let main = ctx.repo; try { main = resolve(ctx.repo, git(ctx.repo, ['rev-parse', '--git-common-dir']).trim(), '..'); } catch { /* not a git tree */ }
  const shas = new Map<string, string | null | undefined>();
  const folder = (p: string) => {
    if (!shas.has(p)) { const f = [join(ctx.repo, p), join(main, p)].find(existsSync); // game-copy lives in the main checkout
      shas.set(p, f ? builds.find(b => (b as any).sha256 === createHash('sha256').update(readFileSync(f)).digest('hex'))?.name ?? null : undefined); }
    return shas.get(p);
  };
  const env: Env = { builds, base, ledger, ancestor, head, repros, folder, now: new Date(Number(process.env.TS3_AUDIT_NOW_MS) || Date.now()), coverage };
  cache.set(k, env); return env;
}
