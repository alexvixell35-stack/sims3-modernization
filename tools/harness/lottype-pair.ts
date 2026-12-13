// M18 exact pairing (docs/370 sec. 200): a re-cloud page-in `census=differs` on a type-changed lot passes only when the objects the identity diff
// lists as missing are exactly the ids logged by `lot-type forbidden-left` for that lot (same ids, same count), plus ids the job names as EA's own
// deletions (eaMissing, proven by the vanilla twin: EA does not ensure mailbox / trash can for kMisc_NoVisitors [inferred]). Extra, any other
// missing id, a count mismatch, a capped diff or a differs lot without a diff line all FAIL.
//   node tools/harness/lottype-pair.ts <ts3native.log> [eaMissingId ...]     node tools/harness/lottype-pair.ts --self-check | --mutate
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';

const DIFFERS = /recloud in lot=(0x[0-9A-F]{16}) census=differs/;
const LEFT = /cloudedborn: lot-type forbidden-left tag=\S+ lot=(0x[0-9A-F]{16}) class=\S+ id=(0x[0-9A-F]+)/;
const DIFF = /cloudedborn: objdiff lot=(0x[0-9A-F]{16}) via=recloud basis=identity total=(\d+) shown=(\d+) missing=(\d+)\[(.*?)\] extra=(\d+)\[/;

export function lotTypePairFails(text: string, eaMissing: string[] = []): string[] {
  const lines: string[] = [], fails: string[] = [];
  for (const l of text.split(/\r?\n/)) if (l.startsWith('ts3fixes: + ') && lines.length) lines[lines.length - 1] += l.slice(12); else if (l) lines.push(l);   // long lines are logged in pieces
  const left = new Map<string, Set<string>>(), diff = new Map<string, RegExpExecArray>(), differs = new Set<string>();
  for (const l of lines) {
    const a = DIFFERS.exec(l); if (a) differs.add(a[1]);
    const b = LEFT.exec(l); if (b) (left.get(b[1]) ?? left.set(b[1], new Set()).get(b[1])!).add(b[2]);
    const c = DIFF.exec(l); if (c) diff.set(c[1], c);
  }
  const allowed = new Set(eaMissing);
  for (const lot of differs) {
    const d = diff.get(lot), want = left.get(lot) ?? new Set<string>();
    if (!d) { fails.push(`lot ${lot}: census=differs without an identity diff line`); continue; }
    if (+d[2] !== +d[3]) fails.push(`lot ${lot}: identity diff capped (total ${d[2]} shown ${d[3]}), cannot pair`);
    if (+d[6] !== 0) fails.push(`lot ${lot}: ${d[6]} extra object(s)`);
    const miss = new Set([...d[5].matchAll(/\bid=(0x[0-9A-F]+)/g)].map(m => m[1]));
    if (miss.size !== +d[4]) fails.push(`lot ${lot}: missing=${d[4]} but ${miss.size} id(s) listed`);
    const other = [...miss].filter(i => !want.has(i) && !allowed.has(i)), notGone = [...want].filter(i => !miss.has(i));
    if (other.length) fails.push(`lot ${lot}: missing id(s) not logged as forbidden-left: ${other.join(', ')}`);
    if (notGone.length) fails.push(`lot ${lot}: forbidden-left id(s) not in the missing set: ${notGone.join(', ')}`);
  }
  return fails;
}

function selfCheck(): void {
  const lot = '0xAE66005049690B20', ent = (id: string) => `id=${id} class=X key=0x1-0x0-0x1 name=n src=native+script lot=this level=0 pos=1,1,1`;
  const mk = (ids: string[], o: { extra?: number; total?: number; shown?: number; count?: number } = {}) =>
    `ts3fixes: cloudedborn: objdiff lot=${lot} via=recloud basis=identity total=${o.total ?? ids.length} shown=${o.shown ?? o.total ?? ids.length} missing=${o.count ?? ids.length}[${ids.map(ent).join('; ')}] extra=${o.extra ?? 0}[] moved=0[] nativeonly=0[]`;
  const left = (id: string) => `ts3fixes: cloudedborn: lot-type forbidden-left tag=late-tick-2 lot=${lot} class=StoveModern id=${id} parent=none`;
  const dif = `ts3fixes: recloud in lot=${lot} census=differs objects=198/204 same=0`;
  const F = ['0xA1', '0xA2', '0xA3', '0xA4'], EA = ['0xB1', '0xB2'];
  const run = (diffIds: string[], leftIds: string[], ea: string[] = EA, o = {}, extra: string[] = [dif]) =>
    lotTypePairFails([...leftIds.map(left), ...extra, mk(diffIds, o)].join('\n'), ea);
  assert.deepEqual(run([...F, ...EA], F), [], 'exact: forbidden-left plus EA own');
  assert.deepEqual(run(F, F), [], 'EA ids allowed, not required');
  assert.deepEqual(run(F, [...F, ...F]), [], 'repeated forbidden-left lines for one id count once');
  assert.ok(run([...F, ...EA], F, EA, { extra: 1 }).some(f => /extra/.test(f)), 'extra object');
  assert.ok(run([...F, ...EA, '0xC9'], F).some(f => /not logged/.test(f)), 'missing id nobody logged');
  assert.ok(run([...F.slice(0, 3), ...EA], F).some(f => /not in the missing set/.test(f)), 'forbidden-left id still present');
  assert.ok(run([...F, ...EA], F.slice(0, 3)).some(f => /not logged/.test(f)), 'one fewer logged than missing');
  assert.ok(run([...F, ...EA], F, [], {}).some(f => /not logged/.test(f)), 'EA ids not named: FAIL (no blanket allow)');
  assert.ok(run([...F, ...EA], F, EA, { count: 5 }).some(f => /listed/.test(f)), 'count says 5, 6 listed');
  assert.ok(run([...F, ...EA], F, EA, { total: 9, shown: 6 }).some(f => /capped/.test(f)), 'capped diff');
  assert.ok(lotTypePairFails(`${left(F[0])}\n${dif}`).some(f => /without an identity diff/.test(f)), 'differs, no diff line');
  assert.deepEqual(lotTypePairFails(left(F[0])), [], 'no differs lot: nothing to pair');
  assert.deepEqual(lotTypePairFails(`${dif}\n${mk(['0xA1'])}`.replace('0xA1', '0xA1')).length, 1, 'differs, missing, nothing logged');
}

// ---- mutants ---- (--mutate: each [name, from, to] is applied to the code above this line in a temp copy; its --self-check must fail)
const MUTANTS: [string, string, string][] = [
  ['extra ignored', 'if (+d[6] !== 0)', 'if (false)'],
  ['other missing ids ignored', 'if (other.length)', 'if (false)'],
  ['EA ids allowed for every lot blanket (all missing allowed)', '!want.has(i) && !allowed.has(i)', 'false'],
  ['forbidden-left not required gone', 'if (notGone.length)', 'if (false)'],
  ['listed count not checked', 'if (miss.size !== +d[4])', 'if (false)'],
  ['capped diff accepted', 'if (+d[2] !== +d[3])', 'if (false)'],
  ['differs without diff accepted', 'if (!d) { fails.push', 'if (!d) { void ((x: string) => x)'],
  ['forbidden-left keyed by line, not id', 'get(b[1])!).add(b[2])', 'get(b[1])!).add(l)'],
];
function mutate(): void {
  const text = readFileSync(fileURLToPath(import.meta.url), 'utf8'), cut = text.indexOf('\n// ---- mutants ----'), head = text.slice(0, cut);
  const dir = mkdtempSync(join(tmpdir(), 'ltpair-mut-'));
  let bad = 0;
  try {
    MUTANTS.forEach(([name, from, to], i) => {
      if (!head.includes(from)) { console.log(`MUTATION ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
      const f = join(dir, `m${i + 1}.ts`);
      writeFileSync(f, head.replace(from, () => to) + text.slice(cut));
      let failed = false;
      try { execFileSync(process.execPath, [f, '--self-check'], { stdio: 'pipe', windowsHide: true }); } catch { failed = true; }
      if (!failed) { console.log(`mutation ${i + 1} (${name}): PASSED - the self-check does not guard this`); bad++; }
    });
  } finally { rmSync(dir, { recursive: true, force: true }); }
  if (bad) { console.log(`lottype-pair mutations: ${bad} not caught`); process.exit(1); }
  console.log(`lottype-pair mutations: ${MUTANTS.length} of ${MUTANTS.length} caught`);
}

if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) { selfCheck(); console.log('lottype-pair self-check ok'); }
  else if (a.includes('--mutate')) mutate();
  else { const f = lotTypePairFails(readFileSync(a[0], 'utf8'), a.slice(1)); console.log(f.length ? f.join('\n') : 'PASS: lot-type pairing exact'); process.exit(f.length ? 1 : 0); }
}
