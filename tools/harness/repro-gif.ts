// Stand-in for the private GIF recorder: queue.ts and profile-world.ts import it, but the public tree does not have it, so
// neither started. It checks the recordGif key as queue.ts expects and records nothing.
//   node tools/harness/repro-gif.ts --self-check
// shortcut: no pictures; replace it with the real recorder when that is published.
import { strict as assert } from 'node:assert';
import { resolve } from 'node:path';

export type RecordGif = { everySec: number; label?: string };

export function checkRecordGif(g: unknown, at: string, o: { hasProfile: boolean; correctnessOnly: boolean }): void {
  const r = g as RecordGif | null;
  if (typeof r !== 'object' || r === null || !(r.everySec >= 2 && r.everySec <= 60)) throw new Error(`${at}: recordGif needs everySec 2..60`);
  if (r.label !== undefined) new RegExp(r.label);
  if (!o.hasProfile || !o.correctnessOnly) throw new Error(`${at}: recordGif is for correctness-only profile or repro jobs (noiseCheck false)`);
}

export function startRecorder(o: { dir: string; cfg: RecordGif; log: (m: string) => void; shot: () => Promise<unknown> }) {
  o.log('recordGif: no recorder in the public tree, no pictures taken');
  return { feed(_line: string) {}, finish: async (_out: string) => 'recordGif: nothing recorded' };
}

if (process.argv[1] && resolve(process.argv[1]) === import.meta.filename && process.argv.includes('--self-check')) {
  const ok = { hasProfile: true, correctnessOnly: true };
  checkRecordGif({ everySec: 2, label: '^LABEL:(.*)$' }, 'j', ok);
  assert.throws(() => checkRecordGif({ everySec: 2 }, 'j', { ...ok, correctnessOnly: false }), /correctness-only/);
  assert.throws(() => checkRecordGif({ everySec: 1 }, 'j', ok), /everySec/);
  console.log('repro-gif self-check ok');
}
