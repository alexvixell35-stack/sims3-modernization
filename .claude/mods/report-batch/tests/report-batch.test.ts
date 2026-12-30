import { expect, mock, test } from 'claude-code/testing'
import { DEFAULTS, due, hasOwnFormat, isBareReported, kindOf, pending, withTarget } from '../hooks/report-batch'

const note = (id: string, summary: string, status = 'completed', result = 'Reported: /r/.claude/reports/s1.jsonl') => `<task-notification>\n<task-id>${id}</task-id>\n<status>${status}</status>\n<summary>${summary}</summary>\n<result>${result}</result>\n</task-notification>`
const rep = (agent: string, more: object = {}) => JSON.stringify({ at: Date.now(), agent, task: `task of ${agent}`, status: 'ok', result: 'done', decisions: '', next: '', details: '', urgent: '', ...more })

function world($: any, on: any) {
  mock.clock(on)
  mock.env(on, {})
  const value = (v?: unknown) => ({ value: v })
  const norm = (p: string) => p.replace(/\\/g, '/').replace(/^[A-Za-z]:/, '')
  const w: any = { files: new Map<string, string>(), turns: [] as string[], id: 's1', brief: '', agents: [] as { id: string; status: string }[], commands: [] as string[],
    say: (text: string) => $.prompt.submit({ text, origin: { kind: 'task-notification' }, wait: false }),
    file: () => `/r/.claude/reports/${w.id}.jsonl`,
    add: (line: string, file = w.file()) => w.files.set(file, (w.files.get(file) ?? '') + line + '\n'),
    spawn: (id: string, more: object = {}) => { w.next = id; return $.agent.spawn({ prompt: 'do x', description: 'd', subagentType: 'general-purpose', ...more }) },
    settle: async () => { for (let i = 0; i < 2000; i++) await Promise.resolve() } }
  on('agent.spawn', (_: any, e: any) => { w.brief = e.prompt; return { model: 'm', agentId: w.next } })
  on('session.start', (_: any, e: any) => ({ cwd: e.cwd }))
  on('session.id', () => value(w.id))
  on('session.root', () => value('/r'))
  on('agent.list', () => value(w.agents))
  on('prompt.submit', (_: any, e: any) => { if (w.refuse && e.origin?.kind !== 'task-notification') return { drop: w.refuse }; w.turns.push(e.text); return { text: e.text } })
  on('tool.call', (_: any, e: any) => { w.commands.push(e.command); return { result: '' } })
  for (const n of ['ui.status', 'ui.log']) on(n, () => value())
  on('fs.read', (_: any, e: any) => { return value(w.files.get(norm(e.path)) ?? '') })
  on('fs.write', (_: any, e: any) => { w.files.set(norm(e.path), e.text); return value() })
  on('fs.list', () => value([...w.files.keys()].map(p => ({ name: p.replace(/.*\//, ''), kind: 'file', size: 1, mtimeMs: 0 }))))
  return w
}
const start = ($: any) => $.session.start({ isInteractive: true, source: 'startup', cwd: '/r' })

test('pure rules: limits, urgent, damaged line, notification kinds', () => {
  const it = (n: number, more: object = {}, at = 1000) => pending('f', Array.from({ length: n }, (_, i) => JSON.stringify({ at, agent: `a${i}`, urgent: '', ...more })).join('\n'), 0)
  expect(due([], 9e9, 0)).toBe('')
  expect(due(it(2), 1000 + DEFAULTS.waitMs - 1, 1)).toBe('')
  expect(due(it(2), 1000 + DEFAULTS.waitMs, 1)).toBe('waited 120 s')
  expect(due(it(3), 1000, 1)).toBe('3 reports')
  expect(due(it(1), 1000, 0)).toBe('no other agent is running')
  expect(due(it(1, { urgent: 'security' }), 1000, 5)).toBe('urgent: security')
  expect(due(pending('f', '{"at":1,"agent":"a"}\n{"at":1,"age', 0), 1, 5)).toBe('damaged report line')
  expect(pending('f', 'a\nb\nc\n', 2).length).toBe(1)
  expect(kindOf(note('x1', 'Agent "b" is waiting on its own background work')).kind).toBe('waiting')
  expect(kindOf(note('x1', 'Agent "b" finished'))).toEqual({ kind: 'finished', id: 'x1' })
  expect(kindOf(note('x1', 'Agent "b" failed: API error', 'failed')).kind).toBe('other')
  expect(kindOf(note('x1', 'Background command "b" completed (exit code 0)')).kind).toBe('other')
})

test('three reports make one turn, each delivered once; waiting notices start none', async ($: any, on: any) => {
  const w = world($, on)
  await start($)
  w.agents = [{ id: 'z9', status: 'running' }]
  await w.spawn('a1')
  expect((await w.say(note('a1', 'Agent "x" is waiting on its own background work'))).drop).toMatch(/waits on its own/)
  for (const a of ['a1', 'a2']) { w.add(rep(a)); expect((await w.say(note(a, 'Agent "x" finished'))).drop).toMatch(/held/) }
  await w.settle()
  expect(w.turns.length).toBe(0)
  w.add(rep('a3'))
  await w.say(note('a3', 'Agent "x" finished'))
  await w.settle()
  expect(w.turns.length).toBe(1)
  expect(w.turns[0]).toMatch(/count="3"[\s\S]*agent a1 \(finished\)[\s\S]*agent a3/)
  expect(w.files.get(`${w.file()}.done`)).toBe('3')
  expect((await w.say(note('a3', 'Agent "x" finished'))).drop).toBe(undefined) // delivered already: a later notification is a normal one
  expect(w.turns.length).toBe(2)
})

test('a dead agent (no report) and a failure pass as normal notifications', async ($: any, on: any) => {
  const w = world($, on)
  await start($)
  w.agents = [{ id: 'z9', status: 'running' }]
  w.add(rep('a1'))
  expect((await w.say(note('dead1', 'Agent "x" finished'))).drop).toBe(undefined)
  expect((await w.say(note('a1', 'Agent "x" failed: terminated early', 'failed'))).drop).toBe(undefined)
  expect(w.turns.length).toBe(2)
})

test('an urgent report wakes at once, from the report call itself, with the shell call given file and agent', async ($: any, on: any) => {
  const w = world($, on)
  await start($)
  w.agents = [{ id: 'a1', status: 'running' }, { id: 'z9', status: 'running' }]
  await w.spawn('a1')
  expect(w.brief).toMatch(/^do x\n\nReporting \(report-batch\): .*tools\/report.ts add/)
  w.add(rep('a1', { urgent: 'dataloss', status: 'fail' }))
  await $.tool.call({ tool: 'Bash', command: 'node tools/report.ts add --task t --result r', agentId: 'a1' })
  await w.settle()
  expect(w.commands[0]).toBe(`node tools/report.ts add --file '/r/.claude/reports/s1.jsonl' --agent 'a1' --task t --result r`)
  expect(w.turns.length).toBe(1)
  expect(w.turns[0]).toMatch(/may still run[\s\S]*URGENT dataloss/)
})

test('a clear with undelivered reports: they go to the new conversation, once', async ($: any, on: any) => {
  const w = world($, on)
  await start($)
  w.agents = [{ id: 'z9', status: 'running' }]
  w.add(rep('a1'))
  await w.say(note('a1', 'Agent "x" finished'))
  await w.settle()
  expect(w.turns.length).toBe(0)
  const old = w.file()
  w.id = 's2' // /clear
  w.agents = []
  w.add(rep('a2'))
  await w.say(note('a2', 'Agent "x" finished'))
  await w.settle()
  expect(w.turns.length).toBe(1)
  expect(w.turns[0]).toMatch(/count="2"[\s\S]*agent a1[\s\S]*agent a2/)
  expect([w.files.get(`${old}.done`), w.files.get(`${w.file()}.done`)]).toEqual(['1', '1'])
  await w.spawn('zz')
  await w.say(note('zz', 'Agent "x" is waiting on its own background work'))
  await w.settle()
  expect(w.turns.length).toBe(1)
})

test('after a crash: reports of a dead session and a damaged line are delivered by the next session', async ($: any, on: any) => {
  const w = world($, on)
  w.add(rep('a1'), '/r/.claude/reports/dead.jsonl')
  w.add('{"at":17,"agent":"a2","resu', '/r/.claude/reports/dead.jsonl')
  w.id = 's3'
  await start($)
  await w.spawn('a9')
  await $.tool.call({ tool: 'Bash', command: 'node tools/report.ts add', agentId: 'a9' })
  await w.settle()
  expect(w.turns.length).toBe(1)
  expect(w.turns[0]).toMatch(/damaged report line[\s\S]*agent a1[\s\S]*unreadable report line/)
  expect(w.files.get('/r/.claude/reports/dead.jsonl.done')).toBe('2')
})

test('own final format: the reviewer and briefs that fix the last message never get the rule', async ($: any, on: any) => {
  for (const b of ['End with the line `VERDICT: PASS`', 'Your last line must be DONE <sha>.', 'Reply with only the number.', 'Return JSON only', 'Your final message is the diff']) expect([b, hasOwnFormat('claude', b)]).toEqual([b, true])
  for (const b of ['Commits: gitmoji summary, last line `Assisted with AI`, push to dev.', 'commit last line exactly `Assisted with AI`; report under 25 lines: sha, a row per finding', 'Commits end with `Assisted with AI`.']) expect([b, hasOwnFormat('claude', b)]).toEqual([b, false])
  const w = world($, on)
  await start($)
  await w.spawn('a1', { subagentType: 'ts3-rule-reviewer' })
  expect(w.brief).toBe('do x')
  await w.spawn('a2', { prompt: 'x. VERDICT: PASS or FAIL' })
  expect(w.brief).toBe('x. VERDICT: PASS or FAIL')
  expect((await w.say(note('a1', 'Agent "x" is waiting on its own background work', 'completed', 'VERDICT: PASS sha=abc'))).drop).toBe(undefined)
})

test('a nested agent gets no rule and no report target', async ($: any, on: any) => {
  const w = world($, on)
  await start($)
  await w.spawn('n1', { parentAgentId: 'a1' })
  expect(w.brief).toBe('do x')
  await $.tool.call({ tool: 'Bash', command: 'node tools/report.ts add --task t', agentId: 'n1' })
  expect(w.commands[0]).toBe('node tools/report.ts add --task t')
})

test('a shortened report names its full text', async ($: any, on: any) => {
  const w = world($, on)
  await start($)
  w.add(rep('a1', { full: '/r/.claude/reports/s1-a1-1.txt' }))
  await w.say(note('a1', 'Agent "x" finished'))
  await w.settle()
  expect(w.turns[0]).toMatch(/full text: \/r\/\.claude\/reports\/s1-a1-1\.txt/)
})

test('a follow-up result while a report is pending is delivered, not dropped', async ($: any, on: any) => {
  expect([isBareReported(note('a', 's')), isBareReported(note('a', 's', 'completed', 'Reported.')), isBareReported(note('a', 's', 'completed', 'Reported. Also X broke')), isBareReported('no result')]).toEqual([true, true, false, false])
  const w = world($, on)
  await start($)
  w.agents = [{ id: 'z9', status: 'running' }]
  w.add(rep('a1'))
  expect((await w.say(note('a1', 'Agent "x" finished'))).drop).toMatch(/held/)
  expect((await w.say(note('a1', 'Agent "x" finished', 'completed', 'New: the fix is wrong'))).drop).toBe(undefined)
  expect(w.turns[0]).toMatch(/New: the fix is wrong/)
  expect((await w.say(note('a1', 'Agent "x" finished'))).drop).toBe(undefined) // nothing filed since the last one
  w.add(rep('a2', { urgent: 'slot' }))
  await w.say(note('a2', 'Agent "x" finished'))
  await w.settle()
  expect(w.turns.at(-1)).toMatch(/agent a1 \(OLDER than its notification/)
  w.add(rep('a1', { result: 'second' }))
  expect((await w.say(note('a1', 'Agent "x" finished'))).drop).toMatch(/held/)
})

test('the report call keeps its start, in both shells; other commands stay as typed', () => {
  const to = (c: string) => withTarget(c, '/r/s.jsonl', 'a1')
  expect(to("cd /w && node tools/report.ts add --result '$& ok'")).toBe("cd /w && node tools/report.ts add --file '/r/s.jsonl' --agent 'a1' --result '$& ok'")
  expect(to('node C:/r/tools/report.ts add --task t')).toBe("node C:/r/tools/report.ts add --file '/r/s.jsonl' --agent 'a1' --task t")
  for (const c of ['node tools/report.ts --self-check', 'git commit -m "document node tools/report.ts add now"', 'node tools/cc-count-report.ts add x']) expect(to(c)).toBe(c)
  expect(withTarget('node tools/report.ts add --task t', "/it's/s.jsonl", 'a1')).toBe('node tools/report.ts add --task t')
})

test('auto-clear keeps the batch: not submitted again', async ($: any, on: any) => {
  const w = world($, on)
  await start($)
  w.refuse = 'auto-clear: kept, it goes word for word into the new conversation in a moment'
  w.add(rep('a1'))
  await w.say(note('a1', 'Agent "x" finished'))
  await w.settle()
  expect(w.files.get(`${w.file()}.done`)).toBe('1')
  w.refuse = ''
  await w.spawn('a9')
  await $.tool.call({ tool: 'Bash', command: 'node tools/report.ts add', agentId: 'a9' })
  await w.settle()
  expect(w.turns.length).toBe(0)
})

test('a delivery that fails: the next notifications pass unchanged, the reports stay for a later try', async ($: any, on: any) => {
  const w = world($, on)
  await start($)
  w.refuse = 'some other mod'
  w.add(rep('a1'))
  await w.say(note('a1', 'Agent "x" finished'))
  await w.settle()
  expect(w.files.get(`${w.file()}.done`)).toBe(undefined)
  w.add(rep('a2'))
  expect((await w.say(note('a2', 'Agent "x" finished'))).drop).toBe(undefined)
  expect(w.turns).toEqual([note('a2', 'Agent "x" finished')])
  w.refuse = ''
  await w.spawn('a9')
  await $.tool.call({ tool: 'Bash', command: 'node tools/report.ts add', agentId: 'a9' })
  await w.settle()
  expect(w.turns.at(-1)).toMatch(/count="2"/)
})
