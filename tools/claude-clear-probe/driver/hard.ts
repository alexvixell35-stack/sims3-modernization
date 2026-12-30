// Live test of the auto-clear mod's hard limit: a real interactive claude in a pseudo-console, with a throwaway
// config folder and a fake API server on localhost. No login, no real tokens, nothing under ~/.claude is touched.
// Usage: node hard.ts <case> <new-run-folder> <mod-folder>   (keep the mod folder a scratch copy: the engine writes types into it)
import { appendFileSync, existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import { createServer } from 'node:http'
import { join, resolve } from 'node:path'
import { createRequire } from 'node:module'
const require = createRequire(import.meta.url)
const pty = require('@lydell/node-pty')
const { Terminal } = require('@xterm/headless')

const [name, dir, modDir] = process.argv.slice(2) as [string, string, string]
const cwd = resolve(dir)
if (existsSync(cwd)) throw new Error(`${cwd} exists: give a new folder`)
const cfg = join(cwd, 'cfg')
const proj = join(cwd, 'proj')
const store = join(cfg, 'projects', proj.replace(/[^a-zA-Z0-9]/g, '-'))
const memory = join(store, 'memory')
const isSoft = name.startsWith('soft')
const t0 = Date.now()
const say = (s: string) => console.log(`[${((Date.now() - t0) / 1000).toFixed(1).padStart(5)}] ${s}`)
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms))

// ---- fake API ----
type Req = { at: number; sid: string; n: number; last: string; all: string }
const reqs: Req[] = []
let handoffHold = 8 // seconds between the written file and READY
let question = 'none'
const textOf = (m: any): string => typeof m.content === 'string' ? m.content : m.content.map((b: any) => b.type === 'text' ? b.text : b.type === 'tool_result' ? `[tool_result] ${typeof b.content === 'string' ? b.content : JSON.stringify(b.content)}` : '').join('\n')
let isHanding = false
async function answer(body: any): Promise<any[]> {
  const msgs = body.messages
  const last = textOf(msgs.at(-1))
  const users = msgs.filter((m: any) => m.role === 'user').map(textOf)
  if (users.some((u: string) => u.includes('SUBAGENT-JOB'))) {
    const s = Number(/SUBAGENT-JOB (\d+)/.exec(users.join('\n'))?.[1])
    await sleep(s * 1000)
    return [{ type: 'text', text: 'AGENT-RESULT-4242' }]
  }
  const start = msgs.findLastIndex((m: any) => m.role === 'user' && textOf(m).includes('Save a handoff now: this conversation'))
  const lastText = msgs.findLastIndex((m: any) => m.role === 'user' && !textOf(m).includes('[tool_result]'))
  if (start >= 0 && start >= lastText) {
    const ask = textOf(msgs[start])
    if (start === msgs.length - 1) {
      isHanding = true
      const file = /^1\. Write (.+?) \(if it exists/m.exec(ask)![1]!
      const mark = /^auto-clear \S+ \w+$/m.exec(ask)![0]
      const ids = /must all be in the file:\n([\s\S]*?)\n2\. In/.exec(ask)![1]
      return [{ type: 'tool_use', id: `toolu_${Date.now()}`, name: 'Write', input: { file_path: file, content: `${mark}\n\n## Loops\nnone\n\n## Agents\n${ids}\n\n## Open questions\n${question}\n\n## Half-done\nnone\n\n## Next\nwait\n` } }]
    }
    writeFileSync(join(cwd, 'writing'), '')
    await sleep(handoffHold * 1000)
    isHanding = false
    return [{ type: 'text', text: 'READY' }]
  }
  const job = /LAUNCH-AGENT (\d+)/.exec(last)
  if (job) return [{ type: 'tool_use', id: `toolu_${Date.now()}`, name: 'Agent', input: { description: 'probe-agent', subagent_type: 'general-purpose', run_in_background: true, prompt: `SUBAGENT-JOB ${job[1]}` } }]
  return [{ type: 'text', text: `OK-${reqs.length}` }]
}
const server = createServer(async (q, res) => {
  let raw = ''
  for await (const c of q) raw += c
  if (!q.url!.startsWith('/v1/messages')) return void res.writeHead(404, { 'content-type': 'application/json' }).end('{}')
  const body = JSON.parse(raw)
  if (q.url!.includes('count_tokens')) return void res.writeHead(200, { 'content-type': 'application/json' }).end('{"input_tokens":5000}')
  const isMain = (body.tools?.length ?? 0) > 3
  const all = body.messages.map(textOf).join('\n')
  if (isMain) {
    const r = { at: Date.now(), sid: String(q.headers['x-claude-code-session-id'] ?? '').slice(0, 8), n: body.messages.length, last: textOf(body.messages.at(-1)), all }
    reqs.push(r)
    appendFileSync(join(cwd, 'requests.jsonl'), JSON.stringify({ t: ((r.at - t0) / 1000).toFixed(1), ...r, all: undefined }) + '\n')
  }
  const content = isMain ? await answer(body) : [{ type: 'text', text: 'probe' }]
  const input = !isMain ? 100 : /FILL-UP/.test(all) ? (isSoft ? 15_000 : 19_000) : 5000
  const usage = { input_tokens: input, output_tokens: 10, cache_creation_input_tokens: 0, cache_read_input_tokens: 0 }
  const stop_reason = content[0].type === 'tool_use' ? 'tool_use' : 'end_turn'
  const msg = { id: `msg_${Date.now()}`, type: 'message', role: 'assistant', model: body.model, content, stop_reason, stop_sequence: null, usage }
  if (!body.stream) return void res.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(msg))
  res.writeHead(200, { 'content-type': 'text/event-stream' })
  const ev = (type: string, d: any) => res.write(`event: ${type}\ndata: ${JSON.stringify({ type, ...d })}\n\n`)
  ev('message_start', { message: { ...msg, content: [], stop_reason: null } })
  content.forEach((b: any, index: number) => {
    ev('content_block_start', { index, content_block: b.type === 'text' ? { type: 'text', text: '' } : { ...b, input: {} } })
    ev('content_block_delta', { index, delta: b.type === 'text' ? { type: 'text_delta', text: b.text } : { type: 'input_json_delta', partial_json: JSON.stringify(b.input) } })
    ev('content_block_stop', { index })
  })
  ev('message_delta', { delta: { stop_reason, stop_sequence: null }, usage })
  ev('message_stop', {})
  res.end()
})
await new Promise<void>(r => server.listen(0, '127.0.0.1', r))
const port = (server.address() as any).port

