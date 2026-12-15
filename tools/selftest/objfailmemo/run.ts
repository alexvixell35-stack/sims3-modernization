// Offline self-check of objfailmemo (mods/ts3fixes/src/ObjFailMemoCore.cs, docs/650): counting per attempt,
// K fails in the window, autonomous-only refusal, exemption, expiry, bounded table.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/objfailmemo/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'objfailmemo-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ObjFailMemoTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ObjFailMemoCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
// glue (the game DLLs are not loadable here): a clouded lot that paged in forgets the pairs of its objects in both memos
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8'), ofm = readFileSync(join(SRC, 'ObjFailMemo.cs'), 'utf8');
const okPin = /RtIn\(id, why\);[^\n]*\r?\n\s+try \{ FailMemoPageIn\(id\); \}/.test(born) && ofm.includes('int a = sOfm.ForgetObjects(objs), b = sPfm.ForgetPools(objs);')
  && ofm.includes('for (int i = 0; i < n; i++) objs[CloudedIc.LotObject(Lo(lot), Hi(lot), i)] = true;');
if (!okPin) { console.log('FAIL objfailmemo glue: the page-in does not forget the lot\'s pairs'); process.exit(1); }
console.log('objfailmemo glue: ok');
