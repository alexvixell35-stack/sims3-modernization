// Post-check of repro clouded-alarmcarry-reload-sv: node tools/harness/alarmcarry-check.ts <native log> | --self-check
// Also repro step `alarmcarry_check`. Compares the picked lot's last capture before the save with the last one after it.
// `global` timers are persisted and never replayed; `captured` moves with normal play, so it is only printed.
// shortcut: the log has counts, no alarm names, so a one-time alarm that fell due cannot be told from a lost one when some
// Global alarm is left: that reads HOLLOW. All gone is FAIL (the sprinkler's alarm repeats);
// more than before is HOLLOW. Exit 0, 1 FAIL, 2 HOLLOW.
import { readFileSync } from 'node:fs';
import assert from 'node:assert';

const LOT = '0x0908001D21C2C960';

export function alarmcarryStep(log: string): { ok: boolean; result?: string; error?: string } {
  const r = check(log);
  return r.code === 0 ? { ok: true, result: r.line } : { ok: false, error: r.code === 2 ? `hollow repro: ${r.line}` : r.line };
}

export function check(log: string): { code: number; line: string } {
  const out = new RegExp(`clouded-alarmcarry: out lot=${LOT} timers=\\d+ captured=(\\d+) global=(\\d+)`);
  let before: RegExpMatchArray | null = null, after: RegExpMatchArray | null = null, saved = false;
  for (const l of log.split('\n')) {
    if (l.includes(`recloud save page-in lot=${LOT} objects=`)) saved = true;
    const m = l.match(out);
    if (m) saved ? (after = m) : (before = m);
  }
  if (!before || !after) return { code: 2, line: `HOLLOW alarmcarry-check: missing capture ${!saved ? '(no save page-in line)' : !before ? 'before the save' : 'after the reload'}` };
  const was = Number(before[2]), is = Number(after[2]), counts = `global ${was} -> ${is}, captured ${before[1]} -> ${after[1]} (not judged)`;
  if (!was) return { code: 2, line: `HOLLOW alarmcarry-check: no Global alarm before the save, ${counts}` };
  const code = is === was ? 0 : is ? 2 : 1; // the named alarm and its duplicates are judged by the catchupcarry steps
  return { code, line: `${['PASS', 'FAIL', 'HOLLOW'][code]} alarmcarry-check: ${counts}` };
}

if (!import.meta.main) { /* imported by repro.ts */ }
else if (process.argv[2] === '--self-check') {
  const o = (c: number, g: number) => `ts3fixes: clouded-alarmcarry: out lot=${LOT} timers=900 captured=${c} global=${g} stale-removed=0 left=0`;
  const save = `ts3fixes: recloud save page-in lot=${LOT} objects=153 ms=9.0`;
  assert.equal(check([o(13, 2), save, o(12, 2)].join('\n')).code, 0);
  assert.equal(check([o(13, 2), save, o(13, 3)].join('\n')).code, 2);
  assert.equal(check([o(13, 2), save].join('\n')).code, 2);
  assert.equal(check([o(13, 2), save, o(12, 1)].join('\n')).code, 2);
  assert.equal(check([o(13, 1), save, o(13, 0)].join('\n')).code, 1);
  assert.equal(check([o(13, 0), save, o(13, 0)].join('\n')).code, 2);
  assert.match(alarmcarryStep('').error!, /^hollow repro: /);
  assert.equal(alarmcarryStep([o(13, 1), save, o(13, 1)].join('\n')).ok, true);
  console.log('alarmcarry-check self-check OK');
} else if (process.argv[2]) {
  const r = check(readFileSync(process.argv[2], 'utf8'));
  console.log(r.line);
  process.exitCode = r.code;
} else { console.log('usage: alarmcarry-check.ts <native log> | --self-check'); process.exitCode = 2; }
