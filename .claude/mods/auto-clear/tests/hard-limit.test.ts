import { expect, mock, test } from 'claude-code/testing'
import { askedUser, isSameDraft } from '../hooks/auto-clear'

// At the hard limit: one clear after READY without the countdown, and nothing that came in between is lost.
async function play($: any, on: any, o: { tokens?: number; noDisk?: boolean; during?: (x: any) => Promise<unknown>; after?: (x: any) => Promise<unknown>; questions?: string; left?: string; reason?: string; answer?: string; env?: Record<string, string>; draft?: string; status?: string; lock?: string; noDraftDisk?: boolean; fill?: (x: any, text: string) => boolean; before?: (x: any) => unknown }) {
  const clock = mock.clock(on)
  mock.store(on)
  mock.env(on, o.env ?? {})
  const files = new Map([['/p/memory/MEMORY.md', '- [Live](handoff-live.md)\n']])
  const norm = (p: string) => p.replace(/\\/g, '/').replace(/^[A-Za-z]:/, '')
  const value = (v?: unknown) => ({ value: v })
  const saved = () => {
    const at = new Date().toISOString()
    files.set('/p/memory/auto-handoff.md', `- session s1 pid 1 savedAt ${at}: auto-handoff/1-1.md (0 loops)\n`)
    files.set('/p/memory/auto-handoff/1-1.json', JSON.stringify({ session: 's1', savedAt: at, liveAt: Date.parse(at), loops: [] }))
    files.set('/p/memory/auto-handoff/1-1.md', `x\nsavedAt: ${at}\n`)
  }
  const sent: any[] = []
  const entered: string[] = []
  const x: any = { $, sent, entered, files, handoff: '', args: '', draft: o.draft ?? '', tokens: o.tokens ?? 190_000, state: undefined, locks: 0, fills: [], log: () => files.get('/p/auto-clear/handoff-history.log') ?? '', record: () => files.get('/p/auto-clear/attempts.json') ?? '', told: [], clears: 0, say: (text: string, kind = 'composer', more = {}) => $.prompt.submit({ text, origin: { kind }, wait: false, ...more }) }
  let id = 's1'
  on('session.start', (_: any, e: any) => ({ cwd: e.cwd }))
  on('session.info', () => value({ transcriptPath: '/p/s1.jsonl', state: x.state }))
  on('session.id', () => value(id))
  on('session.root', () => value('/r'))
  on('session.usage', () => value({ context: { tokens: x.tokens } }))
  on('session.load', () => ({ skip: 'bottom' }))
  on('classic.Stop', () => ({}))
  on('prompt.read', async () => { await x.hang; return value({ text: x.draft, cursor: x.draft.length }) })
  on('process.run', (_: any, e: any) => { if (JSON.stringify(e).includes('lock-state')) x.locks++; return value({ exitCode: 0, stdout: o.lock ?? '', stderr: '' }) })
  on('prompt.fill', (_: any, e: any) => { x.fills.push(e.text); if (o.fill && !o.fill(x, e.text)) return { isFilled: false, text: x.draft, cursor: 0 }; x.draft = e.text; return { isFilled: true, text: e.text, cursor: 0 } })
  on('prompt.submit', (_: any, e: any) => { if (x.refuse) throw new Error('no'); (e.origin?.kind === 'plugin' || !e.origin ? sent : entered).push(e.origin?.kind === 'plugin' || !e.origin ? e : e.text); return { text: e.text } })
  on('turn.start', (_: any, e: any) => ({ turnId: e.turnId }))
  on('turn.complete', () => ({ text: '' }))
  for (const n of ['command.register', 'ui.toast', 'ui.log', 'ui.status']) on(n, (_: any, e: any) => { x.told.push(JSON.stringify(e)); return value() })
  on('fs.exists', (_: any, e: any) => value(files.has(norm(e.path))))
  on('fs.read', (_: any, e: any) => value(files.get(norm(e.path))))
  on('fs.write', (_: any, e: any) => { if ((o.noDisk && e.path.includes('held-')) || (o.noDraftDisk && e.path.includes('draft-'))) throw new Error('disk'); files.set(norm(e.path), e.text); return value() })
  on('fs.rename', (_: any, e: any) => { files.set(norm(e.to), files.get(norm(e.from))!); files.delete(norm(e.from)); return value() })
  on('command.run', { command: 'handoff' }, (_: any, e: any) => { x.args = e.args; return { text: '' } })
  on('command.run', { command: 'clear' }, async () => {
    const r = await $.session.load({ messages: [] })
    if (r.skip !== 'bottom') return { text: r.skip }
    x.handoff = files.get('/p/memory/handoff-live.md')!
    x.clears++
    x.boxAtClear = x.draft
    id = 's2'
    return { text: '' }
  })
  saved()
  if (o.status) files.set('/r/STATUS.md', o.status), files.set('/r/.claude/claude-autoclear.json', '{"statusSections":["Now"]}')
  if (o.left) files.set('/p/auto-clear/held-s1.json', o.left)
  await $.session.start({ isInteractive: true, source: 'startup', cwd: '/p' })
  await $.classic.Stop({ stop_hook_active: false, session_crons: [], background_tasks: [] })
  await $.turn.complete({ turnId: 't1', reason: 'answer', answer: 'x' })
  x.wait = async (ms: number) => { // the mod reads Date.now() itself
    for (const end = Date.now() + ms; Date.now() < end;);
    await clock.advance(1000)
  }
  await o.before?.(x)
  await x.wait(5100)
  if (o.left || !sent.length) return x
  const ask = sent[0].text
  await $.turn.start({ turnId: 't2', text: ask })
  await o.during?.(x)
  files.set('/p/memory/handoff-live.md', `${/auto-clear s1 \w+/.exec(ask)![0]}\n\n## Loops\nnone\n\n## Agents\nnone\n\n## Open questions\n${o.questions ?? 'none'}\n\n## Half-done\nnone\n\n## Dead ends\nnone\n\n## Next\nwait\n`)
  await $.classic.Stop({ stop_hook_active: false, session_crons: [], background_tasks: [] })
  saved()
  await $.turn.complete({ turnId: 't2', reason: o.reason ?? 'answer', answer: o.answer ?? 'READY' })
  await o.after?.(x)
  await clock.advance(3000)
  if (x.clears) {
    await $.turn.start({ turnId: 't3', text: x.args })
    await $.turn.complete({ turnId: 't3', reason: 'answer', answer: 'ok' })
    await clock.advance(1000)
  }
  return x
}
const slow = { timeoutMs: 20_000 }
const words = 'Use  plan B,\nnot "A" $1'
const report = '<task-notification>agent77 done: 42</task-notification>'
test('over the hard limit: clears at once, the messages and reports reach the new conversation word for word', slow, async ($: any, on: any) => {
  const x = await play($, on, { during: x => x.say(words), after: x => x.say(report, 'task-notification') })
  expect(x.clears).toBe(1)
  expect(x.entered).toEqual([])
  expect(x.handoff.includes(words) && x.handoff.includes(report)).toBe(true)
  expect(x.sent.slice(1).map((e: any) => e.text)).toEqual([words, report])
})
const quick = { AUTO_CLEAR_WINDOW_MS: '1500' }
const texts = (x: any) => x.sent.slice(1).map((e: any) => e.text)
for (const when of ['turn', 'countdown'] as const) test(`below the hard limit: a report in the ${when} is kept, the countdown stays, and it is delivered once after the clear`, slow, async ($: any, on: any) => {
  const say = (x: any) => x.say(report, 'task-notification')
  let before = -1
  const x = await play($, on, { tokens: 150_000, env: quick, during: when === 'turn' ? say : undefined, after: async x => { await x.wait(0); if (when === 'countdown') await say(x); before = x.clears; await x.wait(1600) } })
  expect([before, x.clears, x.entered, texts(x), x.handoff.includes(report)]).toEqual([0, 1, [], [report], true])
})
test('below the hard limit: a cancel in the countdown delivers the kept report once to the old conversation', slow, async ($: any, on: any) => {
  const x = await play($, on, { tokens: 150_000, env: quick, after: async x => { await x.wait(0); await x.say(report, 'task-notification'); await x.$.command.run({ command: 'auto-clear', args: 'cancel', origin: { kind: 'composer' } }); await x.wait(1600) } })
  expect([x.clears, x.entered, texts(x)]).toEqual([0, [], [report]])
})
test('below the hard limit: words of the user still postpone', slow, async ($: any, on: any) => {
  const x = await play($, on, { tokens: 150_000, env: quick, after: async x => { await x.wait(0); await x.say(words); await x.wait(1600) } })
  expect([x.clears, x.entered]).toEqual([0, [words]])
})
test('a handoff turn that passes the hard limit ends under the hard rules; its HOLD still postpones', slow, async ($: any, on: any) => {
  const x = await play($, on, { tokens: 150_000, during: async x => { x.tokens = 185_000 } })
  expect(x.clears).toBe(1)
})
test('HOLD in a turn that passed the hard limit: postponed, not failed', slow, async ($: any, on: any) => {
  const x = await play($, on, { tokens: 150_000, answer: 'HOLD: tea?', during: async x => { x.tokens = 185_000 } })
  expect([x.clears, x.record().includes('a question to the user is open')]).toEqual([0, true])
})
const text = 'half  a "thought"\n  $1 é'
const kept = (x: any) => JSON.parse(x.files.get('/p/auto-clear/draft-s1.json')).text
const win = { ...quick, OS: 'Windows_NT' }
for (const tokens of [150_000, 190_000]) test(`locked, ${tokens}: a draft does not wait, is out of the box for the clear and comes back word for word, not sent`, slow, async ($: any, on: any) => {
  const x = await play($, on, { tokens, env: win, lock: '0', draft: text, after: async x => { await x.wait(0); await x.wait(1600) } })
  expect([x.clears, x.boxAtClear, x.draft, kept(x), texts(x), x.entered]).toEqual([1, '', text, text, [], []])
})
test('unlocked, above the hard limit: carried over once unchanged for the set time', slow, async ($: any, on: any) => {
  const x = await play($, on, { env: { ...win, AUTO_CLEAR_DRAFT_MS: '3000' }, lock: '1', draft: text, before: async x => { await x.wait(5100); x.early = x.sent.length; await x.wait(3100) } })
  expect([x.early, x.clears, x.boxAtClear, x.draft]).toEqual([0, 1, '', text])
})
for (const [name, tokens, env, lock] of [['unlocked, soft limit', 150_000, win, '1'], ['lock state not known, soft limit', 150_000, win, 'unknown'], ['lock state not known, hard limit', 190_000, win, ''], ['not Windows', 150_000, quick, '0']] as const)
  test(`${name}: a draft holds the request`, slow, async ($: any, on: any) => {
    const x = await play($, on, { tokens, env, lock, draft: text })
    expect([x.sent.length, x.draft, x.fills, x.locks > 0]).toEqual([0, text, [], env === win])
  })
