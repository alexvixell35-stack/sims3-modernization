// Helpers for the offline self-checks that compile live mod source with game stand-ins (tools/selftest/*src/run.ts,
// tools/selftest/buffgridtick/run.ts): take a member of a .cs file as text, give its *Orig stubs stand-in bodies.
// Same rules as the copy in tools/selftest/savestackbsrc/run.ts. Not a self-check itself.
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

export const ROOT = resolve(import.meta.dirname, '..', '..');
export const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
export const read = (f: string) => readFileSync(join(SRC, f), 'utf8').replaceAll('\r\n', '\n');

// text with comments and string/char literals blanked (same length), so braces and words inside them do not count
export function blank(s: string): string {
  let out = '';
  for (let i = 0; i < s.length;) {
    const c = s[i], n = s[i + 1];
    if (c === '/' && n === '/') { const j = s.indexOf('\n', i); const e = j < 0 ? s.length : j; out += ' '.repeat(e - i); i = e; continue; }
    if (c === '/' && n === '*') { const j = s.indexOf('*/', i + 2); const e = j < 0 ? s.length : j + 2; out += s.slice(i, e).replace(/[^\n]/g, ' '); i = e; continue; }
    if (c === '"' || c === "'") {
      let j = i + 1;
      while (j < s.length && s[j] !== c) j += s[j] === '\\' ? 2 : 1;
      out += c + ' '.repeat(Math.max(0, j - i - 1)) + c; i = j + 1; continue;
    }
    out += c; i++;
  }
  return out;
}
// the whole member that `header` starts: from the start of its line to its matching close brace
export function block(text: string, header: RegExp, what: string): string {
  const m = header.exec(text);
  if (!m) throw new Error(`not found: ${what} (${header})`);
  const b = blank(text), start = text.lastIndexOf('\n', m.index) + 1;
  let i = b.indexOf('{', m.index + m[0].length), depth = 0;
  if (i < 0) throw new Error(`no body: ${what}`);
  for (; i < b.length; i++) {
    if (b[i] === '{') depth++;
    else if (b[i] === '}' && --depth === 0) return text.slice(start, i + 1) + '\n';
  }
  throw new Error(`unbalanced: ${what}`);
}
// one whole line
export const line = (text: string, re: RegExp, what: string) => { const m = re.exec(text); if (!m) throw new Error(`not found: ${what} (${re})`); return m[0] + '\n'; };
// a stand-in body for a stub; the stub must be there
export const sub = (text: string, re: RegExp, to: string, what: string) => { if (!re.test(text)) throw new Error(`stub not found: ${what} (${re})`); return text.replace(re, to); };
