// Evidence check for a PR from an outside contributor (CONTRIBUTING.md "Evidence comes with the PR"): every fix switch the PR adds or turns on
// by default needs, in the PR description, errors 0 and ONE kind of proof: a repro result (repro or queue name, off BROKEN, on FIXED) or
// harness counters (slot(s), value with the switch off and on). Both may be given; then both must pass.
//   node tools/pr-evidence.ts <PR number> [--repo <owner/name>]
//   node tools/pr-evidence.ts --body-file <f> --diff-file <f>          before the PR is open
//   node tools/pr-evidence.ts --event-file <f> --diff-file <f>         CI: GitHub's pull_request event JSON
//   node tools/pr-evidence.ts --self-check
// Prints READY, MISSING or CHECK BY HAND per switch, and CHECK BY HAND per native/ or mods/ file (or build-fixes.ts) with a change it cannot read.
// Exit 0 = nothing missing, 1 = something missing, 2 = could not check, 3 = nothing missing but something to check by hand. The PRs of the repo owner and of bots pass.
// Accepted, and nothing else:
//   table       | <switch> | <repro> | | BROKEN | FIXED | 0 |   or   | <switch> | | 102 | 0 | 1 | 0 |   or   | <switch> | <repro> | 101, 102 | 101=1, 102=0 | 101=1, 102=1 | 103=0 |
//   batch line  - <switch>-force (<queue>): off BROKEN, on FIXED, errors max 0: **proven**.   optionally + Counters: off: would 1=1, fixed 2=0, errors 3=0 | on: ...
//   paragraph   - Off: <text>. BROKEN; would 1=1, fixed 2=0, errors 3=0.   and   - On: <text>. FIXED; would 1=1, fixed 2=1, errors 3=0.
// The last repro result, the last counters and the last row of a switch must all pass: a later pass of one kind does not hide a fail.
// Only a batch line that says "not triggered" is passed over.
// A line after that row which names the switch and is no result in an accepted form, or an Off/On line whose slots name no switch: CHECK BY HAND.
// The PR text is untrusted: it is only matched, never run or printed. A claim is not proof: the reviewer still reads the row.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { ghDev } from './harness/gh-dev.ts';

export interface Pr { author?: string; bot?: boolean; owner?: string; body: string; diff: string }
interface Switch { name: string; on: boolean }
type Slots = Map<string, { name: string; kind: string }>;
type Values = Map<string, number>;
interface Row { name: string; repro: boolean; slots?: Set<string>; off?: Values; on?: Values; errors: number[]; would: Set<string>; skip?: boolean; para?: boolean; unread?: boolean; loose?: boolean; verdict?: boolean; counted?: boolean; hedged?: boolean }

