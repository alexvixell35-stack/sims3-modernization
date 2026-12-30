// The one night window for every hook (Rodney 2026-12-21): 21:00-08:00 PHT (Asia/Manila = UTC+8, no DST; computed from UTC, not the
// system TZ). Used by night-ask-guard.ts and orchestrator-guard.ts (main cap relax, night deletes).   node .claude/hooks/night-window.ts --self-check
import { strict as assert } from 'node:assert';

export const phtHour = (now: Date) => (now.getUTCHours() + 8) % 24;
// mutant: ["night starts after 21", "h >= 21", "h > 21"]
// mutant: ["night ends after 8", "h < 8", "h <= 8"]
export const isNight = (now: Date) => { const h = phtHour(now); return h >= 21 || h < 8; };

if (process.argv.includes('--self-check')) {
  const at = (u: string) => new Date(`2026-12-13T${u}Z`); // 21:00 PHT = 13:00Z, 08:00 PHT = 00:00Z
  assert.equal(isNight(at('12:59:59')), false, '20:59:59 day'); assert.equal(isNight(at('13:00:00')), true, '21:00 night');
  assert.equal(isNight(at('15:59:00')), true, '23:59 night'); assert.equal(isNight(at('23:59:59')), true, '07:59:59 night'); assert.equal(isNight(at('00:00:00')), false, '08:00 day');
  console.log('night-window self-check ok');
}
