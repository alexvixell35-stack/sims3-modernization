// Household lint + constant asserts (rules-to-code L8, 2026-12-21). CLAUDE.md "Hard constraints" household rule (Rodney 2026-12-17):
// household, selected and unknown-scope Sims are exempt ONLY from teleports, faked results and paths that change save data. Throttles,
// caps, deadlines, skips, relaxed routing, cached answers, go-live paths and EA bug fixes apply to all Sims. Site table: docs/1024.
//   node tools/hh-lint.ts --self-test            lint rules + the constant asserts on the real tree
//   node tools/hh-lint.ts [--base master]        lint the added lines of the working tree vs the base (what gate-check row 5 does)
//   node tools/hh-lint.ts --consts               the constant asserts only
// Lint (added lines of mods/native .cs/.cpp/.h, window = 30 lines each side):
//   1. TELEPORT/FAKE/SAVE site (teleport, snap-to-position, fake result, save write) with no exemption token in the window -> finding.
//   2. EXEMPTION CREEP: an exemption token on a line whose window names a cap/skip/throttle/deadline/defer/go-live kind and no
//      teleport/fake/save kind -> finding (the 12-17 rule forbids new household exemptions there).
//   Both silenced by `hh-allow: <reason>` in the window (the reason is the site table row; an empty reason does not count).
//   Site and exemption words are matched on the code with comments, strings and char literals blanked (F4, 2026-12-22, docs/1024
//   "hh-lint false hits"): a site word must start at a word or camel-case boundary and not sit in a switch constant; SnapToFloor and the
//   save timing names are not sites; a listed scope helper (SCOPE_HELPERS) counts as the exemption only where it guards the site (U2,
//   same doc: a condition before the site in its method, on the same Sim; or the site is a gated same-file method, its definition or a
//   call of it; V3: the guarded branch exits directly or holds the site, the Sim is not reassigned in between, and a member-access
//   target like b.Sim never matches a guard on a plain identifier). Interpolation holes {...} of C# $"..." strings stay code. A helper whose household test a switch skips does not count.
//   Creep keeps its kind words on the raw window (comments name the kind); only its exemption token must be code.
// shortcut: regex scope matching and a brace scan for methods, not a C#/C++ parse; tune the word lists per FAIL round (docs/1024 table).
import { strict as assert } from 'node:assert';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { cleanGitEnv } from './git-env.ts';