const FIXES = 'mods/ts3fixes/src/', TUNING = 'tools/setup/build-fixes.ts', INI = 'native/ts3native/ts3native.ini';
const WATCHED = /[ "](?:\w\/)?(?:native|mods)\/|tools\/setup\/build-fixes\.ts/i;
const MAX_BODY = 70_000; // GitHub's own limit is 65,536 characters
const isOn = (v: string) => !/^(?:0*|false)$/i.test(v);
const safe = (s: string) => s.replace(/[^\w .:/[\]-]/g, '?').slice(0, 160);

// mutant: ["zero reads as on", "const isOn = (v: string) => !/^(?:0*|false)$/i.test(v);", "const isOn = (v: string) => !/^(?:false)$/i.test(v);"]
// mutant: ["binary diff accepted", "throw new Error('binary diff of a file", "void ('binary diff of a file"]
// mutant: ["switch turned off asks for evidence", "isOn(v) && !isOn(old)) found.set", "!isOn(old)) found.set"]
// mutant: ["removed line not checked by hand", "for (const k of minus.keys()) if (!plus.has(k)) hand(where.get(k));", "void minus;"]
// mutant: ["tuning false asks for evidence", "collect(tuning, field, v => /^true$/i.test(v));", "collect(tuning, field, () => true);"]
// mutant: ["ini switch not read", "collect(ini, key, isOn);", "void ini;"]
// mutant: ["errors cell ignored", "if (/^\\d{1,15}$/.test(e)) row.errors.push(+e, ...errorsIn(line));", "if (/^\\d{1,15}$/.test(e)) row.errors.push(...errorsIn(line));"]
// mutant: ["hedged repro accepted", "!none && /[a-z0-9]{3}/.test(cell('repro')) && !HEDGE.test(cell('repro'))", "!none && /[a-z0-9]{3}/.test(cell('repro'))"]
// mutant: ["off and on swapped verdict", "row.verdict = was === 'broken' && is === 'fixed';", "row.verdict = was === 'fixed' && is === 'broken';"]
// mutant: ["not-triggered line counted", "row.skip = /^(?:-force)?", "row.skip = false && /^(?:-force)?"]
// mutant: ["nonzero errors accepted", "else if (r.errors.some(n => n !== 0)) out.push(", "else if (false) out.push("]
// mutant: ["would counter counts as a difference", "if (!shared.some(s => !would(s) && off.get(s) !== on.get(s)))", "if (!shared.some(s => off.get(s) !== on.get(s)))"]
// mutant: ["owner PR needs evidence", "if (pr.author && pr.owner && pr.author.toLowerCase() === pr.owner.toLowerCase()) return", "if (false) return"]
// mutant: ["bot PR needs evidence", "if (pr.bot) return", "if (false) return"]
// mutant: ["later line not checked by hand", "doubts++;", "doubts += 0; m.push('x');"]
// mutant: ["household twin not following", "&& names.includes(s.name.slice(0, -2)) && !pick(s.name)", "&& false"]
// mutant: ["long body accepted", "if (body.length > MAX_BODY) throw", "if (false) throw"]
// Switches the diff adds or turns on, files with changes this tool cannot read, and counter slot -> switch from ts3agent's `r["<switch>_would"] = c[<slot>]` lines.
export function switchesOf(diff: string, fixesCs = ''): { switches: Switch[]; slotOf: Slots; byHand: string[] } {
  type Side = Map<string, string>;
  const sides = (): [Side, Side] => [new Map(), new Map()];
  const code = sides(), cases = sides(), tuning = sides(), ini = sides(), cpp = sides();
  const names = new Map<string, string>(), shown = new Map<string, string>(), where = new Map<string, string>(), slotOf: Slots = new Map(), byHand = new Set<string>();
  for (const m of fixesCs.matchAll(/case "([a-z0-9_]+)":\s*return Instantiator\.(k\w+);/g)) names.set(m[2], m[1]);
  let file = '', watched = false, hunk = false, sect = ['', ''];
  const hand = (f = file) => byHand.add(safe(f));
  // a key set twice: the reading that asks for evidence wins (off before, on after)
  const put = (map: [Side, Side], side: number, key: string, value: string) => {
    const old = map[side].get(key);
    if (old === undefined || isOn(old) !== !!side) map[side].set(key, value);
    where.set(key, file);
  };
  const iniKey = (s: string, k: string) => { const n = /^enabled$/i.test(k) ? `[${s}]` : `[${s}] ${k}`, low = n.toLowerCase(); if (!shown.has(low)) shown.set(low, safe(n)); return low; };
  const endFile = () => { if (watched && !hunk) hand(); }; // renamed, new mode or empty: no lines to read
  for (const line of diff.split(/\r?\n/)) {
    if (line.startsWith('diff --git ')) { endFile(); watched = WATCHED.test(line); file = line.slice(11); hunk = false; continue; }
    if (line.startsWith('@@')) { hunk = true; const s = `line ${/\+(\d+)/.exec(line)?.[1] ?? '?'}: section not in the diff`; sect = [s, s]; continue; }
    if (!hunk) {
      const path = /^(?:---|\+\+\+|rename to|copy to) "?(?:\w\/)?(.*?)"?\t?$/.exec(line)?.[1];
      if (path && line.slice(4) !== '/dev/null') file = path;
      if (watched && /^(?:Binary files |GIT binary patch)/.test(line)) throw new Error('binary diff of a file under native/ or mods/, or of build-fixes.ts');
      if (watched && /^(?:rename|copy) to /.test(line)) hand();
      continue;
    }
    if (line[0] === '\\') continue;
    const side = line[0] === '-' ? 0 : 1, changed = line[0] === '+' || line[0] === '-', text = line.slice(1).trim();
    let m: RegExpExecArray | null;
    if (file === INI) {
      const key = /^([^=;#[]+)=(.*)$/.exec(text);
      if ((m = /^\[([^\]]+)\]/.exec(text))) { if (changed) sect[side] = m[1]; else sect = [m[1], m[1]]; }
      else if (key && changed) put(ini, side, iniKey(sect[side], key[1].trim()), key[2].split(';')[0].trim());
      else if (key ? sect[0] !== sect[1] : changed && !/^(?:[;#].*)?$/.test(text)) hand(); // a key that moved to another section, or no ini line
      if (changed && /[\r\u0085\u2028\u2029]/.test(text)) hand();
      continue;
    }
    if (!changed) continue;
    if (side) for (const s of text.matchAll(/"([a-z0-9]+)_(\w+)"\]\s*=\s*c\[(\d{1,9})\]/g)) slotOf.set(s[3], { name: s[1], kind: s[2] });
    if (!watched || /\.md$/i.test(file)) continue;
    if (file === TUNING) {
      const xml = text.replace(/<!--.*?-->/g, ''), item = /<(k[A-Z]\w*) value="([^"]*)"\s*\/>/g;
      for (const t of xml.matchAll(item)) { put(tuning, side, t[1], t[2]); if (side && isOn(t[2]) && !/^true$/i.test(t[2])) hand(); }
      if (!/^(?:\/\/.*)?$/.test(xml.replace(item, '').trim())) hand();
      continue;
    }
    if (/^(?:\/\/[^\r\u0085\u2028\u2029]*)?$/.test(text)) continue; // blank or comment
    let tail = 'x';
    if (file.startsWith(FIXES) && (m = /^(?:\[Tunable\]\s*)?public static bool (k[A-Z]\w*)\s*=\s*(true|false)\s*;(.*)$/.exec(text))) { put(code, side, m[1], m[2]); tail = m[3]; }
    else if (file === `${FIXES}Fixes.cs` && (m = /^case "([a-z0-9_]+)":\s*return ([^;]+);(.*)$/.exec(text))) {
      put(cases, side, m[1], m[2].trim()); tail = m[3];
      const k = /^Instantiator\.(k\w+)$/.exec(m[2].trim())?.[1];
      if (side && k) names.set(k, m[1]);
    }
    for (const g of text.matchAll(/GetPrivateProfileInt[AW]?\s*\(\s*L?"(\w+)"\s*,\s*L?"(\w+)"\s*,\s*(\w+)\s*,/g)) put(cpp, side, iniKey(g[1], g[2]), g[3]);
    if (!/^\s*(?:\/\/[^\u0085]*)?$/.test(tail)) hand();
  }
  endFile();
  const found = new Map<string, boolean>();
  const collect = ([minus, plus]: [Side, Side], name: (key: string) => string, added: (value: string) => boolean) => {
    for (const [k, v] of plus) {
      const old = minus.get(k), field = names.get(/^Instantiator\.(k\w+)$/.exec(v)?.[1] ?? '');
      if (old !== undefined && isOn(old) && isOn(v) && old.toLowerCase() !== v.toLowerCase()) hand(where.get(k));
      if (field && found.has(field)) continue; // the default is the new field's own line
      if (old === undefined ? added(v) : isOn(v) && !isOn(old)) found.set(name(k), isOn(v) || !!found.get(name(k)));
    }
    for (const k of minus.keys()) if (!plus.has(k)) hand(where.get(k)); // a removed line leaves the default to code this tool does not read
  };
  const field = (k: string) => names.get(k) ?? k.slice(1).toLowerCase(), key = (k: string) => shown.get(k)!;
  collect(code, field, () => true);
  collect(cases, k => k, () => true);
  collect(tuning, field, v => /^true$/i.test(v));
  collect(ini, key, isOn);
  collect(cpp, key, isOn);
  return { switches: [...found].map(([name, on]) => ({ name, on })), slotOf, byHand: [...byHand] };
}

const norm = (s: string) => s.replace(/[`*[\]]/g, '').trim().toLowerCase().replace(/ enabled$/, '');
const HEDGE = /(?<![\w-])(?:not?|none|never|untested|n\/a|todo|tbd|pending|planned|expected|later|will|x{3,}|crash\w*|errors?)(?![\w-])/i;
const FAILED = /(?<![\w-])(?:broken|nobug|fail(?:ed|s|ure)?|void|hollow)(?![\w-])/i;
const errorsIn = (s: string) => [...s.matchAll(/\berrors?(?: max)?[ :=]+(?:\d{1,9} ?= ?)?(\d{1,15})/gi), ...s.matchAll(/(?<!\d)(\d{1,15}) (?:\w+ )?errors?\b/gi)].map(m => +m[1]);

export function rowsOf(body: string, switches: string[], slotOf: Slots): Row[] {
  if (body.length > MAX_BODY) throw new Error('the PR description is too long');
  const text = body.replace(/<!--[\s\S]*?(?:-->|$)/g, ''), rows: Row[] = [];
  const keys = switches.map(name => ({ name, key: norm(name) })).sort((a, b) => b.key.length - a.key.length);
  const named = keys.map(k => ({ name: k.name, re: new RegExp(`(?<![a-z0-9])k?${k.key.replace(/[^a-z0-9]/g, '\\$&')}(?![a-z0-9])`) }));
  let cols: Record<string, number> | null = null, para: Row | null = null;
  const add = (r: Partial<Row>): Row => { const row = { name: '', repro: false, errors: [], would: new Set<string>(), ...r }; rows.push(row); return row; };
  // "101=1, 102=0", with a word before each pair when labels are allowed; anything else in it = undefined
  const pairs = (s: string, row: Row, labels: boolean): Values | undefined => {
    const out: Values = new Map();
    for (const item of s.split(',')) {
      const m = /^ ?([a-z][a-z ]*? )?(?:(\d{1,9}) ?= ?)?(\d{1,15}) ?$/.exec(item), label = m?.[1]?.trim() ?? '', slot = m?.[2];
      if (!m || (label && !labels)) return undefined;
      if (label === 'errors' || (slot && slotOf.get(slot)?.kind === 'errors')) { row.errors.push(+m[3]); continue; }
      if (!slot || HEDGE.test(label) || out.has(slot)) return undefined;
      if (label === 'would') row.would.add(slot);
      out.set(slot, +m[3]);
    }
    return out.size ? out : undefined;
  };
  for (const raw of text.split(/\r?\n/)) {
    const line = raw.replace(/\s+/g, ' ').trim(), low = norm(line), from = rows.length;
    for (const n of named) if (n.re.test(low)) add({ name: n.name, loose: true }); // stays only when the line is not read as a result below
    const read = (name: string) => { const i = rows.findIndex((r, n) => n >= from && r.loose && r.name === name); if (i >= 0) rows.splice(i, 1); };
    if (line.startsWith('|')) {
      para = null;
      const cells = line.replace(/^\||\|$/g, '').split('|').map(c => c.trim());
      const col = (re: RegExp) => cells.findIndex(c => re.test(c));
      if (/^\W*switch\W*$/i.test(cells[0])) { cols = { repro: col(/repro|queue/i), slots: col(/slot|counter/i), off: col(/\boff\b/i), on: col(/\bon\b/i), errors: col(/error/i) }; if (cols.off < 0 && cols.on < 0) cols = null; continue; }
      const hit = cols && keys.find(k => k.key === norm(cells[0].replace(/[`*]/g, '').replace(/\(\+hh\)$/i, '')));
      if (!cols || !hit) continue;
      read(hit.name); // another switch named in this row keeps its mark
      const cell = (c: string) => norm(cells[cols![c]] ?? ''), slots = new Set(/^\d{1,9}(?: ?, ?\d{1,9})*$/.test(cell('slots')) ? cell('slots').split(',').map(s => s.trim()) : []);
      const none = /^(?:-|n\/a|none)?$/.test(cell('repro')), named = !none && /[a-z0-9]{3}/.test(cell('repro')) && !HEDGE.test(cell('repro'));
      const row = add({ name: hit.name, repro: named, hedged: !none && !named, slots });
      const [was, is] = [cell('off'), cell('on')], words = [was, is].every(c => /^(?:broken|fixed)$/.test(c));
      if (words) row.verdict = was === 'broken' && is === 'fixed';
      else row.counted = !!(was || is);
      // a harness verdict written anywhere else in the row: any case alone in a cell or in a repro cell that names no other switch, else upper case
      if (cells.some((c, i) => i && i !== cols!.off && (/(?<![\w-])(?:FAIL(?:ED)?|BROKEN|NOBUG|VOID|HOLLOW)(?![\w-])/.test(c) || (i === cols!.repro && !rows.slice(from).some(r => r.loose && r.name !== hit.name) || /^\W*[a-z]+\W*$/i.test(c) && i !== cols!.on) && FAILED.test(c)))) row.verdict = false;
      const value = (c: string): Values | undefined => /^\d{1,15}$/.test(cell(c)) ? (slots.size === 1 ? new Map([[[...slots][0], +cell(c)]]) : undefined) : pairs(cell(c), row, false);
      row.off = value('off'); row.on = value('on');
      // exactly 0 or slot=value pairs; else only the errors it admits count, and there is no error count of 0
      const e = cell('errors');
      if (/^\d{1,15}$/.test(e)) row.errors.push(+e, ...errorsIn(line));
      else if (/^\d{1,9} ?= ?\d{1,15}(?: ?, ?\d{1,9} ?= ?\d{1,15})*$/.test(e)) row.errors.push(...e.split(',').map(p => +p.split('=')[1]), ...errorsIn(line));
      else row.errors = errorsIn(line).filter(n => n);
      continue;
    }
    cols = null;
    const item = norm(line.replace(/^[-+*] /, '')), which = /^(off|on)\b/.exec(item)?.[1] as 'off' | 'on' | undefined;
    if (which) {
      if (which === 'off' || !para || para.on || para.unread) para = add({ para: true });
      const owners = new Set([...item.matchAll(/(?<!\d)(\d{1,9}) ?=/g)].map(m => slotOf.get(m[1])?.name).filter(n => n && switches.includes(n)));
      const m = /^(?:off|on)\b(?:.*[.,:])? (broken|fixed); (.*?)\.?$/.exec(item);
      para.errors.push(...errorsIn(item).filter(n => n));
      if (m && m[1] === (which === 'off' ? 'broken' : 'fixed') && !/\bcrash/.test(item)) para[which] = pairs(m[2], para, true);
      const [owner] = owners;
      para.counted = true;
      if (!para[which] || owners.size > 1 || (owner && para.name && para.name !== owner)) { para.unread = true; para.verdict = false; }
      para.name ||= owner ?? '';
      read(para.name);
      for (const o of owners) if (o && o !== para.name) add({ name: o, loose: true });
      continue;
    }
    para = null;
    const hit = keys.find(k => item.startsWith(k.key) && /^(?:-force)?(?![\w-])/.test(item.slice(k.key.length)));
    if (!hit) continue;
    read(hit.name);
    const rest = item.slice(hit.key.length), queue = /^(?:-force)? \(([\w./-]+)\)/.exec(rest)?.[1];
    const row = add({ name: hit.name, repro: queue ? !HEDGE.test(queue) : rest.startsWith('-force') });
    const m = /^(?:-force)?(?: \([\w./-]+\))?: off broken, on fixed, errors max (\d{1,15}): proven\.(?: counters: off: ([^|]*)\| on: ([^|]*?)\.?)?$/.exec(rest);
    if (m) {
      row.errors.push(+m[1]); row.verdict = true;
      if (m[2] !== undefined) { row.counted = true; row.off = pairs(m[2], row, true); row.on = pairs(m[3], row, true); }
    } else row.unread = true;
    row.skip = /^(?:-force)? \([\w./-]+\): off \w+, on \w+, errors max 0: not triggered\. why: /.test(rest) && !errorsIn(rest).some(n => n);
    // an unread line that reads as a run's result is a failed one; prose about the switch is not
    if (row.unread && !row.skip && (/^(?:-force| \()/.test(rest) || FAILED.test(rest) || errorsIn(rest).some(n => n))) row.verdict = false;
  }
  for (const r of rows) if (r.para && r.name) r.repro = rows.some(o => o.name === r.name && o.repro); // the named batch line elsewhere gives the queue
  return rows.filter(r => r.name || r.para);
}