test('locked: an open dialog still blocks', slow, async ($: any, on: any) => {
  const x = await play($, on, { env: win, lock: '0', draft: text, before: x => { x.state = { status: 'waiting', waitingFor: 'dialog open' } } })
  expect([x.sent.length, x.draft, x.log().includes('dialog open')]).toEqual([0, text, true])
})
test('locked: a dialog that opens after the handoff turn blocks the clear', slow, async ($: any, on: any) => {
  const x = await play($, on, { env: win, lock: '0', draft: text, after: async x => { x.state = { status: 'waiting', waitingFor: 'dialog open' } } })
  expect([x.clears, x.draft]).toEqual([0, text])
})
test('a pasted chip cannot be put back: it holds, also locked', slow, async ($: any, on: any) => {
  const x = await play($, on, { env: win, lock: '0', draft: 'see [Pasted text #1 +9 lines]' })
  expect([x.sent.length, x.fills]).toEqual([0, []])
})
for (const [name, more] of [['cannot be saved', { noDraftDisk: true }], ['cannot be taken out of the box', { fill: (_: any, t: string) => t !== '' }]] as const) test(`a draft that ${name}: no clear, the draft stays`, slow, async ($: any, on: any) => {
  const x = await play($, on, { env: win, lock: '0', draft: text, ...more })
  expect([x.clears, x.draft, x.record().includes('"postponed"')]).toEqual([0, text, true])
})
test('a draft that cannot be put back: the copy stays, the user is told where, and it is tried again', slow, async ($: any, on: any) => {
  let isBroken = true
  const x = await play($, on, { env: win, lock: '0', draft: text, fill: x => !x.clears || !isBroken })
  expect([x.clears, x.draft, kept(x), x.told.some((t: string) => t.includes('draft-s1.json'))]).toEqual([1, '', text, true])
  isBroken = false
  await x.wait(0)
  expect(x.draft).toBe(text)
})
test('above the hard limit each hold is recorded once per reason, with the tokens', slow, async ($: any, on: any) => {
  const x = await play($, on, { draft: text })
  await x.wait(0)
  x.state = { status: 'waiting', waitingFor: 'dialog open' }
  await x.wait(0)
  await x.wait(0)
  const lines = x.log().trim().split('\n')
  expect([lines.length, /^20\S+Z .*190000 tokens: there is a half-typed prompt$/.test(lines[0]), lines[1].includes('dialog open')]).toEqual([2, true, true])
})
test('below the hard limit a hold is not recorded', slow, async ($: any, on: any) => {
  expect((await play($, on, { tokens: 150_000, draft: text })).log()).toBe('')
})
for (const what of ['check', 'message'] as const) test(`a stuck ${what} is recorded`, { timeoutMs: 80_000 }, async ($: any, on: any) => {
  let free = () => {}
  const x = await play($, on, { left: what === 'message' ? JSON.stringify([{ kind: 'composer', text: words }]) : undefined, before: x => { if (what === 'check') x.hang = new Promise<void>(r => { free = r }); else x.refuse = true } })
  await x.wait(16_000)
  await x.wait(16_000)
  expect(x.log().split(what === 'check' ? 'a check has not returned' : 'a kept message is not delivered').length).toBe(2)
  free()
})
for (const [size, isNear] of [[12_000, true], [2_000, false]] as const) test(`the request names the size of the status file (${size})`, slow, async ($: any, on: any) => {
  const x = await play($, on, { status: 'y'.repeat(size) })
  expect([x.sent[0].text.includes(`It is ${size} bytes now. At most 12288 bytes`), x.sent[0].text.includes('one Write')]).toEqual([true, isNear])
})
test('a message that cannot be kept on disk enters the old conversation, no clear', slow, async ($: any, on: any) => {
  const x = await play($, on, { noDisk: true, after: x => x.say(words) })
  expect([x.clears, x.entered]).toEqual([0, [words]])
  expect(x.files.get('/p/auto-clear/attempts.json')!.includes('"postponed"')).toBe(true)
})
test('a picture cannot be sent again: no clear', slow, async ($: any, on: any) => {
  const x = await play($, on, { after: x => x.say(words, 'composer', { attachments: [{ type: 'image' }] }) })
  expect([x.clears, x.entered]).toEqual([0, [words]])
})
test('never while a turn runs', slow, async ($: any, on: any) => {
  expect((await play($, on, { after: x => x.$.turn.start({ turnId: 't9', text: 'other' }) })).clears).toBe(0)
})
test('a kept message that the engine puts back into the prompt box does not hold the clear', slow, async ($: any, on: any) => {
  const x = await play($, on, { after: async x => { await x.say(words); x.draft = words } })
  expect([x.clears, x.draft, x.sent.slice(1).map((e: any) => e.text)]).toEqual([1, '', [words]])
})
test('the box is emptied only of the text that was kept', () => {
  const sent = '<pasted_content id="d3b8">\na\nb\nc\n</pasted_content id="d3b8">'
  expect(['[Pasted text #1 +2 lines]', 'a\nb\nc', '[Pasted text #2 +9 lines]', '[Pasted text #1 +2 lines] and more', ''].map(b => isSameDraft(b, sent))).toEqual([true, true, false, false, false])
  expect([isSameDraft('hi ', 'hi'), isSameDraft('hi you', 'hi')]).toEqual([true, false])
})
test('a half-typed prompt holds the clear', slow, async ($: any, on: any) => {
  expect((await play($, on, { after: async x => { x.draft = 'half' } })).clears).toBe(0)
})
test('an open question is asked again; the status command does not postpone', slow, async ($: any, on: any) => {
  const x = await play($, on, { questions: 'Tea or coffee?', after: x => x.$.command.run({ command: 'auto-clear', args: 'status', origin: { kind: 'composer' } }) })
  expect([x.clears, x.args.includes('Tea or coffee?')]).toEqual([1, true])
})
test('the /ac alias answers like /auto-clear: the status command does not postpone', slow, async ($: any, on: any) => {
  const x = await play($, on, { questions: 'Tea or coffee?', after: x => x.$.command.run({ command: 'ac', args: 'status', origin: { kind: 'composer' } }) })
  expect([x.clears, x.args.includes('Tea or coffee?')]).toEqual([1, true])
})
test('after a reload: the messages left on disk are sent once, then the file is empty', slow, async ($: any, on: any) => {
  const x = await play($, on, { left: JSON.stringify([{ kind: 'composer', text: words }]) })
  await x.wait(0)
  expect(x.sent.filter((e: any) => e.text === words).length).toBe(1)
  expect(JSON.parse(x.files.get('/p/auto-clear/held-s1.json')!)).toEqual([])
})
test('Esc in the handoff turn: no clear, the kept message goes to the old conversation once', slow, async ($: any, on: any) => {
  const x = await play($, on, { during: x => x.say(words), reason: 'aborted' })
  expect([x.clears, x.sent.slice(1).map((e: any) => e.text)]).toEqual([0, [words]])
})
test('over the hard limit a postponed clear is tried again after 60 s, not 10 min', { timeoutMs: 100_000 }, async ($: any, on: any) => {
  const x = await play($, on, { after: x => x.say(words, 'composer', { attachments: [{ type: 'image' }] }) })
  await x.wait(30_000) // in two parts: the kit stops a hook after 40 s
  expect(x.sent.length).toBe(1)
  await x.wait(31_000)
  expect(x.sent.length).toBe(2)
})

