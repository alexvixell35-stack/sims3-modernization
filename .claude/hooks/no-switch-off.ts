// Hook for Stop, SubagentStop and PreToolUse (AskUserQuestion, Agent, SendMessage) (Rodney 2026-12-20): a feature with an issue is triaged and
// fixed, never shipped OFF or proposed OFF, unless the feature itself is wrong (its purpose or design, not "unproven", "HOLLOW" or "risky").
// A recommendation, question or order to switch a feature off is blocked once, so the agent re-evaluates it.
// No AI in this hook: plain code only (regex and word rules), no model call, no prompt/agent type hook, no claude CLI. The only AI cost is the one
// re-evaluation turn of the blocked agent, so the block text stays under 60 words. Few false positives beat catching everything.
//   Passes: a line `WRONG FEATURE: <name>: <why, with evidence>` or `DECIDED BY RODNEY: <date>`; facts ("stays OFF"), test arms, tools, negations;
//           code blocks, "quoted text", > quotes and table rows are skipped.
//   Once:   a stop that this hook already blocked (stop_hook_active + our own log entry), or the same tool text again, passes and is logged.
//   Log:    probe-out/no-switch-off.jsonl (gitignored) in the checkout that holds this file: time, event, agent type, matched sentence, blocked/passed.
//   Registered in .claude/settings.json, resolved via the git common dir like orchestrator-guard.ts.
//   node .claude/hooks/no-switch-off.ts --self-check
// Fail open on any hook error, also when the log cannot be written (without it "once" cannot be kept).
import { strict as assert } from 'node:assert';
import { appendFileSync, existsSync, mkdirSync, readFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';

// "off" as a switch state: not on/off, off-lot, "hold off", "hand off" ...
const OFF = String.raw`(?<![\/-])(?<!\b(?:hold|holding|kick|hand|sign|back|cut|log|spin|day|take|branch|fall|drop|round|trade|pay|one|far)\s)\b(?:off|disabled)\b(?![\/-])(?!,?\s+(?:(?:and|then|or|back|switch|turn)\s+)*on\b)`;
const GAP = String.raw`(?:(?!\b(?:on|but)\b)[^;]){0,70}?`;
const VERB = String.raw`(?:switch(?:ing)?|turn(?:ing)?|flip(?:ping)?|ship(?:ping)?|leave|leaving|keep(?:ing)?|set(?:ting)?|releas(?:e|ing)|be\s+(?:switched|turned|shipped|left|kept|set))`;
// "drop/revert the ... fix|feature"; git objects ("drop the fix branch", "revert the commit of the fix") are not features
const DROP = String.raw`(?:(?:drop(?:ped|ping)?|revert(?:ed|ing)?)\s+(?:the|this|that)\s+(?:(?!(?:of|for|from|in|with|and)\b)[\w-]+\s+){0,2}(?:fix|feature)\b(?!-|\s+(?:branch|commit|worktree|stash|merge|file|row|line|label)\b)|(?:fix|feature)\s+(?:should\s+)?be\s+(?:dropped|reverted)\b)`;
const OFF_PHRASE = new RegExp(String.raw`\b(?:${VERB}\b${GAP}${OFF}|(?:be\s+disabled|disable|disabling)\b(?!-)|${DROP}|(?:set|setting|ship|shipping|use)\b${GAP}\b\w+\s*=\s*(?:false|0)\b)`, 'gi');
const BARE_OFF = new RegExp(String.raw`\brecommend(?:ed|ation)?(?:\s+is)?\s*:?\s+(?:it\s+)?${OFF}|${OFF}[^.;]{0,20}\(recommended\)`, 'gi');
const LABEL_OFF = new RegExp(OFF, 'gi');
// the writer's own recommendation; reports about others ("the agent suggested ...") do not count
const REC = /\brecommendation\b(?! (?:for each|per)\b)[^.:]{0,40}:|\bmy (?:recommendation|advice|pick|proposal)\b|\brecommended\s*[:)]|(?:^\W*|\b(?:I|we|would|and|so|therefore)\s+(?:(?:would|still|also|\w+ly)\s+)?)(?:recommend|suggest|propose|advise)\b|\b(?:I|we|you|v?\d[\w.]*) should\b|\b(?:I would|I'd|better to|best to|safest)\b/i;
const ASKS = /\b(?:should|shall|do we|do you want|ok to|okay to|may I|can (?:I|we))\b.*\?$/i;
// orders in a prompt or option: the verb starts a clause. "keep"/"leave"/"default" OFF in a prompt is a state, not a remedy.
const ORDER = /(?:^\W*(?:\d+\W+)?|[:,]\s*|\b(?:and|then|please|just|so)\s+)$/i;
// "switch <name>, default off" in a prompt is a noun: an order has a determiner or "off <what>", and no punctuation before "off"
const PROMPT_VERB = /^(?:(?:disable|drop|revert)\b|(?:turn|flip|ship)\b[^,:()]*$|switch\s+(?:off$|(?:the|this|that|these|it|its|them|our|both|all)\b[^,:()]*$))/i;
const NOT = /\b(?:not|never|don't|no|nor|without|avoid|against|instead of|rather than)\s+(?:(?:to|be|ask\w*|recommend\w*|suggest\w*|propos\w*|advis\w*|you|we|should|ever|just|simply|it|by)\s+){0,3}$/i;
// not a feature of ours, or off only to measure or prove something
const OTHER = /\b(?:laptop|monitor|pc|machine|wi-?fi|kaspersky|antivirus|defender|firewall|steam|guard|hook flags?|(?:claude|tool|git|session|stop|ask|news) hook|auto-?sync|auto-?update|cron|scheduled task|loop|workflow|logging|log|tracing|trace|profiler|overlay|recording|notifications?|arms?|baseline|control run|a\/b|bisect)\b|\bto (?:confirm|verify|prove|reproduce|measure|compare|isolate|check|see)\b|\band (?:re)?run\b|\bfor (?:the|this|that|one|a) (?:\w+ )?(?:test|run|repro|smoke|timing)\b/i;
const ESCAPE = /^\W*WRONG FEATURE:\s*[^<:\s][^:\n]*:\s*[^<\s].{9,}|^\W*DECIDED BY RODNEY:\s*[^<\n]*\d/m;

export type Kind = 'message' | 'ask' | 'label' | 'prompt';

/** The sentence that recommends, asks for or orders switching a feature off, or null. */
// mutant: ["facts blocked", "kind === 'label' || rec || ", "true || "]
// mutant: ["negation ignored", "NOT.test(before)", "false"]
// mutant: ["tools and arms blocked", "OTHER.test(near)", "false"]
// mutant: ["escape lines ignored", "if (ESCAPE.test(raw))", "if (false)"]
export function find(raw: string, kind: Kind): string | null {
  if (ESCAPE.test(raw)) return null;
  const text = raw.replace(/\r/g, '').replace(/^\s*(```|~~~)[^]*?(?:^\s*\1|$(?![^]))/gm, '')
    .replace(/^\s*[|>].*$/gm, '')
    .replace(/[“”]/g, '"').replace(/[‘’]/g, "'").replace(/"[^"\n]{1,400}"/g, '""')
    .replace(/`([^`\n]*)`/g, (_, c: string) => (/\s/.test(c) ? '``' : c)).replace(/\*/g, '')
    .replace(/(\brecommend(?:ation|ed)\b[^\n.]{0,30}?:?)[ \t]*\n+[\s\-#\d.)]*/gi, '$1: ')   // a "Recommendation" heading belongs to the next line
    .replace(/\n(?=[a-z])/g, ' ');
  for (const part of text.split(/\n+|(?<=[.?!])\s+|;/)) {
    const s = part.trim();
    const rec = REC.test(s) || ASKS.test(s);
    const hits = [...s.matchAll(OFF_PHRASE), ...s.matchAll(BARE_OFF), ...(kind === 'label' ? s.matchAll(LABEL_OFF) : [])];
    for (const m of hits) {
      const before = s.slice(0, m.index), near = m[0] + s.slice(m.index + m[0].length).slice(0, 45);
      const order = (kind === 'ask' || (kind === 'prompt' && PROMPT_VERB.test(m[0]) && (!/^switch\s+off$/i.test(m[0]) || /^\s+\w/.test(s.slice(m.index + m[0].length))))) && ORDER.test(before);
      if (!(kind === 'label' || rec || order)) continue;
      if (NOT.test(before) || /\b(?:(?:not|never)\s+(?:off|disabled)$|no|nothing|none)\b/i.test(m[0]) || /\bsays\b/i.test(before) || OTHER.test(near) || /(?:^|\s)--\w/.test(s)) continue;
      return s;
    }
  }
  return null;
}

type Input = { hook_event_name?: string; session_id?: string; agent_id?: string; agent_type?: string; stop_hook_active?: boolean; last_assistant_message?: string; tool_name?: string; tool_input?: Record<string, any> };
type Entry = { at: string; event: string; session: string; agent: string; agentType: string; sentence: string; result: 'blocked' | 'passed' };

function scan(i: Input): string | null {
  if (i.hook_event_name === 'Stop' || i.hook_event_name === 'SubagentStop') return find(i.last_assistant_message ?? '', 'message');
  const t = i.tool_input ?? {};
  if (i.tool_name === 'AskUserQuestion') {
    const all: [string, Kind][] = (t.questions ?? []).flatMap((q: any) => [[q.question ?? '', 'ask'],
      ...(q.options ?? []).flatMap((o: any) => [[o.label ?? '', 'label'], [o.description ?? '', 'ask']])]);
    if (all.some(([x]) => ESCAPE.test(x))) return null;
    for (const [x, k] of all) { const s = find(x, k); if (s) return s; }
    return null;
  }
  const msg = i.tool_name === 'Agent' ? t.prompt : i.tool_name === 'SendMessage' ? t.message : '';
  return typeof msg === 'string' ? find(msg, 'prompt') : null;
}

export const reason = (sentence: string) => `no-switch-off: "${sentence.length > 60 ? sentence.slice(0, 57) + '...' : sentence}". Features with an issue get fixed, not switched off. Re-evaluate: root cause, do or propose the fix, say what is missing. OFF only if purpose or design is wrong, on its own line: \`WRONG FEATURE: <name>: <why, evidence>\` (or \`DECIDED BY RODNEY: <date>\`).`;

/** The hook's JSON output, or null = allow. Every match is logged. */
// mutant: ["blocks forever", "result: again ? 'passed' : 'blocked'", "result: 'blocked'"]
// mutant: ["other hook's block counts as ours", "i.stop_hook_active && old.length > 0", "i.stop_hook_active"]
export function run(i: Input, log: string, now: number): object | null {
  const sentence = scan(i);
  if (!sentence) return null;
  const event = i.tool_name && i.hook_event_name === 'PreToolUse' ? i.tool_name : i.hook_event_name ?? '';
  const id = { event, session: i.session_id ?? '', agent: i.agent_id ?? '' };
  const old = (existsSync(log) ? readFileSync(log, 'utf8').split('\n') : []).flatMap(l => { try { return l ? [JSON.parse(l) as Entry] : []; } catch { return []; } })
    .filter(e => e.result === 'blocked' && e.event === id.event && e.session === id.session && e.agent === id.agent && now - Date.parse(e.at) < 30 * 60_000);
  const stop = i.hook_event_name !== 'PreToolUse';
  // stop_hook_active alone is not enough: agent-procs.ts may have blocked the first stop
  const again = stop ? !!(i.stop_hook_active && old.length > 0) : old.some(e => e.sentence === sentence);
  const entry: Entry = { at: new Date(now).toISOString(), ...id, agentType: i.agent_type ?? 'main', sentence, result: again ? 'passed' : 'blocked' };
  mkdirSync(dirname(log), { recursive: true });
  appendFileSync(log, JSON.stringify(entry) + '\n');
  if (again) return null;
  return stop ? { decision: 'block', reason: reason(sentence) }
    : { hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'deny', permissionDecisionReason: reason(sentence) } };
}

async function selfCheck() {
  const { mkdtempSync, rmSync } = await import('node:fs');
  const { tmpdir } = await import('node:os');
  const hit = (k: Kind, ...xs: string[]) => xs.forEach(x => assert.ok(find(x, k), `should block (${k}): ${x}`));
  const ok = (k: Kind, ...xs: string[]) => xs.forEach(x => assert.equal(find(x, k), null, `should pass (${k}): ${x}`));
  const CASE = 'Recommendation: switch the household half off for v0.3.6 (`kFireClipHh=False`, as in v0.3.5) and keep the NPC half on';
  hit('message', CASE, 'should v0.3.6 turn the fire fix on for household Sims? I recommend off',
    'Only 3 rounds ran. I recommend switching the fire fix off until the live test passes.',
    '## Recommendation\n\n- Switch off the stair fix for v0.3.6.',
    '**Recommendation:** ship v0.3.6 with the row cap **OFF**.',
    'It is not proven, so I suggest disabling the stair fix for this release.',
    'Should we turn the household half off?', 'Do you want me to disable the fire fix in v0.3.6?',
    'I\u2019d leave the new router off for now.', 'We should ship it disabled.', 'I recommend that the fire fix be turned off for household Sims.',
    'Recommendation: set `kFireClipHh=False` for v0.3.6.', 'The safest option is to keep the fire fix off in v0.3.6.',
    'I recommend leaving it off for v0.3.6.', 'Recommendation: OFF.', 'Ship with both mood panel switches OFF (my pick).', 'I recommend no: run it in the next chain and ship with the switch off.',
    'The test arm hung twice. I recommend switching the fix off.',
    'I recommend to drop the fix for v0.3.6.', 'We should revert the fix.', 'I suggest dropping the stair fix.', 'I recommend reverting the feature.', 'Should we drop the feature?',
    'I recommend that the fix be reverted.', 'Should the fix be dropped?');
  ok('message', 'I recommend to revert commit abc123.', 'We should drop the stash.', 'I suggest dropping the fix branch.', 'We should revert the commit of the fix.', 'I recommend reverting the merge.',
    'The fix was reverted in v0.3.5.', 'We dropped the fix yesterday.', 'I recommend not reverting the fix.', 'I recommend reverting the fix to reproduce the hang.');
  ok('message', 'clouding stays OFF in v0.3.6', 'switch default OFF until the live test', 'I recommend running the test arms off/on, 5 rounds each.',
    'You should turn off the laptop.', 'We should turn off the laptop tonight.', 'do not switch it off', 'I recommend not switching it off.', 'I recommend against turning the fix off.',
    'Never propose switching a feature off.', 'I recommend to hold off on the merge.', 'We should hold off the chain until git is clean.',
    'The rule says: "I recommend switching the feature off" is blocked.', '> Recommendation: switch the household half off',
    '```\nRecommendation: switch the household half off\n```\nDone.', '| Switch | Off | On |\n|---|---|---|\n| I recommend turning X off | 1 | 2 |',
    'I suggest passing `--no-cache` to turn caching off.', 'I recommend turning the orchestrator guard off for this session.',
    'The hook blocks recommendations to switch a feature off.', 'The agent suggested switching the fix off; I found the root cause instead.',
    'The fix was switched off in v0.3.5.', 'We should fix the half that was switched off in v0.3.5.', 'I recommend turning the fix on; it was off in v0.3.5.',
    'I recommend to switch the household half on, it was off before.', 'I recommend switching the fix off to reproduce the hang, then on.', 'I recommend keeping it on, not off.',
    'I should have started the fix instead of asking you to turn it off.', 'STATUS.md says v0.3.6 should have the guard fix turned OFF, I should leave the notes off it.',
    'We should hand off the job.', 'We should turn the switch off and on again.', 'Recommendation: merge rc5. The old path is disabled.', '',
    `${CASE}\nWRONG FEATURE: fire clip household half: it hides real fires from the player, docs/1 shows the design assumes NPC lots.`,
    `${CASE}\nDECIDED BY RODNEY: 2026-12-20`);
  hit('message', `${CASE}\nWRONG FEATURE:`, `${CASE}\nWRONG FEATURE: <name>: <why the design is wrong>`, `${CASE}\nWRONG FEATURE: fire clip:`, `${CASE}\nDECIDED BY RODNEY: <date>`);
  hit('label', 'Household half off (Recommended)', 'Switch it off', 'Ship disabled', 'Drop the fix', 'Revert the feature');
  ok('label', 'Keep it on', 'Arms off/on', 'Hold off', 'Turn off the laptop', 'Hand off to an agent', 'Revert commit abc123', 'Drop the stash');
  hit('ask', 'Turn the fire fix off for v0.3.6?', 'Ship v0.3.6 with the household half off.');
  ok('ask', 'Clouding stays OFF in v0.3.6. Publish now?', 'Loses the fix, as if it were off.');
  hit('prompt', 'The fix hangs in round 3. Switch the household half off and rebuild.', 'Fix the hang: disable the fire fix for household Sims.', '- Ship rc5 with the fire fix OFF.', 'Revert the fix and rebuild.', 'Drop the feature.');
  ok('prompt', 'Revert commit abc123 and push.', 'Drop the stash.', 'Never revert the fix.', 'Revert the fix and run the repro, it must FAIL.');
  ok('prompt', 'Build it behind a default-off switch.', 'Keep clouding OFF in this build.', 'Turn the fix off and run the repro, it must FAIL.', 'Run two arms: switch off, switch on.',
    'Never switch a feature off as the remedy.', 'Find why the fix was switched off.', 'Turn the switch off for the control run.',
    'Turn no switch off.', 'Turn nothing off without asking.', 'disable-model-invocation: true', 'Selftests: never lowered, multiples, switch off.',
    'Switch off: nothing is written.', 'Add switch detailprioexact (tuning kDetailPriorityExact), default off.', '- Switch kCloudedSaveComplete, default off');
  assert.ok(reason('x '.repeat(90)).split(/\s+/).length < 90 && reason(CASE).split(/\s+/).length < 60, 'block text under 60 words');

  const dir = mkdtempSync(join(tmpdir(), 'nso-')), log = join(dir, 'sub', 'l.jsonl'), T = Date.parse('2026-12-20T00:00:00Z');
  const entries = () => readFileSync(log, 'utf8').trim().split('\n').map(l => JSON.parse(l) as Entry);
  const st = (o: Input) => run({ hook_event_name: 'SubagentStop', session_id: 's', agent_id: 'a', agent_type: 'ts3-fail-triage', last_assistant_message: CASE, ...o }, log, T) as any;
  assert.equal(st({ last_assistant_message: 'done' }), null); assert.ok(!existsSync(log), 'no match: no log');
  assert.equal(st({ stop_hook_active: true }).decision, 'block', 'another hook blocked the first stop: still told once');
  assert.equal(st({ stop_hook_active: true }), null, 'second stop passes');
  assert.deepEqual(entries().map(e => e.result), ['blocked', 'passed']); assert.equal(entries()[0].agentType, 'ts3-fail-triage'); assert.ok(entries()[0].sentence.startsWith('Recommendation'));
  assert.equal(st({ stop_hook_active: false }).decision, 'block', 'a fresh stop is checked again');
  assert.equal(st({ agent_id: 'b' }).decision, 'block');
  assert.equal(st({ hook_event_name: 'Stop', agent_id: undefined, agent_type: undefined }).decision, 'block');
  const tool = (tool_name: string, tool_input: Record<string, any>) => run({ hook_event_name: 'PreToolUse', session_id: 's', tool_name, tool_input }, log, T) as any;
  const q = { questions: [{ question: 'Fire fix in v0.3.6?', header: 'Fire', options: [{ label: 'On', description: 'ship it' }, { label: 'Household half off', description: 'as in v0.3.5' }] }] };
  assert.equal(tool('AskUserQuestion', q).hookSpecificOutput.permissionDecision, 'deny'); assert.equal(tool('AskUserQuestion', q), null, 'same question again passes');
  assert.ok(tool('Agent', { prompt: 'Switch the fire fix off for v0.3.6.' })); assert.ok(tool('SendMessage', { to: 'x', message: 'Disable the fire fix and rebuild.' }));
  assert.equal(tool('SendMessage', { to: 'x', message: { type: 'shutdown_request' } }), null); assert.equal(tool('Bash', { command: 'x' }), null);
  assert.throws(() => run({ hook_event_name: 'Stop', last_assistant_message: CASE }, join(log, 'x.jsonl'), T), 'log not writable: throws, main allows');
  rmSync(dir, { recursive: true, force: true });
  console.log('no-switch-off self-check ok');
}

if (process.argv.includes('--self-check')) await selfCheck();
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  try {
    const out = run(JSON.parse(readFileSync(0, 'utf8')), join(import.meta.dirname, '..', '..', 'probe-out', 'no-switch-off.jsonl'), Date.now());
    if (out) process.stdout.write(JSON.stringify(out));
  } catch (e) {
    process.stderr.write(`no-switch-off: hook error, allowing: ${(e as Error).message}\n`);
  }
}