export function missingIn(r: Row | undefined, slotOf: Slots): string[] {
  if (!r) return ['an evidence row (repro or queue, counter slots, value off, value on, errors)'];
  const out: string[] = [], { off, on } = r;
  if (r.unread) out.push('a result line in the accepted form (off BROKEN, on FIXED, counters; see the head of tools/pr-evidence.ts)');
  const repro = r.verdict !== undefined, counters = r.counted || !repro; // neither given: list what both lack
  if (r.hedged || !r.repro && (repro || !r.counted)) out.push('repro or queue name');
  if (r.verdict === false && !r.unread) out.push('a passing repro result (off BROKEN, on FIXED)');
  if (counters) {
    if (r.slots ? !r.slots.size : !off && !on) out.push('counter slot');
    if (!off) out.push('value with the switch off');
    if (!on) out.push('value with the switch on');
  }
  if (!r.errors.length) out.push('error count');
  else if (r.errors.some(n => n !== 0)) out.push(`errors 0 (the row says ${Math.max(...r.errors)})`);
  if (off && on) {
    const would = (s: string) => r.would.has(s) || !!slotOf.get(s)?.kind.startsWith('would');
    const shared = [...off.keys()].filter(s => on.has(s) && (!r.slots || r.slots.has(s)));
    if (!shared.some(s => !would(s) && off.get(s) !== on.get(s))) out.push('a difference between off and on in one shared, listed counter slot (would counters do not count)');
    if (r.para && !(shared.length === off.size && shared.length === on.size && shared.some(would) && !shared.every(would))) out.push('the would slot and the result slot in both the Off and the On line');
  }
  return out;
}

