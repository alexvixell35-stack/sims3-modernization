// Reads of files a running game queue may change (Saves, game Bin) and the text of a crashed dry run (v037final4: one gate
// dry run died once, its error lost). Skips only in a dry run, only for BUSY codes, always with a printed line; everything else throws.
//   node tools/harness/live-read.ts --self-check
import { resolve } from 'node:path';
// mutant: ["a real run skips a busy file","if (!dryRun || !BUSY.test(code ?? '')) throw e;","if (!BUSY.test(code ?? '')) throw e;"]
// mutant: ["any error swallowed in a dry run","if (!dryRun || !BUSY.test(code ?? '')) throw e;","if (!dryRun) throw e;"]
// mutant: ["skip printed nowhere","log(`dry-run: skipped","void (`dry-run: skipped"]
// mutant: ["error line dropped for the tail","if (!err) return","if (true) return"]
// mutant: ["error code lost","code && !err.includes(code) ?","false ?"]
// mutant: ["secret written to the saved log","t.split(v).join(`<${k}>`) : t)","t : t)"]
// mutant: ["every variable redacted","&& /TOKEN|SECRET|PASSWORD|API_?KEY|_PAT$/i.test(k)",""]
export const BUSY = /^(ENOENT|EBUSY|EPERM|EACCES)$/;
export function liveRead(what: string, dryRun: boolean, read: () => string, log: (m: string) => void = console.log): string {
  try { return read(); } catch (e) {
    const { code, path } = e as NodeJS.ErrnoException;
    if (!dryRun || !BUSY.test(code ?? '')) throw e;
    log(`dry-run: skipped ${what}: ${code} ${path ?? ''} (another process may be changing it)`);
    return `not read (${code})`;
  }
}

// the line a row shows for a failed dry run: the thrown `XxxError: ...` line and its code; else the last 2 lines
export function errorLine(out: string): string {
  const lines = out.split(/\r?\n/).filter(l => l.trim());
  const err = lines.find(l => /^\s*(Uncaught )?\w*Error\b/.test(l)), code = lines.map(l => /^\s*code: '(\w+)'/.exec(l)?.[1]).find(Boolean);
  if (!err) return lines.slice(-2).join(' | ').slice(0, 220);
  return `${err.trim().slice(0, 300)}${code && !err.includes(code) ? ` (code ${code})` : ''}`;
}

// a saved dry-run log never carries the value of a secret-named environment variable
export const redact = (text: string, env: NodeJS.ProcessEnv = process.env): string =>
  Object.entries(env).reduce((t, [k, v]) => (v && v.length >= 8 && /TOKEN|SECRET|PASSWORD|API_?KEY|_PAT$/i.test(k) ? t.split(v).join(`<${k}>`) : t), text);

// not top-level await: gate-check.ts imports this file, awaiting it back would never settle
async function selfCheck() {
  const assert = (await import('node:assert/strict')).default;
  const { mkdtempSync, readFileSync, rmSync, writeFileSync } = await import('node:fs');
  const { tmpdir } = await import('node:os');
  const { join } = await import('node:path');
  const { checkBuild } = await import('./gate-check.ts');
  const { failed, preflight } = await import('./preflight.ts');
  const d = mkdtempSync(join(tmpdir(), 'liveread-'));
  try {
    const said: string[] = [], gone = () => readFileSync(join(d, 'gone'), 'utf8');
    assert.equal(liveRead('save hash', true, gone, m => said.push(m)), 'not read (ENOENT)');
    assert.match(said[0], /skipped save hash: ENOENT .*gone/);
    assert.throws(() => liveRead('save hash', false, gone), /ENOENT/, 'a real run never skips');
    assert.throws(() => liveRead('x', true, () => { throw new Error('bug'); }), /bug/, 'other errors are not swallowed');
    for (const code of ['EBUSY', 'EPERM', 'EACCES']) assert.equal(liveRead('x', true, () => { throw Object.assign(new Error(code), { code }); }, () => {}), `not read (${code})`);
    assert.throws(() => liveRead('x', true, () => { throw Object.assign(new Error('full'), { code: 'EMFILE' }); }), /full/, 'another code still throws');
    // a missing required package still fails
    writeFileSync(join(d, 'q.json'), JSON.stringify({ jobs: [{ id: 'j', asi: 'tested', extraAsi: { asi: 'b/atlas.asi' } }] }));
    assert.ok(failed(preflight(join(d, 'q.json'), { cwd: d, atlasRepo: d })), 'missing required package fails');
    const crash = `node:fs:1\r\n  ^\r\n\r\nError: EBUSY: resource busy or locked, open 'x'\r\n    at readFileSync\r\n  code: 'EBUSY',\r\n}\r\n\r\nNode.js v22\r\n`;
    const saved: string[] = [];
    const row = checkBuild({ changes: [], buildsAdded: [], slug: 'x', queuesToRun: () => ['q/a.json'], dryRun: () => ({ ok: false, out: crash }), saveLog: (q: string, t: string) => { saved.push(t); return `gate/${q}.log`; } } as any);
    assert.equal(row.status, 'FAIL');
    assert.match(row.detail[0], /Error: EBUSY: resource busy or locked, open 'x'; full output: gate\/q\/a\.json\.log/);
    assert.equal(saved[0], crash, 'whole output saved');
    assert.equal(errorLine('a\nb\nc'), 'b | c');
    assert.equal(errorLine("Error: locked\n  code: 'EPERM',\n}"), 'Error: locked (code EPERM)');
    assert.equal(redact('dir=/srv/shared1', { PLAIN_DIR: '/srv/shared1' }), 'dir=/srv/shared1', 'only secret names are redacted');
    assert.equal(redact('t=abcdefgh123', { MY_TOKEN: 'abcdefgh123', HOME: '/home/user' }), 't=<MY_TOKEN>');
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('live-read self-check ok');
}
if (process.argv[1] && import.meta.filename === resolve(process.argv[1]) && process.argv.includes('--self-check')) void selfCheck();
