// Does a save hold records of these classes? Reads a save COPY. Exit 0 none, 1 found, 2 cannot read.
//   node tools/save-has-class.ts <save folder or .nhd> <ClassName>...
//   node tools/save-has-class.ts --self-check
// A name matches the class itself, a nested class of it, or a generic argument, with or without its namespace.
import assert from 'node:assert/strict';
import { readdirSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { nhdObjs, openObjs } from './save-objs.ts';

export const found = (classes: string[], want: string[]) =>
  classes.filter(c => want.some(w => new RegExp(`(^|[.<,+])${w.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}($|[<>,+\`])`).test(c)));

if (process.argv.includes('--self-check')) {
  const C = ['Ts3Fixes.RhHhWaitWork', 'Ts3Fixes.HsHelmHandOff+Definition', 'List<Ts3Fixes.RhHhWaitWork>', 'Ts3Fixes.RhHhWaitWorker'];
  assert.deepEqual(found(C, ['RhHhWaitWork']), [C[0], C[2]]);
  assert.deepEqual(found(C, ['HsHelmHandOff']), [C[1]]);
  assert.deepEqual(found(C, ['RhHhCarDef']), []);
  console.log('save-has-class self-check OK');
} else if (import.meta.main) {
  const [path, ...want] = process.argv.slice(2);
  try {
    if (!path || !want.length) throw new Error('usage: save-has-class.ts <save folder or .nhd> <ClassName>...');
    const files = statSync(path).isDirectory() ? readdirSync(path).filter(f => f.endsWith('.nhd')).map(f => join(path, f)) : [path];
    const names = files.flatMap(f => openObjs(nhdObjs(f)).classes.map(c => c.name));
    if (!names.length) throw new Error('no classes read');
    const hit = found(names, want);
    console.log(hit.length ? `found: ${hit.join(' ')}` : `none of ${want.join(' ')} in ${names.length} classes`);
    process.exit(hit.length ? 1 : 0);
  } catch (e) { console.error(`cannot read: ${(e as Error).message}`); process.exit(2); }
}
