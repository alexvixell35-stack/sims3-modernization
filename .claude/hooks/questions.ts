// Claude Code hook (SessionStart, UserPromptSubmit, Stop) + check for orchestrator-guard.ts: the open questions of one terminal.
// File: .claude/questions/<pid>-<start time>.json in the main checkout (gitignored). The key is the claude process (auto-handoff.ts identify), so it
// survives /clear and no terminal touches the file of another. A JSON list; the model writes { text, options, state: "open" }, the hook adds the rest.
// Only the user's own typed reply closes a question:
//  - SessionStart gives the open ones as ONE numbered batch. The first prompt the user types after the batch stood in an answer closes by code what it
//    says, when it is only an answer ("1a 2b 3 yes"). That he typed it is known from typed-<session>.json, written by the auto-clear mod (the hook input
//    does not say where a prompt came from). Without the mod nothing is closed by code.
//  - Any other reply is recorded by the model with his exact words, which must stand in a prompt he typed (transcript), and is told to him as such.
// Open questions of a terminal that was closed move to the next session that starts, marked "from another terminal".
// Open over 6 h: the batch may show a suggested answer with its rule line. It closes nothing.
//   node .claude/hooks/questions.ts --self-check
import { strict as assert } from 'node:assert';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, realpathSync, renameSync, rmSync, statSync, symlinkSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { alive, identify } from './auto-handoff.ts';

/** `shown`: when the batch with it stood in an answer. `aged`: the 6 h note was given. `closedAt`: a later answer needs later words. `reported`: a
 *  model record was told to the user. `from`: the closed terminal it came from. The model may write only state, answer, by, words, suggested and rule. */
export type Q = { id: number; askedAt: string; text: string; options: string[]; state: 'open' | 'answered'; answer?: string; by?: 'user' | 'model'; words?: string; closedAt?: string; suggested?: string; rule?: string; shown?: number; aged?: boolean; reported?: boolean; from?: string };
type Typed = { at: number; text: string };
const ROOT = resolve(import.meta.dirname, '..', '..');
const DIR = join(ROOT, '.claude', 'questions');
const AGE = 6 * 3600e3;
const letter = (i: number) => String.fromCharCode(97 + i);

/** The questions in this text; throws when it is damaged. */
function parse(raw: string): Q[] {
  const a = JSON.parse(raw.replace(/^\uFEFF/, ''));
  if (!Array.isArray(a)) throw new Error('not a JSON list');
  for (const q of a) {
    if (typeof q?.text !== 'string' || !q.text.trim()) throw new Error('a question has no text');
    if (!Array.isArray(q.options) || q.options.length > 26 || q.options.some((o: unknown) => typeof o !== 'string' || !o.trim())) throw new Error('options must be a list of at most 26 texts');
    if (!['open', 'answered'].includes(q.state)) throw new Error('state must be open or answered');
  }
  return a;
}
function write(file: string, qs: Q[]) {
  mkdirSync(dirname(file), { recursive: true });
  const tmp = `${file}.${process.pid}.tmp`;
  writeFileSync(tmp, JSON.stringify(qs, null, 1) + '\n');
  renameSync(tmp, file);
}
/** Number and times: they come from here, so the model cannot backdate them. */
function number(qs: Q[], now: number) {
  let top = Math.max(0, ...qs.map((q) => q.id || 0)); const at = new Date(now).toISOString();
  return qs.map((q) => q.state === 'answered' && !q.closedAt ? { ...q, closedAt: at, shown: 0 } : q.id ? q : { ...q, id: ++top, askedAt: at, options: q.options.map((o, i) => o.toLowerCase().startsWith(letter(i)) ? o.replace(/^[a-z][).:]\s*(?=\S)/i, '') : o) });
}