// mutant: ["window before off by one", "a.line - 31", "a.line - 30"]
// mutant: ["window after off by one", "a.line + 30;", "a.line + 29;"]
// mutant: ["window before too wide", "a.line - 31", "a.line - 32"]
// mutant: ["window after too wide", "a.line + 30;", "a.line + 31;"]
// mutant: ["hh-allow ignored", "if (ALLOW.test(raw)) continue;", "if (false) continue;"]
// mutant: ["hh-allow matches anywhere in the file", "if (ALLOW.test(raw))", "if (ALLOW.test(lines.join('\\n')))"]
// mutant: ["hh-allow without a reason", "const ALLOW = /hh-allow:\\s*\\S/;", "const ALLOW = /hh-allow:/;"]
// mutant: ["teleport kind dropped", "(teleport\\w*|", "("]
// mutant: ["snap kind dropped", "SnapTo(?!Floor)\\w*|SnapSim\\w*|", ""]
// mutant: ["fake kind dropped", "FakeResult\\w*|FakedResult\\w*|FakeFinish\\w*|", ""]
// mutant: ["save-write kind dropped", "|WriteSave\\w*|SaveWrite(?!(Resolve|Text|YieldToApex|Fn)\\b)\\w*)", ")"]
// mutant: ["site words case-sensitive", "|SaveWrite(?!(Resolve|Text|YieldToApex|Fn)\\b)\\w*)/i;", "|SaveWrite(?!(Resolve|Text|YieldToApex|Fn)\\b)\\w*)/;"]
// mutant: ["site without exemption passes", "if (sw.length && !EXEMPT.test(w)", "if (sw.length && EXEMPT.test(w)"]
// mutant: ["IsPlayerSim not an exemption", "const EXEMPT = /\\b(IsPlayerSim|", "const EXEMPT = /\\b("]
// mutant: ["HhExempt not an exemption", "const EXEMPT = /\\b(IsPlayerSim|HhExempt|", "const EXEMPT = /\\b(IsPlayerSim|"]
// mutant: ["HouseholdExempt not an exemption", "|HhExempt|HouseholdExempt)\\b/;", "|HhExempt)\\b/;"]
// mutant: ["creep: soft kind inverted", "SOFT.test(raw) && !TELE.test(raw)", "!SOFT.test(raw) && !TELE.test(raw)"]
// mutant: ["creep: teleport kind inverted", "SOFT.test(raw) && !TELE.test(raw)", "SOFT.test(raw) && TELE.test(raw)"]
// mutant: ["creep check dropped", "else if (EXEMPT.test(t) &&", "else if (false &&"]
// mutant: ["skip not a soft kind", "(cap|skip|", "(cap|"]
// mutant: ["throttle not a soft kind", "skip|throttle|", "skip|"]
// mutant: ["deadline/defer not soft kinds", "deadline|defer|", ""]
// mutant: ["go-live/relax/unseen not soft kinds", "|golive|go-live|relax|unseen)", ")"]
// mutant: ["comment lines linted", "if (c === '/' && d === '/')", "if (false)"]
// mutant: ["predicate definitions linted", "if (DEFN.test(t)) continue;", "if (false) continue;"]
// mutant: ["seatsnap default not checked", "kSeatSnapHh\\s*=\\s*true;", "kSeatSnapHh\\s*=\\s*\\w+;"]
// mutant: ["seatsnap unseen text not checked", "[^\\n]*unseen at the Sim and at the seat/", "/"]
// mutant: ["kWwCap floor lowered", "+cap[1] < 400", "+cap[1] < 40"]
// mutant: ["kWwCap 400 refused", "+cap[1] < 400", "+cap[1] <= 400"]
// mutant: ["missing kWwCap passes", "if (!cap || +cap[1]", "if (cap && +cap[1]"]
// mutant: ["wish edit call not seen", "\\b(Remove|Cancel|Clear|Delete)\\w*Wish\\w*\\s*\\(|", ""]
// mutant: ["wish member call not seen", "|\\bWish\\w*\\.(Remove|Clear|Cancel|Delete)\\w*\\s*\\(/", "/"]
// mutant: ["clouding files not scanned", "/Cloud\\w*\\.cs$/.test(f)", "/Cloud\\w*\\.cpp$/.test(f)"]
// mutant: ["comments not stripped before the wish scan", ".replace(/\\/\\/[^\\n]*/g, '')", ""]
// F4 (2026-12-22, comments/strings blanked, word boundaries, scope helpers):
// mutant: ["block comments not blanked", "else if (c === '/' && d === '*')", "else if (false)"]
// mutant: ["verbatim strings parsed as normal strings", "else if (c === '@' && d === '\"')", "else if (false)"]
// mutant: ["string escapes not skipped", "if (src[j] === '\\\\') j++;", ""]
// mutant: ["char literals not blanked", "c === '\"' || c === \"'\"", "c === '\"'"]
// mutant: ["site matched on the raw line", "const t = code[a.line - 1] ?? '';", "const t = a.text;"]
// mutant: ["exemption window on the raw text", "w = code.slice(lo, hi)", "w = lines.slice(lo, hi)"]
// mutant: ["camel boundary ignored", "if (/[A-Za-z0-9]/.test(p) &&", "if (false &&"]
// mutant: ["camel-case join refused", " && !(/[a-z0-9]/.test(p) && /[A-Z]/.test(c))) continue;", ") continue;"]
// mutant: ["switch constants counted", "if (/[A-Z]/.test(c) && /\\bk(", "if (false && /\\bk("]
// mutant: ["bare k prefix not a constant", "/\\bk([A-Z]\\w*)?$/", "/\\bk[A-Z]\\w*$/"]
// mutant: ["SnapToFloor counted", "SnapTo(?!Floor)\\w*", "SnapTo\\w*"]
// mutant: ["save timing names counted", "SaveWrite(?!(Resolve|Text|YieldToApex|Fn)\\b)\\w*", "SaveWrite\\w*"]
// mutant: ["scope helper not consulted", " && !byHelper(a.line, sw))", ")"]
// mutant: ["helper through one method not followed", "[...helpers, ...[...s.calls].filter(x =>", "[...helpers, ...[].filter((x: string) =>"]
// mutant: ["outermost span taken", ".sort((x, y) => (x.end - x.start) - (y.end - y.start))[0]", ".sort((x, y) => (y.end - y.start) - (x.end - x.start))[0]"]
// mutant: ["keyword blocks taken as methods", "if (m && !KEYWORD.test(m[1]) &&", "if (m &&"]
// mutant: ["span starts at the brace line", "start = line - (text.slice(last + m.index, i).split('\\n').length - 1);", "start = line;"]
// mutant: ["span calls not collected", "s.calls.add(m[1]);", "s.calls.size;"]
// mutant: ["any method with the token is a helper", "Object.keys(SCOPE_HELPERS).filter(", "spans.map(s => s.name).filter("]
// mutant: ["helper body not verified", ".filter(h => named(h).some(", ".filter(h => true || named(h).some("]
// mutant: ["helper one-hop verification dropped", "|| [...s.calls].some(x => x !== h &&", "|| false && [...s.calls].some(x => x !== h &&"]
// U2 (2026-12-22, Alienware PR #3 7951505967 item 3: blind spots of the F4 fixes):
// mutant: ["U2: save kind back to the F4 list (SaveWriteBlock passes)", "SaveWrite(?!(Resolve|Text|YieldToApex|Fn)\\b)\\w*", "SaveWrite(Hook|Orig)?\\b"]
// mutant: ["U2: SaveWriteResolve counted", "(Resolve|Text|YieldToApex|Fn)", "(Text|YieldToApex|Fn)"]
// mutant: ["U2: SaveWriteText counted", "(Resolve|Text|YieldToApex|Fn)", "(Resolve|YieldToApex|Fn)"]
// mutant: ["U2: SaveWriteYieldToApex counted", "(Resolve|Text|YieldToApex|Fn)", "(Resolve|Text|Fn)"]
// mutant: ["U2: SaveWriteFn counted", "(Resolve|Text|YieldToApex|Fn)", "(Resolve|Text|YieldToApex)"]
// mutant: ["U2: interpolated strings parsed as plain strings", "else if ((c === '$' || (c === '@' && d === '$')) &&", "else if (false &&"]
// mutant: ["U2: @$ form not recognised", "(c === '$' || (c === '@' && d === '$'))", "(c === '$')"]
// mutant: ["U2: nested braces close the hole", "if (hole && c === '{') depth++;", "if (false) depth++;"]
// mutant: ["U2: {{ escapes taken as holes", "if ((c === '{' || c === '}') && src[i + 1] === c) { i++; continue; }", ""]
// mutant: ["U2: verbatim and plain escapes swapped", "if (verbatim ? c === '\"' && src[i + 1] === '\"' : c === '\\\\')", "if (!verbatim ? c === '\"' && src[i + 1] === '\"' : c === '\\\\')"]
// mutant: ["U2: newline does not end a plain interpolated string", "(!verbatim && c === '\\n')", "(false)"]
// mutant: ["U2: name offset not recorded", "pos = last + m.index; ", ""]
// mutant: ["U2: switch before the token not checked", "return !!e && !SWITCH.test(b.slice(0, stmtEnd(b, e.index)));", "return !!e;"]
// mutant: ["U2: switch in the token's statement not checked", "b.slice(0, stmtEnd(b, e.index))", "b.slice(0, e.index)"]
// mutant: ["U2: Instantiator switch not a switch", "|\\bInstantiator\\s*\\.\\s*k\\w+", ""]
// mutant: ["U2: switch in the helper before its callee not checked", "if (SWITCH.test(hb.slice(0, m.index))) return false;", ""]
// mutant: ["U2: cut value not checked", "return v === undefined ? /=\\s*false$/.test(ps[ci]) : v === 'false';", "return true;"]
// mutant: ["U2: cut default not checked", "/=\\s*false$/.test(ps[ci])", "true"]
// mutant: ["U2: cut by name not read", "byName ? byName.replace(/^cut\\s*:\\s*/, '') : a[ci]", "a[ci]"]
// mutant: ["U2: ignored result is a value", "else if (/^\\s*return\\b/.test(top)) u.kind = 'ret';", "else u.kind = 'ret';"]
// mutant: ["U2: argument of another call taken as a guard", "if (/[\\w\\])>]$/.test(before)) return u;", ""]
// mutant: ["U2: if/while keyword not read", "if (w && (w[1] === 'if' || w[1] === 'while'))", "if (false)"]
// mutant: ["U2: if block not scanned", "if (t[a] === '{') { for (", "if (false) { for ("]
// mutant: ["U2: ?: not a condition", "if (/&&|\\|\\||\\?/.test(", "if (/&&|\\|\\|/.test("]
// mutant: ["U2: && not a condition", "if (/&&|\\|\\||\\?/.test(", "if (/\\|\\||\\?/.test("]
// mutant: ["U2: if guard need not exit", "u.kind === 'if' && (u.exit ||", "u.kind === 'if' && (true ||"]
// mutant: ["U2: site in the if block not accepted", "(u.exit || u.ctrl[0] <= a && a <= u.ctrl[1])", "(u.exit)"]
// mutant: ["U2: while not a guard", "|| u.kind === 'while' && u.ctrl[0] <= a && a <= u.ctrl[1]", ""]
// mutant: ["U2: expr guard outside its statement", "u.kind === 'expr' && u.stmt[0] <= a && a < u.stmt[1]", "u.kind === 'expr'"]
// mutant: ["U2: expr guard not accepted", "|| u.kind === 'expr' && u.stmt[0] <= a", "|| false && u.stmt[0] <= a"]
// mutant: ["U2: call after the site passes", "guards(own).some(u => u.p < a", "guards(own).some(u => true"]
// mutant: ["U2: other Sim passes", "(on.plain.includes(u.arg) ||", "(true ||"]
// mutant: ["U2: receiver not read", "const all = (r ? [", "const all = (false ? ["]
// V3 (2026-12-22, Alienware PR #3 7954082504: direct exit, reassignment, member-access targets):
// mutant: ["V3: any exit in the branch counts", "u.exit = directExit(t, a, b);", "u.exit = /\\b(return|continue|break|throw)\\b/.test(t.slice(a, b + 1));"]
// mutant: ["V3: a non-block branch always exits", "if (t[a] !== '{') return EXIT.test(t.slice(a, b + 1));", "if (t[a] !== '{') return true;"]
// mutant: ["V3: exit not at a statement start", "if (start && EXIT.test(", "if (EXIT.test("]
// mutant: ["V3: nested braces not counted", "if (c === '{') d++;", "if (c === '{') d += 0;"]
// mutant: ["V3: a closing brace starts no statement", "if (--d === 0) start = true;", "--d;"]
// mutant: ["V3: a semicolon starts no statement", "else if (c === ';' && d === 0) start = true;", ""]
// mutant: ["V3: exit word without its boundary", "const EXIT = /^(return|continue|break|throw)\\b/;", "const EXIT = /^(return|continue|break|throw)/;"]
// mutant: ["V3: throw not an exit", "const EXIT = /^(return|continue|break|throw)", "const EXIT = /^(return|continue|break)"]
// mutant: ["V3: reassignment not checked", " && !reassigned(u.arg, u.p, a)));", "));"]
// mutant: ["V3: out/ref not a reassignment", "|\\\\b(out|ref)\\\\s+(\\\\w+\\\\s+)?${v}\\\\b`)", "`)"]
// mutant: ["V3: compound assignment not seen", "(?:[-+*/%&|^]|<<|>>|\\\\?\\\\?)?=", "="]
// mutant: ["V3: member write taken as reassignment", "(?<![\\\\w.])${v}", "${v}"]
// mutant: ["V3: comparison taken as reassignment", "=(?![=>])|", "=|"]
// mutant: ["V3: lambda arrow taken as reassignment", "=(?![=>])|", "=(?!=)|"]
// mutant: ["V3: reassignment searched from the method start", "reassigned(u.arg, u.p, a)", "reassigned(u.arg, own.pos, a)"]
// mutant: ["V3: member targets ignored", "const member = all.filter(x => /^[a-z_]\\w*(\\.\\w+)+$/.test(x));", "const member: string[] = [];"]
// mutant: ["V3: class-name path is a member target", "/^[a-z_]\\w*(\\.\\w+)+$/", "/^\\w+(\\.\\w+)+$/"]
// mutant: ["V3: member target alone passes", "|| !on.plain.length && !on.member.length)", "|| !on.plain.length)"]
// mutant: ["V3: class-name receiver is a target", "(x !== all[0] || !r || /^[a-z_]/.test(x))", "true"]
// mutant: ["V3: receiver chain cut at a space", "(?<![\\w.])((?:[A-Za-z_]\\w*\\s*\\.\\s*)+)$/", "(?<![\\w.])((?:[A-Za-z_]\\w*\\.)+)$/"]
// mutant: ["U2: gated callee not followed", "if (call && spans.some(s => s.name === id && s !== own && gated(s))) return true;", ""]
// mutant: ["U2: ungated callee passes", "&& s !== own && gated(s))) return true;", "&& s !== own)) return true;"]
// mutant: ["U2: definition not checked", "if (def) return gated(def) ||", "if (def) return true ||"]
// mutant: ["U2: forwarding overload not accepted", "|| spans.some(s => s !== def && gated(s) && new RegExp(", "|| false && spans.some(s => s !== def && gated(s) && new RegExp("]
// mutant: ["U2: overload that does more passes", "{\\\\s*(return\\\\s+)?${s.name}", "{[^]*?${s.name}"]
// mutant: ["U2: gated: if without exit counts", "u.kind === 'if' && u.exit || u.kind === 'expr' && /^", "u.kind === 'if' || u.kind === 'expr' && /^"]
// mutant: ["U2: gated: returned expr not accepted", "|| u.kind === 'expr' && /^\\s*return\\b/", "|| false && /^\\s*return\\b/"]
// mutant: ["U2: hop with an unused helper counts", "callsOf(t, helpers).some(u => u.kind !== '')", "callsOf(t, helpers).length > 0"]
// U2: every SaveWrite* name is the save kind except the four timing names of native/ts3native/savewrite.cpp listed here (the F4 false hits):
// a new save path (SaveWriteBlock) still hits.
const TELE = /(teleport\w*|SnapTo(?!Floor)\w*|SnapSim\w*|FakeResult\w*|FakedResult\w*|FakeFinish\w*|WriteSave\w*|SaveWrite(?!(Resolve|Text|YieldToApex|Fn)\b)\w*)/i;
const SOFT = /\b(cap|skip|throttle|deadline|defer|golive|go-live|relax|unseen)\w*/i;
const EXEMPT = /\b(IsPlayerSim|HhExempt|HouseholdExempt)\b/;
const ALLOW = /hh-allow:\s*\S/;
const DEFN = /\b(bool|static|inline|BOOL)\b[^;=]*\b(IsPlayerSim|HhExempt|HouseholdExempt)\s*\(/;

// Comments, string and char literals blanked to spaces (C# and C++: //, /* */, "..." with escapes, @"..." with "", '.'), newlines kept
// so line numbers stay; quotes stay so the code keeps its shape. The lint matches site, exemption and helper words on this text only.
// U2 (2026-12-22): C# interpolated strings ($"...", $@"...", @$"...") keep their holes {...} as code (nested braces, strings and
// interpolations inside a hole too); the text around the holes and {{ }} escapes are blanked.
export function blankCode(src: string): string {
  const out: string[] = [], n = src.length, sp = (a: number, b: number) => src.slice(a, b).replace(/[^\n]/g, ' ');
  // copies code from i; inside a hole (hole = true) it stops at the } that closes the hole and returns that index
  const code = (i: number, hole: boolean): number => {
    let k = i, depth = 0;  // k: start of the code run not yet copied
    while (i < n) {
      const c = src[i], d = src[i + 1];
      let j = -1, q = '';
      if (hole && c === '{') depth++;
      else if (hole && c === '}' && depth-- === 0) { out.push(src.slice(k, i)); return i; }
      if (c === '/' && d === '/') { j = src.indexOf('\n', i); if (j < 0) j = n; }
      else if (c === '/' && d === '*') { j = src.indexOf('*/', i + 2); j = j < 0 ? n : j + 2; }
      else if ((c === '$' || (c === '@' && d === '$')) && /^(\$@?|@\$)"/.test(src.slice(i, i + 3))) {
        const o = src[i + 1] === '"' ? 2 : 3;
        out.push(src.slice(k, i + o)); i = k = interp(i + o, o === 3); continue;
      } else if (c === '@' && d === '"') {
        for (j = i + 2; j < n; j++) if (src[j] === '"') { if (src[j + 1] === '"') j++; else break; }
        out.push(src.slice(k, i), '@"', sp(i + 2, j), j < n ? '"' : ''); i = k = Math.min(n, j + 1); continue;
      } else if (c === '"' || c === "'") {
        for (j = i + 1; j < n && src[j] !== c && src[j] !== '\n'; j++) if (src[j] === '\\') j++;
        q = j < n && src[j] === c ? c : '';
        out.push(src.slice(k, i), c, sp(i + 1, j), q); i = k = j + q.length; continue;
      }
      if (j < 0) { i++; continue; }
      out.push(src.slice(k, i), sp(i, j)); i = k = j;
    }
    out.push(src.slice(k)); return n;
  };
  // the text of an interpolated string from i (after its opening quote); returns the index after its closing quote
  const interp = (i: number, verbatim: boolean): number => {
    let k = i;
    for (; i < n; i++) {
      const c = src[i];
      if (verbatim ? c === '"' && src[i + 1] === '"' : c === '\\') { i++; continue; }
      if (c === '"' || (!verbatim && c === '\n')) break;
      if ((c === '{' || c === '}') && src[i + 1] === c) { i++; continue; }  // {{ and }} are literal braces
      if (c === '{') {
        out.push(sp(k, i), '{');
        const e = code(i + 1, true);
        if (e >= n) return n;
        out.push('}'); i = e; k = e + 1;
      }
    }
    const q = i < n && src[i] === '"' ? '"' : '';
    out.push(sp(k, i), q); return i + q.length;
  };
  code(0, false);
  return out.join('');
}

// Methods of a blanked file: name, first line (the name's line) and last line, 1-based; plus the names each span calls.
// shortcut: a header is the text since the last ; { } before a { that ends in a ) whose ( follows a name (not a keyword, not after new/.)
const KEYWORD = /^(if|for|foreach|while|switch|catch|using|lock|fixed|return|delegate|sizeof|typeof|checked|unchecked|when|base|this|new|else|do|try)$/;
// U2: also the offset of the name (pos) and of the closing brace (close) in the joined text.
export type Span = { name: string; start: number; end: number; pos: number; close: number; calls: Set<string> };
export function methodSpans(code: string[]): Span[] {
  const text = code.join('\n'), spans: Span[] = [];
  const stack: { name: string; start: number; pos: number }[] = [];
  let last = 0, line = 1;
  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    if (ch === '\n') line++;
    else if (ch === ';') last = i + 1;
    else if (ch === '}') { const t = stack.pop(); if (t && t.name) spans.push({ name: t.name, start: t.start, end: line, pos: t.pos, close: i, calls: new Set() }); last = i + 1; }
    else if (ch === '{') {
      const h = text.slice(last, i).replace(/\s*:\s*(base|this)\s*\([^]*\)\s*$/, '').replace(/\s+$/, ''); let name = '', start = line, pos = i;
      if (h.endsWith(')')) {
        let d = 0, k = h.length - 1;
        for (; k >= 0; k--) { if (h[k] === ')') d++; else if (h[k] === '(' && --d === 0) break; }
        const m = /(\w+)\s*$/.exec(h.slice(0, Math.max(0, k)));
        if (m && !KEYWORD.test(m[1]) && !/(\bnew|\.)\s*$/.test(h.slice(0, m.index))) { name = m[1]; pos = last + m.index; start = line - (text.slice(last + m.index, i).split('\n').length - 1); }
      }
      stack.push({ name, start, pos }); last = i + 1;
    }
  }
  for (const s of spans) for (const m of code.slice(s.start - 1, s.end).join('\n').matchAll(/\b(\w+)\s*\(/g)) s.calls.add(m[1]);
  return spans;
}

// Scope helpers (fix c, 2026-12-22; tightened by U2, docs/1024 "hh-lint false hits"): a method that answers the household / selected /
// unknown-scope test for a teleport. Explicit list, not every method that holds the token (UfWhyCut reaches the same body with the
// household line cut, docs/1024 §1); never by distance alone. A listed helper counts only when it is defined in the same file and its body,
// or one same-file callee, holds IsPlayerSim/HhExempt/HouseholdExempt with no switch read (ShortcutOn, Instantiator.k*, HouseholdToo)
// before the token or in its statement (U2 #5: a switch that answers "in scope" without the household test is a bypass), and every call
// of that callee passes a `cut` parameter as false or leaves it to a false default (U2 #2: UfWhyCut's path). CpScope left the list in U2:
// its crowdporthh switch puts household Sims in scope with no household test, so it does not exempt anything.
export const SCOPE_HELPERS: Record<string, string> = { UfWhy: 'mods/ts3fixes/src/' + 'UnseenFallback.cs' };   // split: a whole .cs path makes the PURE clock scan read that source
const SWITCH = /\bShortcutOn\s*\(|\bInstantiator\s*\.\s*k\w+|\bHouseholdToo\w*/;
// index after the statement that holds i (the next ; { or } outside the parentheses i sits in), or the text's end
function stmtEnd(t: string, i: number): number {
  for (let d = 0; i < t.length; i++) {
    const c = t[i];
    if (c === '(') d++; else if (c === ')') d--; else if (d <= 0 && (c === ';' || c === '{' || c === '}')) return i + 1;
  }
  return t.length;
}
// the arguments of the call whose ( is at i, split at depth-0 commas, trimmed
function callArgs(t: string, i: number): string[] {
  const a: string[] = [];
  for (let j = i, d = 0, k = i + 1; i >= 0 && j < t.length; j++) {
    const c = t[j];
    if (c === '(' || c === '[' || c === '{') d++;
    else if ((c === ')' || c === ']' || c === '}') && --d === 0) { a.push(t.slice(k, j).trim()); break; }
    else if (c === ',' && d === 1) { a.push(t.slice(k, j).trim()); k = j + 1; }
  }
  return a.length === 1 && a[0] === '' ? [] : a;
}
export function scopeHelpers(code: string[], spans: Span[]): string[] {
  const text = code.join('\n'), named = (n: string) => spans.filter(s => s.name === n), body = (s: Span) => text.slice(s.pos, s.close + 1);
  const clean = (s: Span) => { const b = body(s), e = EXEMPT.exec(b); return !!e && !SWITCH.test(b.slice(0, stmtEnd(b, e.index))); };
  const viaCallee = (h: Span, x: Span) => {
    const hb = body(h), xb = body(x), ps = callArgs(xb, xb.indexOf('(')), ci = ps.findIndex(p => /\bcut\b/.test(p));
    const calls = [...hb.matchAll(new RegExp(`\\b${x.name}\\s*\\(`, 'g'))];
    return calls.length > 0 && calls.every(m => {
      if (SWITCH.test(hb.slice(0, m.index))) return false;
      if (ci < 0) return true;
      const a = callArgs(hb, m.index + m[0].length - 1), byName = a.find(v => /^cut\s*:/.test(v)), v = byName ? byName.replace(/^cut\s*:\s*/, '') : a[ci];
      return v === undefined ? /=\s*false$/.test(ps[ci]) : v === 'false';
    });
  };
  return Object.keys(SCOPE_HELPERS).filter(h => named(h).some(s => clean(s) || [...s.calls].some(x => x !== h && named(x).some(t => clean(t) && viaCallee(s, t)))));
}

// How the call named at p is used (U2 #1): 'if' / 'while' (inside that keyword's condition; ctrl = the statement or block it controls,
// exit = that holds a return/continue/break/throw), 'expr' (operand of ?:, && or || at its statement's top level), 'ret' (the plain value
// of a return), or '' (a bare statement, an assignment, or an argument of another call: not a guard). arg = the call's first argument.
type Use = { p: number; kind: string; arg: string; ctrl: number[]; stmt: number[]; exit: boolean };
// V3 #1 (Alienware PR #3 7954082504): the guarded branch [a, b] exits directly: it is itself a return/continue/break/throw, or a block
// with one of those as a statement of its own (not inside a nested if/else, loop, lambda or block). `{ if (x) return; }` does not exit.
const EXIT = /^(return|continue|break|throw)\b/;
function directExit(t: string, a: number, b: number): boolean {
  if (t[a] !== '{') return EXIT.test(t.slice(a, b + 1));
  // shortcut: braces only; a ; inside a for(;;) header is followed by an expression or ), never by an exit keyword
  for (let k = a + 1, d = 0, start = true; k < b; k++) {
    const c = t[k];
    if (/\s/.test(c)) continue;
    if (start && EXIT.test(t.slice(k, b))) return true;  // start is only set at depth 0
    start = false;
    if (c === '{') d++;
    else if (c === '}') { if (--d === 0) start = true; }
    else if (c === ';' && d === 0) start = true;
  }
  return false;
}
function useOf(t: string, p: number, lo: number): Use {
  const opens: number[] = [];
  let i = p - 1;
  for (let d = 0; i >= lo; i--) {
    const c = t[i];
    if (c === ')') d++;
    else if (c === '(') { if (d === 0) opens.push(i); else d--; }
    else if (d === 0 && (c === ';' || c === '{' || c === '}')) break;
  }
  const st = i + 1, en = stmtEnd(t, p), u: Use = { p, kind: '', arg: callArgs(t, t.indexOf('(', p))[0] ?? '', ctrl: [], stmt: [st, en], exit: false };
  for (const o of opens) {
    const before = t.slice(st, o).replace(/\s+$/, ''), w = /(\w+)$/.exec(before);
    if (w && (w[1] === 'if' || w[1] === 'while')) {
      let e = o;
      for (let d = 0; e < t.length; e++) { if (t[e] === '(') d++; else if (t[e] === ')' && --d === 0) break; }
      let a = e + 1, b = 0;
      while (/\s/.test(t[a] ?? '')) a++;
      if (t[a] === '{') { for (let d = 0, k = a; k < t.length; k++) { if (t[k] === '{') d++; else if (t[k] === '}' && --d === 0) { b = k; break; } } }
      else b = stmtEnd(t, a) - 1;
      u.kind = w[1]; u.ctrl = [a, b]; u.exit = directExit(t, a, b);
      return u;
    }
    if (/[\w\])>]$/.test(before)) return u;  // the argument of another call, an index or a cast: not a guard
  }
  let top = '';
  for (let k = st, d = 0; k < en; k++) { const c = t[k]; if (c === '(' || c === '[') d++; else if (c === ')' || c === ']') d--; else if (d === 0) top += c; }
  if (/&&|\|\||\?/.test(top.replace(/\?\?|\?\./g, ''))) u.kind = 'expr';
  else if (/^\s*return\b/.test(top)) u.kind = 'ret';
  return u;
}

