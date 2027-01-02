import { join } from 'node:path'
import { Claude, project, say, cronAsk, sleep, rows } from './lab.ts'
const cwd = join(import.meta.dirname, 'runs', process.argv[2])
project(cwd, [['SessionStart', null], ['SessionEnd', null], ['Stop', null], ['PreToolUse', null], ['PostToolUse', null], ['PostToolUseFailure', null], ['PostToolBatch', null], ['UserPromptSubmit', null]], '')
const c = new Claude(cwd); let d: any
try {
  await c.ready()
  await c.turn('Load CronDelete with ToolSearch, then call CronDelete with id "deadbeef". Reply DONE.')
  await c.turn(cronAsk('7 3 * * *', 'KEEP-PROBE'))
  await c.turn('Call the Agent tool once with run_in_background false, subagent_type general-purpose, description "fg-agent", prompt "Load CronCreate with ToolSearch, call it once with cron 9 4 * * *, prompt SUB-PROBE, recurring true. Then run the Bash command: node wait.cjs 1". Then reply DONE.')
  await c.turn('Call CronDelete on the KEEP-PROBE job (CronList shows its id). Reply DONE.')
  // Esc in a turn, then the terminal goes away
  await c.type('Run this Bash command in the foreground: node wait.cjs 30'); await sleep(9000); c.p.write('\x1b'); await sleep(2500)
  say('close terminal'); c.p.kill(); await sleep(6000)
  d = new Claude(cwd, ['--continue']); await d.ready(); await d.turn('Reply PONG.')
  say('closed; alive? ' + (() => { try { process.kill(+c.pid, 0); return true } catch { return false } })())
} finally { c.kill(); d?.kill() }
process.exit(0)
