import { copyFileSync, mkdirSync, readFileSync, readdirSync, existsSync } from 'node:fs'
import { join } from 'node:path'
import { homedir } from 'node:os'
import { Claude, project, rows, say, cronAsk } from './lab.ts'
const cwd = join(import.meta.dirname, 'runs', process.argv[2]); const hook = join(cwd, '.claude/hooks/auto-handoff.ts').replaceAll('\\', '/')
project(cwd, [['SessionStart', null], ['SessionEnd', null], ['Stop', null], ['PostToolUse', 'CronCreate|CronDelete|ScheduleWakeup|Agent']], `node "${hook}"`)
mkdirSync(join(cwd, '.claude/hooks')); copyFileSync(process.argv[3], hook)
const c = new Claude(cwd); setTimeout(() => { say('hard stop'); c.kill(); process.exit(1) }, 240_000)
try {
  await c.ready()
  await c.turn(cronAsk('7 3 * * *', 'SMOKE-LOOP ' + Array.from({ length: 150 }, (_, i) => 'word' + i).join(' ') + ' ' + 'SMOKE-END'))
  await c.clear()
  await c.turn('Do not call any tool. Quote the lines of your session start context that mention a job id, and say if that loop is running or not.')
  say('ANSWER\n' + c.screen().slice(-900))
  await c.turn('Call CronList and reply with the job ids only.')
  say('CRONLIST\n' + c.screen().slice(-300))
  const job = rows(cwd).find((r) => r.ev === 'PostToolUse')?.i.tool_response.id
  const mem = join(homedir(), '.claude/projects', cwd.replace(/[^a-z0-9]/gi, '-'), 'memory'); const dir = join(mem, 'auto-handoff')
  if (!existsSync(dir)) say('NO STATE ' + dir)
  for (const f of readdirSync(dir).filter((f) => f.endsWith('.json'))) { const s = JSON.parse(readFileSync(join(dir, f), 'utf8')); const md = readFileSync(join(dir, f.replace('.json', '.md')), 'utf8')
    say(JSON.stringify({ job, f, loops: s.loops.map((l: any) => [l.id, l.prompt.length, l.prompt.endsWith('SMOKE-END')]), lost: s.lostLoops.length, sessionIsNew: s.session === rows(cwd).at(-1).i.session_id, sameSavedAt: md.includes(s.savedAt), users: s.users.length })) }
  say(readFileSync(join(mem, 'auto-handoff.md'), 'utf8').split('\n').filter((l) => l.startsWith('- ')).join('\n'))
} finally { c.kill() }
process.exit(0)