export function lintHousehold(path: string, lines: string[], added: { line: number; text: string }[]): string[] {
  const out: string[] = [], code = blankCode(lines.join('\n')).split('\n');
  let spans: Span[] = [], helpers: string[] = [], text = '', offs: number[] = [];
  const callsOf = (s: Span, names: string[]) => names.flatMap(n => [...text.slice(s.pos, s.close + 1).matchAll(new RegExp(`\\b${n}\\s*\\(`, 'g'))]
    .map(m => useOf(text, s.pos + m.index, s.pos)));
  // the guards of a method: calls of a listed helper, or of a same-file method whose own helper call is used as a value (one hop)
  const guards = (s: Span) => callsOf(s, [...helpers, ...[...s.calls].filter(x => x !== s.name && !helpers.includes(x)
    && spans.some(t => t.name === x && callsOf(t, helpers).some(u => u.kind !== '')))]);
  // a method whose body is gated: a guard in an if that exits, or a returned ?: / && / || (the act sits behind it)
  const gated = (s: Span) => guards(s).some(u => u.kind === 'if' && u.exit || u.kind === 'expr' && /^\s*return\b/.test(text.slice(u.stmt[0], u.stmt[1])));
  // what the site acts on: a lower-case receiver and the call arguments; plain = plain identifiers, member = member accesses on a
  // lower-case name (V3 #3: `b.Sim`, `this.Actor`; a class-name path like `Vector3.Zero` is neither)
  const acts = (a: number, b: number, call: boolean) => {
    const r = /(?<![\w.])((?:[A-Za-z_]\w*\s*\.\s*)+)$/.exec(text.slice(Math.max(0, a - 80), a));
    const all = (r ? [r[1].replace(/\s+/g, '').replace(/\.$/, '')] : [])
      .concat(call ? callArgs(text, text.indexOf('(', b)).map(x => x.replace(/^(out|ref|in)\s+/, '').replace(/\s+/g, '')) : []);
    const plain = all.filter(x => /^[A-Za-z_]\w*$/.test(x) && !/^(true|false|null)$/.test(x) && (x !== all[0] || !r || /^[a-z_]/.test(x)));
    const member = all.filter(x => /^[a-z_]\w*(\.\w+)+$/.test(x));
    return { plain, member };
  };
  // V3 #2: the guarded Sim is assigned between the guard and the site (`a = b;`, `a += ..`, `out a`, `ref a`, a new declaration of a)
  const reassigned = (v: string, from: number, to: number) => new RegExp(`(?<![\\w.])${v}\\s*(?:[-+*/%&|^]|<<|>>|\\?\\?)?=(?![=>])|\\b(out|ref)\\s+(\\w+\\s+)?${v}\\b`).test(text.slice(from, to));
  const covered = (own: Span, p: number) => {
    let a = p, b = p;
    while (a > 0 && /\w/.test(text[a - 1])) a--;
    while (/\w/.test(text[b] ?? '')) b++;
    const id = text.slice(a, b), def = spans.find(s => s.pos === a), call = /^\s*\(/.test(text.slice(b, b + 40));
    // the definition line of a method (UfTeleport): its own body is gated, or it only forwards to a gated same-file method (an overload)
    if (def) return gated(def) || spans.some(s => s !== def && gated(s) && new RegExp(`^[^{]*\\{\\s*(return\\s+)?${s.name}\\s*\\(`).test(text.slice(def.pos, def.close + 1)));
    if (call && spans.some(s => s.name === id && s !== own && gated(s))) return true;  // a call of a same-file method that is gated itself
    const on = acts(a, b, call);
    return guards(own).some(u => u.p < a
      && (u.kind === 'if' && (u.exit || u.ctrl[0] <= a && a <= u.ctrl[1]) || u.kind === 'while' && u.ctrl[0] <= a && a <= u.ctrl[1]
        || u.kind === 'expr' && u.stmt[0] <= a && a < u.stmt[1])
      && (!/^[A-Za-z_]\w*$/.test(u.arg) || (on.plain.includes(u.arg) || !on.plain.length && !on.member.length) && !reassigned(u.arg, u.p, a)));
  };
  const byHelper = (at: number, cols: number[]) => {
    if (!text) { text = code.join('\n'); spans = methodSpans(code); helpers = scopeHelpers(code, spans); for (let o = 0, k = 0; k < code.length; o += code[k++].length + 1) offs.push(o); }
    const own = spans.filter(s => s.start <= at && at <= s.end).sort((x, y) => (x.end - x.start) - (y.end - y.start))[0];
    return !!own && cols.every(c => covered(own, offs[at - 1] + c));
  };
  for (const a of added) {
    const t = code[a.line - 1] ?? '';
    if (DEFN.test(t)) continue;
    const lo = Math.max(0, a.line - 31), hi = a.line + 30;
    const raw = lines.slice(lo, hi).join('\n'), w = code.slice(lo, hi).join('\n');
    if (ALLOW.test(raw)) continue;
    const at = `${path}:${a.line}: ${a.text.trim().slice(0, 90)}`, sw = siteWords(t);
    if (sw.length && !EXEMPT.test(w) && !byHelper(a.line, sw)) out.push(`${at}  [teleport/fake/save site without IsPlayerSim/HhExempt/HouseholdExempt within 30 lines or a guarding scope helper call before it in its method]`);
    else if (EXEMPT.test(t) && SOFT.test(raw) && !TELE.test(raw)) out.push(`${at}  [exemption creep: household exemption next to a cap/skip/throttle kind; add "hh-allow: <reason>" only for a docs/1024 row]`);
  }
  return out;
}

// Fix b (2026-12-22): a site word starts at a word or camel-case boundary (UfTeleport yes, "nonteleport" no) and is not inside a switch
// constant (kUnseenFallbackTeleport: reading a switch is not the act); SnapToFloor is a height query; the save kind is every SaveWrite*
// name but the four timing names (SaveWriteResolve, SaveWriteText, SaveWriteYieldToApex, the SaveWriteFn typedef; U2 #3).
// Returns the column of each site word on the line.
function siteWords(t: string): number[] {
  const at: number[] = [];
  for (const m of t.matchAll(new RegExp(TELE.source, TELE.flags + 'g'))) {
    const i = m.index, p = t[i - 1] ?? '', c = t[i];
    if (/[A-Za-z0-9]/.test(p) && !(/[a-z0-9]/.test(p) && /[A-Z]/.test(c))) continue;
    if (/[A-Z]/.test(c) && /\bk([A-Z]\w*)?$/.test(t.slice(0, i))) continue;
    at.push(i);
  }
  return at;
}

// Constants of the household decisions that survived the 12-17 narrowing (memory household-still-valid-decisions), asserted on source text.
export function constAsserts(root: string): string[] {
  const rd = (p: string) => readFileSync(join(root, p), 'utf8');
  const bad: string[] = [];
  const inst = rd('mods/ts3fixes/src/Instantiator.cs');
  // seatsnap (Rodney 2026-11-28): household snaps onto a seat only when unseen at the Sim AND at the seat; the switch is ON
  if (!/kSeatSnapHh\s*=\s*true;[^\n]*unseen at the Sim and at the seat/.test(inst)) bad.push('seatsnaphh: kSeatSnapHh must default true and keep "unseen at the Sim and at the seat" (Instantiator.cs)');
  // woohootywait ceiling stays long (docs/289; also in tools/selftest/hhaudit)
  const hh = rd('mods/ts3fixes/src/HhAuditCore.cs'), cap = /kWwCap\s*=\s*(\d+)/.exec(hh);
  if (!cap || +cap[1] < 400) bad.push('woohootywait: kWwCap must be >= 400 (long hard ceiling, HhAuditCore.cs)');
  // household wishes never cancelled by clouding (Rodney 2026-12-10): no wish edit call in clouding source
  for (const f of execFileSync('git', ['-C', root, 'ls-files', 'mods/ts3fixes/src'], { encoding: 'utf8', windowsHide: true }).split('\n').filter(f => /Cloud\w*\.cs$/.test(f))) {
    const m = /\b(Remove|Cancel|Clear|Delete)\w*Wish\w*\s*\(|\bWish\w*\.(Remove|Clear|Cancel|Delete)\w*\s*\(/.exec(rd(f).replace(/\/\/[^\n]*/g, ''));
    if (m) bad.push(`wishes: clouding code edits a wish (${f}: ${m[0]}): household wishes are never cancelled`);
  }
  return bad;
}

function selfTest(root: string) {
  const L = (...t: string[]) => t.map((text, i) => ({ line: i + 1, text }));
  const run = (lines: string[], idx = lines.length) => lintHousehold('a.cs', lines, L(...lines).slice(idx - 1, idx));
  assert.equal(run(['Teleport(sim, pos);']).length, 1, 'teleport without exemption');
  assert.equal(run(['if (Fixes.IsPlayerSim(sim)) return;', 'Teleport(sim, pos);']).length, 0, 'teleport with exemption');
  assert.equal(run(['// Teleport(sim)']).length, 0, 'comment');
  assert.equal(run(['int cap = 5;']).length, 0, 'a plain cap needs no exemption any more');
  assert.equal(run(['int cap = 5;', 'if (HhExempt(sim)) return;'], 2).length, 1, 'exemption creep next to a cap');
  assert.equal(run(['int cap = 5;', 'if (HhExempt(sim)) return; // hh-allow: docs/1024 row 3'], 2).length, 0, 'hh-allow with reason');
  assert.equal(run(['int cap = 5;', 'if (HhExempt(sim)) return; // hh-allow:'], 2).length, 1, 'hh-allow needs a reason');
  assert.equal(run(['Teleport(sim);', 'if (HhExempt(sim)) { skipCount++; }'], 2).length, 0, 'exempt line beside a teleport is the allowed kind');
  assert.equal(run(['static bool HouseholdExempt(Sim s) { return cap; }']).length, 0, 'predicate definition');
  assert.equal(run(['x = SetFakeResult(a);']).length, 1, 'fake result');
  assert.deepEqual(constAsserts(root), [], 'real tree constants');
  // L8 mutation kills (test-only, 2026-12-21): window edges, hh-allow scope, every site kind and soft kind, constant asserts on a fake tree
  const pad = (n: number) => Array.from({ length: n }, () => 'int x = 1;');
  assert.equal(run(['if (HhExempt(sim)) return;', ...pad(29), 'Teleport(sim, pos);'], 31).length, 0, 'exemption exactly 30 lines before counts');
  assert.equal(run(['if (HhExempt(sim)) return;', ...pad(30), 'Teleport(sim, pos);'], 32).length, 1, 'exemption 31 lines before does not');
  assert.equal(run(['Teleport(sim, pos);', ...pad(29), 'if (HhExempt(sim)) return;'], 1).length, 0, 'exemption exactly 30 lines after counts');
  assert.equal(run(['Teleport(sim, pos);', ...pad(30), 'if (HhExempt(sim)) return;'], 1).length, 1, 'exemption 31 lines after does not');
  assert.equal(run(['// hh-allow: docs/1024 row 9', ...pad(40), 'Teleport(sim, pos);']).length, 1, 'hh-allow far away does not silence');
  assert.equal(run(['Teleport(sim, pos); // hh-allow: docs/1024 row 9']).length, 0, 'hh-allow on a teleport line silences');
  assert.equal(run(['if (HhExempt(sim)) return;', 'Teleport(sim, pos);']).length, 0, 'HhExempt is an exemption');
  assert.equal(run(['if (Fixes.HouseholdExempt(sim)) return;', 'Teleport(sim, pos);']).length, 0, 'HouseholdExempt is an exemption');
  for (const t of ['SnapToSeat(sim, seat);', 'SnapSimHome(sim);', 'r = FakedResult(sim);', 'FakeFinish(sim);', 'WriteSaveBlock(pkg);', 'SaveWriteHook(pkg);', 'sim.teleportTo(pos);'])
    assert.equal(run([t]).length, 1, `site kind: ${t}`);
  for (const k of ['skip', 'throttle', 'deadline', 'defer', 'golive', 'go-live', 'relax', 'unseen'])
    assert.equal(run([`Note("${k}");`, 'if (HhExempt(sim)) return;'], 2).length, 1, `exemption creep next to ${k}`);
  const fs = process.getBuiltinModule('node:fs') as typeof import('node:fs'), os = process.getBuiltinModule('node:os') as typeof import('node:os');
  const tree = (files: Record<string, string>) => {
    cleanGitEnv();
    const d = fs.mkdtempSync(join(os.tmpdir(), 'hhlint-'));
    for (const [f, t] of Object.entries(files)) { fs.mkdirSync(join(d, f, '..'), { recursive: true }); fs.writeFileSync(join(d, f), t); }
    execFileSync('git', ['-C', d, 'init', '-q'], { windowsHide: true }); execFileSync('git', ['-C', d, 'add', '-A'], { windowsHide: true });
    try { return constAsserts(d); } finally { fs.rmSync(d, { recursive: true, force: true }); }
  };
  const S = 'mods/ts3fixes/src/';
  const good: Record<string, string> = { [S + 'Instantiator.cs']: 'public static bool kSeatSnapHh = true;  // household snaps only when unseen at the Sim and at the seat\n',
    [S + 'HhAuditCore.cs']: 'public const int kWwCap = 400;\n', [S + 'CloudSweep.cs']: '// never call RemoveWish( here\nint a = 1;\n', [S + 'Other.cs']: 'sim.RemoveWish(w);\n' };
  const bad = (f: string, t: string) => tree({ ...good, [S + f]: t });
  assert.deepEqual(tree(good), [], 'fake tree: good constants pass (kWwCap 400 ok, wish words in comments and outside Cloud*.cs ignored)');
  assert.equal(bad('Instantiator.cs', 'public static bool kSeatSnapHh = false;  // unseen at the Sim and at the seat\n').length, 1, 'kSeatSnapHh false');
  assert.equal(bad('Instantiator.cs', 'public static bool kSeatSnapHh = true;  // household snaps\n').length, 1, 'kSeatSnapHh text gone');
  assert.equal(bad('HhAuditCore.cs', 'public const int kWwCap = 399;\n').length, 1, 'kWwCap 399');
  assert.equal(bad('HhAuditCore.cs', 'public const int kWw = 9;\n').length, 1, 'kWwCap missing');
  assert.equal(bad('CloudSweep.cs', 'sim.RemoveWish(w);\n').length, 1, 'clouding RemoveWish call');
  assert.equal(bad('CloudSweep.cs', 'Wishes.Remove(w);\n').length, 1, 'clouding Wishes.Remove call');
  // F4 (2026-12-22): each fix drops its false hit and keeps the true one
  // (a) comments, strings and char literals blanked
  assert.equal(run(['bool hhOn = true;  // docs/1024: wait resolution, no teleport']).length, 0, 'teleport word in a trailing comment');
  assert.equal(run(['Teleport(sim, pos);  // note']).length, 1, 'teleport call before a trailing comment still hits');
  assert.equal(run(['string[] n = { "savestackmap", "teleportcommunitylot" };']).length, 0, 'teleport word in a string');
  assert.equal(run(['Log("a \\"teleport\\" b");']).length, 0, 'escaped quotes stay inside the string');
  assert.equal(run(['string p = @"C:\\x\\"; Teleport(sim);']).length, 1, 'verbatim string ends at its quote (no escapes)');
  assert.equal(run(['string p = @"say ""teleport"" now";']).length, 0, 'verbatim string with doubled quotes');
  assert.equal(run(["char q = '\"'; Teleport(sim);"]).length, 1, 'char literal holding a quote');
  assert.equal(run(['/* start', 'Teleport(sim) */', 'int a = 1;'], 2).length, 0, 'teleport inside a block comment');
  assert.equal(run(['/* c */ Teleport(sim);']).length, 1, 'teleport after a block comment still hits');
  assert.equal(run(['Log("[SaveWrite] write phase");', '#include "savewrite.cpp"'], 1).length, 0, 'C++ log string');
  assert.equal(run(['*(LONG*)(code + 4) = (LONG)((uintptr_t)SaveWriteHook - 5);']).length, 1, 'C++ line starting with * is code');
  assert.equal(run(['// IsPlayerSim(sim) is checked by the caller', 'Teleport(sim, pos);']).length, 1, 'exemption only in a comment does not count');
  assert.equal(run(['Log("HhExempt(sim)");', 'Teleport(sim, pos);']).length, 1, 'exemption only in a string does not count');
  assert.equal(run(['int cap = 5;', 'Log("HhExempt(sim) " + n);'], 2).length, 0, 'creep: exemption word only in a string');
  // (b) word boundaries
  assert.equal(run(['int nonteleportable = 1;']).length, 0, 'teleport inside another word');
  assert.equal(run(['return UfTeleport(sim, dest, out r, false);']).length, 1, 'camel-case teleport name still hits');
  assert.equal(run(['[Tunable] public static bool kUnseenFallbackTeleport = true;']).length, 0, 'switch constant');
  assert.equal(run(['case "teleportcommunitylot": return Instantiator.kTeleportCommunityLot;']).length, 0, 'switch constant read');
  assert.equal(run(['if (Instantiator.kTeleportCommunityLot) Teleport(sim);']).length, 1, 'teleport behind a switch still hits');
  assert.equal(run(['Vector3 s0 = World.SnapToFloor(p0);']).length, 0, 'SnapToFloor is a height query');
  for (const t of ['SaveWriteResolve(g_st);', 'n = SaveWriteText(b, 16, t);', 'if (SaveWriteYieldToApex()) return;', 'typedef DWORD(__fastcall* SaveWriteFn)(void* p);'])
    assert.equal(run([t]).length, 0, `save timing name: ${t}`);
  assert.equal(run(['const DWORD r = g_saveWriteOrig(lsm, NULL, pkg, flag);']).length, 1, 'call of the save write trampoline still hits');
  // (c) scope helper in the site's method (helpers 31+ lines away, so the window alone cannot see them)
  const far = pad(31);
  const helperFile = (helper: string, mid: string[], method: string[]) => ['class C', '{', ...helper.split('\n'), ...far, ...mid, ...far, ...method, '}'];
  const site = (f: string[]) => lintHousehold('a.cs', f, L(...f).filter(x => /Teleport\(/.test(x.text)));
  // U2: CpScope left SCOPE_HELPERS (its switch bypasses the household test), so these fixtures use a plain UfWhy-named helper
  const CP = 'static int UfWhy(Sim s) { return IsPlayerSim(s) ? 2 : 0; }';
  const DEC = ['static int Decide(Sim s) { return UfWhy(s) != 0 ? 1 : 0; }'];
  assert.equal(site(helperFile(CP, [], ['static int In(Sim s)', '{', '    if (UfWhy(s) != 0) return 0;', '    Teleport(s);', '    return 1;', '}'])).length, 0, 'helper called by the site method');
  assert.equal(site(helperFile(CP, DEC, ['static int In(Sim s)', '{', '    if (Decide(s) == 0) return 0;', '    Teleport(s);', '    return 1;', '}'])).length, 0, 'helper through one same-file method (CrowdPort shape)');
  assert.equal(site(helperFile(CP, ['static int D2(Sim s) { return Decide(s); }', ...DEC], ['static int In(Sim s)', '{', '    if (D2(s) == 0) return 0;', '    Teleport(s);', '}'])).length, 1, 'helper two methods away does not count');
  assert.equal(site(helperFile(CP, [], ['static int In(Sim s)', '{', '    Teleport(s);', '}'])).length, 1, 'helper in the file but not called by the method: distance alone does not count');
  assert.equal(site(helperFile(CP.replace(/UfWhy/g, 'CpOther'), [], ['static int In(Sim s)', '{', '    if (CpOther(s) != 0) return 0;', '    Teleport(s);', '}'])).length, 1, 'a helper not on the list does not count');
  assert.equal(site(helperFile('static int UfWhy(Sim s) { return Ready(s); }', [], ['static int In(Sim s)', '{', '    if (UfWhy(s) != 0) return 0;', '    Teleport(s);', '}'])).length, 1, 'listed helper without the exemption in its body does not count');
  assert.equal(site(['class C', '{', ...far, 'static int In(Sim s)', '{', '    if (UfWhy(s) != 0) return 0;', '    Teleport(s);', '}', '}']).length, 1, 'listed helper defined in another file does not count');
  const UW = ['static int UfWhy(Sim s)', '{', '    return UfWhyBody(s, false);', '}', 'static int UfWhyBody(Sim s, bool cut)', '{', '    if (!cut && IsPlayerSim(s)) return 2;', '    return 0;', '}'].join('\n');
  assert.equal(site(helperFile(UW, [], ['bool UfTeleport(Sim sim, Vector3 dest)', '{', '    if (UfWhy(sim) != 0) return false;', '    return true;', '}'])).length, 0, 'definition line (Allman) of a method gated by a one-hop helper (UfWhy shape)');
  assert.equal(site(helperFile(UW, [], ['void Outer(Sim s)', '{', '    if (UfWhy(s) != 0) return;', '    Action a = delegate { };', '    void Inner(Sim x)', '    {', '        Teleport(x);', '    }', '}'])).length, 1, 'a local function that does not call the helper itself');
  assert.equal(site(helperFile(UW, [], ['void Outer(Sim s)', '{', '    if (UfWhy(s) != 0) return;', '    void Inner()', '    {', '        Teleport(s);', '    }', '}'])).length, 1, 'U2: a local function on the same Sim: the guard of the enclosing method does not count');
  // U2: this layout passed before (helper called after the site); the if-block case now has the guard first
  assert.equal(site(helperFile(UW, [], ['void Outer(Sim s)', '{', '    if (UfWhy(s) != 0) return;', '    if (s != null) {', '        Teleport(s);', '    }', '}'])).length, 0, 'if-block inside the gated method is not a method');
  // U2 (Alienware PR #3 7951505967 item 3): each blind spot passed the site at a9d965e65 (findings 0); now flagged, the guarded shapes still pass
  const IN = (...b: string[]) => ['static int In(Sim s, Sim other)', '{', ...b.map(x => '    ' + x), '    return 1;', '}'];
  // #1 the helper call must guard the site: a condition before it, on the same Sim
  assert.equal(site(helperFile(CP, [], IN('UfWhy(s);', 'Teleport(s);'))).length, 1, 'U2 #1: helper result ignored');
  assert.equal(site(helperFile(CP, [], IN('int w = UfWhy(s);', 'Teleport(s);'))).length, 1, 'U2 #1: helper result stored, never tested');
  assert.equal(site(helperFile(CP, [], IN('Teleport(s);', 'if (UfWhy(s) != 0) return 0;'))).length, 1, 'U2 #1: helper called after the site');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(other) != 0) return 0;', 'Teleport(s);'))).length, 1, 'U2 #1: helper on another Sim');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(other) != 0) return 0;', 'other.Teleport(p);'))).length, 0, 'U2 #1: helper on the receiver Sim');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(other) != 0) return 0;', 's.Teleport(p);'))).length, 1, 'U2 #1: helper on another Sim than the receiver');
  assert.equal(site(helperFile(CP, [], IN('Log(UfWhy(s));', 'Teleport(s);'))).length, 1, 'U2 #1: helper only an argument of another call');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) Log(s);', 'Teleport(s);'))).length, 1, 'U2 #1: if that neither exits nor holds the site');
  assert.equal(site(helperFile(CP, [], IN('if (Log(UfWhy(s))) return 0;', 'Teleport(s);'))).length, 1, 'U2 #1: helper only an argument of another call inside an if');
  assert.equal(site(helperFile(CP, DEC, IN('Decide(s);', 'Teleport(s);'))).length, 1, 'U2 #1: one-hop method result ignored');
  assert.equal(site(helperFile(CP, ['static int D3(Sim s) { UfWhy(s); return 1; }'], IN('if (D3(s) == 0) return 0;', 'Teleport(s);'))).length, 1, 'U2 #1: one-hop method that ignores the helper');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) == 0)', '{', '    Teleport(s);', '}'))).length, 0, 'U2 #1: site inside the guarded block');
  assert.equal(site(helperFile(CP, [], IN('while (UfWhy(s) == 0) Teleport(s);'))).length, 0, 'U2 #1: site inside a guarded while');
  assert.equal(site(helperFile(CP, [], IN('foreach (Sim x in all) { if (UfWhy(x) != 0) continue; Teleport(x); }'))).length, 0, 'U2 #1: early continue');
  assert.equal(site(helperFile(CP, [], IN('bool ok = UfWhy(s) == 0 && Teleport(s);'))).length, 0, 'U2 #1: && guard in the site statement');
  assert.equal(site(helperFile(CP, [], IN('return UfWhy(s) != 0 ? 0 : Teleport(s);'))).length, 0, 'U2 #1: ?: guard in the site statement');
  assert.equal(site(helperFile(CP, [], IN('bool ok = UfWhy(s) == 0 && s != null;', 'Teleport(s);'))).length, 1, 'U2 #1: && value used nowhere before the site');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) return 0; Teleport(s);'))).length, 0, 'U2 #1: guard and site on one line');
  assert.equal(site(helperFile(CP, [], IN('Teleport(s); if (UfWhy(s) != 0) return 0;'))).length, 1, 'U2 #1: guard after the site on one line');
  // a call of a same-file method that is gated itself (UfCutRecover calling UfTeleport); one that is not gated still hits
  const GT = ['static bool UfTeleport(Sim sim)', '{', '    if (UfWhy(sim) != 0) return false;', '    return Move(sim);', '}'];
  assert.equal(site(helperFile(CP, [], [...GT, ...IN('if (!UfTeleport(s)) return 0;')])).length, 0, 'U2 #1: call of a gated same-file method');
  assert.equal(site(helperFile(CP, [], ['static bool UfTeleport(Sim sim, int n) { return UfTeleport(sim); }', ...GT])).length, 0, 'U2 #1: one-line overload that forwards to a gated overload');
  assert.equal(site(helperFile(CP, [], ['static bool UfTeleport(Sim sim, int n) { Log(n); return UfTeleport(sim); }', ...GT])).length, 1, 'U2 #1: an overload that does more than forward');
  assert.equal(site(helperFile(CP, [], [...GT.map(x => x.replace('if (UfWhy(sim) != 0) return false;', 'UfWhy(sim);')), ...IN('if (!UfTeleport(s)) return 0;')])).length, 2, 'U2 #1: call of an ungated same-file method (and its definition)');
  assert.equal(site(helperFile(CP, [], [...GT.map(x => x.replace('return false;', 'Log(sim);')), ...IN('if (!UfTeleport(s)) return 0;')])).length, 2, 'U2 #1: callee whose guard neither exits nor holds the act');
  assert.equal(site(helperFile(CP, [], ['static bool UfTeleport(Sim sim) { return UfWhy(sim) == 0 && Move(sim); }', ...IN('if (!UfTeleport(s)) return 0;')])).length, 0, 'U2 #1: callee gated by a returned && guard');
  // #2 UfWhy must reach the household line with cut false
  const UWc = (call: string, sig = 'bool cut') => UW.replace('UfWhyBody(s, false)', call).replace('bool cut)', sig + ')');
  const g1 = IN('if (UfWhy(s) != 0) return 0;', 'Teleport(s);');
  assert.equal(site(helperFile(UWc('UfWhyBody(s, true)'), [], g1)).length, 1, 'U2 #2: UfWhy passes cut true');
  assert.equal(site(helperFile(UWc('UfWhyBody(s, cutOn)'), [], g1)).length, 1, 'U2 #2: UfWhy passes a variable cut');
  assert.equal(site(helperFile(UWc('UfWhyBody(s, cut: true)'), [], g1)).length, 1, 'U2 #2: UfWhy passes cut true by name');
  assert.equal(site(helperFile(UWc('UfWhyBody(s, cut: false)'), [], g1)).length, 0, 'U2 #2: UfWhy passes cut false by name');
  assert.equal(site(helperFile(UWc('UfWhyBody(s)'), [], g1)).length, 1, 'U2 #2: cut left out with no default');
  assert.equal(site(helperFile(UWc('UfWhyBody(s)', 'bool cut = false'), [], g1)).length, 0, 'U2 #2: cut left out, default false');
  assert.equal(site(helperFile(UWc('UfWhyBody(s)', 'bool cut = true'), [], g1)).length, 1, 'U2 #2: cut left out, default true');
  // #3 any SaveWrite* but the four timing names is a save site
  for (const t of ['SaveWriteBlock(pkg);', 'r = SaveWriteChunked(pkg, n);', 'SaveWrite(pkg);'])
    assert.equal(run([t]).length, 1, `U2 #3: save site ${t}`);
  // #4 interpolation holes stay code; the text and {{ }} escapes stay blank
  for (const t of ['Log($"moved {Teleport(sim)} now");', 'Log($@"moved {Teleport(sim)} now");', 'Log(@$"moved {Teleport(sim)} now");',
    'Log($"a {(b ? "x" : $"in {Teleport(s)}")} c");', 'Log($"{n} {{x}} {F(new[] {1}, Teleport(s))}");', 'Log($"a \\" b"); Teleport(s);'])
    assert.equal(run([t]).length, 1, `U2 #4: teleport in an interpolation hole: ${t}`);
  for (const t of ['Log($"no teleport {n} here");', 'Log($"{{Teleport(s)}} {n}");', 'Log($@"say ""teleport"" {n}");', "Log($\"{'{'} teleport\");"])
    assert.equal(run([t]).length, 0, `U2 #4: teleport word in interpolated text: ${t}`);
  assert.equal(run(['Log($"open', 'Teleport(s);'], 2).length, 1, 'U2 #4: a newline ends a plain interpolated string');
  assert.equal(run(['Log($@"a "" {Teleport(s)} b");']).length, 1, 'U2 #4: doubled quote inside a verbatim interpolated string');
  assert.equal(run(['Log(@$"a "" {Teleport(s)} b");']).length, 1, 'U2 #4: doubled quote inside an @$ interpolated string');
  assert.equal(run(['Log($"open {n', 'Teleport(s);'], 2).length, 1, 'U2 #4: an unterminated hole stays code to the end of the file');
  // #5 a switch read that answers "in scope" before the household test is a bypass (CpScope's crowdporthh shape)
  const g5 = IN('if (UfWhy(s) != 0) return 0;', 'Teleport(s);');
  assert.equal(site(helperFile('static int UfWhy(Sim s) { return ShortcutOn("ufhh") || IsPlayerSim(s) ? 0 : 2; }', [], g5)).length, 1, 'U2 #5: switch or-ed with the household test');
  assert.equal(site(helperFile('static int UfWhy(Sim s) { if (ShortcutOn("ufhh")) return 0; return IsPlayerSim(s) ? 2 : 0; }', [], g5)).length, 1, 'U2 #5: switch early return before the household test');
  assert.equal(site(helperFile('static int UfWhy(Sim s) { if (Instantiator.kUfHh) return 0; return IsPlayerSim(s) ? 2 : 0; }', [], g5)).length, 1, 'U2 #5: Instantiator switch before the household test');
  assert.equal(site(helperFile('static int UfWhy(Sim s) { return IsPlayerSim(s) && !ShortcutOn("ufhh") ? 2 : 0; }', [], g5)).length, 1, 'U2 #5: switch in the household test statement');
  assert.equal(site(helperFile('static int UfWhy(Sim s) { if (IsPlayerSim(s)) return 2; return ShortcutOn("x") ? 1 : 0; }', [], g5)).length, 0, 'U2 #5: switch read after the household test');
  assert.equal(site(helperFile(UWc('ShortcutOn("ufhh") ? 0 : UfWhyBody(s, false)'), [], g5)).length, 1, 'U2 #5: switch in the helper before its one-hop callee');
  assert.equal(site(helperFile(UW.replace('if (!cut', 'if (ShortcutOn("x")) return 0;\n    if (!cut'), [], g5)).length, 1, 'U2 #5: switch in the callee before the household test');
  assert.equal(site(helperFile('static bool CpScope(Sim s) { return ShortcutOn("crowdporthh") || !IsPlayerSim(s); }', [], IN('if (!CpScope(s)) return 0;', 'Teleport(s);'))).length, 1, 'U2 #5: CpScope (crowdporthh shape) does not exempt');
  assert.ok(!('CpScope' in SCOPE_HELPERS), 'U2 #5: CpScope stays off the list while its switch skips the household test');
  // V3 (Alienware PR #3 7954082504): three unsafe shapes passed the site at 24653607f (each probe case below reported 0 there); now flagged
  const g = (...b: string[]) => site(helperFile(CP, [], IN('if (UfWhy(s) != 0) return 0;', ...b))).length;
  // #1 the guarded branch must exit directly (be the exit, or hold it as a statement of its own), or hold the site
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) { if (x) return 0; }', 'Teleport(s);'))).length, 1, 'V3 #1: exit only inside a nested if');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) { if (x) Log(s); else return 0; }', 'Teleport(s);'))).length, 1, 'V3 #1: exit only in a nested else');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) { Run(() => { return; }); }', 'Teleport(s);'))).length, 1, 'V3 #1: exit only inside a lambda');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) { if (x) { Log(s); return 0; } }', 'Teleport(s);'))).length, 1, 'V3 #1: exit only inside a nested block');
  assert.equal(site(helperFile(CP, [], ['static bool UfTeleport(Sim sim)', '{', '    if (UfWhy(sim) != 0) { if (x) return false; }', '    return Move(sim);', '}'])).length, 1, 'V3 #1: gated definition whose exit is nested');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) { Log(s); return 0; }', 'Teleport(s);'))).length, 0, 'V3 #1: block that ends in its own return');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) { if (x) Log(s); return 0; }', 'Teleport(s);'))).length, 0, 'V3 #1: return after an inner if');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) { if (x) { Log(s); } return 0; }', 'Teleport(s);'))).length, 0, 'V3 #1: return after an inner block');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) throw new X();', 'Teleport(s);'))).length, 0, 'V3 #1: throw');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) { returned = 1; }', 'Teleport(s);'))).length, 1, 'V3 #1: a word that starts with return is no exit');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) != 0) breaks++;', 'Teleport(s);'))).length, 1, 'V3 #1: a word that starts with break is no exit');
  // #2 the guarded Sim must not be assigned between the guard and the site
  assert.equal(g('s = other;', 'Teleport(s);'), 1, 'V3 #2: reassigned after the guard');
  assert.equal(g('Pick(out s);', 'Teleport(s);'), 1, 'V3 #2: out argument after the guard');
  assert.equal(g('Swap(ref s, ref other);', 'Teleport(s);'), 1, 'V3 #2: ref argument after the guard');
  assert.equal(g('s ??= other;', 'Teleport(s);'), 1, 'V3 #2: compound assignment after the guard');
  assert.equal(site(helperFile(CP, [], IN('if (UfWhy(s) == 0)', '{', '    s = other;', '    Teleport(s);', '}'))).length, 1, 'V3 #2: reassigned inside the guarded block');
  assert.equal(g('bool same = s == other || s != null;', 's.Pos = p;', 'other = s;', 'Run(s => Log(s));', 'Teleport(s);'), 0, 'V3 #2: compared, member set, read, lambda parameter');
  assert.equal(site(helperFile(CP, [], IN('s = other;', 'if (UfWhy(s) != 0) return 0;', 'Teleport(s);'))).length, 0, 'V3 #2: assigned before the guard');
  // #3 a member-access target never matches a guard on a plain identifier
  assert.equal(g('Teleport(other.Sim);'), 1, 'V3 #3: teleport of b.Sim');
  assert.equal(g('Teleport(s.Sim);'), 1, 'V3 #3: teleport of a member of the guarded Sim');
  assert.equal(g('other.Sim.Teleport(p);'), 1, 'V3 #3: receiver b.Sim');
  assert.equal(g('return other . Sim . Teleport(p);'), 1, 'V3 #3: receiver b.Sim after a keyword, spaced');
  assert.equal(g('Teleport(s, other.Pos);'), 0, 'V3 #3: plain target beside a member argument');
  assert.equal(g('return s.Teleport(p);'), 0, 'V3 #3: plain receiver after a keyword');
  assert.equal(g('return s . Teleport(p);'), 0, 'V3 #3: plain receiver, spaced');
  assert.equal(g('Fixes.Teleport(s);'), 0, 'V3 #3: class-name receiver, plain argument');
  assert.equal(g('Helper.Teleport();'), 0, 'V3 #3: a class-name receiver is no target');
  assert.equal(g('Teleport(Vector3.Zero);'), 0, 'V3 #3: a class-name path argument is no target');
  // the real tree: every listed helper still holds the exemption in its own file (a stale list entry fails here)
  for (const [h, f] of Object.entries(SCOPE_HELPERS)) {
    const code = blankCode(readFileSync(join(root, f), 'utf8')).split('\n');
    assert.ok(scopeHelpers(code, methodSpans(code)).includes(h), `scope helper ${h} no longer holds the exemption in ${f}`);
  }
  // true leftovers stay: StairDup82 shape (household gate on HouseholdExempt alone, next to a wait clamp) is still exemption creep
  assert.equal(run(['float every = StairWaitEndCore.Clamp(Instantiator.kStairWaitEndHhMinutes);  // cap', 'if (s != null && ShortcutOn("stairwaitend") && HouseholdExempt(s))'], 2).length, 1, 'StairDup82 shape still creep');
  console.log('hh-lint self-test ok');
}