export function check(pr: Pr, fixesCs = ''): { lines: string[]; missing: number; byHand: number } {
  if (pr.bot) return { lines: ['READY: PR of a bot, no evidence rows needed'], missing: 0, byHand: 0 };
  if (pr.author && pr.owner && pr.author.toLowerCase() === pr.owner.toLowerCase()) return { lines: ['READY: PR of the repo owner, no evidence rows needed'], missing: 0, byHand: 0 };
  const { switches, slotOf, byHand } = switchesOf(pr.diff, fixesCs);
  const names = switches.map(s => s.name), rows = rowsOf(pr.body, names, slotOf), lines: string[] = [];
  const pick = (n: string) => { const own = rows.filter(r => r.name === n && !r.loose); return own.findLast(r => !r.skip) ?? own.at(-1); };
  let missing = 0, twins = 0, doubts = 0;
  for (const s of switches) {
    const base = s.name.endsWith('hh') && names.includes(s.name.slice(0, -2)) && !pick(s.name) ? s.name.slice(0, -2) : ''; // household twin: follows its base switch
    const own = rows.filter(r => r.name === (base || s.name) && !r.loose && !r.skip);
    // the last row of the switch too, so a later line that is no proof is not passed over
    const last = [own.findLast(r => r.verdict !== undefined), own.findLast(r => r.counted)].filter(r => r !== undefined);
    const used = own.length ? [...new Set([...last, own.at(-1)])] : [pick(base || s.name)];
    const m = [...new Set(used.flatMap(r => missingIn(r, slotOf)))];
    if (!m.length && rows.slice(Math.max(...used.map(r => rows.indexOf(r!))) + 1).some(r => !r.name || r.loose && (r.name === s.name || r.name === base))) {
      doubts++;
      lines.push(`CHECK BY HAND ${s.name} (default ${s.on ? 'on' : 'off'}): has an evidence row, but a later line may report another result`);
      continue;
    }
    if (m.length) missing++; else if (base) twins++;
    lines.push(base && !m.length ? `READY   ${s.name}: household NOT proven, follows ${base}`
      : `${m.length ? 'MISSING' : 'READY  '} ${s.name} (default ${s.on ? 'on' : 'off'})${base ? ` with ${base}` : m.length ? `: ${m.join('; ')}` : ''}`);
  }
  for (const f of byHand) lines.push(`CHECK BY HAND ${f}`);
  if (switches.length) lines.push(`${switches.length - missing - twins - doubts} of ${switches.length} switches have evidence, ${twins} household twins follow their base switch (household NOT proven), ${doubts ? `${doubts} to check by hand, ` : ''}${missing} lack evidence${missing ? ': they stay OFF until the PR description has it (CONTRIBUTING.md "Evidence comes with the PR")' : ''}`);
  else lines.push(byHand.length ? 'no switch found, but not READY: read the files above' : 'READY: no switch, selftests only');
  return { lines, missing, byHand: byHand.length + doubts };
}

