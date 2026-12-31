import { join } from 'node:path'
import { Claude, project, rows, sleep, say, agentAsk, cronAsk } from './lab.ts'
const cwd = join(import.meta.dirname, 'runs', process.argv[2])
project(cwd, [['SessionStart', null], ['SessionEnd', null], ['Stop', null], ['PostToolUse', 'CronCreate|CronDelete|ScheduleWakeup|Agent'], ['PostToolUseFailure', 'CronDelete|CronCreate|Agent']], '')
const c = new Claude(cwd); let d: Claude | null = null
setTimeout(() => { say('hard stop'); c.kill(); d?.kill(); process.exit(1) }, 560_000)
try {
  await c.ready()
  await c.turn('Reply PONG.')
  const long = 'LONG-PROBE ' + Array.from({ length: 150 }, (_, i) => 'word' + i).join(' ') + ' LONG-END'
  await c.turn(cronAsk('7 3 * * *', long))
  await c.turn(cronAsk('0 5 1 1 *', 'ONESHOT-PROBE', false))
  await c.turn(agentAsk(45))
  await c.turn('Use ScheduleWakeup (load it with ToolSearch) once: delaySeconds 3000, reason "probe", prompt "WAKE-PROBE". Then reply DONE.')
  await c.clear()
  await c.turn('Call CronList, then reply with the number of jobs.')
  const job = /"id":"(\w+)"/.exec(JSON.stringify(rows(cwd).filter((r) => r.ev === 'PostToolUse' && r.i.tool_name === 'CronCreate').map((r) => r.i.tool_response)))?.[1]
  say('agent end wait'); await sleep(40000)
  await c.turn('Use CronDelete (load with ToolSearch) with id "deadbeef". Whatever the result, reply DONE.')
  const sid = rows(cwd).filter((r) => r.i?.session_id).at(-1).i.session_id
  say('kill'); c.kill(); await sleep(2500)
  d = new Claude(cwd, ['--resume', sid]); await d.ready()
  await d.turn('Call CronList, then use CronDelete on every job it lists. Then reply DONE.')
  await d.turn('Reply PONG.')
  await d.type('/exit'); await sleep(22000)
} finally { c.kill(); d?.kill() }
process.exit(0)