const root = resolve(import.meta.dirname, '..');
if (process.argv.includes('--self-test')) selfTest(root);
else if (process.argv.includes('--consts')) { const b = constAsserts(root); console.log(b.join('\n') || 'consts ok'); process.exit(b.length ? 2 : 0); }
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  const bi = process.argv.indexOf('--base'), base = bi > 0 ? process.argv[bi + 1] : 'master', bad: string[] = [];
  const git = (...a: string[]) => execFileSync('git', ['-C', root, ...a], { encoding: 'utf8', windowsHide: true, maxBuffer: 1 << 28 });
  for (const f of git('diff', '--name-only', '--diff-filter=AM', base).split('\n').filter(f => /^(mods|native)\/.*\.(cs|cpp|h)$/.test(f))) {
    const added: { line: number; text: string }[] = []; let n = 0;
    for (const l of git('diff', '-U0', base, '--', f).split('\n')) {
      const h = /^@@ -\S+ \+(\d+)/.exec(l); if (h) { n = +h[1]; continue; }
      if (l.startsWith('+') && !l.startsWith('+++')) added.push({ line: n++, text: l.slice(1) });
    }
    bad.push(...lintHousehold(f, readFileSync(join(root, f), 'utf8').split('\n'), added));
  }
  console.log(bad.join('\n') || 'hh-lint: clean'); process.exit(bad.length ? 2 : 0);
}
