// docs/12392 section 8.1: the free genie test and its call sites (the return's five, the save, the question). Windows (.NET Framework csc).
//   node tools/selftest/othersims-genie/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedOtherSimsGenieCore.cs');
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-genie-core${tag}.cs`), exe = join(out, `othersims-genie-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'GenieTest.cs'), c], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
// [what, file, start of the method ('' = whole file), exact text it must hold]
const ask = '(d.IsGenie && !OsFreeGenie(d))';
type Row = [string, string, string, string];
const rows: Row[] = [
  ['UdNoReturn', 'UnloadDesim.cs', 'static bool UdNoReturn(', ask], ['UdRsDecide', 'UnloadDesim.cs', 'static int UdRsDecide(', ask], ['UdRsHoldFar', 'UnloadDesim.cs', 'static bool UdRsHoldFar(', ask],
  ['DrDecide', 'DesimReturn.cs', 'static int DrDecide(', ask], ['DsDecide', 'DesimSave.cs', 'static int DsDecide(SimDescription d, out int why)', ask],
  ['body before the save', 'DirectSave.cs', 'static int DvSort(', 'd.IsPregnant || d.IsGenie || d.IsEP11Bot'],
  ['OsAsk', 'CloudedOtherSims.cs', '', 'type == OtherSimsCore.kGenie ? OsGenieAsk(s)'],
  ['switch', 'CloudedOtherSimsGenie.cs', '', '!Instantiator.kCloudedOtherSims || '], ['hold name', 'CloudedOtherSimsGenie.cs', '', 'HeldBack(OtherSimsCore.kGenie, Instantiator.kCloudedOtherSimsHold)'],
  ['lamp', 'CloudedOtherSimsGenie.cs', '', 'g != null && g.IsTiedToLamp'], ['home', 'CloudedOtherSimsGenie.cs', '', 'd.LotHome != null'],
  ['household scope', 'CloudedOtherSimsGenie.cs', '', 'IsPlayerDesc(d)'], ['a throw keeps the body', 'CloudedOtherSimsGenie.cs', '', 'catch (Exception) { return "genie:unknown"; }'],
  ['held unless free', 'CloudedOtherSimsGenie.cs', '', 'if (why == null) a.Act = OtherSimsCore.kPass;'],
];
const holds = (text: string, r: Row): boolean => {
  const at = text.indexOf(r[2]);
  if (at < 0) return false;
  const end = r[2] ? text.indexOf('\n        }\n', at) : text.length;
  return text.slice(at, end).includes(r[3]);
};
check('rules', rules(core, ''));
for (const r of rows) check('source: ' + r[0], holds(rd(r[1]), r));
if (process.argv.includes('--mutate')) {
  const lines = core.split('\n').filter(l => /^ {12}if \(.*\) return /.test(l));
  check('5 conditions', lines.length === 5);
  for (const l of lines) check('SURVIVED without: ' + l.trim(), !rules(core.replace(l, ''), '-m'));
  for (const r of rows) {
    const t = rd(r[1]), i = t.indexOf(r[3], t.indexOf(r[2]));
    check('SURVIVED without: ' + r[0], !holds(t.slice(0, i) + t.slice(i + r[3].length), r));
  }
  console.log(`othersims-genie mutations: ${lines.length + rows.length} tried`);
}
console.log(bad ? `othersims-genie: ${bad} FAIL` : 'othersims-genie ok');
process.exit(bad ? 1 : 0);