/** The committed text of a cited rule line, '' when it is none. ~/.claude counts only when it is a git repository. */
function ruleLine(rule: unknown, root: string, home: string): string {
  const m = /^(?:(CLAUDE|AGENTS)\.md|~[\\/]\.claude[\\/]CLAUDE\.md):(\d+)$/.exec(String(rule ?? '').trim());
  if (!m) return '';
  try {
    const text = execFileSync('git', ['-C', m[1] ? root : join(home, '.claude'), 'show', `HEAD:./${m[1] ?? 'CLAUDE'}.md`], { encoding: 'utf8', timeout: 2000, windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] });
    const line = (text.split('\n')[Number(m[2]) - 1] ?? '').trim();
    return /^#/.test(line) || !/\w/.test(line) ? '' : line;
  } catch { return ''; }
}
const flat = (t: string) => t.replace(/\s+/g, ' ').trim();
/** The words stand in a prompt the user typed after this time. Resent, scheduled, plugin, agent and accepted-suggestion prompts have another origin; a paste does not count. */
function isTyped(transcript: string, words: string, after: number): boolean {
  let raw = ''; try { raw = readFileSync(transcript, 'utf8'); } catch { return false; }
  return raw.split('\n').some((l) => {
    if (!l.includes('"human"')) return false;
    try {
      const j = JSON.parse(l); const c = j.message?.content;
      if (j.type !== 'user' || j.isMeta || j.isSidechain || j.origin?.kind !== 'human' || !['typed', 'queued'].includes(j.promptSource) || !((j.sentAtMs ?? Date.parse(j.timestamp)) > after)) return false;
      const text = typeof c === 'string' ? c : c.map((x: any) => x.type === 'text' ? x.text : '').join('\n');
      return ` ${flat(text.replace(/<pasted_content[\s\S]*?<\/pasted_content[^>]*>/g, ' '))} `.split(flat(words)).some((_, i, a) => i > 0 && !/[\p{L}\p{N}]$/u.test(a[i - 1]!) && !/^[\p{L}\p{N}]/u.test(a[i]!));
    } catch { return false; }
  });
}
/** One form per file: links, 8.3 names, and on Windows the trailing dots, spaces and "::$DATA" it ignores. */
function canon(p: string): string {
  let head = resolve(p); let tail = '';
  if (process.platform === 'win32') head = head.replace(/::\$DATA$/i, '').replace(/[. ]+(?=[\\/]|$)/g, '');
  for (;;) {
    try { head = join(realpathSync.native(head), tail); break; } catch { if (dirname(head) === head) { head = join(head, tail); break; } tail = join(basename(head), tail); head = dirname(head); }
  }
  return process.platform === 'linux' ? head : head.replaceAll('\\', '/').toLowerCase();
}

/** Why the model may not write this over the file; '' when it may. `old`: null when there is no file yet. */
export function check(old: string | null, next: string, now: number, root: string, transcript: string, home = homedir()): string {
  let was: Q[] = []; let qs: Q[];
  try { was = old === null ? [] : parse(old); } catch { return 'the questions file is damaged; it is set aside at the next prompt, do not overwrite it now'; }
  try { qs = parse(next); } catch (e) { return `not valid: ${(e as Error).message}`; }
  const all = (q: object) => JSON.stringify(Object.entries(q).sort());
  const fixed = ({ state, answer, by, words, suggested, rule, ...rest }: Q) => all(rest);
  for (const o of was) {
    const n = o.id ? qs.filter((q) => q.id === o.id) : qs.filter((q) => !q.id && fixed(q) === fixed(o)); // no id yet: written in this same turn
    if (n.length !== 1) return `question ${o.id || JSON.stringify(o.text.slice(0, 60))} is missing or doubled: every question stays in the file`;
    if (fixed(n[0]!) !== fixed(o)) return `question ${o.id}: only state, answer, by, words, suggested and rule may change`;
  }
  for (const q of qs) {
    const o = q.id ? was.find((x) => x.id === q.id) : undefined;
    if (!o) {
      const extra = Object.keys(q).filter((k) => !['text', 'options', 'state'].includes(k));
      if (extra.length || q.state !== 'open') return `a new question has only text, options and state "open" (the hook adds the rest)${extra.length ? `, not ${extra.join(', ')}` : ''}`;
      continue;
    }
    if (all(q) === all(o)) continue;
    if (q.state === 'open') {
      if (q.answer !== undefined || q.by !== undefined || q.words !== undefined) return `question ${q.id}: an open question has no answer, by or words`;
      if (o.state === 'answered' && !o.closedAt) return `question ${q.id} was answered in this turn: open it again in the next one`;
      if (q.suggested === undefined && q.rule === undefined) continue;
      if (typeof q.suggested !== 'string' || !q.suggested.trim()) return `question ${q.id}: "rule" goes with "suggested"`;
      if (!(now - Date.parse(o.askedAt) > AGE)) return `question ${q.id} is open for less than 6 h: no suggestion yet`;
      if (!ruleLine(q.rule, root, home)) return `question ${q.id}: "rule" must be CLAUDE.md:<line>, AGENTS.md:<line> or ~/.claude/CLAUDE.md:<line>, a committed line with a rule`;
      continue;
    }
    if (o.state !== 'open') return `question ${q.id} is answered: its answer is fixed. Only state "open" without answer, by and words is allowed, to ask it again`;
    if (typeof q.answer !== 'string' || !q.answer.trim() || typeof q.words !== 'string' || !q.words.trim() || q.by !== 'model') return `question ${q.id}: an answer you record needs "answer", "by": "model" and "words" (the exact words of the user)`;
    if (!isTyped(transcript, q.words, Date.parse(o.closedAt ?? o.askedAt))) return `question ${q.id}: "words" do not stand in a prompt the user typed in this conversation after the question was ${o.closedAt ? 'closed' : 'written down'}. It stays open`;
  }
  return '';
}