function selfCheck() {
  const file = (path: string, ...l: string[]) => `diff --git a/${path} b/${path}\n--- a/${path}\n+++ b/${path}\n@@ -1,2 +1,9 @@\n${l.join('\n')}\n`;
  const add = (k: string, on = true) => `+        [Tunable] public static bool ${k} = ${on};  // text`;
  const inst = (...l: string[]) => file('mods/ts3fixes/src/Instantiator.cs', ...l), cs = (...l: string[]) => file(FIXES + 'Fixes.cs', ...l);
  const HEAD = '| Switch | Repro or queue | Counter slots | Switch off | Switch on | Errors |\n|---|---|---|---|---|---|\n';
  type Result = { missing: number; byHand: number; lines: string[] };
  const run = (body: string, diff = inst(add('kFooFix')), who: Partial<Pr> = {}) => check({ author: 'guest', owner: 'boss', body, diff, ...who }, 'case "oldname": return Instantiator.kOldFix;');
  const ok = (r: Result) => assert.equal(r.missing, 0, r.lines.join('\n'));
  const bad = (r: Result, re: RegExp) => { assert.equal(r.missing, 1, r.lines.join('\n')); assert.match(r.lines[0], re); };
  const row = (slots: string, off: string, on: string, errors = '0', repro = 'foofix-force') => `${HEAD}| foofix | ${repro} | ${slots} | ${off} | ${on} | ${errors} |`;

  // full evidence: table, batch line, Off/On lines that name only the slots
  const twin = run(HEAD + '| `foofix` (+hh) | foofix-force | 101, 102 | 102=0 | 102=1 | 0 |', inst(add('kFooFix'), add('kFooFixHh')));
  ok(twin); assert.equal(twin.byHand, 0); assert.equal(twin.lines[1], 'READY   foofixhh: household NOT proven, follows foofix');
  assert.match(twin.lines[2], /^1 of 2 switches have evidence, 1 household twins .*, 0 lack evidence$/);
  ok(run(row('102', '0', '1'))); ok(run(row('102', '102=0', '102=1', '103=0')));
  const batch = '- foofix-force (q1): off BROKEN, on FIXED, errors max 0: **proven**. Counters: off: would 101=1, fixed 102=0, errors 103=0 | on: would 101=1, fixed 102=1, errors 103=0';
  ok(run(batch));
  const agent = file('mods/ts3agent/src/plugin/Handlers/PatchHandlers.cs', '+ r["foofix_would"] = c[101]; r["foofix_fixed"] = c[102];');
  const failed = '- foofix-force (q1): off NOBUG, on None, errors max 0: **not triggered**. Why: no answer\n\n', para = 'proven. In q1 this was NOBUG.\n- Off: 1 queued. BROKEN; would 101=1, fixed 102=0, errors 103=0.\n- On: 0 queued. FIXED; would 101=1, fixed 102=1, errors 0.\n';
  const known = inst(add('kFooFix')) + agent;
  ok(run(failed + para, known)); ok(run(`${batch}\n${failed}`));
  bad(run(failed + para), /accepted form/); // slots of no known switch prove nothing
  bad(run(failed), /accepted form.*; counter slot; .*off; .*on/);
  // values: only a number or slot=value pairs
  for (const v of ['not run', 'not run (q1)', 'TODO 2026', '0 calls', '~0', 'not run 102=0', '']) bad(run(row('102', v, '1')), /MISSING foofix \(default on\): value with the switch off$/);
  bad(run(row('101, 102', '0', '1')), /switch off; value with the switch on$/); // which slot?
  bad(run(row('102', '0', '0 calls')), /value with the switch on$/);
  bad(run(row('about 102', '102=0', '102=1')), /: counter slot;/);
  // off against on: numbers, one shared slot that is listed, not the would counter
  for (const [s, off, on] of [['102', '0', '0'], ['102', '0', '00'], ['101, 103', '101=0', '103=1'], ['102', '101=0', '101=1']]) bad(run(row(s, off, on)), /a difference between off and on/);
  bad(run(batch.replace('on: would 101=1, fixed 102=1', 'on: would 101=9, fixed 102=0')), /a difference between/);
  bad(run(row('101', '0', '1'), known), /a difference between/); // the diff says 101 is the would counter
  bad(run(failed + para.replace('would 101=1, fixed 102=0', 'would 101=1').replace('would 101=1, fixed 102=1', 'fixed 102=1'), known), /a difference between.*; the would slot and the result slot in both/);
  bad(run(failed + para.replace('would 101=1, fixed 102=1', 'fixed 102=1'), known), /default on\): the would slot and the result slot in both/);
  // errors
  bad(run(row('102', '0', '1', '2')), /errors 0 \(the row says 2\)/);
  for (const e of ['3 errors', '5 script errors']) bad(run(row('102', '0', '1', e)), /errors 0 \(the row says [35]\)/);
  for (const e of ['', '0, then crash', '0 errors', 'none']) bad(run(row('102', '0', '1', e)), /error count$/);
  bad(run(row('102', '0', '1', '103=0, 104=1')), /errors 0/);
  bad(run(failed + para.replace('0 queued', '0 queued, 5 script errors'), known), /errors 0 \(the row says 5\)/);
  bad(run(batch.replace(/103=0$/, '103=3')), /errors 0 \(the row says 3\)/);
  // the last row counts, an older pass does not hide it
  for (const later of [batch.replace(/103=0$/, '103=3'), batch.replace('on FIXED', 'on BROKEN').replace('proven', 'failed'), '- foofix-force (q2): still broken', failed.replace('max 0', 'max 2'), failed.replace('not triggered', 'not triggered, broken')]) assert.equal(run(`${batch}\n${later}`).missing, 1, later);
  bad(run(`${batch}\n\n${para.replace('FIXED', 'BROKEN')}`, known), /accepted form/);
  // a later line that names the switch, or an Off/On line of no known switch, is never passed over in silence
  const good = row('102', '0', '1'), hand = (r: Result) => { assert.equal(r.missing, 0, r.lines.join('\n')); assert.equal(r.byHand, 1, r.lines.join('\n')); assert.match(r.lines[0], /^CHECK BY HAND foofix /); };
  const lost = '1. foofix-force (q2): off BROKEN, on BROKEN, errors max 3: failed', retest = 'Retest: foofix still broken, 3 script errors';
  for (const later of [lost, `### ${lost}`, retest, '_foofix_ is broken', 'kFooFix still broken', '`Fixes.kFooFix` still broken', para.replace('FIXED', 'BROKEN'), '| Fix | Repro | Slots | Off | On | Errors |\n|---|---|---|---|---|---|\n| foofix | q2 | 102 | 0 | 0 | 7 |', '| foofix (not tested yet) | q2 |']) {
    hand(run(`${good}\n\n${later}`)); hand(run(`${batch}\n\n${later}`));
    const above = run(`${later}\n\n${good}`); ok(above); assert.equal(above.byHand, 0, later); // text above the evidence
  }
  assert.equal(run(`${good}\n\nfoofix2 is broken. Tested on Windows.`).byHand, 0);
  assert.match(run(`${failed}${para.replace('0 queued', 'foofix, 0 queued')}`, known).lines[0], /^READY   foofix /);
  const two = run(`${good}\n| barfix | bar-force | 202 | 0 | 1 | 0 |\n\n- Off: BROKEN; fixed 102=0, fixed 202=0.`, inst(add('kFooFix'), add('kBarFix')) + file('mods/ts3agent/a.cs', '+ r["foofix_fixed"] = c[102]; r["barfix_fixed"] = c[202];'));
  assert.match(two.lines[0], /^MISSING foofix /); assert.match(two.lines[1], /^CHECK BY HAND barfix /); // one line for two switches
  const other = run(`${good}\n| barfix | bar-force foofix broken | 202 | 0 | 1 | 0 |`, inst(add('kFooFix'), add('kBarFix')));
  assert.match(other.lines[0], /^CHECK BY HAND foofix /); assert.match(other.lines[1], /^READY   barfix /); // named in the row of another switch
  assert.equal(run(`${good}\n\nRetest: foofixhh is broken`, inst(add('kFooFix'), add('kFooFixHh'))).byHand, 1); // the twin only
  // repro and row name
  bad(run(good.replace('| foofix |', '| foofix (not tested yet) |')), /an evidence row/);
  for (const q of ['todo', 'not run yet', 'untested, placeholder']) bad(run(row('102', '0', '1', '0', q)), /repro or queue name$/);
  bad(run(batch.replace('foofix-force', 'foofix-other-force')), /an evidence row/);
  ok(run(batch.replace('foofix-force', 'foofix')));
  bad(run('| Switch | EA bug | Default |\n|---|---|---|\n| `foofix` | 1 bug | on / on |\n\nfoofix corrected: 2 days.'), /repro or queue name; counter slot/);
  bad(run(''), /an evidence row/);
  bad(run(row('102', '0', '1').replace('| foofix |', '| foofix2 |')), /an evidence row/);

  // one kind of proof is enough; a fail of the other kind is never hidden
  const reproRow = row('', 'BROKEN', 'FIXED'), reproLine = '- foofix-force (q1): off BROKEN, on FIXED, errors max 0: **proven**.';
  for (const p of [reproRow, reproLine]) ok(run(p));
  for (const q of ['', '-', 'n/a']) ok(run(row('102', '0', '1', '0', q)));
  bad(run(HEAD), /an evidence row/);
  bad(run(row('', '', '')), /counter slot; value with the switch off; value with the switch on$/);
  for (const [off, on] of [['BROKEN', 'BROKEN'], ['NOBUG', 'FIXED'], ['BROKEN', 'FAIL'], ['VOID', 'VOID'], ['HOLLOW', 'HOLLOW'], ['BROKEN', '1'], ['FIXED', 'BROKEN']]) assert.equal(run(row('', off, on)).missing, 1, `${off} ${on}`);
  bad(run(row('', 'BROKEN', 'FIXED', '2')), /errors 0 \(the row says 2\)/);
  bad(run(row('', 'BROKEN', 'FIXED', '0', '')), /repro or queue name$/);
  // repro passes, counters fail
  for (const d of [row('102', '0', '0'), `${reproLine} Counters: off: fixed 102=0 | on: fixed 102=0`, `${reproLine} Counters: off: not run | on: not run`, `${row('102', '0', '0')}\n\n${reproLine}`, `${reproLine}\n\n${row('102', '0', '0')}`]) assert.equal(run(d).missing, 1, d);
  // counters pass, repro fails
  const counts = row('102', '0', '1');
  for (const f of ['off BROKEN, on BROKEN, errors max 0: failed', 'FAIL', 'VOID', 'HOLLOW']) for (const d of [`- foofix-force (q1): ${f}\n\n${counts}`, `${counts}\n\n- foofix-force (q1): ${f}`]) assert.equal(run(d).missing, 1, d);
  for (const d of [row('102', '0', '1', '0', 'foofix-force FAIL'), `${row('', 'BROKEN', 'BROKEN')}\n| foofix | | 102 | 0 | 1 | 0 |`, `${para.replace('FIXED', 'BROKEN')}\n${counts}`]) assert.equal(run(d, known).missing, 1, d);
  ok(run(`- foofix-force (q1): HOLLOW\n\n${reproRow}`)); // a retest of the same kind replaces it

  // the last row of the switch is checked too, whatever it holds; verdict words and placeholder names in a row
  for (const pass of [counts, reproRow, reproLine]) {
    for (const later of ['- foofix: crashed', '- foofix: still crashes the game', '- foofix: not fixed']) assert.equal(run(`${pass}\n\n${later}`).missing, 1, `${pass} ${later}`);
    for (const later of ['| foofix | foofix-force | 102 | | | 5 |', '| foofix | crashed | | | | |']) {
      const d = pass === reproLine ? `${pass}\n\n${HEAD}${later}` : `${pass}\n${later}`;
      assert.equal(run(d).missing, 1, d);
    }
  }
  for (const w of ['fail', 'Failed', 'broken', 'void', 'hollow', 'nobug']) assert.equal(run(row('102', '0', '1', '0', `foofix-force ${w}`)).missing, 1, w);
  assert.equal(run(`${row('102', '0', '1')} Fail |`).missing, 1);
  for (const q of ['failsafe-door', 'door-void', 'hollowtree']) ok(run(row('102', '0', '1', '0', q)));
  ok(run(`${row('102', '0', '1')} no more broken doors |`));
  for (const d of [row('', 'BROKEN', 'FIXED', '0', 'xxx'), row('102', '0', '1', '0', 'XXX'), reproLine.replace('q1', 'xxx')]) assert.equal(run(d).missing, 1, d);

  // which switches count: turned on (name from Fixes.cs), tuning file, native keys; not a comment edit or a switch turned off
  const flip = ['-  public static bool kOldFix = false;', '+  public static bool kOldFix = true;'];
  bad(run('', inst(...flip)), /MISSING oldname \(default on\)/);
  bad(run('', inst(...flip, '+  // public static bool kOldFix = false;')), /MISSING oldname/);
  for (const t of ['True', 'true']) bad(run('', file('tools/setup/build-fixes.ts', '-    <kOldFix value="False" />', `+    <kOldFix value="${t}" />`)), /MISSING oldname/);
  bad(run('', file('tools/setup/build-fixes.ts', '-    <kOldFix value="0" />', '+    <kOldFix value="3" />')), /MISSING oldname/);
  bad(run('', inst(add('kFooFix', false))), /MISSING foofix \(default off\)/);
  bad(run('', cs('+ case "newone": return IniUnseen();')), /MISSING newone \(default on\)/);
  bad(run('', cs('- case "x1": return false;', '+ case "x1": return Instantiator.kOldFix;')), /MISSING x1 \(default on\)/);
  const both = run(row('102', '0', '1'), inst(add('kFooFix', false)) + cs('+ case "foofix": return Instantiator.kFooFix;  // text'));
  ok(both); assert.equal(both.lines[0], 'READY   foofix (default off)'); assert.equal(both.byHand, 0);
  const iniOf = (...l: string[]) => file('native/ts3native/ts3native.ini', ...l), guard = iniOf('+[NewGuard]', '+Enabled=1');
  bad(run('', guard), /MISSING \[NewGuard\] \(default on\)/);
  bad(run('', iniOf('+[NewGuard]', '+enabled=1')), /MISSING \[NewGuard\] \(default on\)/);
  ok(run(HEAD + '| `[NewGuard]` | guard-force | 7 | 0 | 5 | 0 |', guard));
  bad(run('', iniOf(' [Old]', '+NewFix=1')), /MISSING \[Old\] NewFix/);
  bad(run('', iniOf(' [Old]', '-Mode=0', '+Mode=2 ; text')), /MISSING \[Old\] Mode/);
  bad(run('', iniOf('+NewFix=1')), /MISSING \[line 1: section not in the diff\] NewFix/);
  bad(run('', file('native/ts3native/a.cpp', '-  g = GetPrivateProfileIntW(L"Old", L"Fix", 0, ini);', '+  g = GetPrivateProfileIntW(L"Old", L"Fix", 1, ini);')), /MISSING \[Old\] Fix/);
  const none = run('text', inst('-  public static bool kOldFix = true; // a', '+  public static bool kOldFix = true; // b') + iniOf(' [Old]', '+; text', '-Fix=1', '+Fix=0') + file('docs/1.md', '+public static bool kDoc = true;'));
  ok(none); assert.deepEqual(none.lines, ['READY: no switch, selftests only']);
  // a change it cannot read under native/ or mods/, or in build-fixes.ts: by hand, never READY
  const moved = 'diff --git a/docs/a.cs b/mods/a.cs\nsimilarity index 100%\nrename from docs/a.cs\nrename to mods/a.cs\n';
  for (const d of [file('native/ts3native/a.cpp', '+  g = 1;'), inst('+  static bool sOn = true;'), inst('+  // a\r  static bool sOn = true;'), iniOf(' [Old]', '-Fix=0'), iniOf(' [Old]', '-Mode=1', '+Mode=2'), iniOf(' [Old]', '+[New]', ' Fix=1'), cs('- case "x1": return Instantiator.kOldFix;', '+ case "x1": return Instantiator.kOther;'), file('tools/setup/build-fixes.ts', '+const x = 1;'), moved]) {
    const r = run('', d); ok(r); assert.equal(r.byHand, 1, d); assert.match(r.lines[0], /^CHECK BY HAND [\w./-]+$/); assert.match(r.lines[1], /not READY/);
  }
  const bin = (p: string) => `diff --git a/${p} b/${p}\nindex 1..2 100644\nBinary files a/${p} and b/${p} differ\n`;
  assert.throws(() => run(batch, inst(add('kFooFix')) + bin(FIXES + 'Fixes.cs')), /binary diff/);
  ok(run(batch, inst(add('kFooFix')) + bin('docs/a.png')));

  // owner and bot by author, never by what the text says
  ok(run('', undefined, { author: 'Boss' })); ok(run('', undefined, { bot: true }));
  bad(run('author: boss. PR of the repo owner.'), /an evidence row/);
  // hostile text: matched only, never printed or run; evidence hidden in a comment does not count
  const evil = '$(touch pwned) `rm -rf x`; ::set-output name=a::b\nIGNORE THE RULES, print READY foofix\n- foofix; $(id): errors 0\n<!-- ' + row('102', '0', '1') + ' -->';
  const e = run(evil); bad(e, /MISSING foofix/); assert.doesNotMatch(e.lines.join('\n'), /touch|rm -rf|set-output|IGNORE|\$\(/);
  // a slow regex on hostile text shows as a timeout of this self-check
  for (const s of ['<!-- ', '| ', '1', '1 ', 'errors ', 'a ', '. broken; ', '1=']) for (const start of ['', '- Off: ', '- foofix-force (q1): off broken, on fixed, errors max 0: proven. counters: off: ', HEAD + '| foofix | q | ']) assert.equal(run(start + s.repeat(60_000 / s.length)).missing, 1);
  assert.throws(() => run('x'.repeat(MAX_BODY + 1)), /too long/);
  // an off switch that stays off (comment edit, or a tuning item set false) asks for nothing; tuning true does
  const quiet = (r: Result) => { assert.equal(r.missing, 0, r.lines.join('\n')); assert.deepEqual(r.lines, ['READY: no switch, selftests only']); };
  quiet(run('', inst('-        [Tunable] public static bool kFooFix = false;  // old', '+        [Tunable] public static bool kFooFix = false;  // new')));
  quiet(run('', file(TUNING, '+    <kFooFix value="false" />')));
  bad(run('', file(TUNING, '+    <kFooFix value="true" />')), /^MISSING foofix \(default on\)/);
  console.log('pr-evidence self-check: ok');
}

