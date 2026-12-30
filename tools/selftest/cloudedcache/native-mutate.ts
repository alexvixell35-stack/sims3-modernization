// Mutation check of the native clouded caches (docs/389 N1 lot memo + pair index, the memo replay of docs/51 I-718-1 / I-722-1 / I-722-2) against
// selftest.exe --clouded: each mutant of clouded.cpp is built into a scratch copy of native/ts3native and must FAIL. Each
// mutant runs twice: with the random-equivalence test (TestClCacheRandom, clouded-test.h) and without it (TS3_CL_NO_RANDOM=1,
// the older fixed cases alone), so the report says which suite kills it. Windows + MSVC (vswhere), ~25 s per mutant.
//   node tools/selftest/cloudedcache/native-mutate.ts            all mutants
//   node tools/selftest/cloudedcache/native-mutate.ts --list     names only
//   node tools/selftest/cloudedcache/native-mutate.ts --grep <t>  only the mutants whose name contains t
// Manual (not in selftest-all: needs MSVC and ~5 min).
import { execFileSync, spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const NAT = join(ROOT, 'native', 'ts3native');
const WORK = join(ROOT, 'native', 'clmut-work');  // sibling of ts3native: its ../worldimage includes resolve; removed after a clean run
const src = readFileSync(join(NAT, 'clouded.cpp'), 'utf8');

// [name, from, to]: `from` must occur exactly once in clouded.cpp. Left out as equivalent (cost only, the answer stays the
// walk's): replay not descending into layers (the record cursor misaligns: every later hit fails), the lot-vtable verdict
// compare (ClIsLotVt does not change in the test), the VECBAD / UNR / OTHSPAN re-asks (the fake tree is always readable),
// the vector [b, e) compare (the replay reads every slot in walk order anyway: a moved, grown or shrunk vector, e.g. a layer
// erased, I-722-2, shows as another node or record kind at the next slot; killed there by the slot-holds-node mutant)
const muts: [string, string, string][] = [
  ['memo replay skips the lot id compare (I-722-1 duplicate earlier)', '            if (kind == CL_LR_LOT && (CL_RD(node + 0x48) != s.c || CL_RD(node + 0x4C) != s.d)) return -1;\n', ''],
  ['memo replay skips the slot-holds-node compare', '        if (node != s.a) return -1;\n', ''],
  ['memo replay skips the vtable compare', '!ClProbe(node, 4) || CL_RD(node) != s.b || ', '!ClProbe(node, 4) || '],
  ['memo replay stops before the node', '        if (i == r) return 1;  // a memo entry always names a lot record', '        if (i + 1 == r) return 1;'],
  ['memo fill: the last twin wins', 'if (g_clLm[s].id == id) break;  // the first node in walk order wins, as ClFindIn', 'if (g_clLm[s].id == id) { g_clLm[s].node = node, g_clLm[s].rec = g_clLrN - 1; break; }'],
  ['memo fill caps at 4 lots, not ClFindIn\'s 4096', 'if (id && g_clLmLots < 4096)', 'if (id && g_clLmLots < 4)'],
  ['failed memo check answers 0 (no walk)', '        if (ClLmOk(m, id)) return g_clLmHits++, m->node;\n    }', '        return ClLmOk(m, id) ? m->node : 0;\n    }'],
  ['memo hit without the replay', '        return ClLmPlay(g_clLmWm + 0x9C, 0, &k, m->rec) == 1;', '        return ClLmPlay(g_clLmWm + 0x9C, 0, &k, m->rec) == 1 || k;'],
  ['pair index not rebuilt on a count change', '    if (!x.slot || x.gen != gen || x.n != n) {', '    if (!x.slot || x.gen != gen) {'],
  ['pair index not rebuilt on a new generation', '    if (!x.slot || x.gen != gen || x.n != n) {', '    if (!x.slot || x.n != n) {'],
  ['pair index: the last twin wins', 'if (a[x.slot[s]].lot == a[i].lot && a[x.slot[s]].obj == a[i].obj) break;  // the first row wins',
    'if (a[x.slot[s]].lot == a[i].lot && a[x.slot[s]].obj == a[i].obj) { x.slot[s] = i; break; }  // the first row wins'],
  ['pair index probe ignores the lot', '        if (i < 0) return -1;\n        if (a[i].obj == obj && a[i].lot == lot) return i;', '        if (i < 0) return -1;\n        if (a[i].obj == obj) return i;'],
  // docs/370 §159.3 CallerFrames (the frame walk for the careers gate; --grep "caller frames" runs these alone)
  ['caller frames: no row cap (a frame cycle)', 'f && rows < CL_CALLER_MAX;', 'f;'],
  ['caller frames: a row cut at the buffer end', '            if (w + r > cap) break;', '            if (w > cap) break;'],
  ['caller frames: assembly from the module name (+0x1C)', '(img + 0x18)', '(img + 0x1C)'],
  ['caller frames: class from the namespace (+0x38)', '(k + 0x34)', '(k + 0x38)'],
  ['caller frames: a fault answers the rows so far', '    } __except (EXCEPTION_EXECUTE_HANDLER) {\n        return -1;\n    }\n    return w;', '    } __except (EXCEPTION_EXECUTE_HANDLER) {\n        return w;\n    }\n    return w;'],
  ['caller frames: a NULL name is empty, not "?"', "    if (!n && cap > 0) o[n++] = L'?';\n", ''],
  ['caller frames: a "|" in a name kept', " && s[n] != '|' ?", ' ?'],
  ['caller frames: a NULL buffer read', '    if (!buf) return -1;\n    const DWORD idx', '    const DWORD idx'],
];

if (process.argv.includes('--list')) { muts.forEach(([n], i) => console.log(`${i} ${n}`)); process.exit(0); }
const nl = src.includes('\r\n') ? '\r\n' : '\n';
for (const [n, from] of muts) {
  const k = src.split(from.replace(/\n/g, nl)).length - 1;
  if (k !== 1) { console.log(`FAIL mutant "${n}": its text occurs ${k} times`); process.exit(1); }
}
const vswhere = join(process.env['ProgramFiles(x86)'] || 'C:\\Program Files (x86)', 'Microsoft Visual Studio', 'Installer', 'vswhere.exe');
if (!existsSync(vswhere)) { console.log('native-mutate: no Visual Studio (vswhere) - skipped'); process.exit(0); }
const vs = execFileSync(vswhere, ['-latest', '-products', '*', '-requires', 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', '-property', 'installationPath'], { windowsHide: true, encoding: 'utf8' }).trim();
rmSync(WORK, { recursive: true, force: true });
mkdirSync(WORK, { recursive: true });
cpSync(NAT, WORK, { recursive: true, filter: (p) => !/^[\\/]out([\\/]|$)/.test(p.slice(NAT.length)) });  // the build output folder only
const cmd = join(WORK, 'mut.cmd');
writeFileSync(cmd, `@echo off\r\ncall "${vs}\\VC\\Auxiliary\\Build\\vcvars32.bat" >nul || exit /b 1\r\ncd /d "${WORK}"\r\n`
  + `cl /nologo /O2 /MT /W4 /WX /wd4505 /Fe"${WORK}\\selftest.exe" selftest.cpp kernel32.lib /link /BASE:0x20000000 >cl.log 2>&1 || exit /b 2\r\n`);
const run = (noRandom: boolean) => spawnSync(join(WORK, 'selftest.exe'), ['--clouded'], { windowsHide: true, stdio: 'ignore', timeout: 180000, env: { ...process.env, ...(noRandom ? { TS3_CL_NO_RANDOM: '1' } : {}) } }).status === 0;
let killedNew = 0, killedOld = 0, survived = 0;
const only = process.argv.includes('--only') ? Number(process.argv[process.argv.indexOf('--only') + 1]) : -1;
const grep = process.argv.includes('--grep') ? process.argv[process.argv.indexOf('--grep') + 1] : '';
let ran = 0;
muts.forEach(([n, from, to], i) => {
  if ((only >= 0 && i !== only) || (grep && !n.includes(grep))) return;
  ran++;
  writeFileSync(join(WORK, 'clouded.cpp'), src.replace(from.replace(/\n/g, nl), to.replace(/\n/g, nl)));
  const b = spawnSync('cmd.exe', ['/c', cmd], { windowsHide: true, stdio: 'ignore', timeout: 600000 });
  if (b.status !== 0) { console.log(`FAIL mutant ${i} "${n}": build failed (see ${join(WORK, 'cl.log')})`); survived++; return; }
  const withRandom = !run(false), oldOnly = !run(true);
  if (withRandom) killedNew++;
  if (oldOnly) killedOld++;
  if (!withRandom) survived++;
  console.log(`mutant ${i} ${withRandom ? 'killed' : 'SURVIVED'} (fixed cases alone: ${oldOnly ? 'killed' : 'survived'}): ${n}`);
});
if (!survived) rmSync(WORK, { recursive: true, force: true });
console.log(`native-mutate: ${killedNew}/${ran} killed with the random test, ${killedOld}/${ran} by the fixed cases alone`);
process.exit(survived ? 1 : 0);
