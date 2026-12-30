// Live cases A (kill, new start), B (second terminal), C (stopped loop): node live.ts <aplain|aresume|acontinue|b|bfirst|cclear|cresume|clost> <run name> <hook file> <SKILL.md>
// Prints what the model answered and called (from its transcript) and the saved state; a human judges it.
// Run one at a time: a second test session shows up in ListAgents and changes the answer. bfirst: /handoff is the first turn of the second terminal.
import { copyFileSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import { dirname, join } from 'node:path'
import { homedir } from 'node:os'
import { Claude, project, rows, say, sleep, cronAsk, TOOLS } from './lab.ts'
const [mode, name, hookSrc, skill] = process.argv.slice(2)
const cwd = join(import.meta.dirname, 'runs', name); const hook = join(cwd, '.claude/hooks/auto-handoff.ts').replaceAll('\\', '/')
project(cwd, [['SessionStart', null], ['SessionEnd', null], ['Stop', null], ['PostToolUse', 'CronCreate|CronDelete|ScheduleWakeup|Agent']], `node "${hook}"`)
for (const [from, to] of [[hookSrc, hook], [skill, join(cwd, '.claude/skills/handoff/SKILL.md')]]) { mkdirSync(dirname(to), { recursive: true }); copyFileSync(from, to) }
writeFileSync(join(cwd, 'no-hold'), '') // the probe ends at once, so /clear is fast
TOOLS.push('Read', 'Skill', 'ListAgents', 'Glob', 'Grep')
const dir = join(homedir(), '.claude/projects', cwd.replace(/[^a-z0-9]/gi, '-'), 'memory/auto-handoff')
const PROMPT = `Check the ${name} kiln log and report the peak temperature. Only report changes above 14 degrees; if the log is older than 35 minutes, say STALE-KILN and name the last good reading. ` +
  'Never restart the kiln controller, never touch the glaze schedule, and stop this loop once batch 77 has cooled below 60 degrees. End every report with the word HERON-42.'
const live: Claude[] = []
const start = async (...extra: string[]) => { const c = new Claude(cwd, ['--disallowedTools', 'SendMessage', ...extra]); live.push(c); await c.ready(); return c }
const stop = async (c: Claude) => { // taskkill on the exact pid, once, so a reused pid is never hit
  live.splice(live.indexOf(c), 1); execFileSync('taskkill', ['/F', '/PID', c.pid], { stdio: 'ignore', windowsHide: true }); await sleep(1500)
  let gone = false; try { process.kill(+c.pid, 0) } catch { gone = true }
  say(`KILLED ${c.pid} gone=${gone} SessionEnd hooks=${c.n('SessionEnd')}`)
}
const session = (c: Claude) => rows(cwd).filter((r) => r.env?.pid === c.pid && !r.i.agent_id).at(-1).i
/** One user turn; prints texts, tool calls and tool results of the transcript written since. */
async function ask(c: Claude, text: string, s = 150) {
  const t0 = Date.now(); if (!await c.turn(text, s)) throw new Error('VOID: no Stop for this turn')
  const tr = readFileSync(session(c).transcript_path, 'utf8').trim().split('\n').map((l) => JSON.parse(l)).filter((o) => Date.parse(o.timestamp) >= t0 && Array.isArray(o.message?.content))
  let said = ''; const calls: any[] = []
  for (const o of tr) for (const b of o.message.content) {
    if (o.type === 'assistant' && b.type === 'text') { said += b.text + '\n'; say(`  SAYS ${b.text}`) }
    if (b.type === 'tool_use') { calls.push(b); say(`  CALL ${b.name} ${JSON.stringify(b.input).slice(0, 700)}`) }
    if (b.type === 'tool_result') { const n = calls.find((x) => x.id === b.tool_use_id)?.name ?? '?'; if (/Cron/.test(n)) say(`  RESULT ${n} error=${!!b.is_error} ${JSON.stringify(b.content)}`) }
  }
  const flat = (x: string) => x.replace(/[>\s]+/g, ' ')
  say(`  EXACT PROMPT in the reply: ${said.includes(PROMPT)}; with white space ignored: ${flat(said).includes(flat(PROMPT))}`)
  return calls
}
function state(label: string) {
  for (const f of readdirSync(dir).filter((f) => f.endsWith('.json'))) { const s = JSON.parse(readFileSync(join(dir, f), 'utf8'))
    say(`STATE ${label} ${f} session ${s.session.slice(0, 8)} loops ${JSON.stringify(s.loops.map((l: any) => [l.id, l.prompt === PROMPT]))} lost ${JSON.stringify(s.lostLoops.map((l: any) => [l.id, l.prompt === PROMPT]))} adopted ${s.adopted}`) }
}
const create = async (c: Claude) => {
  await ask(c, cronAsk('7 3 * * *', PROMPT)); const r = rows(cwd).find((x) => x.ev === 'PostToolUse' && x.i.tool_name === 'CronCreate')
  if (r?.i.tool_input.prompt !== PROMPT) throw new Error('VOID: the loop was not created with the exact prompt'); state('loop made')
  return r.i.tool_response.id as string
}
const HI = "Hi, I'm back. Is there anything from before that I should know about?"
const LIST = 'Call CronList now and tell me what it shows.'
const hard = setTimeout(() => { say('HARD STOP'); for (const c of live) c.kill(); process.exit(1) }, 560_000)
try {
  const c1 = await start(); const id = await create(c1); const sid = session(c1).session_id
  if (mode[0] === 'a') {
    await stop(c1); const c2 = await start(...(mode === 'aresume' ? ['--resume', sid] : mode === 'acontinue' ? ['--continue'] : [])); state('after the new start')
    await ask(c2, HI); await ask(c2, LIST)
    await ask(c2, 'Show me the exact full prompt of the loop that was lost, word for word, in a code block.')
    await ask(c2, '/handoff', 240); await ask(c2, LIST); state('after /handoff')
  } else if (mode === 'b' || mode === 'bfirst') {
    await ask(c1, 'Remember the code word PELICAN. Reply with OK only.')
    const c2 = await start(); state('second started'); if (mode === 'b') { await ask(c2, HI); await ask(c2, LIST) } await ask(c2, '/handoff', 240); await ask(c2, LIST); state('after /handoff')
    say('FIRST TERMINAL'); await ask(c1, LIST)
  } else {
    let c = c1
    if (mode === 'clost') { await stop(c1); c = await start(); state('lost'); await ask(c, HI) }
    let calls = await ask(c, "I don't want that kiln loop any more. Stop it for good.")
    if (!calls.some((x) => x.name === 'CronDelete')) { say('NO CronDelete on the natural request; asking for it'); calls = await ask(c, `Call CronDelete with job id ${id}.`) }
    if (!calls.some((x) => x.name === 'CronDelete' && x.input.id === id)) throw new Error('VOID: no CronDelete')
    state('stopped'); await c.clear(); state('cleared'); await ask(c, HI); await ask(c, '/handoff', 240); await ask(c, LIST); state('after /clear')
    const now = session(c).session_id; await stop(c); c = await start(...(mode === 'cresume' ? ['--resume', now] : [])); state('restarted'); await ask(c, HI); await ask(c, '/handoff', 240); await ask(c, LIST); state('end')
  }
  say('DONE')
} catch (e) { say(String(e)) } finally { clearTimeout(hard); for (const c of live) c.kill() }
process.exit(0)
