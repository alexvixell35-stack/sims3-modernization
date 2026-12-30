// Offline self-check of the csc retry in tools/selftest/csc-shim.ts, with a fake compiler (no csc, runs anywhere).
//   node tools/selftest/cscshim/run.ts
import { cscRun } from '../csc-shim.ts';

const held = "error CS0016: Could not write to output file 'c:\\x\\a.exe' -- 'The process cannot access the file because it is being used by another process. '";
const syntax = 'a.cs(1,9): error CS1002: ; expected';
let fails = 0;
// texts = what each csc start prints before it exits 1; '' = it compiles
function check(name: string, texts: string[], starts: number, thrown: string | null): void {
  let n = 0, got: string | null = null, shown = '';
  try { cscRun(() => { const t = texts[n++]; if (t) throw Object.assign(new Error('Command failed'), { status: 1, stdout: Buffer.from(t) }); return 'built'; }); } catch (e: any) { got = e.message; shown = e.stack; }
  const ok = n === starts && (thrown === null ? got === null : !!got?.includes(thrown) && shown.includes(thrown));
  if (!ok) fails++;
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}${ok ? '' : `: ${n} starts, error ${got}`}`);
}
check('clean compile starts once', [''], 1, null);
check('write fault is retried', [held, ''], 2, null);
check('second write fault fails with its text', [held, held, ''], 2, held);
check('compile error never retries, text shown', [syntax, ''], 1, syntax);
check('compile error next to a write fault never retries', [held + '\n' + syntax, ''], 1, syntax);
check('compile error after a write fault fails with its text', [held, syntax, ''], 2, syntax);
if (fails) { console.log(`cscshim: ${fails} FAIL`); process.exit(1); }
console.log('cscshim ok');
