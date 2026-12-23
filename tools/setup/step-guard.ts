// step-guard.ts (docs/12318): gives every step of Fixes.Apply / Fixes.ApplyTuned its own try/catch in the COPY that build-fixes.ts
// compiles. The source keeps its plain lines (`ApplyX();`), so a branch that adds one is covered without doing anything and
// nothing conflicts. A step that throws is written to AppliedLog() by StepFailed (StepGuard.cs) and the next step runs.
// Rules: the order never changes; text is only added inside a line, never a line break, so line numbers stay the source's.
// Guarded: a statement that is one call, and an if / loop / block without `return` (as one step: what is inside runs together).
// Left as written: everything up to the statement that creates the log, declarations and assignments (a later line may need the
// value), returns, a statement with its own try, and one holding a preprocessor line. A throw there still ends Apply, as before.
// Test: node tools/selftest/stepguard/run.ts

export type Step = { name: string; line: number };
export type Guarded = { text: string; steps: Step[]; bare: Step[] };

// comments, strings and chars as blanks of the same length (line breaks stay), so braces and semicolons in them do not count
function blank(cs: string): string {
  return cs.replace(/\/\/[^\n]*|\/\*[\s\S]*?\*\/|@"(?:[^"]|"")*"|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])+'/g, m => m.replace(/[^\r\n]/g, ' '));
}

function close(code: string, open: number): number {
  let d = 0;
  for (let i = open; i < code.length; i++) {
    if ('({['.includes(code[i])) d++;
    else if (')}]'.includes(code[i]) && --d === 0) return i;
  }
  throw new Error('step-guard: unbalanced brackets');
}

const BLOCK = /^(if|for|foreach|while|do|using|lock|switch|unchecked|checked|try)\b|^\{/;

// end (exclusive) of the statement that starts at i
function statementEnd(code: string, i: number): number {
  const block = BLOCK.test(code.slice(i, i + 12)), isDo = /^do\b/.test(code.slice(i, i + 3));
  for (let p = i; p < code.length; p++) {
    let end = -1;
    if (code[p] === ';') end = p + 1;
    else if ('({['.includes(code[p])) {
      const brace = code[p] === '{';
      p = close(code, p);
      if (brace && block && !/^\s*[;.,)]/.test(code.slice(p + 1))) end = p + 1; // not the body of a delegate inside a longer statement
    }
    if (end < 0) continue;
    const next = /^\s*(else|catch|finally)\b/.exec(code.slice(end, end + 400)) ?? (isDo && code[end - 1] === '}' ? /^\s*while\b/.exec(code.slice(end, end + 400)) : null);
    if (!block || !next) return end;
    p = end + next[0].length - 1;
  }
  throw new Error('step-guard: statement without an end');
}

function stepName(src: string): string {
  const call = /^([\w.]+)\s*\(/.exec(src);
  if (!call || BLOCK.test(src)) return /\b(Apply\w+)\s*\(/.exec(src)?.[1] ?? 'Block';
  if (call[1] !== 'Patch') return call[1].split('.').pop()!;
  const type = /typeof\(\s*(?:[\w]+\.)*(\w+)/.exec(src)?.[1], method = /"([\w.]+)"/.exec(src)?.[1]; // Patch(typeof(GoHome), "Run", ...)
  return ['Patch', type, method].filter(Boolean).join('.');
}

function guardMethod(cs: string, head: RegExp, after: RegExp | null, out: Guarded): string {
  const code = blank(cs), m = head.exec(code);
  if (!m) throw new Error(`step-guard: ${head} not found in Fixes.cs`);
  const open = code.indexOf('{', m.index), end = close(code, open);
  let i = open + 1, from = open + 1, text = cs.slice(0, open + 1), live = !after;
  for (;;) {
    while (i < end && /\s/.test(code[i])) i++;
    if (i >= end) break;
    const e = statementEnd(code, i), src = cs.slice(i, e), c = code.slice(i, e), line = cs.slice(0, i).split('\n').length;
    const call = /^[A-Za-z_][\w.]*\s*\(/.test(c) && close(c, c.indexOf('(')) >= 0 && /;$/.test(c), block = BLOCK.test(c);
    const own = /^try\b/.test(c), step = { name: stepName(src), line };
    if (live && !own && (call || block) && !(block && /\breturn\b/.test(c)) && !/^\s*#/m.test(c)) {
      out.steps.push(step);
      text += cs.slice(from, i) + `try { ${src} } catch (System.Exception stepGuardE) { if (StepFailed("${step.name}", ${line}, stepGuardE)) throw; }`;
      from = e;
    } else if (live && !own && /\b(Apply\w+|Patch)\s*\(/.test(c)) out.bare.push(step);
    if (after?.test(src)) live = true;
    i = e;
  }
  if (!live) throw new Error(`step-guard: ${after} not found in ${head}: the log must exist before the first guarded step`);
  return text + cs.slice(from);
}

/** Fixes.cs as it is compiled. `file` is what compiler messages name. */
export function guardSteps(cs: string, file: string): Guarded {
  const out: Guarded = { text: '', steps: [], bare: [] };
  const bom = cs.startsWith('﻿') ? '﻿' : '';
  let t = guardMethod(cs.slice(bom.length), /\bstatic void Apply\(\)/, /SetData\("ts3fixes\.applied"/, out);
  t = guardMethod(t, /\bstatic void ApplyTuned\(string when\)/, null, out);
  out.text = `${bom}#line 1 "${file}"\n${t}`;
  return out;
}
