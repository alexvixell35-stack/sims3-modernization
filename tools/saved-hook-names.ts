// Names a released build can have put into a save: hook class + the game's method name (docs/1016 §5). The loader maps them to
// the game's method through the hook that asks for it today, so a hook class or a (class, method) pair of a release may not
// disappear from mods/ts3fixes/src.
//   node tools/saved-hook-names.ts               check the source against docs/data/saved-hook-names.txt (exit 1 on a lost name)
//   node tools/saved-hook-names.ts --add <tag>   add the names of a release tag (at every release)
//   node tools/saved-hook-names.ts --self-check  fixtures, then the check (selftest-all.ts runs this)
// mutant: ["names kept by SaveNames.cs ignored","return !retired.has(l) && (","return ("]
// mutant: ["a hook class that is gone accepted"," || !new RegExp(`\\\\bclass ${cls}\\\\b`).test(source))",")"]
// mutant: ["a changed method accepted","!now.has(l) || ",""]
// mutant: ["a nested hook class keeps its outer name","m[2].split('.').pop()","m[2]"]
// mutant: ["a lost name passes","gone > 0 || ",""]
// mutant: ["a short or missing list passes"," || saved < 1000",""]
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..');
const SRC = 'mods/ts3fixes/src';
const DATA = join(ROOT, 'docs', 'data', 'saved-hook-names.txt');

// Patch(type, "Method", types, typeof(Hook), "Body", "Stub"|null)
const CALL = /\bPatch\(\s*(?:typeof\([\w.+<>,]+\)(?:\.GetNestedType\("\w+"[^)]*\))?|[\w.]+)\s*,\s*"([\w.<>]+)"(?:(?!\bPatch\()[\s\S]){0,900}?typeof\(([\w.]+)\)\s*,\s*"\w+"\s*,\s*(?:"\w+"|null)\s*\)/g;

export function names(source: string): Set<string> {
  const out = new Set<string>();
  for (const m of source.matchAll(CALL)) out.add(`${m[2].split('.').pop()}\t${m[1]}`);
  return out;
}

export function lost(saved: string[], source: string): string[] {
  const now = names(source);
  // a class that is gone, its names kept by SaveNames.cs
  const retired = new Set([...source.matchAll(/\bSnRetired\(typeof\([\w.]+\)(?:\.GetNestedType\("\w+"[^)]*\))?, "(\w+)", "(\w+)"\)/g)].map(m => `${m[2]}\t${m[1]}`));
  return saved.filter(l => {
    const cls = l.split('\t')[0];
    return !retired.has(l) && (!now.has(l) || !new RegExp(`\\bclass ${cls}\\b`).test(source));
  });
}

// a short list means the data file is missing or cut, not that nothing was released
export const failed = (gone: number, saved: number) => gone > 0 || saved < 1000;

const read = () => existsSync(DATA) ? readFileSync(DATA, 'utf8').split(/\r?\n/).filter(l => l && !l.startsWith('#')) : [];

function main(args: string[]): void {
  if (args[0] === '--self-check') {
    const src = 'Patch(typeof(A.Lot), "Run", new Type[] { typeof(int) }, typeof(XHook), "RunHook", "RunOrig"); Patch(t, "Go", null, typeof(Y.YHook), "G", null); class XHook { } class YHook { }';
    const ok = [...names(src)].join() === 'XHook\tRun,YHook\tGo' && lost(['XHook\tRun', 'YHook\tGo'], src).length === 0
      && lost(['XHook\tRun'], src.replace('class XHook', 'class ZHook')).length === 1
      && lost(['ZHook\tGo'], src + 'SnRetired(typeof(B.T), "Go", "ZHook");').length === 0
      && lost(['NHook\tGo'], src + 'SnRetired(typeof(B.T).GetNestedType("D", BindingFlags.NonPublic), "Go", "NHook");').length === 0
      && lost(['YHook\tGo'], src.replace('"Go"', '"Gone"')).length === 1
      && failed(1, 5000) && failed(0, 999) && !failed(0, 1000);
    console.log(`saved-hook-names self-check: ${ok ? 'ok' : 'FAIL'}`);
    if (!ok) process.exit(1);
  }
  if (args[0] === '--add') {
    const tag = args[1];
    if (!/^v[\w.-]+$/.test(tag ?? '')) throw new Error('usage: --add <tag>');
    const tar = execFileSync('git', ['-C', ROOT, 'archive', tag, SRC], { windowsHide: true, maxBuffer: 1 << 30 }).toString('utf8');  // plain tar: the sources are readable in it
    const found = names(tar), had = new Set(read());
    const all = [...new Set([...had, ...found])].sort();
    const tags = new Set((existsSync(DATA) ? /^# tags: (.*)$/m.exec(readFileSync(DATA, 'utf8'))?.[1].split(' ') : undefined) ?? []);
    tags.add(tag);
    writeFileSync(DATA, `# tools/saved-hook-names.ts: hook class, the game's method name, as a save of a released build can name them.\n# tags: ${[...tags].join(' ')}\n${all.join('\n')}\n`);
    console.log(`${tag}: ${found.size} names, ${all.length - had.size} new, ${all.length} in all`);
    return;
  }
  const dir = join(ROOT, SRC);
  const source = readdirSync(dir, { recursive: true, encoding: 'utf8' }).filter(f => f.endsWith('.cs')).map(f => readFileSync(join(dir, f), 'utf8')).join('\n');
  const saved = read(), gone = lost(saved, source);
  for (const l of gone) console.log(`LOST ${l.replace('\t', '::')}`);
  console.log(`saved hook names: ${saved.length} released, ${gone.length} lost`);
  if (failed(gone.length, saved.length)) process.exit(1);
}

if (resolve(process.argv[1] ?? '') === import.meta.filename) main(process.argv.slice(2));
