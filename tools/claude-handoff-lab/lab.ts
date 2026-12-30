// Drives real interactive Claude Code sessions (Haiku) in pseudo-consoles it owns. A module: scenarios import it.
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import { join } from 'node:path'
import { createRequire } from 'node:module'
const require = createRequire(import.meta.url)
const pty = require('@lydell/node-pty')
const { Terminal } = require('@xterm/headless')
export const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms))
export const say = (s: string) => console.log(`[${new Date().toISOString().slice(11, 23)}] ${s}`)
export const env = Object.fromEntries(Object.entries(process.env).filter(([k]) => !/^(CLAUDE|ANTHROPIC_MODEL)/.test(k)))
const exe = execFileSync('where', ['claude'], { encoding: 'utf8', windowsHide: true }).split(/\r?\n/)[0]
export const TOOLS = ['Bash(node wait.cjs:*)', 'Agent', 'CronCreate', 'CronList', 'CronDelete', 'ScheduleWakeup', 'ToolSearch']
export function project(cwd: string, hooks: [string, string | null][], command: string) {
  if (existsSync(cwd)) throw new Error(`${cwd} exists`)
  mkdirSync(join(cwd, '.claude'), { recursive: true })
  writeFileSync(join(cwd, 'wait.cjs'), "const s=+process.argv[2];setTimeout(()=>console.log('waited',s),s*1000)\n")
  const h: any = {}
  const log = `node "${join(import.meta.dirname, 'probe-hook.cjs').replaceAll('\\', '/')}"`
  for (const [ev, matcher] of hooks) h[ev] = [{ ...(matcher ? { matcher } : {}), hooks: [log, ...(command ? [command] : [])].map((c) => ({ type: 'command', command: c, timeout: 20 })) }]
  writeFileSync(join(cwd, '.claude/settings.json'), JSON.stringify({ hooks: h }, null, 1))
}
export const rows = (cwd: string): any[] => existsSync(join(cwd, 'hooks.log')) ? readFileSync(join(cwd, 'hooks.log'), 'utf8').trim().split('\n').map((l) => JSON.parse(l)) : []
export class Claude {
  p: any; term = new Terminal({ cols: 140, rows: 45, allowProposedApi: true }); cwd: string
  constructor(cwd: string, extra: string[] = []) {
    this.cwd = cwd
    this.p = pty.spawn(exe, ['--model', 'haiku', '--strict-mcp-config', '--permission-mode', 'default', '--allowedTools', ...TOOLS, ...extra], { cwd, env, cols: 140, rows: 45, name: 'xterm-256color' })
    this.p.onData((d: string) => this.term.write(d)); this.term.onData((d: string) => this.p.write(d))
  }
  screen() { const b = this.term.buffer.active; return Array.from({ length: 45 }, (_, i) => b.getLine(b.baseY + i)?.translateToString(true) ?? '').filter((l) => l.trim()).join('\n') }
  n(ev: string) { return rows(this.cwd).filter((r) => r.ev === ev && r.env?.pid === this.pid && !r.i.agent_id).length }
  pid = ''
  async until(name: string, test: () => boolean, s = 60) {
    for (const end = Date.now() + s * 1000; Date.now() < end; await sleep(200)) if (test()) return true
    say(`TIMEOUT: ${name}\n${this.screen()}`); return false
  }
  async ready() {
    const n0 = rows(this.cwd).length; let trusted = false
    for (let i = 0; i < 200; i++) {
      await sleep(400)
      const r = rows(this.cwd).slice(n0).find((x) => x.ev === 'SessionStart' && x.env.entry === 'cli' && !Claude.used.has(x.env.pid))
      if (r) { this.pid = r.env.pid; Claude.used.add(this.pid); await sleep(2500); say(`session pid ${this.pid} id ${r.i.session_id} source ${r.i.source}`); return }
      if (!trusted && /Trust this folder/.test(this.screen())) {
        if (!this.screen().replace(/\s/g, '').includes(this.cwd.replace(/\s/g, ''))) throw new Error('trust prompt for another folder')
        for (let k = 0; k < 8 && !/❯ Yes, I trust/.test(this.screen()); k++) { await sleep(1000); if (/❯ No, exit/.test(this.screen())) this.p.write('\x1b[B'); await sleep(500) }
        if (!/❯ Yes, I trust/.test(this.screen())) throw new Error('trust prompt not as expected')
        this.p.write('\r'); trusted = true
      }
    }
    throw new Error('no session\n' + this.screen())
  }
  static used = new Set<string>()
  async type(text: string) { say(`type: ${text.slice(0, 110)}`); if (text.length > 200) { this.p.write('\x1b[200~' + text + '\x1b[201~') } else this.p.write(text); await sleep(900); this.p.write('\r') }
  async turn(text: string, s = 120) { const n = this.n('Stop'); await this.type(text); const ok = await this.until('turn', () => this.n('Stop') > n, s); await sleep(1200); return ok }
  async clear() { const n = this.n('SessionStart'); await this.type('/clear'); await this.until('cleared', () => this.n('SessionStart') > n, 20); await sleep(1500) }
  /** Only a process this class started: the pid comes from its own hook. */
  kill() { try { execFileSync('taskkill', ['/T', '/F', '/PID', this.pid || String(this.p.pid)], { stdio: 'ignore', windowsHide: true }) } catch {} }
}
export const agentAsk = (s: number, name = 'probe-agent') => `Call the Agent tool once with run_in_background true, subagent_type general-purpose, description "${name}", prompt "Run this one Bash command in the foreground with timeout 300000: node wait.cjs ${s} . Then reply AGENT-DONE." Then end your turn at once with the word LAUNCHED.`
export const cronAsk = (cron: string, prompt: string, recurring = true) => `Use CronCreate (load it with ToolSearch first) exactly once: cron "${cron}", recurring ${recurring}, and as prompt exactly the text between the markers, unchanged.\n<<<${prompt}>>>\nThen reply with the job id only.`
