// docs/1011 rule 25, moment gate: a diff that touches the save path needs a queue with a `saveMatrix` job that pins this branch's
// new build(s) (memory save-change-test-matrix: the full matrix runs for every save-path change). Pure over git + the queue json.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","return check(files, mj,","return check([], mj,"]
import { git, jobsOf } from './lint-util.ts';

export const rules = [{ id: 'save-matrix', n: 25, moments: 'gate', source: 'memory save-change-test-matrix' }];

// save writers / readers: native save pipeline files (tests, fakes and the slim tool excluded) and the managed save fixes
export const SAVE_PATH = [/^native\/ts3native\/(?:save[a-z]*|decompress|footprint)(?:-core)?\.(?:cpp|h)$/, /^mods\/ts3fixes\/src\/\w*Save\w*\.cs$/];
export const touchesSavePath = (files: string[]) => files.filter(f => SAVE_PATH.some(r => r.test(f)));
// mutant: ["matrix missing ignored","if (!matrixJobs.length) return","if (false) return"]
// mutant: ["old matrix pin accepted","!matrixJobs.some(m => m.pins.some(p => newBuilds.includes(p)))","false"]
// mutant: ["managed save fixes dropped",", /^mods\\/ts3fixes\\/src\\/\\w*Save\\w*\\.cs$/]","]"]
// mutant: ["test files counted","(?:-core)?\\.(?:cpp|h)$/","(?:-[a-z]+)?\\.(?:cpp|h)$/"]
// mutant: ["gate only dropped","export const atGate = (m: string) => m === 'gate';","export const atGate = (m: string) => true;"]
const PINS = ['asi', 'iniBase', 'fixesPackage', 'fixesBuild', 'agentPackage'];
const pinNames = (j: any) => PINS.flatMap(k => typeof j[k] === 'string' ? [j[k].replace(/^game-copy\//, '')] : []);

export function check(files: string[], matrixJobs: { queue: string; pins: string[] }[], newBuilds: string[] | null): Finding[] {
  const hit = touchesSavePath(files);
  if (!hit.length) return [];
  const msg = (why: string) => `diff touches the save path (${hit.slice(0, 3).join(', ')}${hit.length > 3 ? `, +${hit.length - 3}` : ''}) and ${why}; run the save matrix (queue job with saveMatrix) on the new build`;
  if (!matrixJobs.length) return [{ rule: 'save-matrix', kind: 'violation', msg: msg('no queue has a saveMatrix job') }];
  if (newBuilds?.length && !matrixJobs.some(m => m.pins.some(p => newBuilds.includes(p)))) return [{ rule: 'save-matrix', kind: 'violation', queue: matrixJobs[0].queue, msg: msg(`no saveMatrix job pins a build this branch registered (${newBuilds.slice(0, 3).join(', ')})`) }];
  return [];
}
const names = (txt: string | null) => { try { return txt ? ((JSON.parse(txt).builds ?? []) as { name: string }[]).map(b => b.name) : null; } catch { return null; } };
export const atGate = (m: string) => m === 'gate';
export function audit(ctx: AuditCtx): Finding[] {
  if (!atGate(ctx.moment)) return [];
  const files = (git(ctx.repo, ['diff', '--name-only', `${ctx.base}...HEAD`]) ?? '').split('\n').filter(Boolean);
  const now = names(((): string | null => { try { return readFileSync(join(ctx.repo, 'docs/data/builds.json'), 'utf8'); } catch { return null; } })()), was = names(git(ctx.repo, ['show', `${ctx.base}:docs/data/builds.json`]));
  const mj = ctx.queues.flatMap(q => jobsOf(q.json).filter(j => j.saveMatrix).map(j => ({ queue: q.name, pins: pinNames(j) })));
  return check(files, mj, now && was ? now.filter(n => !was.includes(n)) : null);
}

if (process.argv.includes('--self-check') && /lint-save\.ts$/.test(process.argv[1] ?? '')) {
  for (const f of ['native/ts3native/savewrite.cpp', 'native/ts3native/saveframes-core.h', 'native/ts3native/decompress.cpp', 'native/ts3native/footprint.cpp', 'mods/ts3fixes/src/SaveCleanup.cs', 'mods/ts3fixes/src/SavedStacks.cs', 'mods/ts3fixes/src/OutfitWaitSaved.cs'])
    assert.equal(touchesSavePath([f]).length, 1, f);
  for (const f of ['native/ts3native/savecompress-test.cpp', 'native/ts3native/savecompress-fake.h', 'native/ts3native/saveslim-tool.cpp', 'native/ts3native/clouded.cpp', 'docs/save.md', 'mods/ts3fixes/src/Other.cs'])
    assert.equal(touchesSavePath([f]).length, 0, f);
  const m = (pins: string[]) => [{ queue: 'q', pins }];
  assert.equal(check(['docs/a.md'], [], []).length, 0, 'no save path, no finding');
  assert.equal(check(['native/ts3native/savewrite.cpp'], [], []).length, 1, 'no matrix queue');
  assert.equal(check(['native/ts3native/savewrite.cpp'], m(['ts3native.asi.old']), ['ts3native.asi.new']).length, 1, 'matrix pins an old build');
  assert.equal(check(['native/ts3native/savewrite.cpp'], m(['ts3native.asi.new']), ['ts3native.asi.new']).length, 0);
  assert.equal(check(['native/ts3native/savewrite.cpp'], m(['ts3native.asi.x']), null).length, 0, 'builds unknown: matrix existing is enough');
  assert.equal(check(['native/ts3native/savewrite.cpp'], m(['ts3native.asi.x']), []).length, 0, 'no new build registered');
  assert.equal(atGate('gate') && !atGate('write') && !atGate('start'), true, 'gate only');
  console.log('lint-save self-check ok');
}