// ---- throwaway project and config ----
mkdirSync(join(proj, '.claude/skills/handoff'), { recursive: true })
mkdirSync(join(proj, '.claude/hooks'))
mkdirSync(memory, { recursive: true })
writeFileSync(join(memory, 'MEMORY.md'), '- [Live handoff](handoff-live.md) — READ FIRST (newest)\n')
writeFileSync(join(proj, '.claude/skills/handoff/SKILL.md'), '---\nname: handoff\ndescription: Probe handoff.\n---\nHANDOFF-SKILL $ARGUMENTS\n')
// stands in for the auto-handoff hook: says which session saved, and when
writeFileSync(join(proj, '.claude/hooks/stub.mjs'), `import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
const e = JSON.parse(readFileSync(0, 'utf8'))
if (e.hook_event_name === 'SessionEnd') {
  writeFileSync(${JSON.stringify(join(cwd, 'ending'))}, '')
  await new Promise(r => setTimeout(r, ${name === 'pendingend' ? 6000 : 0}))
} else {
  const mem = join(dirname(e.transcript_path), 'memory'), now = new Date(), savedAt = now.toISOString()
  mkdirSync(join(mem, 'auto-handoff'), { recursive: true })
  writeFileSync(join(mem, 'auto-handoff/1-1.md'), '---\\nsession: ' + e.session_id + '\\nsavedAt: ' + savedAt + '\\n---\\n')
  writeFileSync(join(mem, 'auto-handoff/1-1.json'), JSON.stringify({ session: e.session_id, savedAt, liveAt: +now }))
  writeFileSync(join(mem, 'auto-handoff.md'), '- session ' + e.session_id + ' pid 1 savedAt ' + savedAt + ': auto-handoff/1-1.md (0 loops)\\n')
}
`)
const hook = [{ hooks: [{ type: 'command', command: 'node "$CLAUDE_PROJECT_DIR/.claude/hooks/stub.mjs"', timeout: 20 }] }]
writeFileSync(join(proj, '.claude/settings.json'), JSON.stringify({ hooks: { Stop: hook, SessionEnd: hook, SessionStart: hook } }))
const key = proj.replace(/\\/g, '/')
writeFileSync(join(cfg, '.claude.json'), JSON.stringify({ hasCompletedOnboarding: true, theme: 'dark', numStartups: 5, projects: { [key]: { hasTrustDialogAccepted: true, hasCompletedProjectOnboarding: true } } }))
const env: Record<string, string> = Object.fromEntries(Object.entries(process.env).filter(([k]) => !/^(CLAUDE|ANTHROPIC|AUTO_CLEAR)|TOKEN|SECRET|PASSWORD|API_KEY/i.test(k))) as any
Object.assign(env, {
  TERM: 'xterm-256color', CLAUDE_CONFIG_DIR: cfg, ANTHROPIC_BASE_URL: `http://127.0.0.1:${port}`, ANTHROPIC_AUTH_TOKEN: 'fake',
  CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC: '1', DISABLE_AUTOUPDATER: '1', CLAUDE_CODE_SESSIONEND_HOOKS_TIMEOUT_MS: '15000',
  AUTO_CLEAR_TOKENS: '10000', AUTO_CLEAR_HARD_TOKENS: '18000', AUTO_CLEAR_WINDOW_MS: '15000', AUTO_CLEAR_RETRY_MS: '20000',
})