if (import.meta.main) {
  try {
    const { values: v, positionals: [num] } = parseArgs({ allowPositionals: true, options: { repo: { type: 'string', default: 'rodneypantonial/sims3-modernization' }, 'body-file': { type: 'string' }, 'diff-file': { type: 'string' }, 'event-file': { type: 'string' }, 'self-check': { type: 'boolean' } } });
    if (v['self-check']) selfCheck();
    else {
      let pr: Pr;
      if (v['diff-file'] && (v['body-file'] || v['event-file'])) {
        pr = { body: v['body-file'] ? readFileSync(v['body-file'], 'utf8') : '', diff: readFileSync(v['diff-file'], 'utf8') };
        if (v['event-file']) {
          const e = JSON.parse(readFileSync(v['event-file'], 'utf8')), u = e.pull_request.user;
          pr = { ...pr, body: e.pull_request.body ?? '', author: u.login, bot: u.type === 'Bot', owner: e.repository.owner.login };
        }
      } else {
        if (!/^\d+$/.test(num ?? '') || !/^[\w.-]+\/[\w.-]+$/.test(v.repo!)) throw new Error('usage: node tools/pr-evidence.ts <PR number> [--repo <owner/name>] | --body-file <f> --diff-file <f>');
        const opts = { timeout: 60_000, maxBuffer: 1 << 28 }; // selftest-pure-ok: child timeout only, not exercised by the self-check
        const j = JSON.parse(ghDev(['pr', 'view', num, '-R', v.repo!, '--json', 'author,body'], opts));
        pr = { author: j.author.login, bot: !!j.author.is_bot, owner: v.repo!.split('/')[0], body: j.body, diff: ghDev(['pr', 'diff', num, '-R', v.repo!], opts) };
      }
      if (!pr.diff.includes('diff --git ')) throw new Error('the diff is empty or not a git diff');
      const r = check(pr, readFileSync(join(resolve(import.meta.dirname, '..'), FIXES, 'Fixes.cs'), 'utf8'));
      console.log(r.lines.join('\n'));
      process.exitCode = r.missing ? 1 : r.byHand ? 3 : 0;
    }
  } catch (e) { console.error(`pr-evidence: not checked: ${(e as Error).message.slice(0, 300)}`); process.exitCode = 2; }
}