/** For orchestrator-guard.ts. null: this call is not about a questions file; '': allowed; else why it is refused. */
export function guard(i: any, now = Date.now(), dir = DIR, who: (i: any) => { key: string } | null = (x) => identify(x, process.env), home = homedir()): string | null {
  const ti = i.tool_input ?? {}; const p = ti.file_path ?? ti.notebook_path ?? ti.path;
  if (typeof p !== 'string' || !p) return null;
  const f = canon(resolve(i.cwd ?? process.cwd(), p));
  if (!/\/\.claude\/questions(?:\/|$)/i.test(f)) return null;
  const me = i.agent_id || i.agent_type ? null : who(i);
  if (!me) return 'questions: only the main session of a terminal uses its questions file; put the question in your report';
  const own = join(dir, me.key + '.json');
  if (f !== canon(own)) return `questions: this belongs to another terminal; yours is ${own}`;
  if (i.tool_name === 'Read' || i.tool_name === 'Grep') return null; // the normal rules decide
  if (i.tool_name !== 'Write') return 'questions: change this file with Write only (the whole list), so it can be checked';
  const why = check(existsSync(own) ? readFileSync(own, 'utf8') : null, String(ti.content ?? ''), now, resolve(dir, '..', '..'), String(i.transcript_path ?? ''), home);
  return why && `questions: ${why}`;
}