// ---- terminal ----
const term = new Terminal({ cols: 140, rows: 45, allowProposedApi: true })
const probe = resolve(import.meta.dirname, '../mod')
const p = pty.spawn(execFileSync('where', ['claude'], { encoding: 'utf8', windowsHide: true }).split(/\r?\n/)[0],
  ['--model', 'claude-haiku-4-5', '--strict-mcp-config', '--debug-file', join(cwd, 'debug.log'), '--allowedTools', 'Write', 'Read', 'Edit', 'Agent',
    '--plugin-dir', resolve(modDir), ...(name === 'veto' ? ['--plugin-dir', probe] : [])],
  { cwd: proj, env, cols: 140, rows: 45, name: 'xterm-256color' })
p.onData((d: string) => term.write(d))
term.onData((d: string) => p.write(d))
const screen = () => Array.from({ length: 45 }, (_, i) => term.buffer.active.getLine(term.buffer.active.baseY + i)?.translateToString(true) ?? '').filter(l => l.trim()).join('\n')
async function until(what: string, test: () => boolean, s = 40) {
  for (const end = Date.now() + s * 1000; Date.now() < end; await sleep(100)) if (test()) { say(`ok: ${what}`); return true }
  say(`TIMEOUT: ${what}\n${screen()}`)
  return false
}
async function type(text: string, enter = true) { say(`type: ${JSON.stringify(text).slice(0, 150)}`); p.write(text); await sleep(400); if (enter) p.write('\r') }
const paste = (text: string) => type(`\x1b[200~${text}\x1b[201~`)
const first = () => reqs[0]?.sid
const isCleared = () => reqs.some(r => r.sid !== first())
const inNew = (s: string) => reqs.some(r => r.sid !== first() && r.last.includes(s))
const inOld = (s: string) => reqs.some(r => r.sid === first() && r.last.includes(s))
const attempts = () => { try { return readFileSync(join(store, 'auto-clear/attempts.json'), 'utf8') } catch { return 'none' } }
const check = (what: string, ok: boolean) => say(`${ok ? 'PASS' : 'FAIL'}: ${what}`)
const writing = () => until('handoff turn under way', () => existsSync(join(cwd, 'writing')), 40)
const ready = () => until('READY sent', () => existsSync(join(cwd, 'writing')) && !isHanding, 40)
const words = 'Use  plan B, not "A" $1 & ünï <b>'
const block = Array.from({ length: 30 }, (_, i) => `pasted line ${i}  "x" $${i}`).join('\n')
async function arrives(...texts: string[]) {
  await until('cleared', isCleared, 60)
  for (const t of texts) check(`arrives in the new conversation: ${JSON.stringify(t).slice(0, 60)}`, await until('arrival', () => inNew(t), 45))
  for (const t of texts) check('sent once there', reqs.filter(r => r.sid !== first() && r.last.includes(t) && !r.last.includes('HANDOFF-SKILL')).length === 1)
  for (const t of texts) check('not in the old conversation', !inOld(t))
}

