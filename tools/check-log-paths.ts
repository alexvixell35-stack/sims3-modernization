// Players share ts3native.log: no native Log() line may print a raw path (it holds the Windows user name).
// Usage: node tools/check-log-paths.ts [dir]   (default: native/ts3native). Prints file:line per hit, exit 1 on hits.
// A Log() call is flagged when its format has a wide string (%S, %ls, %ws) or one of its arguments is named like a path
// (path, dir, folder, exe, root, docs, profile, or a camelCase *Path/*Dir/*Folder/*Root), unless the call passes it through a scrubber (ClRel, Tail, wcsrchr,
// CrScrub, UdScrubbed) or carries `// log-path: ok <why>` on its first line (e.g. an ini key name, a scrubbed buffer).
// Self-check runs first on every call (exit 2 if it fails). Test sources (selftest.cpp, *-test.h/.cpp, *-tool.cpp) are skipped.
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..');
const OK_MARK = '// log-path: ok';
const SCRUB = /\b(?:ClRel|Tail|wcsrchr|CrScrub|UdScrubbed)\s*\(/;
const WIDE = /%-?\d*(?:S|ls|ws)\b|%-?\d*(?:S|ls|ws)(?=[^A-Za-z])/;
const PATHY = /(?:^|[.>])(?:[a-z]\w*(?:Path|Dir|Folder|Root)|path|dir|folder|exe|root|docs|profile)$/;

// The text of each Log("...", ...) call: from `Log(` to its closing paren, strings and chars skipped.
export function logCalls(src: string): { line: number; text: string; args: string[] }[] {
  const out: { line: number; text: string; args: string[] }[] = [];
  const re = /(?<![\w.>])Log\s*\(/g;
  for (let m; (m = re.exec(src)); ) {
    let i = m.index + m[0].length, depth = 1, cur = '';
    const args: string[] = [];
    for (; i < src.length && depth; i++) {
      const c = src[i];
      if (c === '"' || c === "'") {
        let j = i + 1;
        while (j < src.length && src[j] !== c) j += src[j] === '\\' ? 2 : 1;
        cur += src.slice(i, j + 1), i = j;
        continue;
      }
      if (c === '/' && src[i + 1] === '/') { while (i < src.length && src[i] !== '\n') i++; continue; }
      if ('([{'.includes(c)) depth++;
      if (')]}'.includes(c)) depth--;
      if (depth === 1 && c === ',') { args.push(cur.trim()), cur = ''; continue; }
      if (depth) cur += c;
    }
    args.push(cur.trim());
    if (!args[0].startsWith('"')) continue; // Log(buf) forwarders, not format strings
    const line = src.slice(0, m.index).split('\n').length;
    out.push({ line, text: src.slice(m.index, i), args });
  }
  return out;
}

export function flag(src: string): { line: number; why: string }[] {
  const lines = src.split('\n');
  const hits: { line: number; why: string }[] = [];
  for (const c of logCalls(src)) {
    if (lines[c.line - 1].includes(OK_MARK) || (c.line > 1 && lines[c.line - 2].trim().startsWith(OK_MARK))) continue;
    const fmt = c.args.filter((a) => a.startsWith('"')).join(' ');
    const rest = c.args.filter((a) => !a.startsWith('"'));
    const raw = rest.filter((a) => !SCRUB.test(a));
    if (WIDE.test(fmt) && raw.some((a) => !/^\d|^0x|^"|^\(?(?:DWORD|int|long|unsigned)/.test(a))) {
      if (!rest.some((a) => SCRUB.test(a))) { hits.push({ line: c.line, why: 'wide string argument without a scrubber' }); continue; }
    }
    const p = raw.find((a) => PATHY.test(a));
    if (p) hits.push({ line: c.line, why: `path-named argument '${p}' without a scrubber` });
  }
  return hits;
}

function selfCheck() {
  const t = (s: string) => flag(s).length;
  console.assert(t('Log("x %ls", path);') === 1, 'wide raw');
  console.assert(t('Log("x %S", ClRel(f));') === 0, 'wide ClRel');
  console.assert(t('Log("x %ls (err %lu)", wcsrchr(r.path, L\'\\\\\') + 1, r.err);') === 0, 'wcsrchr');
  console.assert(t('Log("w \\"%s\\" (f %lu)", obj, path, flags);') === 1, 'char path arg');
  console.assert(t('Log("w \\"%s\\"", obj, path);  // log-path: ok scrubbed by DwgPath') === 0, 'marker');
  console.assert(t('// log-path: ok key name\n    Log("k %ls", key);') === 0, 'marker line above');
  console.assert(t('Log("n %d %s", n, ok ? "a" : "b");') === 0, 'no path');
  console.assert(t('Log("n %lu %lu %lu", s.files, dirty, exeTs);') === 0, 'files/dirty/exeTs are not paths');
  console.assert(t('Log("d %s", g_wiDir);') === 1, 'camelCase Dir');
  console.assert(t('Log(buf);') === 0, 'forwarder');
  console.assert(t('g_x.Log("x %ls", path);') === 0, 'member Log is another function');
  console.assert(t('Log("a %s", f(a, ")"), dir);') === 1, 'paren in string');
  console.assert(t('Log("save %ls", Tail(g_sj.bak));') === 0, 'Tail');
  console.assert(logCalls('Log("a, b", x, f(y, z));')[0].args.length === 3, 'args split at top level');
}

function main() {
  let failed = false;
  const prevAssert = console.assert;
  console.assert = (v: unknown, ...m: unknown[]) => { if (!v) { failed = true; prevAssert(v, ...m); } };
  selfCheck();
  console.assert = prevAssert;
  if (failed) { console.error('check-log-paths: self-check FAILED'); process.exit(2); }
  const dir = resolve(ROOT, process.argv[2] ?? 'native/ts3native');
  let n = 0;
  for (const f of readdirSync(dir).sort()) {
    if (!/\.(cpp|h)$/.test(f) || /^selftest\.cpp$|-test\.(h|cpp)$|-tool\.cpp$/.test(f)) continue;
    for (const h of flag(readFileSync(join(dir, f), 'utf8').replace(/\r\n/g, '\n'))) {
      console.log(`${relative(ROOT, join(dir, f)).replace(/\\/g, '/')}:${h.line}: ${h.why}`), n++;
    }
  }
  console.log(n ? `check-log-paths: ${n} hit(s): scrub the path (ClRel/Tail/CrScrub) or mark '${OK_MARK} <why>'` : 'check-log-paths: ok');
  process.exit(n ? 1 : 0);
}
main();