const isAnswer = (prompt: string) => /^\s*(?:\d+\s*[).:]?\s*(?:yes|no|[a-z])(?![a-z\d])[\s,;.]*)+$/i.test(prompt);
/** Closes what a pure answer like "1a 2b 3 yes" says. */
function answer(prompt: string, qs: Q[]): string[] {
  const all = [...prompt.matchAll(/(\d+)\s*[).:]?\s*(yes|no|[a-z])(?![a-z\d])/gi)].map((m) => [Number(m[1]), m[2]!.toLowerCase()] as const);
  return [...new Set(all.map(([id]) => id))].map((id) => {
    const said = all.filter(([x]) => x === id); const q = qs.find((x) => x.id === id && (x.shown || x.state !== 'open'));
    if (!q) return `${id}: no such question.`;
    if (q.state !== 'open') return `${id}: closed already (${q.answer}).`;
    if (said.length > 1) return `${id}: answered twice, stays open.`;
    const v = said[0]![1]; const hit = v.length === 1 ? [v.charCodeAt(0) - 97] : q.options.flatMap((o, i) => new RegExp(`^${v}\\b`, 'i').test(o) ? [i] : []);
    const o = hit.length === 1 ? q.options[hit[0]!] : undefined;
    if (o === undefined) return `${id}: "${v}" fits no single option, stays open.`;
    q.state = 'answered'; q.answer = `${letter(hit[0]!)}) ${o}`; q.by = 'user';
    return `${id}: ${q.answer} (${flat(q.text).slice(0, 100)})`;
  });
}
const block = (q: Q) => `${q.id}. ${q.from ? '(from another terminal, now closed) ' : ''}${q.text}${q.options.map((o, i) => `\n   ${letter(i)}) ${o}`).join('')}`;
/** For "the batch stood in this answer": Markdown marks, list marks and white space do not count. */
const bare = (t: string) => flat(t.replace(/[*_`>\\]/g, '').replace(/^\s*[-•]\s+/gm, ''));

/** Open questions of terminals that are gone move into this one. */
function adopt(dir: string, key: string, qs: Q[], isAlive: (key: string) => boolean): Q[] {
  if (!existsSync(dir)) return qs;
  for (const f of readdirSync(dir)) {
    if (f.startsWith('typed-')) try { if (Date.now() - statSync(join(dir, f)).mtimeMs > 7 * 24 * 3600e3) rmSync(join(dir, f)); } catch { /* the next start */ } // selftest-slow-ok: age of a file
    const other = /^(\d+-\w+)\.json$/.exec(f)?.[1];
    if (!other || other === key) continue;
    const from = join(dir, f); const taken = join(dir, `${f}.${process.pid}.taken`);
    try {
      let theirs: Q[]; try { theirs = parse(readFileSync(from, 'utf8')); } catch { theirs = [{ id: 1, askedAt: new Date(0).toISOString(), text: `The questions file of a closed terminal is damaged; its questions may be lost. Look at ${taken}?`, options: [], state: 'open' }]; }
      const isBad = !!theirs[0] && Date.parse(theirs[0].askedAt) === 0;
      const keep = theirs.filter((q) => q.state === 'open' || (q.by === 'model' && !q.reported));
      if (isAlive(other)) continue;
      renameSync(from, taken); // two sessions that start together: only one gets the file
      try {
        const top = Math.max(0, ...qs.map((q) => q.id || 0));
        const more = [...qs, ...keep.map((q, i) => ({ ...q, id: top + 1 + i, askedAt: isBad || !q.askedAt ? new Date().toISOString() : q.askedAt, shown: 0, from: other }))]; // selftest-slow-ok: a time stamp
        if (keep.length) write(join(dir, key + '.json'), more);
        qs = more;
      } catch (e) { renameSync(taken, from); throw e; }
      if (!isBad) rmSync(taken, { force: true });
    } catch { /* another session took it, or it is held: the next start tries again */ }
  }
  return qs;
}

/** One hook event. Returns the text for the model, '' for none. `text`: the prompt, or at Stop the last answer. `typed`: the prompts the user typed. */
export function run(event: string, text: string, key: string, now: number, dir = DIR, isAlive: (key: string) => boolean = () => true, typed: Typed[] = [], home = homedir()): string {
  const file = join(dir, key + '.json'); const out: string[] = [];
  let qs: Q[] = []; const raw = existsSync(file) ? readFileSync(file, 'utf8') : '';
  try { if (raw) qs = parse(raw); } catch {
    if (event === 'Stop') return ''; // its output does not reach the model: the next prompt says it
    const bad = join(dir, `bad-${key}-${now}.json`);
    renameSync(file, bad);
    out.push(`The questions file was damaged and is kept as ${bad}. Tell the user, and write its open questions again (that file, and "## Open questions" in handoff-live.md, have them).`);
  }
  if (event === 'SessionStart') {
    if (qs.length && qs.every((q) => q.state === 'answered' && (q.by === 'user' || q.reported))) { qs = []; rmSync(file, { force: true }); } // all done: numbers start at 1 again
    qs = adopt(dir, key, qs, isAlive);
  }
  qs = number(qs, now);
  if (event === 'Stop') {
    const said = bare(text); const isList = /^\W*\d+[.):]\s/m.test(text); // another numbered list: "1a" is about that one
    for (const q of qs) if (q.state === 'open') q.shown = said.includes(bare(block(q))) ? now : isList ? 0 : q.shown;
  }
  if (event === 'UserPromptSubmit') {
    const shown = Math.max(0, ...qs.map((q) => q.shown || 0));
    const first = typed.find((t) => t.at > shown); // only the first prompt he typed since the batch
    if (isAnswer(text) && shown && first?.text.trim() === text.trim()) {
      out.push(`Answers of the user to the open questions, recorded in the questions file:\n${answer(text, qs).join('\n')}\nAct on them. If he meant something else, set that question to open again.`);
      qs = number(qs, now);
    } else if (isAnswer(text) && qs.some((q) => q.state === 'open')) out.push('This prompt looks like an answer, but it is not proven that the user typed it as his reply to the batch of open questions. Nothing is recorded; they stay open. Do not act on it as an answer to them unless he clearly means them; then record it with his words.');
    if (first) for (const q of qs) q.shown = 0;
  }
  const open = qs.filter((q) => q.state === 'open');
  const old = open.filter((q) => now - Date.parse(q.askedAt) > AGE);
  if (event === 'SessionStart') {
    out.unshift(`Questions file of this terminal: ${file} (format and rules: handoff skill, "Open questions"). Other files in that folder belong to other terminals.`);
    if (open.length) out.push(`Open questions. Put them once, as this one numbered batch, word for word, at the end of your first answer. An answer looks like "1a 2b"; what is not answered stays open. A suggestion is no answer.\n${open.map((q) => { const r = q.suggested && ruleLine(q.rule, resolve(dir, '..', '..'), home); return block(q) + (r ? `\n   Suggested: ${q.suggested} (${q.rule}: "${r.slice(0, 300)}")` : ''); }).join('\n')}`);
    for (const q of open) q.shown = 0;
  }
  const aged = event === 'Stop' ? [] : event === 'SessionStart' ? old : old.filter((q) => !q.aged);
  if (aged.length) out.push(`Open for over 6 h: ${aged.map((q) => q.id).join(', ')}. If a rule the user already set speaks to it, you may add "suggested": "..." and "rule": "<file>.md:<line>" (CLAUDE.md, AGENTS.md); the next batch shows it. Only the user answers: it stays open.`);
  for (const q of aged) q.aged = true;
  const told = event === 'Stop' ? [] : qs.filter((q) => q.state === 'answered' && q.by === 'model' && !q.reported);
  if (told.length) out.push(`Show the user in this answer what was recorded by the model, not by code, so that he can correct it:\n${told.map((q) => `${q.id}. ${flat(q.text)}\n   ${q.answer} (recorded by the model from his words: "${flat(q.words ?? '')}")`).join('\n')}`);
  for (const q of told) q.reported = true;
  if (qs.length && JSON.stringify(qs, null, 1) + '\n' !== raw) write(file, qs);
  return out.join('\n');
}

function selfCheck() {
  const d = mkdtempSync(join(tmpdir(), 'questions-')); const dir = join(d, '.claude', 'questions'); const home = join(d, 'home');
  const T = Date.parse('2026-12-29T00:00:00Z'); const H = 3600e3; const A = '11-1'; const B = '22-2';
  const f = (k: string) => join(dir, k + '.json'); const get = (k: string): Q[] => JSON.parse(readFileSync(f(k), 'utf8'));
  const put = (k: string, x: unknown) => { mkdirSync(dir, { recursive: true }); writeFileSync(f(k), typeof x === 'string' ? x : JSON.stringify(x)); };
  const q = (text: string, options = ['red', 'blue']) => ({ text, options, state: 'open' });
  const go = (event: string, k = A, now = T, prompt = '', live: string[] = [A, B]) => run(event, prompt, k, now, dir, (x) => live.includes(x), typed, home);
  let typed: Typed[] = []; let t = T;
  /** The batch stands in an answer; then the user types this. */
  const show = (k = A) => go('Stop', k, ++t, go('SessionStart', k, t).replaceAll('\n   ', '\n   - ').replace(/^(\d+\.)/gm, '**$1**'));
  const type = (text: string) => { typed.push({ at: ++t, text }); return go('UserPromptSubmit', A, t, text); };
  const reply = (text: string) => { show(); return type(text); };
  const states = (k = A) => get(k).map((x) => x.state).join();
  const fresh = () => rmSync(dir, { recursive: true, force: true });
  try {
    // numbers and times come from the hook; a batch after the clear; a partial answer leaves the rest open
    assert.equal(go('Stop'), ''); assert.ok(!existsSync(dir), 'no question: no file');
    put(A, [q('Colour?', ['a) red', 'b) blue']), q('Size?', ['small', 'big']), q('Go?', ['yes', 'no'])]); go('Stop');
    assert.deepEqual(get(A).map((x) => [x.id, x.askedAt, x.options[0]]), [[1, '2026-12-29T00:00:00.000Z', 'red'], [2, '2026-12-29T00:00:00.000Z', 'small'], [3, '2026-12-29T00:00:00.000Z', 'yes']]);
    assert.match(go('UserPromptSubmit', A, T, '1a'), /not proven/, 'not shown yet: "1a" is about something else'); assert.equal(states(), 'open,open,open');
    const batch = go('SessionStart'); assert.match(batch, /\n1\. Colour\?\n {3}a\) red\n {3}b\) blue\n2\. Size\?\n {3}a\) small\n {3}b\) big\n3\. Go\?/); assert.equal(batch.split('Colour?').length, 2);
    assert.match(type('1b 3 yes'), /not proven/, 'the batch did not stand in an answer yet'); assert.equal(states(), 'open,open,open');
    assert.match(reply('1b 3 yes'), /1: b\) blue \(Colour\?\)\n3: a\) yes \(Go\?\)/); assert.equal(states(), 'answered,open,answered'); assert.equal(get(A)[0]!.by, 'user');
    assert.match(go('SessionStart'), /first answer[^\n]*\n2\. Size\?/, 'the rest is asked again under the same number'); assert.doesNotMatch(go('SessionStart'), /Colour/);
    assert.match(reply('1a'), /1: closed already/); assert.equal(get(A)[0]!.answer, 'b) blue');
    for (const [p, re] of [['2c', /fits no single option/], ['2a 2b', /twice/], ['2 yes', /fits no single option/], ['9a', /no such question/]] as const) { assert.match(reply(p), re, p); assert.equal(get(A)[1]!.state, 'open', p); }
    for (const p of ['2a please', 'do 2a', '2 apples', '2ab', '2', '']) { assert.equal(reply(p), '', p); assert.equal(get(A)[1]!.state, 'open', p); }
    // not his own typed reply to this batch: scheduled or resent text (no journal line), a second prompt, a queued one, another numbered list in between
    // mutant: ["any prompt counts as typed", "shown && first?.text.trim() === text.trim()", "shown"]
    show(); assert.match(go('UserPromptSubmit', A, ++t, '2a'), /not proven that the user typed it/); assert.equal(get(A)[1]!.state, 'open');
    show(); type('hello'); assert.match(type('2a'), /not proven/, 'not the first prompt after the batch'); assert.equal(get(A)[1]!.state, 'open');
    typed.push({ at: ++t, text: '2a' }); show(); assert.match(go('UserPromptSubmit', A, ++t, '2a'), /not proven/, 'typed before the batch stood there');
    // mutant: ["another list keeps the batch", "isList ? 0 : q.shown", "q.shown"]
    show(); go('Stop', A, ++t, 'Which one?\n1. this\n2. that'); assert.match(type('2a'), /not proven/, 'about another list'); assert.equal(get(A)[1]!.state, 'open');
    show(); go('Stop', A, ++t, 'An agent is done.'); go('UserPromptSubmit', A, ++t, '<task-notification>');
    assert.match(type(' 2) A. '), /2: a\) small/, 'a report in between is no reply'); assert.equal(states(), 'answered,answered,answered'); go('SessionStart'); assert.ok(!existsSync(f(A)), 'all closed: numbers start again');

    // two terminals: a live one keeps its file, a closed one hands over once
    put(A, [q('Mine?')]); put(B, [q('Theirs?')]); go('Stop'); go('Stop', B);
    assert.doesNotMatch(go('SessionStart'), /Theirs/); assert.equal(get(B).length, 1);
    const both = go('SessionStart', A, T, '', [A]); assert.match(both, /\n1\. Mine\?/); assert.match(both, /\n2\. \(from another terminal, now closed\) Theirs\?/); assert.ok(!existsSync(f(B)));
    assert.doesNotMatch(go('SessionStart', '33-3', T, '', [A]), /Theirs/, 'only one session gets them'); assert.deepEqual(readdirSync(dir), [A + '.json']);
    put(B, '{cut'); assert.match(go('SessionStart', A, T, '', [A]), /closed terminal is damaged/); assert.equal(readdirSync(dir).filter((x) => x.endsWith('.taken')).length, 1);

    // damaged file: kept and said
    fresh(); put(A, '[{"text": "Col'); assert.equal(go('Stop'), ''); assert.ok(existsSync(f(A)));
    assert.match(go('UserPromptSubmit', A, T, 'hi'), /damaged and is kept as .*bad-11-1-/); assert.equal(readFileSync(join(dir, `bad-${A}-${T}.json`), 'utf8'), '[{"text": "Col');

    // 6 h: told once per question on a prompt
    fresh(); put(A, [q('Colour?')]); go('Stop'); assert.equal(go('UserPromptSubmit', A, T + 5 * H, 'x'), '');
    assert.match(go('UserPromptSubmit', A, T + 7 * H, 'x'), /over 6 h: 1\./); assert.equal(go('UserPromptSubmit', A, T + 7 * H, 'x'), '');

    // a suggestion: committed rule lines only; shown with the line, closes nothing
    const git = (...a: string[]) => execFileSync('git', ['-C', d, '-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'commit.gpgsign=false', '-c', 'core.hooksPath=none', ...a], { stdio: 'ignore', windowsHide: true });
    mkdirSync(join(d, 'memory')); writeFileSync(join(d, 'memory', 'inbox.md'), 'Red.\n'); writeFileSync(join(d, 'CLAUDE.md'), '# Rules\nRed is the colour.\n\n'); writeFileSync(join(d, 'notes.md'), 'x\n');
    git('init', '-q'); git('add', 'CLAUDE.md', 'notes.md', 'memory'); git('commit', '-qm', 'x'); writeFileSync(join(d, 'CLAUDE.md'), '# Rules\nRed is the colour.\n\nBlue is better.\n');
    const o: Q = { id: 1, askedAt: new Date(T).toISOString(), text: 'Colour?', options: ['red', 'blue'], state: 'open', shown: 0 };
    const log = join(d, 'session.jsonl');
    const said = (text: string, more: object = {}) => JSON.stringify({ type: 'user', origin: { kind: 'human' }, promptSource: 'typed', sentAtMs: T + H, message: { content: text }, ...more }) + '\n';
    const c = (next: unknown, hours = 7, old: unknown = [o]) => check(old === null ? null : JSON.stringify(old), typeof next === 'string' ? next : JSON.stringify(next), T + hours * H, d, log, home);
    const idea = (rule?: string) => ({ ...o, suggested: 'a) red', rule });
    assert.equal(c([idea('CLAUDE.md:2')]), ''); assert.match(c([idea('CLAUDE.md:2')], 5), /less than 6 h/);
    // mutant: ["a suggestion needs no rule", "if (!ruleLine(q.rule, root, home))", "if (false)"]
    for (const r of [undefined, 'CLAUDE.md', 'CLAUDE.md:1', 'CLAUDE.md:3', 'CLAUDE.md:4', 'CLAUDE.md:99', 'notes.md:1', 'AGENTS.md:1', '~/.claude/CLAUDE.md:1', 'memory/inbox.md:1', '../CLAUDE.md:2']) assert.match(c([idea(r)]), /"rule" must be/, String(r));
    put(A, [{ ...idea('CLAUDE.md:2') }]); assert.match(go('SessionStart'), /b\) blue\n {3}Suggested: a\) red \(CLAUDE\.md:2: "Red is the colour\."\)/); assert.equal(states(), 'open');
    for (const text of ['Delete the worktrees?', 'Post the PR reply?', 'Switch the fix on?']) { const x = { ...o, text }; assert.match(c([{ ...x, state: 'answered', answer: 'yes', rule: 'CLAUDE.md:2' }], 7, [x]), /exact words/, text); assert.match(c([{ ...x, state: 'rule-answered', answer: 'yes', rule: 'CLAUDE.md:2' }], 7, [x]), /state must be/, text); }

    // the model records an answer: his exact words, typed after the question
    const mine = (words?: string, more: object = {}) => ({ ...o, state: 'answered', answer: 'b) blue', by: 'model', words, ...more });
    assert.match(c([mine('take blue')]), /do not stand in a prompt/, 'no transcript');
    writeFileSync(log, said('Hi,  take blue\nfor the colour') + said([{ type: 'text', text: 'and big' }] as any, { promptSource: 'queued' }) + said('early words', { sentAtMs: T - 1 })
      + said('scheduled words', { origin: undefined, promptSource: 'system' }) + said('resent words', { origin: { kind: 'plugin', name: 'auto-clear', asUser: true }, promptSource: 'system' })
      + said('proposed words', { promptSource: 'suggestion_accepted' }) + said('peer words', { origin: { kind: 'peer' } }) + said('see <pasted_content id="1">\npasted words\n</pasted_content id="1">') + '{cut "human"\n');
    assert.equal(c([mine('take blue for the')]), ''); assert.equal(c([mine('and big')]), '');
    // mutant: ["any prompt has his words", "j.origin?.kind !== 'human' || !['typed', 'queued'].includes(j.promptSource) || ", ""]
    for (const w of ['take red', 'ake blue', 'early words', 'scheduled words', 'resent words', 'proposed words', 'peer words', 'pasted words']) assert.match(c([mine(w)]), /do not stand in a prompt/, w);
    for (const x of [mine(undefined), mine(' '), mine('take blue', { by: 'user' }), mine('take blue', { by: undefined }), mine('take blue', { answer: undefined })]) assert.match(c([x]), /exact words/);
    // once answered it is fixed; open again is allowed, and then needs later words
    // mutant: ["a recorded answer can change", "if (o.state !== 'open') return", "if (false) return"]
    const done = { ...mine('take blue'), closedAt: new Date(T + 2 * H).toISOString() }; const again = { ...o, closedAt: done.closedAt };
    for (const x of [{ answer: 'a) red' }, { words: 'and big' }, { by: 'user' }]) assert.match(c([{ ...done, ...x }], 7, [done]), /its answer is fixed/);
    assert.equal(c([again], 7, [done]), ''); assert.match(c([{ ...again, answer: 'a) red' }], 7, [done]), /open question has no answer/); assert.match(c([o], 7, [done]), /only state/); assert.match(c([o], 7, [mine('take blue')]), /answered in this turn/);
    assert.match(c([{ ...done, answer: 'a) red' }], 7, [again]), /do not stand in a prompt/); writeFileSync(log, said('no, red', { sentAtMs: T + 3 * H })); assert.equal(c([{ ...done, answer: 'a) red', words: 'no, red' }], 7, [again]), '');
    // and it is shown once as recorded by the model
    put(A, [mine('take blue')]); go('Stop'); assert.ok(get(A)[0]!.closedAt); assert.match(go('UserPromptSubmit', A, T, 'x'), /b\) blue \(recorded by the model from his words: "take blue"\)/); assert.equal(go('UserPromptSubmit', A, T, 'x'), '');

    // the rest of what the model may write
    assert.equal(c([q('New?')], 0, null), ''); assert.equal(c([o, q('New?')]), ''); assert.equal(c([q('New?'), q('Two?')], 0, [q('New?')]), '', 'two writes in one turn');
    assert.match(c([]), /missing/); assert.match(c([q('Two?')], 0, [q('New?')]), /missing/); assert.match(c([{ ...o, text: 'Color?' }]), /only state/); assert.match(c([{ ...o, askedAt: new Date(0).toISOString() }]), /only state/); assert.match(c([{ ...o, shown: 5 }]), /only state/);
    assert.match(c([o, { ...q('New?'), askedAt: 'x' }]), /not askedAt/); assert.match(c([o, { ...q('New?'), state: 'answered', answer: 'x' }]), /new question/);
    assert.match(c('[{'), /not valid/); assert.match(c([o], 7, 'x'), /damaged/);

    // the guard: own file with Write, nothing else
    const g = (tool_name: string, file_path: string, more: object = {}, content = JSON.stringify([q('New?')])) => guard({ tool_name, cwd: d, tool_input: { file_path, content }, ...more }, T, dir, () => ({ key: A }), home);
    fresh(); assert.equal(g('Write', f(A)), ''); assert.equal(g('Write', '.claude/questions/11-1.json'), ''); assert.equal(g('Read', f(A)), null);
    assert.match(g('Edit', f(A))!, /Write only/); assert.match(g('Write', f(A), {}, 'x')!, /not valid/);
    for (const t of ['Write', 'Read', 'Edit']) { assert.match(g(t, f(B))!, /another terminal/); assert.match(g(t, f(A), { agent_id: 'x' })!, /only the main session/); }
    assert.match(guard({ tool_name: 'Grep', cwd: d, tool_input: { path: dir } }, T, dir, () => ({ key: A }))!, /another terminal/);
    assert.match(guard({ tool_name: 'Write', cwd: d, tool_input: { file_path: f(A) } }, T, dir, () => null)!, /only the main session/, 'a session of another checkout');
    mkdirSync(dir, { recursive: true }); symlinkSync(dir, join(d, 'link'), 'junction'); assert.match(g('Edit', join(d, 'link', A + '.json'))!, /Write only/, 'a link'); assert.match(g('Write', join(d, 'link', 'new.json'))!, /another terminal/);
    if (process.platform === 'win32') for (const p of [`.claude/questions./${B}.json`, `.claude/questions /${B}.json`, `.claude/questions/${B}.json.`, `.CLAUDE/Questions/${B}.json::$DATA`]) assert.match(g('Write', p)!, /another terminal/, p);
    assert.match(g('Write', join(dir, 'typed-s1.json'))!, /another terminal/, 'the journal of typed prompts');
    for (const p of ['.claude/settings.json', '.claude/questions/../settings.json', '.claude/hooks/questions.ts', '.claude/questions.json']) assert.equal(g('Write', p), null, p);
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('questions self-check ok');
}

// Hook-only entry: importing this file must not read stdin.
if (process.argv[1] && basename(process.argv[1]) === 'questions.ts') {
  if (process.argv.includes('--self-check')) selfCheck();
  else try {
    const inp = JSON.parse(readFileSync(0, 'utf8')); const me = identify(inp, process.env);
    let typed: Typed[] = []; try { typed = JSON.parse(readFileSync(join(DIR, `typed-${inp.session_id}.json`), 'utf8')); } catch { /* no mod: nothing is proven to be typed */ }
    const text = me && run(String(inp.hook_event_name), String(inp.prompt ?? inp.last_assistant_message ?? ''), me.key, Date.now(), DIR, (k) => alive(k, me.sessions), typed); // selftest-slow-ok: the hook entry, no check
    if (text) process.stdout.write(text + '\n');
  } catch (e) { process.stderr.write(`questions: ${(e as Error).message}\n`); } // never blocks
}
