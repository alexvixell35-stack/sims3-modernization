import { join } from 'node:path'; import { readFileSync, writeFileSync } from 'node:fs'; import { spawnSync, execFileSync } from 'node:child_process'
import { Claude, project, rows, sleep, env } from './lab.ts'
const cwd = join(import.meta.dirname, 'runs', process.argv[2])
project(cwd, [['SessionStart', null], ['SessionEnd', null], ['Stop', null]], '')
const f = join(cwd, '.claude/settings.json'); writeFileSync(f, readFileSync(f, 'utf8').replaceAll('probe-hook.cjs', 'probe-hook2.cjs'))
const c = new Claude(cwd)
try {
  await c.ready(); await c.turn('Reply PONG.')
  console.log('os start', execFileSync('powershell.exe', ['-NoProfile', '-Command', `(Get-Process -Id ${Number(c.pid)}).StartTime.ToFileTimeUtc()`], { encoding: 'utf8', windowsHide: true }).trim())
  for (const [n, e] of [['plain', env], ['nested', { ...env, CLAUDE_CODE_ENTRYPOINT: 'cli', CLAUDE_PID: c.pid, CLAUDECODE: '1' }]] as any) {
    const r = spawnSync('claude', ['-p', 'Reply PONG.', '--model', 'haiku', '--strict-mcp-config'], { cwd, env: e, encoding: 'utf8', shell: true, timeout: 90000, input: '', windowsHide: true }); console.log(n, r.status, r.stdout.slice(0, 80))
  }
} finally { c.kill() }
for (const r of rows(cwd)) console.log(r.t.slice(14, 23), r.ev, r.env.pid, r.env.entry, r.i.session_id.slice(0, 4), JSON.stringify(r.s))
process.exit(0)
