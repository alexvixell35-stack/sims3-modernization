// srm3 reset diagnosis (docs/handoff/srm3-reset-diag-1219.md): which methods the checksums of a load's refused saved frames belong to.
//   node tools/srm3-match.ts --fixes <Ts3Fixes.dll> --game <dir with the game's script dlls> --table            the suspects' checksums
//   node tools/srm3-match.ts --fixes ... --game ... --log <queue job log> | --dropped 1A2B3C4D,...           every method with such a checksum
// A saved frame holds the checksum of the method body at save time; a hooked game method then holds the hook's body, so a dropped
// checksum matches a hook body (save made with the mods, load without) or a game body (the reverse). Names and checksums only.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { readdirSync } from 'node:fs';
import { parseArgs } from 'node:util';
import assert from 'node:assert/strict';
import { methodSums } from './il-checksum.ts';

export const hex = (n: number) => n.toString(16).toUpperCase().padStart(8, '0');
// the droppedChecksums of the last sim_gone_load step line that carries them
export function parseDropped(log: string): string[] {
  let out: string[] = [];
  for (const l of log.split('\n')) { const m = /"droppedChecksums":\[([^\]]*)\]/.exec(l); if (m) out = [...m[1].matchAll(/"([0-9A-F]{8})"/g)].map(x => x[1]); }
  return out;
}
export const SUSPECT = /Sim::LoopIdle|LoopIdleHook::IdleHook|::DoRoute\(|BuRouteHook::|FollowRouteAction::PerformRoute|SflRouteHook::|Route::(Plan|Replan)\(|RouteBackoffHook::(Plan|Replan)|InteractionInstance::WaitForSyncComplete|SfHook::Wait|SrSetupHook::Setup|ReceiveHook::Recv|SocialInteraction::(ReceiveSocialInteraction|SetupTwoPersonSocial)|GoHome::Run|GoHomeHook::Run/;

if (import.meta.main) {
  const { values: v } = parseArgs({ options: { fixes: { type: 'string' }, game: { type: 'string' }, table: { type: 'boolean' }, log: { type: 'string' }, dropped: { type: 'string' }, 'self-check': { type: 'boolean' } } });
  if (v['self-check']) {
    assert.deepEqual(parseDropped('x "droppedChecksums":["0A1B2C3D","FFFFFFFF"],"droppedHooks":[]'), ['0A1B2C3D', 'FFFFFFFF']);
    assert.deepEqual(parseDropped('no such line'), []);
    assert.equal(hex(255), '000000FF');
    assert.ok(SUSPECT.test('Sims3.Gameplay.Sim::LoopIdle(float)') && !SUSPECT.test('Sims3.Gameplay.Sim::Other(float)'));
    console.log('srm3-match self-check: PASS'); process.exit(0);
  }
  assert.ok(v.fixes && v.game, 'need --fixes <Ts3Fixes.dll> and --game <dir>');
  const rows: { sum: string; id: string; src: string }[] = [];
  for (const m of methodSums(v.fixes, 'Ts3Fixes')) rows.push({ sum: hex(m.sum), id: m.id, src: 'hook' });
  for (const f of readdirSync(v.game).filter(n => n.endsWith('.dll')))
    try { for (const m of methodSums(join(v.game, f), f.replace(/\.dll$/, ''))) rows.push({ sum: hex(m.sum), id: m.id, src: 'game' }); } catch (e) { console.error(`${f}: ${(e as Error).message}`); }
  if (v.table) for (const r of rows.filter(r => SUSPECT.test(r.id))) console.log(`${r.sum}  ${r.src}  ${r.id}`);
  const dropped = v.dropped ? v.dropped.split(',') : v.log ? parseDropped(readFileSync(v.log, 'utf8')) : [];
  if (!v.table) console.log(`${dropped.length} dropped checksums`);
  for (const d of dropped) { const hit = rows.filter(r => r.sum === d.toUpperCase()); console.log(`${d}  ${hit.length ? hit.map(r => `${r.src}:${r.id}`).join(' | ') : 'no method'}`); }
}
// mutant: ["hex padding dropped", "padStart(8, '0')", "padStart(1, '0')"]
// mutant: ["hex lowercase", "toString(16).toUpperCase()", "toString(16)"]
// mutant: ["checksum width changed", "[0-9A-F]{8}", "[0-9A-F]{7}"]
// mutant: ["suspect LoopIdle dropped", "Sim::LoopIdle|", "Sim::LoopIdleX|"]
