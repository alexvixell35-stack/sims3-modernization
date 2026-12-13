// PreToolUse hook for AskUserQuestion (docs/409; Rodney 2026-12-11): at night an open question blocked the main session until
// morning while the game machine sat idle (12-08, 12-10). Between 21:00 and 08:00 PHT (Asia/Manila = UTC+8, no DST; computed
// from UTC, not the system TZ) and with no chain, queue.ts, game or job running, the question is denied: pick the recommended
// option, queue the next chain in the backlog, log the decision. A busy machine (asking idles nothing) or daytime: allowed.
//   Registered in .claude/settings.json (matcher AskUserQuestion), resolved via the git common dir like orchestrator-guard.ts.
//   node .claude/hooks/night-ask-guard.ts --self-check
// Fail open on a hook error (bad input); a failed process listing counts as idle (denying a question costs nothing).
import { strict as assert } from 'node:assert';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

export const REASON = "Night/idle: don't ask. Pick the recommended option, put the next chain in probe-out/queue/backlog/, and log the decision to probe-out/queue/morning-decisions.md.";
export const phtHour = (now: Date) => (now.getUTCHours() + 8) % 24;
export const isNight = (now: Date) => { const h = phtHour(now); return h >= 21 || h < 8; };
// busy: reasons from idle-watchdog.ts busyReasons (a build lock alone is not a running chain)
export const decide = (tool: string | undefined, now: Date, busy: () => string[]): string | null =>
  tool !== 'AskUserQuestion' || !isNight(now) || busy().some(r => r !== 'main.lock') ? null : REASON;

function selfCheck() {
  const idle = () => [] as string[], chain = () => ['chain chain-x.sh'];
  const at = (utc: string) => new Date(`2026-12-11T${utc}Z`);
  // edges in PHT: 21:00 PHT = 13:00Z, 08:00 PHT = 00:00Z
  assert.equal(phtHour(at('13:00:00')), 21); assert.equal(phtHour(at('00:00:00')), 8); assert.equal(phtHour(at('16:30:00')), 0);
  assert.equal(decide('AskUserQuestion', at('12:59:59'), idle), null, '20:59 PHT: day');
  assert.equal(decide('AskUserQuestion', at('13:00:00'), idle), REASON, '21:00 PHT: night');
  assert.equal(decide('AskUserQuestion', at('23:59:59'), idle), REASON, '07:59 PHT: night');
  assert.equal(decide('AskUserQuestion', at('00:00:00'), idle), null, '08:00 PHT: day');
  assert.equal(decide('AskUserQuestion', at('18:00:00'), chain), null, 'busy machine: allowed');
  assert.equal(decide('AskUserQuestion', at('18:00:00'), () => ['main.lock']), REASON, 'a build lock alone is idle');
  assert.equal(decide('Bash', at('18:00:00'), idle), null, 'other tools untouched');
  let called = false; decide('AskUserQuestion', at('03:00:00'), () => { called = true; return []; }); assert.ok(!called, 'no process scan by day');
  console.log('night-ask-guard self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  try {
    const input = JSON.parse(readFileSync(0, 'utf8'));
    const { busyReasons } = await import('../../tools/harness/idle-watchdog.ts');
    const { realProcs } = await import('../../tools/harness/track.ts');
    const { QUEUE_DIR } = await import('../../tools/harness/hold.ts');
    const reason = decide(input.tool_name, new Date(), () => { try { return busyReasons(QUEUE_DIR, realProcs()); } catch { return []; } });
    if (reason) process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'deny', permissionDecisionReason: reason } }));
  } catch (e) {
    process.stderr.write(`night-ask-guard: hook error, allowing: ${(e as Error).message}\n`);
  }
}
