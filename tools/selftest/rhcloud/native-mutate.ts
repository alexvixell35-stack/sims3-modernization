// docs/1003 mutation check of the native rabbit-hole keep arm (ClRhKeepArm, ClPageRowFlags, OutBegin/OutWrite arm life) against selftest.exe --clouded. Copy of cloudedcache/native-mutate.ts; each mutant must FAIL.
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
const WORK = join(ROOT, 'native', 'rhmut-work');  // sibling of ts3native: its ../worldimage includes resolve; removed after a clean run
const src = readFileSync(join(NAT, 'clouded.cpp'), 'utf8');

// [name, from, to]: `from` must occur exactly once in clouded.cpp. Left out as equivalent (cost only, the answer stays the
// walk's): replay not descending into layers (the record cursor misaligns: every later hit fails), the lot-vtable verdict
// compare (ClIsLotVt does not change in the test), the VECBAD / UNR / OTHSPAN re-asks (the fake tree is always readable),
// the vector [b, e) compare (the replay reads every slot in walk order anyway: a moved, grown or shrunk vector, e.g. a layer
// erased, I-722-2, shows as another node or record kind at the next slot; killed there by the slot-holds-node mutant)
const muts: [string, string, string][] = [
  ["arm ignores the switch", "    if (!on || !lot || !obj || lot != outLot) return -1;", "    on = true;\n    if (!on || !lot || !obj || lot != outLot) return -1;"],
  ["arm ignores the open page-out lot", "    if (!on || !lot || !obj || lot != outLot) return -1;", "    outLot = lot;\n    if (!on || !lot || !obj || lot != outLot) return -1;"],
  ["arm accepts obj 0", "    if (!on || !lot || !obj || lot != outLot) return -1;", "    if (!on || !lot || lot != outLot) return -1;"],
  ["full table does not refuse first", "    if (g_clKeptFull) return -2;\n", ""],
  ["no start-over for a new lot", "    if (g_clOutKeep != lot) ClKeptForget(lot);\n", ""],
  ["table cap not checked", "    if (!ClKept(lot, obj) && g_clKeptN >= CL_CLOUD_MAX) return -2;\n", ""],
  ["arm not recorded", "    g_clOutKeep = lot;\n    return ClKeptCount(lot);", "    return ClKeptCount(lot);"],
  ["page row loses CL_KEEPS", "return CL_PAGED | (keeps ? CL_KEEPS : 0);", "return CL_PAGED | (keeps ? 0 : 0);"],
  ["OutBegin keeps a stale arm", "static void ClRhArmBegin() { g_clOutKeep = 0; }", "static void ClRhArmBegin() { }"],
  ["OutWrite keeps the arm", "g_clOutKeep == outId; g_clOutKeep = 0; return k;", "g_clOutKeep == outId; return k;"],
  ["OutWrite keeps for any lot", "g_clOutKeep != 0 && g_clOutKeep == outId;", "g_clOutKeep != 0 && outId != 0;"],
  // docs/370 §220.5c: a twin's parent row (act 2 only: source pin in tools/selftest/cloudedtwinslot/run.ts)
  ["twin link: dropped with the switch off", "    if (!g_clTwinLinkOn) return;\n", ""],
  ["twin link: another object's row is dropped", "(e - 0x18) == fresh) *(DWORD*)", "(e - 0x18) == fresh || fresh) *(DWORD*)"],
  ["twin link: the row stays", "*(DWORD*)(uintptr_t)(c + 0x2C) = e - 0x18, g_clTwinLinks++;", "g_clTwinLinks++;"],
  ["twin link: another context is taken", "!ClIsXformCtx(c)) continue;\n        const DWORD b = CL_RD(c + 0x28), e = CL_RD(c + 0x2C);\n        if (e <= b || (e - b) % 0x18 || !Readable((const void*)(uintptr_t)(e - 0x18), 0x18)) return;", "!CL_RD(c)) continue;\n        const DWORD b = CL_RD(c + 0x28), e = CL_RD(c + 0x2C);\n        if (e <= b || (e - b) % 0x18 || !Readable((const void*)(uintptr_t)(e - 0x18), 0x18)) return;"],
  // save guard (docs/handoff/save-beside-skip-1213.md): ClBesideSkip, ClFixupNewOnly, ClRowEnds, ClReloadTakes, ClReloadWhole
  ["beside: another key is the same object", ", (const void*)(uintptr_t)(obj + 0x18), 16)) return false;", ", (const void*)(uintptr_t)(obj + 0x18), 0)) return false;"],
  ["beside: only the key's first dword compared", ", (const void*)(uintptr_t)(obj + 0x18), 16)) return false;", ", (const void*)(uintptr_t)(obj + 0x18), 4)) return false;"],
  ["beside: an object of another lot is on this one", "        if (onLot[i] == live) return true;\n    return false;\n}\n// The first try", "        if (onLot[i] == live) return true;\n    return n >= 0;\n}\n// The first try"],
  ["beside: a destroyed object is there", "(CL_RD(live + 0x28) & 0x400000) || ", ""],
  ["beside: the pair is kept", "    g_clRemapN = pair, InterlockedDecrement", "    InterlockedDecrement"],
  ["beside: the skip counts as a collision", "    g_clRemapN = pair, InterlockedDecrement(&g_clCollisions);", "    g_clRemapN = pair;"],
  ["beside: another record's pair is taken", "if (g_clRemapOld[pair] != id || !ClBesideSame", "if (!ClBesideSame"],
  ["beside: the fresh object stays", "    g_clBesideOps.destroy(svc, fresh);\n", ""],
  ["beside: the object on the lot is destroyed", "    g_clBesideOps.destroy(svc, fresh);\n", "    g_clBesideOps.destroy(svc, id);\n"],
  ["beside: the skip is not counted", "    g_clBesideN++, InterlockedIncrement(&g_clBesideAll);", "    InterlockedIncrement(&g_clBesideAll);"],
  ["beside: a linked object is linked again", "    if (!g_clBesideOps.parent(live)) ClBesideLink", "    ClBesideLink"],
  ["beside: an unlinked object stays unlinked", "    if (!g_clBesideOps.parent(live)) ClBesideLink(g_clIo.set, fresh, id);\n", ""],
  ["beside link: another object's row is taken", "if (row[0] != fresh || !row[1]) return 0;", "if ((row[0] != fresh && !fresh) || !row[1]) return 0;"],
  ["beside link: a row without a parent is taken", "if (row[0] != fresh || !row[1]) return 0;", "if (row[0] != fresh) return 0;"],
  ["beside link: the script context's row is taken", "!ClIsXformCtx(c)) continue;\n        const DWORD b = CL_RD(c + 0x28), e = CL_RD(c + 0x2C);\n        if (e <= b || (e - b) % 0x18 || !Readable((const void*)(uintptr_t)(e - 0x18), 0x18)) return 0;", "!CL_RD(c)) continue;\n        const DWORD b = CL_RD(c + 0x28), e = CL_RD(c + 0x2C);\n        if (e <= b || (e - b) % 0x18 || !Readable((const void*)(uintptr_t)(e - 0x18), 0x18)) return 0;"],
  ["beside link: a full list hands over", "|| g_clBesideRows >= CL_BESIDE_ROWS ", ""],
  ["beside link: handed over without EA's end", "            if (g_clXctxVt[3] != g_clBesideOps.xend) return 0;\n", ""],
  ["beside link: a taken slot is overwritten", "(in && in != live)", "(in && !in)"],
  ["beside link: its own slot counts as taken", "(in && in != live)", "in"],
  ["beside link: a slot it would not hold counts", "CL_RB(r + 0x14) && !CL_RB(r + 0x15)", "!CL_RB(r + 0x15)"],
  ["beside link: a bone counts as a slot", "CL_RB(r + 0x14) && !CL_RB(r + 0x15)", "CL_RB(r + 0x14)"],
  ["beside link: an object picked up meanwhile is linked", "if (g_clBesideOps.parent(live) || (in", "if ((in"],
  ["beside link: every row is tested", "const DWORD live = ours ? g_clBesideOps.find(g_clBesideSvc, row[0]) : 0;", "const DWORD live = g_clBesideOps.find(g_clBesideSvc, row[0]);"],
  ["beside link: the private vtable stays at the end", "    ClXctxRestore();\n    g_clBesideDropped", "    g_clBesideDropped"],
  ["beside link: the end is not tested", "g_clBesideDropped = ClBesideVet((DWORD)(uintptr_t)self);", "ClBesideVet(0);"],
  ["reserve: a quarter of the start slots", "0x9E3779B97F4A7C15ULL) >> 48); }", "0x9E3779B97F4A7C15ULL) >> 50); }"],
  ["beside link: the script context under the private vtable is not known", " || CL_RD(c) == (DWORD)(uintptr_t)g_clCtxVt; }", "; }"],
  ["beside link: the script context under EA's vtable is not known", "return CL_RD(c) == CL_CTX_VT || CL_RD(c)", "return CL_RD(c)"],
  ["beside: on in an edition that is not verified", "    if (!verified) { Log(\"SKIP clouded: beside-skip", "    if (!verified && !g_clKeepOn) { Log(\"SKIP clouded: beside-skip"],
  ["beside: skips while it is off", "    if (!g_clBesideOn) return false;  // KeepObjects", "    // KeepObjects"],
  ["beside: never on", "static bool ClBesideArm(bool verified, bool want) {\n", "static bool ClBesideArm(bool verified, bool want) {\n    verified = false;\n"],
  ["beside: on with BesideSkip=0", "    if (!want) { Log(\"SKIP clouded: beside-skip", "    if (!want && !g_clKeepOn) { Log(\"SKIP clouded: beside-skip"],
  ["beside: managed is told it is on", "return g_clReserveLive && g_clBesideOn ? 1 : 0;", "return g_clReserveLive ? 1 : 0;"],
  ["fix-up: new only without a skip", "return skipped > 0 && before > 0 && now", "return skipped >= 0 && before > 0 && now"],
  ["fix-up: new only on an empty lot", "return skipped > 0 && before > 0 && now >= before && v[before - 1] == last;", "return skipped > 0 && (before <= 0 || (now >= before && v[before - 1] == last));"],
  ["fix-up: a shrunk vector is trusted", "before > 0 && now >= before && v[before - 1]", "before > 0 && (now >= before || now >= 0) && v[before - 1]"],
  ["fix-up: a reordered vector is trusted", "now >= before && v[before - 1] == last;", "now >= before && (v[before - 1] == last || last);"],
  ["row end: a partial load drops the row", "|| (rc == -21 && objects > 0); }", "|| (rc <= -20 && objects > 0); }"],
  ["row end: an empty load drops the row", "|| (rc == -21 && objects > 0); }", "|| (rc == -21 && objects >= 0); }"],
  ["row end: a load with another count keeps the row", "return rc == 0 || objects < 0 || (rc == -21 && objects > 0); }", "return rc == 0 || objects < 0; }"],
  ["row end: the row of a gone lot stays", "return rc == 0 || objects < 0 || (rc", "return rc == 0 || (rc"],
  ["reload: a paged row is dropped with an earlier manifest", "(exact || (*flags & CL_PAGED))", "exact"],
  ["reload: a filled born row is taken back with an earlier manifest", "(exact || (*flags & CL_PAGED))", "(exact || (*flags & CL_PAGED) || !*flags)"],
  ["reload: a gone lot is taken", "    return objects > 0 && (*flags & CL_FOREIGN);", "    return objects != 0 && (*flags & CL_FOREIGN);"],
  ["backstop: as many objects as the row's is not whole", "row.count > 0 && objects >= (int)row.count;", "row.count > 0 && objects > (int)row.count;"],
  ["backstop: fewer objects are whole", "row.count > 0 && objects >= (int)row.count;", "row.count > 0 && objects + 1 >= (int)row.count;"],
  ["backstop: its own manifest is ignored", "return !exact && (row.flags & CL_PAGED) && row.count", "return (!exact || exact) && (row.flags & CL_PAGED) && row.count"],
  ["backstop: a born row is a page", "return !exact && (row.flags & CL_PAGED) && row.count", "return !exact && row.count"],
  ["backstop: a row without a count is whole", "(row.flags & CL_PAGED) && row.count > 0 && objects", "(row.flags & CL_PAGED) && objects"],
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
