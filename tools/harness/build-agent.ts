// Compiles mods/ts3agent against the game's own DLLs: the loader (src/loader, stable) and the plugin
// (src/plugin, all commands, hot-reloadable), and packs both into build/ts3agent.package.
//   node tools/harness/build-agent.ts          full package (needs a game restart to take effect)
//   node tools/harness/build-agent.ts --self-check   package layout and the .built hash; needs no compiler or game DLLs
//   node tools/harness/build-agent.ts --hot    plugin only, uniquely named, for tools/harness/reload-agent.ts
// Windows-only by nature: it needs the .NET Framework C# compiler that ships with Windows (csc.exe, C# 5).
import { createHash } from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { readIndex } from '../extract-assemblies.ts';
import { TYPE_S3SA, fnv64, s3saEncode, writePackage } from '../dbpf.ts';
import { deterministicDll } from './deterministic-dll.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
const CSC = process.env.TS3_CSC ?? 'C:\\Windows\\Microsoft.NET\\Framework\\v4.0.30319\\csc.exe'; // TS3_CSC: another C# compiler, e.g. Roslyn on Linux
const REF_DIR = process.env.TS3_REF_DIR ?? join(ROOT, 'game-copy', 'assemblies'); // from tools/extract-assemblies.ts
const REFS = ['mscorlib', 'System', 'System.Xml', 'ScriptCore', 'SimIFace', 'Sims3Metadata',
              'Sims3GameplaySystems', 'Sims3GameplayObjects', 'Sims3StoreObjects', 'UI'];
const ASSEMBLY = 'Ts3Agent';
const INSTANTIATOR = 'Ts3Agent.Instantiator';
const TYPE_XML = 0x0333406c;
// Tuning XML for the instantiator class: loading it runs the static constructor that starts the agent.
const TUNING_XML = `<?xml version="1.0" encoding="utf-8"?>
<base>
  <Current_Tuning>
    <kInstantiator value="True" />
  </Current_Tuning>
</base>
`;

function sources(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap(e =>
    e.isDirectory() ? sources(join(dir, e.name)) : e.name.endsWith('.cs') ? [join(dir, e.name)] : []);
}

// The package, and the content of its .built file: cycle.ts rebuilds only while build/ts3agent.package is this build,
// so a package a chain/queue copied over it is kept (rerun4 b87).
function packAgent(loader: Buffer, plugin: Buffer): { pkg: Buffer; built: string } {
  const pkg = writePackage([
    { type: TYPE_S3SA, group: 0, instance: fnv64(ASSEMBLY), data: s3saEncode(loader) },
    { type: TYPE_S3SA, group: 0, instance: fnv64(`${ASSEMBLY}Plugin`), data: s3saEncode(plugin) },
    { type: TYPE_XML, group: 0, instance: fnv64(INSTANTIATOR), data: Buffer.from(TUNING_XML, 'utf8') },
  ]);
  return { pkg, built: createHash('sha256').update(pkg).digest('hex') };
}

if (process.argv.includes('--self-check')) {
  const assert = (await import('node:assert')).strict;
  const loader = Buffer.from('loader dll'), plugin = Buffer.alloc(700, 7), { pkg, built } = packAgent(loader, plugin);
  const at = (type: number, name: string) => { const e = readIndex(pkg).filter(x => x.type === type && x.inst === fnv64(name)); assert.equal(e.length, 1, `one ${name}`); return pkg.subarray(e[0].offset, e[0].offset + e[0].fileSize); };
  assert.equal(readIndex(pkg).length, 3);
  assert.ok(at(TYPE_S3SA, 'Ts3Agent').equals(s3saEncode(loader)), 'the loader under its own name');
  assert.ok(at(TYPE_S3SA, 'Ts3AgentPlugin').equals(s3saEncode(plugin)), 'the plugin under its own name');
  assert.ok(at(TYPE_XML, 'Ts3Agent.Instantiator').equals(Buffer.from(TUNING_XML, 'utf8')), 'the tuning XML starts the agent');
  assert.equal(built, createHash('sha256').update(pkg).digest('hex'));
  assert.notEqual(packAgent(loader, Buffer.alloc(700, 8)).built, built, 'another plugin, another .built');
  console.log('build-agent self-check ok');
  process.exit(0);
}

const missing = REFS.filter(r => !existsSync(join(REF_DIR, `${r}.dll`)));
if (missing.length) {
  console.error(`missing game DLLs in ${REF_DIR}: ${missing.join(', ')}. Run tools/extract-assemblies.ts first.`);
  process.exit(1);
}
const outDir = process.env.TS3_BUILD_DIR ?? join(ROOT, 'build');
mkdirSync(outDir, { recursive: true });
const src = join(ROOT, 'mods', 'ts3agent', 'src');
const refs = REFS.map(r => `/reference:${join(REF_DIR, `${r}.dll`)}`);
function csc(out: string, files: string[], extra: string[] = []) {
  // the sources go through a response file: on one command line they pass Windows' 32k limit
  writeFileSync(`${out}.rsp`, [`/out:${out}`, ...refs, ...extra, ...files].map(x => `"${x}"`).join('\n'));
  execFileSync(CSC, ['/nologo', '/nostdlib+', '/noconfig', '/target:library', '/optimize+', '/langversion:5', '/warn:4',
    '/nowarn:414,169,649', `@${out}.rsp`], { windowsHide: true, stdio: 'inherit' });
  writeFileSync(out, deterministicDll(readFileSync(out))); // csc 4.0 has no /deterministic: fixed timestamp, MVID and type GUID from the content (docs/data/change-ledger/ noise)
}
const loaderDll = join(outDir, `${ASSEMBLY}.dll`);
const hot = process.argv.includes('--hot');
if (!hot) csc(loaderDll, sources(join(src, 'loader')));
// A hot plugin needs a new assembly name each time, or the runtime may hand back the copy it already loaded.
const pluginName = hot ? `${ASSEMBLY}Plugin_${Date.now().toString(36)}` : `${ASSEMBLY}Plugin`; // selftest-slow-ok: a unique name, no measured time
const pluginDll = join(outDir, `${pluginName}.dll`);
csc(pluginDll, sources(join(src, 'plugin')), [`/reference:${loaderDll}`]);
if (hot) {
  writeFileSync(join(outDir, 'hot-plugin.txt'), pluginDll);
  console.log(`built hot plugin ${pluginDll}`);
} else {
  const { pkg, built } = packAgent(readFileSync(loaderDll), readFileSync(pluginDll));
  const out = join(outDir, 'ts3agent.package');
  writeFileSync(out, pkg);
  writeFileSync(`${out}.built`, built);
  console.log(`built ${out} (${pkg.length} bytes)`);
}
