// Which handler a repro step goes to in tools/harness/profile-world.ts. That script runs the game as soon as it is loaded, so
// this takes its `const call = ...;` dispatch out of the file and runs it with stand-in handlers.
//   node tools/selftest/reprostep/run.ts
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { stripTypeScriptTypes } from 'node:module';

const src = readFileSync(join(import.meta.dirname, '..', '..', 'harness', 'profile-world.ts'), 'utf8').replaceAll('\r\n', '\n');
const code = /^  const call = (\(\) => s\.cmd === 'native_set'[\s\S]*?);$/m.exec(src)?.[1];
assert.ok(code, 'profile-world.ts: the step dispatch (const call = ...) was not found');
const NAMES = ['s', 'nativeSet', 'nativeWindowStep', 'get', 'nativeMarks', 'valueWindowStep', 'readFileSync', 'NLOG', 'ag', 'valueMarks'];
const run = new Function(...NAMES, `return (${stripTypeScriptTypes(`(${code})`)})();`);
const nm = new Map(), vm = new Map();
const go = (s: any) => run(s, () => ['native_set'], (_s: any, read: () => string, m: unknown) => ['native', read(), m === nm], (p: string) => `get ${p}`, nm,
  (_s: any, io: any, m: unknown) => ['value', io.log(), io.ag('time')[1], m === vm], (f: string, enc: string) => `${f} ${enc}`, 'the log', (cmd: string, _a: unknown, ms?: number) => ['agent', cmd, ms], vm, () => ['gif']);

assert.deepEqual(go({ cmd: 'native_set' }), ['native_set']);
for (const cmd of ['native_mark', 'native_check']) assert.deepEqual(go({ cmd }), ['native', 'get native', true], cmd);
for (const cmd of ['value_mark', 'value_check']) assert.deepEqual(go({ cmd }), ['value', 'the log latin1', 'time', true], cmd);
assert.deepEqual(go({ cmd: 'sim_where' }), ['agent', 'sim_where', undefined]);
assert.deepEqual(go({ cmd: 'spawn_sims' }), ['agent', 'spawn_sims', 30000]);
assert.deepEqual(go({ cmd: 'spawn_sims', timeoutS: 5 }), ['agent', 'spawn_sims', 5000]);
// both runners fail a step whose verdict is not the one the repro's "expect" names (the rule itself: fixes-require.ts verdictFail)
const code2 = (f: string) => readFileSync(join(import.meta.dirname, '..', '..', 'harness', f), 'utf8').replace(/^\s*\/\/.*$/gm, '');
assert.match(code2('profile-world.ts'), /const vf = verdictFail\(reproEntry\.expect, r\);\s*if \(vf && !later\) await reproFail\(vf\);/);
assert.match(code2('repro.ts'), /const vf = verdictFail\(r\.expect, resF\);\s*if \(vf && !later\) await bad\(/);
// a read that its own until repeats is judged on the answer that ends the wait (fixes-require.ts polledRead), in both runners
assert.match(code2('repro.ts'), /const lf = met && later \? answerFail\(s, r\.expect, last\) : null;\s*if \(lf\) await bad\(/);
assert.match(code2('profile-world.ts'), /const f = polledRead\(s\) \? answerFail\(s, reproEntry\.expect, last\) : null;\s*if \(f\) await reproFail\(f\);/);
assert.equal(code2('profile-world.ts').match(/step: reproStep, judge: reproJudge,/g)?.length, 2);
assert.match(code2('repro.ts'), /if \(same && await bad\(/);
assert.match(code2('repro.ts'), /if \(!last\?\.ok\) seenSame\.since = undefined;/);
// walk-target.ts in repro.ts: the local walk_target step, {{name}} from "keep", and until.moves taking part in every poll
assert.match(code2('repro.ts'), /s\.cmd === 'walk_target'[^?]*\?\s*await walkTarget\(args, /);
assert.match(code2('repro.ts'), /try \{ s = fillStep\(s0, vars\); \}/);
assert.match(code2('repro.ts'), /if \(s\.keep\) try \{[^\n]*keepVars\(s\.keep, /);
assert.match(code2('repro.ts'), /const walkHollow = \(s\.cmd === 'walk_target' && \/\^hollow: \/\.test\(String\(res\.error\)\)\) \|\| \(!!s\.tiers && TIER_HOLLOW\.test\(String\(res\.error\)\)\);\s*if \(!res\.ok && \(!s\.optional \|\| s\.tiers\) && !s\.until\) \{ if \(walkHollow\) await bad\(s, stepNo, s\.tiers \? `FAIL: \$\{String\(res\.error\)\}` : `FAIL: hollow repro: /);
assert.match(code2('repro.ts'), /const moved = mv \? movesSeen\(mv, u\.moves, res, Date\.now\(\)\) : true; return moved && res\?\.ok/);
console.log('reprostep selftest: ok');

// verdictFail: a counter read-back line has no verdict by design and is skipped; a verdict line is still checked
const { verdictFail } = await import('../../harness/fixes-require.ts');
const ex = "off: 'verdict: BROKEN', on: 'verdict: FIXED'";
assert.equal(verdictFail(ex, { ok: true, result: 'xfix result (switch off): would 1 fixed 0 errors 0' }), null);
assert.equal(verdictFail(ex, { ok: true, result: 'xfix check (switch on): verdict: FIXED' }), null);
assert.match(verdictFail(ex, { ok: true, result: 'xfix check (switch on): verdict: BROKEN' }) ?? '', /verdict is BROKEN, expect says FIXED/);
assert.match(verdictFail(ex, { ok: true, result: 'xfix result (switch on): verdict: BROKEN' }) ?? '', /expect says FIXED/);
console.log('reprostep verdictFail: ok');