const cases: Record<string, () => Promise<unknown>> = {
  async hard() {
    await type('FILL-UP'); await ready(); const at = Date.now()
    await until('cleared', isCleared, 40)
    const s = (reqs.find(r => r.sid !== first())!.at - at) / 1000
    check(`clear and /handoff ${s.toFixed(1)} s after READY, window 15 s`, s < 12)
    check('/handoff ran in the new conversation', inNew('HANDOFF-SKILL')); await sleep(15000)
    check('one clear only', new Set(reqs.map(r => r.sid)).size === 2)
  },
  async during() { await type('FILL-UP'); await writing(); await type(words); await arrives(words) },
  async paste() { await type('FILL-UP'); await writing(); await paste(block); await arrives(block) },
  async two() { await type('FILL-UP'); await writing(); await type('first message 111'); await sleep(1000); await type('second message 222'); await arrives('first message 111', 'second message 222') },
  async agent() {
    handoffHold = 14
    await type('FILL-UP LAUNCH-AGENT 14'); await writing()
    await arrives('AGENT-RESULT-4242')
  },
  async pending() { handoffHold = 3; await type('FILL-UP'); await ready(); await type(words); await arrives(words) },
  async pendingend() { handoffHold = 3; await type('FILL-UP'); await until('SessionEnd hook runs', () => existsSync(join(cwd, 'ending')), 60); await type(words); await arrives(words) },
  async question() {
    question = 'Tea or coffee? (a) tea (b) coffee'
    await type('FILL-UP'); await until('cleared', isCleared, 60)
    check('question is in the /handoff prompt', inNew(question)); check('question is on the screen', screen().includes('Tea or coffee?'))
  },
  async draft() {
    await type('FILL-UP'); await writing(); await type('half typed', false); await ready(); await sleep(20000)
    check('no clear while a prompt is half typed', !isCleared()); check('the draft is still there', screen().includes('half typed'))
    p.write('\x15'); await until('cleared once the prompt is empty', isCleared, 90)
  },
  async soft() {
    await type('FILL-UP'); await ready(); const at = Date.now()
    await until('countdown shown', () => /auto-clear in \d+ s/.test(screen()), 15)
    await until('cleared', isCleared, 60)
    const s = (reqs.find(r => r.sid !== first())!.at - at) / 1000
    check(`cleared ${s.toFixed(1)} s after READY, window 15 s`, s >= 14)
  },
  async softmsg() {
    await type('FILL-UP'); await until('countdown shown', () => /auto-clear in \d+ s/.test(screen()), 60)
    await type(words); check('enters the old conversation', await until('arrival', () => inOld(words), 10)); await sleep(15000)
    check('postponed, no clear', !isCleared() && attempts().includes('postponed'))
  },
  async softagent() {
    handoffHold = 3
    await type('FILL-UP LAUNCH-AGENT 20'); await until('countdown shown', () => /auto-clear in \d+ s/.test(screen()), 60)
    check('report enters the old conversation', await until('arrival', () => inOld('AGENT-RESULT-4242'), 30)); await sleep(5000)
    check('postponed, no clear', !isCleared() && attempts().includes('postponed'))
  },
  async veto() {
    writeFileSync(join(proj, 'probe-cmd.json'), JSON.stringify({ op: 'veto', args: true }))
    await until('veto taken', () => !existsSync(join(proj, 'probe-cmd.json')), 10)
    await type('FILL-UP'); await writing(); await type(words)
    check('message goes to the old conversation', await until('arrival', () => inOld(words), 60)); await sleep(3000)
    check('no clear', !isCleared()); check('mod stopped itself', /"stopped"/.test(attempts()))
  },
  async esc() {
    await type('FILL-UP'); await writing(); await type(words); await sleep(1500); p.write('\x1b'); await sleep(4000); await type('go on')
    check('message goes to the old conversation', await until('arrival', () => inOld(words), 45)); await sleep(8000)
    check('no clear', !isCleared()); check('sent once', reqs.filter(r => r.last.includes(words)).length === 1)
  },
  async status() { await type('FILL-UP'); await writing(); await type('/auto-clear status'); await until('cleared', isCleared, 60); check('status did not postpone', !attempts().includes('postponed')) },
}
const stop = () => { try { execFileSync('taskkill', ['/T', '/F', '/PID', String(p.pid)], { stdio: 'ignore', windowsHide: true }) } catch {} }
setTimeout(() => { say('hard stop after 4 min'); stop(); process.exit(1) }, 240_000)
try {
  for (let i = 0; i < 40 && !(p.pid > 0); i++) await sleep(250)
  say(`case ${name}, pid ${p.pid}`)
  if (!(await until('prompt', () => existsSync(join(memory, 'auto-handoff.md')) && /❯/.test(screen()), 60))) throw new Error('VOID: no session')
  await sleep(2500)
  await cases[name]!()
} catch (err) { say(`VOID: ${String(err)}`) } finally {
  for (const r of reqs) console.log(`  ${((r.at - t0) / 1000).toFixed(1)} ${r.sid} n=${r.n} ${JSON.stringify(r.last.replace(/<system-reminder>[\s\S]*?<\/system-reminder>/g, '')).slice(0, 150)}`)
  writeFileSync(join(cwd, 'screen.txt'), screen()); writeFileSync(join(cwd, 'result-attempts.json'), attempts())
  const left = existsSync(join(store, 'auto-clear')) ? readdirSync(join(store, 'auto-clear')).filter(f => f.startsWith('held-')).map(f => `${f.slice(0, 13)} ${readFileSync(join(store, 'auto-clear', f), 'utf8')}`) : []
  say(`held files: ${left.join(' | ').slice(0, 300) || 'none'}`)
  stop(); say('end')
}
process.exit(0)