const says = (x: any, turnId: string, answer: string) => x.$.turn.complete({ turnId, reason: 'answer', answer })
const seen = 'Done.\n\nShip now or wait?\n- **Ship:** today\n- **Wait:** tomorrow'
test('an open question below the hard limit: no handoff turn is spent, also after a later report', slow, async ($: any, on: any) => {
  const x = await play($, on, { tokens: 150_000, before: async x => { await says(x, 'q1', seen); await x.say(report, 'task-notification'); await says(x, 'q2', 'Build passed.') } })
  expect([x.sent.length, x.log().split('a question to the user looks open').length]).toEqual([0, 2])
})
test('an answered question: the handoff request goes out', slow, async ($: any, on: any) => {
  const x = await play($, on, { tokens: 150_000, before: async x => { await says(x, 'q1', seen); await x.say('ship'); await says(x, 'q2', 'Shipped.') } })
  expect([x.sent.length, x.sent[0]?.text.includes('Ship now or wait?')]).toEqual([1, false])
})
test('an open question that reaches the hard limit: the handoff goes ahead at once and is told the question', slow, async ($: any, on: any) => {
  const x = await play($, on, { tokens: 150_000, before: async x => { await says(x, 'q1', seen); await x.wait(5100); x.early = x.sent.length; x.tokens = 190_000; await says(x, 'q2', 'Build passed.') }, questions: 'Ship now or wait?' })
  expect([x.early, x.sent[0]?.text.includes('Ship now or wait?'), x.clears, x.args.includes('Ship now or wait?')]).toEqual([0, true, 1, true])
})
test('a late HOLD is remembered: a later report brings no second handoff turn', slow, async ($: any, on: any) => {
  const x = await play($, on, { tokens: 150_000, env: { AUTO_CLEAR_RETRY_MS: '50' }, answer: 'HOLD: tea?', after: async x => { await x.say(report, 'task-notification'); await says(x, 'q2', 'Build passed.'); await x.wait(5100) } })
  expect([x.sent.length, x.clears]).toEqual([1, 0])
})
test('askedUser: only a question of its own near the end counts', () => {
  expect(askedUser(seen)).toBe(seen)
  for (const t of ['**Ship or wait?**', 'OK to push (yes or no?)']) expect(askedUser(t)).toBe(t)
  for (const t of ['', 'Done.', 'He asked "ship or wait?" and I said yes.', '> ship or wait?\n\nDone.', 'Run `a ? b : c` or `what?`', '```\nwhat?\n\nwho?\n```\nDone.', 'See https://x.y/?a=1', 'Why?\n\nBecause.\n\nTwo.\n\nThree.']) expect(askedUser(t)).toBe('')
})
