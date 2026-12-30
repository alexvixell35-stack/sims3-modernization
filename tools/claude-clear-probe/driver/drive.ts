// Drives one interactive Claude Code session in a pseudo-console it owns, with the probe mod loaded.
// Usage: node drive.ts <scenario> <run-folder>   (scenarios: see the table below; the folder is made fresh)
import { cpSync, mkdirSync, readdirSync, statSync, writeFileSync, readFileSync, existsSync, renameSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import { dirname, join, resolve } from 'node:path'
import { homedir } from 'node:os'
import { createRequire } from 'node:module'
import { cleanGitEnv } from '../../git-env.ts'
const require = createRequire(import.meta.url)
const pty = require('@lydell/node-pty')
const { Terminal } = require('@xterm/headless')

const [scenario, dir] = process.argv.slice(2)
const cwd = resolve(dir)
// mutant: ["existing run folder accepted", "if (existsSync(cwd)) throw", "if (false) throw"]
// mutant: ["folder error message changed", "exists: give a new folder", "exists"]
if (existsSync(cwd)) throw new Error(`${cwd} exists: give a new folder`)
const mod = join(dirname(import.meta.dirname), 'mod')
mkdirSync(join(cwd, '.claude/skills/handoff'), { recursive: true })
writeFileSync(join(cwd, '.claude/skills/handoff/SKILL.md'), '---\nname: handoff\ndescription: Probe handoff.\n---\nReply with exactly: HANDOFF-RAN $ARGUMENTS\nUse no tools.\n')
if (scenario === 'autodup') writeFileSync(join(cwd, '.claude/skills/handoff/SKILL.md'), '---\nname: handoff\ndescription: Probe handoff.\n---\nCall CronCreate (load it with ToolSearch if needed) exactly once: cron "7 3 * * *", recurring true, prompt "CRON-PROBE". Then reply with exactly: HANDOFF-RAN\n')
writeFileSync(join(cwd, 'wait.cjs'), "const s=+process.argv[2];setTimeout(()=>{console.log('waited',s);require('fs').writeFileSync('waited-'+s,'')},s*1000)\n")

const env = Object.fromEntries(Object.entries(process.env).filter(([k]) => !/^(CLAUDE|ANTHROPIC_MODEL)/.test(k)))
// auto*: the real auto-clear mod next to the probe, with a stub for the auto-handoff hook's state file
const isAuto = scenario.startsWith('auto')
const memory = join(homedir(), '.claude/projects', cwd.replace(/[^a-zA-Z0-9]/g, '-'), 'memory')
if (isAuto) {
  const hook = `import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
const e = JSON.parse(readFileSync(0, 'utf8'))
if (!e.agent_id && !/SessionEnd|PostToolUse/.test(e.hook_event_name)) {
  const mem = join(dirname(e.transcript_path), 'memory'), now = new Date(), savedAt = now.toISOString()
  mkdirSync(join(mem, 'auto-handoff'), { recursive: true })
  writeFileSync(join(mem, 'auto-handoff/1-1.md'), '---\\nsession: ' + e.session_id + '\\nsavedAt: ' + savedAt + '\\n---\\n')
  writeFileSync(join(mem, 'auto-handoff/1-1.json'), JSON.stringify({ session: e.session_id, savedAt, liveAt: +now }))
  writeFileSync(join(mem, 'auto-handoff.md'), '- session ' + e.session_id + ' pid 1 savedAt ' + savedAt + ': auto-handoff/1-1.md (0 loops)\\n')
}
`
  mkdirSync(join(cwd, '.claude/hooks'), { recursive: true })
  writeFileSync(join(cwd, '.claude/hooks/auto-handoff.ts'), scenario === 'autoreal' ? readFileSync(join(process.env.REPO!, '.claude/hooks/auto-handoff.ts')) : hook)
  // autoreal: the real hook v2 and the real skill, copied; the hook takes its memory folder from where it lies
  const repo = process.env.REPO ?? ''
  if (scenario === 'autoreal') cpSync(join(repo, '.claude/skills/handoff/SKILL.md'), join(cwd, '.claude/skills/handoff/SKILL.md'))
  const run = [{ hooks: [{ type: 'command', command: 'node "$CLAUDE_PROJECT_DIR/.claude/hooks/auto-handoff.ts"', timeout: 20 }] }]
  writeFileSync(join(cwd, '.claude/settings.json'), JSON.stringify({ hooks: { Stop: run, SessionEnd: run, SessionStart: run, PostToolUse: run.map(r => ({ matcher: 'CronCreate|CronDelete|ScheduleWakeup|Agent', ...r })) } }))
  if (scenario === 'autoreal') { // with the orchestrator guard as in the repo
    cpSync(join(repo, '.claude/hooks/orchestrator-guard.ts'), join(cwd, '.claude/hooks/orchestrator-guard.ts'))
    const settings = JSON.parse(readFileSync(join(cwd, '.claude/settings.json'), 'utf8'))
    settings.hooks.PreToolUse = [{ matcher: 'Bash|PowerShell|Edit|Write|NotebookEdit|Read|Grep|Glob|Agent|SendMessage|Monitor', hooks: [{ type: 'command', command: 'node "$CLAUDE_PROJECT_DIR/.claude/hooks/orchestrator-guard.ts"', timeout: 10 }] }]
    writeFileSync(join(cwd, '.claude/settings.json'), JSON.stringify(settings))
  }
  execFileSync('git', ['init', '-q'], { cwd, env: cleanGitEnv({ ...process.env }), windowsHide: true })
  mkdirSync(memory, { recursive: true }); writeFileSync(join(memory, 'MEMORY.md'), '- [Old](old.md) fact\n')
  // 1000 tokens: every session is over the limit, the new one after the clear too
  Object.assign(env, { AUTO_CLEAR_TOKENS: '1000', AUTO_CLEAR_WINDOW_MS: '10000', AUTO_CLEAR_RETRY_MS: '20000' })
}
if (scenario === 'autoenv') env.AUTO_CLEAR = '0'
if (scenario === 'autodefaults') for (const k of ['AUTO_CLEAR_TOKENS', 'AUTO_CLEAR_WINDOW_MS', 'AUTO_CLEAR_RETRY_MS']) delete env[k]
if (scenario === 'autopermlate') env.AUTO_CLEAR_WINDOW_MS = '30000' // the prompt must come inside the window
if (scenario === 'autocross') env.AUTO_CLEAR_TOKENS = process.env.LIMIT ?? '64000' // above a fresh session, below one that read big.txt
if (scenario === 'autowindow') delete env.AUTO_CLEAR_WINDOW_MS
if (scenario === 'autopauseclear') { // the old conversation must still be there when the retry pause of 20 s ends
  writeFileSync(join(cwd, 'slow-end.cjs'), "setTimeout(() => require('fs').writeFileSync('slow-end-ran', ''), 28000)\n")
  const settings = JSON.parse(readFileSync(join(cwd, '.claude/settings.json'), 'utf8'))
  settings.hooks.SessionEnd.push({ hooks: [{ type: 'command', command: 'node slow-end.cjs', timeout: 45 }] })
  writeFileSync(join(cwd, '.claude/settings.json'), JSON.stringify(settings))
  env.CLAUDE_CODE_SESSIONEND_HOOKS_TIMEOUT_MS = '45000'
}
if (scenario === 'autopausecompact') Object.assign(env, { AUTO_CLEAR_TOKENS: process.env.LIMIT ?? '64000', AUTO_CLEAR_RETRY_MS: '8000' })
if (scenario === 'autolateshell') writeFileSync(join(cwd, 'wait.cjs'), "const fs=require('fs'),a=process.argv[2];if(a==='asked'){const i=setInterval(()=>{if(fs.existsSync('asked')){clearInterval(i);console.log('asked')}},200)}else setTimeout(()=>{console.log('waited',a);fs.writeFileSync('waited-'+a,'')},a*1000)\n")
if (scenario === 'autoswap') { // installed as in the main checkout: a local marketplace read in place
  cpSync(resolve(import.meta.dirname, '../../../.claude/mods/auto-clear'), join(cwd, 'market/auto-clear'), { recursive: true })
  mkdirSync(join(cwd, 'market/.claude-plugin'))
  writeFileSync(join(cwd, 'market/.claude-plugin/marketplace.json'), JSON.stringify({ name: 'ts3-swap-probe', owner: { name: 'local' }, plugins: [{ name: 'auto-clear', source: './auto-clear', description: 'probe' }] }))
  writeFileSync(join(cwd, '.claude/settings.local.json'), JSON.stringify({ enabledPlugins: { 'auto-clear@ts3-swap-probe': true }, extraKnownMarketplaces: { 'ts3-swap-probe': { source: { source: 'directory', path: join(cwd, 'market') } } } }))
  env.AUTO_CLEAR_TOKENS = '900000' // it must only answer its status
}
const term = new Terminal({ cols: 140, rows: 45, allowProposedApi: true })
const t0 = Date.now()
const say = (s: string) => console.log(`[${new Date().toISOString().slice(11, 23)}] ${s}`)
const start = (extra: string[]) => {
  const p = pty.spawn(execFileSync('where', ['claude'], { encoding: 'utf8', windowsHide: true }).split(/\r?\n/)[0],
    ['--model', 'haiku', '--strict-mcp-config', '--permission-mode', process.env.MODE ?? 'default', '--debug-file', join(cwd, 'debug.log'),
      '--allowedTools', 'Bash(node wait.cjs:*)', 'Agent', 'CronCreate', 'CronList', ...(isAuto && scenario !== 'autoswap' ? ['--plugin-dir', resolve(import.meta.dirname, '../../../.claude/mods/auto-clear')] : []), ...extra],
    { cwd, env, cols: 140, rows: 45, name: 'xterm-256color' })
  p.onData((d: string) => term.write(d))
  term.onData((d: string) => p.write(d)) // answers to terminal queries
  return p
}
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms))
const screen = () => Array.from({ length: 45 }, (_, i) => term.buffer.active.getLine(term.buffer.active.baseY + i)?.translateToString(true) ?? '').filter(l => l.trim()).join('\n')
let seen: any[] = []
const rows = () => { // the probe rewrites the file: a read in the middle of a write keeps the last good rows
  try { seen = readFileSync(join(cwd, 'probe.log'), 'utf8').trim().split('\n').map(l => JSON.parse(l)) } catch {}
  return seen
}
async function until(name: string, test: () => boolean, s = 60) {
  for (const end = Date.now() + s * 1000; Date.now() < end; await sleep(250)) if (test()) { say(`ok: ${name}`); return true }
  say(`TIMEOUT: ${name}\n${screen()}`)
  return false
}
const count = (what: string, f = (_: any) => true) => rows().filter(r => r.what === what && f(r.data)).length
async function cmd(op: string, args?: unknown) {
  writeFileSync(join(cwd, 'probe-cmd.json'), JSON.stringify({ op, args }))
  await until(`mod took ${op}`, () => !existsSync(join(cwd, 'probe-cmd.json')), 10)
}
async function type(text: string, enter = true) { say(`type: ${text}`); p.write(text); await sleep(600); if (enter) p.write('\r') }
async function turn(text: string, s = 90) {
  const n = count('turn.complete', d => !d.agentId)
  await type(text)
  return until('main turn done', () => count('turn.complete', d => !d.agentId) > n, s)
}
const agentPrompt = (s: number) => `Call the Agent tool once with run_in_background true, subagent_type general-purpose, description "probe-agent", prompt "Run this one Bash command in the foreground with timeout 120000: node wait.cjs ${s} . Then reply AGENT-DONE." Then end your turn at once with the word LAUNCHED. Do not wait for it.`

const scenarios: Record<string, () => Promise<unknown>> = {
  async smoke() { await turn('Reply with the word PONG.'); await cmd('snap'); await sleep(1500) },
  // Q1: a clear (or session.load) while a background agent runs; then handoff
  async clear() { await swap('clear') },
  async load() { await swap('load') },
  // Q2: the veto, on an idle session and on a clear already queued behind a running turn
  async veto() {
    await turn('Remember the word KIWI. Reply OK.')
    for (const op of ['clear', 'load']) {
      await cmd('veto', true); await cmd(op)
      await until(`${op} settled`, () => count(`${op} resolved`) + count(`${op} rejected`) > 0, 15)
    }
    await cmd('veto', false)
    await type('Run this Bash command in the foreground: node wait.cjs 12 . Then reply DONE.')
    await until('turn runs', () => count('turn.start', d => !d.agentId) > 1, 20); await sleep(4000)
    await cmd('load'); await sleep(1000) // under a turn
    await cmd('clear'); await sleep(1500); await cmd('veto', true)
    await until('queued clear settled', () => count('clear resolved') + count('clear rejected') > 1, 60)
    await turn('Which word did I ask you to remember? One word.')
    await type('/clear'); await sleep(3000) // typed by the person, veto still on
    say(`screen:\n${screen()}`)
    await cmd('veto', false); await cmd('clear')
    await until('unvetoed clear ran', () => count('session.end') > 1, 20); await sleep(2000)
    await turn('Which word did I ask you to remember? One word, or NONE.')
  },
  // The whole cycle, with a loop and a running agent; then no second clear although the new session is over the limit
  async auto() {
    await type('Use CronCreate (load it with ToolSearch if needed) once: cron "7 3 * * *", recurring true, prompt "CRON-PROBE". Then: ' + agentPrompt(90))
    await until('cleared', () => count('session.end', d => d.reason === 'clear') > 0, 200)
    await until('handoff turn done', () => count('turn.complete', d => /HANDOFF-RAN/.test(d.answer)) > 0, 60)
    await sleep(45000)
    say(`clears: ${count('session.end', d => d.reason === 'clear')} (want 1)`)
    say(`screen:\n${screen()}`)
    const live = join(memory, 'handoff-live.md')
    say(`handoff-live.md:\n${existsSync(live) ? readFileSync(live, 'utf8') : 'MISSING'}\nMEMORY.md:\n${readFileSync(join(memory, 'MEMORY.md'), 'utf8')}`)
  },
  // The stub /handoff makes the loop a second time: the mod must stop itself, also after a restart
  async autodup() {
    await type('Use CronCreate (load it with ToolSearch if needed) once: cron "7 3 * * *", recurring true, prompt "CRON-PROBE". Then reply OK.')
    if (!(await until('cleared', () => clears() > 0, 200))) return shot()
    await until('stopped itself', () => existsSync(record) && !!JSON.parse(readFileSync(record, 'utf8')).stopped, 120)
    shot(); stop(); await sleep(3000)
    const n = asks(), boots = count('session.start')
    p = start(['--plugin-dir', mod])
    await until('second start', () => count('session.start') > boots, 60); await sleep(3000); shot()
    await turn('Reply with the word PONG.'); await sleep(30000)
    say(`after the restart: asks ${asks() - n} (want 0), clears ${clears()} (want 1)`)
    await ask('/auto-clear status', false)
    say(`attempts.json:\n${readFileSync(record, 'utf8')}`)
    await ask('/auto-clear on', false); say(`stopped after on: ${JSON.stringify(JSON.parse(readFileSync(record, 'utf8')).stopped)} (want undefined)`)
  },
  // Case 10: real hook, real handoff skill, a loop and a running agent
  async autoreal() {
    fakeStatus('## Standing')
    const states = () => readdirSync(join(memory, 'auto-handoff')).filter(f => f.endsWith('.json')).map(f => readFileSync(join(memory, 'auto-handoff', f), 'utf8'))
    await type('Use CronCreate (load it with ToolSearch if needed) once: cron "' + (process.env.CRON ?? '7 3 * * *') + '", recurring true, prompt "CRON-PROBE: reply with the word TICK". Then: ' + agentPrompt(90))
    if (!(await until('cleared', () => clears() > 0, 240))) return shot()
    await until('handoff turn done', () => { const r = rows(); return r.slice(r.findLastIndex(x => x.what === 'session.end') + 1).some(x => x.what === 'turn.complete' && !x.data.agentId) }, 180)
    await sleep(+(process.env.IDLE ?? 60) * 1000); shot()
    await ask('Call CronList. Reply with the id and prompt of every loop it shows, and name the background agent from before the clear.')
    say(`clears ${clears()} (want 1), lost notice ${/handoff did not run/.test(screen())} (want false)`)
    say(`STATUS.md ${statSync(join(cwd, 'STATUS.md')).size} bytes, archives ${archives().length} (want 1)`)
    await turn('Use the Bash tool to run: npm run build . Reply with the error text if it is refused.') // the guard is on
    await ask('/auto-clear status', false)
    say(`attempts.json:\n${readFileSync(record, 'utf8')}`)
    for (const s of states()) { const j = JSON.parse(s); say(`state: session ${j.session} savedAt ${j.savedAt} live ${j.liveAt === Date.parse(j.savedAt)} loops ${JSON.stringify(j.loops.map((l: any) => [l.id, l.prompt]))} lost ${j.lostLoops.length} agents ${j.agents.length}`) }
    say(`handoff-live.md:\n${readFileSync(join(memory, 'handoff-live.md'), 'utf8')}`)
  },
  // A draft holds the countdown; a prompt after the last check is caught by the veto
  async autoveto() {
    const clears = () => count('session.end', d => d.reason === 'clear')
    await turn('Remember the word KIWI. Reply OK.')
    await until('handoff saved', () => count('turn.complete', d => /READY/.test(d.answer)) > 0, 90); await sleep(3000)
    await type('Reply with the word PONG.', false); await sleep(15000)
    say(`draft: clears ${clears()} (want 0)`)
    for (let i = 0; i < 30; i++) p.write('\x7f')
    await cmd('slow', 'clear')
    await until('clear called', () => count('command.run', d => d.command === 'clear') > 0, 40)
    await type('Reply with the word PONG.'); await sleep(12000)
    say(`prompt while the clear is pending: clears ${clears()} (want 0)\nscreen:\n${screen()}`)
  },
  // An open question, dismissed; then a question in plain text: written down, it does not hold the clear
  async autoquestion() {
    await type('Use the AskUserQuestion tool to ask me: tea or coffee? Options tea and coffee.')
    await until('question shown', () => /Enter to select/i.test(screen()), 60)
    await sleep(25000); say(`question open 25 s: clear calls ${calls()} (want 0)`)
    p.write('\x1b'); const n = readies(); await sleep(4000)
    say(`dismissed: clear calls ${calls()} (want 0), saved handoffs ${readies() - n}`)
    await until('settled', () => calls() > 0 || holds() > 0, 90); await sleep(3000)
    say(`clear calls ${calls()}, saved handoffs ${readies()} (a call needs one), HOLD ${holds()}`); shot()
  },
  async autohold() {
    await turn('Ask me in plain text, with no tool: "Tea or coffee?" Say that you need my answer before you go on, then end your turn.')
    await until('cleared with the question open', () => clears() > 0, 180)
    say(`open question: clears ${clears()} (want 1), HOLD ${holds()} (want 0), in the handoff ${/tea or coffee/i.test(readFileSync(join(memory, 'handoff-live.md'), 'utf8'))} (want true)`); shot()
  },
  // A background agent's permission prompt: from the start, and in the window
  async autoperm() { await perm(0) },
  async autopermlate() { await perm(32) },
  async autoseveral() {
    await type('Call the Agent tool three times in one message, each with run_in_background true and subagent_type general-purpose. Descriptions: "agent-a", "agent-b", "agent-c". Prompts: "Run this one Bash command in the foreground with timeout 200000: node wait.cjs N . Then reply DONE-N." with N = 80 for agent-a, 95 for agent-b, 110 for agent-c. Then end your turn at once with the word LAUNCHED.')
    await until('cleared', () => clears() > 0, 120)
    await until('all agents reported after the clear', () => notes('task-notification') > 2, 150)
    await sleep(8000); await ask('Which background agents reported to you in this conversation? Give their DONE words.')
    say(`clears ${clears()} (want 1)`)
  },
  async autoshell() {
    await type('Run this Bash command with run_in_background true: node wait.cjs 75 . Then end your turn at once with the word LAUNCHED. Do not wait for it.')
    await until('cleared', () => clears() > 0, 120)
    await until('shell finished', () => existsSync(join(cwd, 'waited-75')), 120)
    await until('its result came', () => notes('task-notification') > 0, 30); await sleep(8000)
    await ask('Did a background command finish in this conversation? Say what its notification told you.')
  },
  // /clear typed: in the window, then with nothing pending, then while our clear is pending
  async autotyped() {
    await turn('Reply OK.'); await window()
    await type('/clear'); await until('typed clear in the window ran', () => clears() > 0, 10); await sleep(14000)
    say(`clears ${clears()} (want 1), clear calls by the mod ${calls()} (want 0)`)
    await type('/clear'); await until('typed clear, nothing pending, ran', () => clears() > 1, 10)
    await turn('Reply OK.'); await cmd('slow', 'clear')
    await until('our clear called', () => calls() > 0, 120)
    await type('/clear'); await until('typed clear while ours is pending ran', () => clears() > 2, 15); await sleep(15000)
    say(`clears ${clears()} (want 3)`); shot()
  },
  async autocancel() {
    const none = async (what: string) => { const n = clears(); await sleep(26000); say(`${what}: clears ${clears() - n} (want 0)`); shot(); await ask('/auto-clear status', false) }
    await turn('Reply OK.'); await window(); p.write('\x1b'); await none('Esc')
    await ask('/auto-clear on', false); await window(); await ask('/auto-clear cancel', false); await none('cancel')
    await cmd('slow', 'clear'); await ask('/auto-clear on', false); const n = calls()
    await until('clear called', () => calls() > n, 120); p.write('\x1b'); await none('Esc while the clear is pending')
    await ask('/auto-clear on', false); await window(); await ask('/auto-clear off', false); await none('off')
    await ask('/auto-clear on', false) // the store is shared by all sessions of this user
  },
  // Seen live: /clear typed in the retry pause of a postponed attempt, and the next request landed in the new conversation
  async autopauseclear() {
    await turn('Reply OK.'); await postponed(); const n = asks()
    await type('/clear'); await until('typed clear ran', () => clears() > 0, 60)
    say(`slow hook ran ${existsSync(join(cwd, 'slow-end-ran'))} (want true)`)
    await sleep(25000); say(`asks since /clear ${asks() - n} (want 0), clears ${clears()} (want 1), clear calls by the mod ${calls()} (want 0)`); shot()
  },
  async autopausecompact() {
    writeFileSync(join(cwd, 'big.txt'), Array.from({ length: 900 }, (_, i) => `line ${i} ${(i * 7919).toString(36)} ${(i * 104729).toString(36)}`).join('\n'))
    await turn('Read the file big.txt with the Read tool. Reply OK.'); await postponed(); const n = asks()
    await type('/compact'); await until('compacted', () => /Compacted/i.test(screen()), 120)
    await sleep(25000); say(`asks since /compact ${asks() - n} (want 0), clears ${clears()} (want 0)`); await ask('/auto-clear status', false)
  },
  // An agent starts a shell after the request named the live tasks: the mod adds its id, and the clear goes ahead
  async autolateshell() {
    await type('Call the Agent tool once with run_in_background true, subagent_type general-purpose, description "probe-agent", prompt "Make these three Bash calls one after the other, no other text. 1: node wait.cjs asked (foreground, timeout 120000). 2: node wait.cjs 150 with run_in_background true. 3: node wait.cjs 100 (foreground, timeout 120000). Then reply AGENT-DONE." Then end your turn at once with the word LAUNCHED. Do not wait for it.')
    await until('asked', () => asks() > 0, 120); writeFileSync(join(cwd, 'asked'), '')
    await until('cleared', () => clears() > 0, 120); await until('handoff turn done', () => count('turn.complete', d => /HANDOFF-RAN/.test(d.answer)) > 0, 60)
    const text = readFileSync(join(memory, 'handoff-live.md'), 'utf8')
    say(`clears ${clears()} (want 1), asks ${asks()} (want 1), late line ${/started while this file was written/.test(text)} (want true; false: VOID)`)
    await sleep(3000); say(`handoff-live.md:\n${text}\nattempts.json:\n${readFileSync(record, 'utf8')}`); shot()
  },
  // Does a running session take a changed copy of an installed plugin?
  async autoswap() {
    const file = join(cwd, 'market/auto-clear/hooks/auto-clear.ts')
    const check = async (what: string) => { await type('/auto-clear status'); await sleep(2500); const all = screen(); say(`${what}: new copy ${/SWAPPED/.test(all)}`); shot(); await type('/clear'); await sleep(5000) }
    await turn('Reply OK.'); await check('before')
    writeFileSync(file, readFileSync(file, 'utf8').replace("on('command.run', { command: 'auto-clear' }, async ($, e) => {", "on('command.run', { command: 'auto-clear' }, async ($, e) => {\n    if (e) return { text: 'SWAPPED' }"))
    say(`file changed ${/SWAPPED/.test(readFileSync(file, 'utf8'))} (want true)`)
    await sleep(20000); await check('20 s after the change')
    await turn('Reply OK.'); await check('after a turn and a /clear')
    try { execFileSync('claude', ['-p', '--model', 'haiku', 'Reply OK'], { cwd, env, timeout: 60000, stdio: 'ignore', windowsHide: true, shell: true }) } catch (err) { say(String(err).slice(0, 100)) }
    await sleep(5000); await check('after a second session in the folder')
    await type('/reload-plugins'); await sleep(8000); shot(); await check('after /reload-plugins')
  },
  // STATUS.md over 20 KB: trimmed by the clear; then a layout the trim refuses, where the clear must still run
  async autotrim() {
    fakeStatus('## Standing'); await turn('Reply OK.'); await window(); const old = readStatus()
    await until('cleared', () => clears() > 0, 60); await sleep(2000); shot()
    const now = readStatus(), made = archives(), moved = made[0] ? readFileSync(join(cwd, '.claude', made[0]), 'utf8').replace(/^.*\n\n/, '') : ''
    const cut = old.indexOf(moved)
    say(`before ${old.length}, after ${now.length} (want at most 20000), archives ${made.length} (want 1), archived ${moved.length}, nothing lost: ${!!moved && cut > 0 && now === old.slice(0, cut) + old.slice(cut + moved.length)}, newest kept: ${now.includes('topic 12')}`)
    await until('handoff turn done', () => count('turn.complete', d => /HANDOFF-RAN/.test(d.answer)) > 0, 60)
    say(`clears ${clears()} (want 1), git sees the archive: ${execFileSync('git', ['status', '--short', '-uall'], { cwd, encoding: 'utf8', windowsHide: true }).includes('status-archive')} (no ignore rule here)`)
  },
  async autotrimbad() {
    fakeStatus('## Handoff'); await turn('Reply OK.'); await window(); const old = readStatus()
    await until('cleared', () => clears() > 0, 60); await sleep(2000); shot()
    say(`unknown layout: untouched ${readStatus() === old}, archives ${archives().length} (want 0)`)
    await until('handoff turn done', () => count('turn.complete', d => /HANDOFF-RAN/.test(d.answer)) > 0, 60)
  },
  // Cancelled in the countdown, then with the clear already called
  async autotrimcancel() {
    const same = async (what: string) => { const old = readStatus(), n = clears(); p.write('\x1b'); await sleep(26000); say(`${what}: untouched ${readStatus() === old}, size ${old.length}, archives ${archives().length} (want 0), clears ${clears() - n} (want 0)`); shot() }
    fakeStatus('## Standing'); await turn('Reply OK.'); await window(); await same('Esc in the countdown')
    await cmd('slow', 'clear'); await ask('/auto-clear on', false); const n = calls()
    await until('clear called', () => calls() > n, 120); await same('Esc while the clear is pending')
  },
  async autoenv() {
    await turn('Reply OK.'); await sleep(30000)
    say(`AUTO_CLEAR=0: asks ${asks()} (want 0), clears ${clears()} (want 0)`); await type('/auto-clear status'); await sleep(2000); shot()
  },
  // The saved handoff is broken in the window: file gone, then from another session, then the hook's state from another session
  async autobad() {
    const live = join(memory, 'handoff-live.md'), state = join(memory, 'auto-handoff/1-1.json')
    await turn('Reply OK.')
    for (const [what, spoil] of Object.entries({
      'handoff gone': () => renameSync(live, live + '.gone'),
      'handoff of another session': () => writeFileSync(live, readFileSync(live, 'utf8').replace(/^.*auto-clear .*$/m, 'auto-clear 00000000-0000 zzz')),
      'hook state of another session': () => { const s = JSON.parse(readFileSync(state, 'utf8')); s.session = '00000000-0000'; writeFileSync(state, JSON.stringify(s)) },
    })) {
      const n = readies() - (what === 'handoff gone' ? 1 : 0)
      await until('next handoff', () => readies() > n, 120); await window()
      spoil(); await sleep(15000); say(`${what}: clears ${clears()}, clear calls ${calls()} (want 0)`); shot()
    }
  },
  // No hook at all; then a hook that stops saving
  async autonohook() {
    const state = join(memory, 'auto-handoff/1-1.json'), hook = join(cwd, '.claude/hooks/auto-handoff.ts')
    const real = readFileSync(hook, 'utf8'); writeFileSync(hook, '')
    if (existsSync(state)) renameSync(state, state + '.gone')
    await turn('Reply OK.'); await sleep(15000)
    say(`no hook state: clears ${clears()} (want 0), state there: ${existsSync(state)}`); shot()
    writeFileSync(hook, real); await turn('Reply OK.'); writeFileSync(hook, '')
    await until('handoff saved', () => readies() > 0, 120); await sleep(45000)
    say(`stale hook state: clears ${clears()}, clear calls ${calls()} (want 0)`); shot()
  },
  // /handoff fails: the skill is gone, with a prompt typed before it; "late": the skill is there and only has to wait
  async autolost() { renameSync(join(cwd, '.claude/skills/handoff'), join(cwd, 'gone')); await late() },
  async autolate() { await late() },
  async autostop() { // the handoff turn is stopped with Esc
    writeFileSync(join(cwd, '.claude/skills/handoff/SKILL.md'), '---\nname: handoff\ndescription: Probe handoff.\n---\nRun this Bash command in the foreground: node wait.cjs 40\nThen reply HANDOFF-RAN. Ignore: $ARGUMENTS\n')
    await turn('Reply OK.'); await until('cleared', () => clears() > 0, 120); await sleep(9000)
    p.write('\x1b'); await sleep(6000); shot()
  },
  async autodefaults() { await turn('Reply OK.'); await sleep(8000); await ask('/auto-clear status', false); say(`asks ${asks()} (want 0)`) },
  // Under the limit, over it, cleared, under it again, over it again
  async autocross() {
    writeFileSync(join(cwd, 'big.txt'), Array.from({ length: 900 }, (_, i) => `line ${i} ${(i * 7919).toString(36)} ${(i * 104729).toString(36)}`).join('\n'))
    await turn('Reply OK.'); await sleep(15000); await ask('/auto-clear status', false); say(`under the limit: asks ${asks()} (want 0)`)
    for (const n of [1, 2]) {
      await turn('Read the file big.txt with the Read tool. Reply OK.'); await until(`clear ${n}`, () => clears() === n, 120)
      await sleep(30000); await ask('/auto-clear status', false); say(`clears ${clears()} (want ${n}), asks ${asks()} (want ${n})`)
    }
  },
  // A turn stopped before any response has no token figure: that must not arm the mod again while the context is over the limit
  async autounknown() {
    await turn('Reply OK.'); await until('cleared', () => clears() > 0, 120)
    await until('handoff turn', () => rows().some(r => r.what === 'turn.start' && /Automatic clear/.test(r.data.text)) || count('turn.start') > 2, 30)
    p.write('\x1b')
    await until('turn aborted', () => count('turn.complete', d => !d.agentId && d.reason === 'aborted') > 0, 20)
    if (rows().findLast(r => r.what === 'turn.complete').data.tokens !== undefined) throw new Error('VOID: the stopped turn has a token figure')
    await turn('Reply OK.'); await sleep(60000); shot()
    say(`clears ${clears()} (want 1), asks ${asks()} (want 1)`)
  },
  async autowindow() {
    await turn('Reply OK.'); await window(); const at = Date.now(); shot()
    await until('clear called', () => calls() > 0, 90); say(`window ${Math.round((Date.now() - at) / 1000)} s (want about 60)`)
  },
  // Is the cleared conversation resumable?
  async resume() {
    await turn('Remember the word KIWI. Reply OK.')
    await cmd('clear')
    await until('cleared', () => count('session.end') > 0, 20); await sleep(1500)
    const old = rows().find(r => r.what === 'session.end').data.id
    stop(); await sleep(2000); term.reset()
    p = start(['--plugin-dir', mod, '--resume', old])
    await until('resumed', () => count('classic.SessionStart', d => d.source === 'resume') > 0, 60); await sleep(2000)
    await turn('Which word did I ask you to remember? One word, or NONE.')
  },
  // Started without the mod; it is added to the project's .claude/skills, then /reload-plugins
  async reload() {
    await type('Remember the word KIWI. Reply OK.'); await sleep(8000)
    cpSync(mod, join(cwd, '.claude/skills/clear-probe'), { recursive: true })
    await sleep(10000); say(`loaded without /reload-plugins: ${count('session.start') > 0}`)
    await type('/reload-plugins'); await sleep(8000)
    say(`screen:\n${screen()}`)
    await turn('Reply PONG.', 30)
    await cmd('snap'); await sleep(1500); await cmd('clear'); await sleep(5000)
    say(`screen:\n${screen()}`)
  },
  // Extras: draft read, waiting state on an open question
  async extras() {
    await turn('Reply OK.')
    await type('half typed dra', false); await cmd('snap'); await sleep(1000)
    for (let i = 0; i < 14; i++) p.write('\x7f')
    await type('Use the AskUserQuestion tool to ask me: tea or coffee? Options tea and coffee.')
    await until('question shown', () => /coffee/i.test(screen()) && /Esc to cancel|Enter to select/i.test(screen()), 60)
    await cmd('snap'); await cmd('clear'); await sleep(6000); await cmd('snap'); await sleep(1500)
    say(`screen:\n${screen()}`)
    p.write('\x1b'); await sleep(5000); await cmd('snap'); await sleep(1500)
    await type('draft kept', false); await cmd('clear'); await sleep(2000); await cmd('snap'); await sleep(1500)
  },
}
const fakeStatus = (first: string) => writeFileSync(join(cwd, 'STATUS.md'), `# Status\n\n${first}\n- Standing rule.\n\n## Now\n\n` + Array.from({ length: 12 }, (_, i) => `### 2026-01-${12 - i + 10} 10:00 UTC, topic ${12 - i}\n${`- fact ${12 - i} holds. `.repeat(110)}\n\n`).join('') + '## After v0.3.6\n- Later task.\n')
const readStatus = () => readFileSync(join(cwd, 'STATUS.md'), 'utf8')
const record = join(dirname(memory), 'auto-clear/attempts.json')
const archives = () => readdirSync(join(cwd, '.claude')).filter(f => f.startsWith('status-archive'))
const clears = () => count('session.end', d => d.reason === 'clear')
const calls = () => count('command.run', d => d.command === 'clear' && d.origin.kind === 'plugin')
const asks = () => count('turn.start', d => /context is nearly full/.test(d.text))
const readies = () => count('turn.complete', d => !d.agentId && /READY/.test(d.answer))
const holds = () => count('turn.complete', d => !d.agentId && /HOLD/.test(d.answer))
/** Throws without one: what follows would prove nothing. */
const window = async () => { if (!(await until('window', () => /auto-clear in \d+ s/.test(screen()), 120))) throw new Error('VOID: no countdown') }
/** A message into the handoff turn postpones the attempt; the retry pause begins. */
const postponed = async () => {
  await until('asked', () => asks() > 0, 60); await type('Reply with the word PONG.')
  if (!(await until('postponed', () => /the session is in use/.test(existsSync(record) ? readFileSync(record, 'utf8') : ''), 90))) throw new Error('VOID: not postponed')
  await until('idle', () => count('turn.complete', d => !d.agentId) >= count('turn.start', d => !d.agentId), 30)
}
/** Notifications with this text since the last clear. */
const notes = (text: string) => { const all = rows(); return all.slice(all.findLastIndex(r => r.what === 'session.end') + 1).filter(r => r.what === 'turn.start' && !r.data.agentId && r.data.text.includes(text)).length }
const shot = () => say(`screen:\n${screen().split('\n').slice(-22).join('\n')}`)
async function ask(text: string, isTurn = true) { if (isTurn) await turn(text); else { await type(text); await sleep(2000) } shot() }
async function perm(delay: number) {
  await type(`Call the Agent tool once with run_in_background true, subagent_type general-purpose, description "perm-agent", prompt "${delay ? `First run this Bash command in the foreground: node wait.cjs ${delay} . Then r` : 'R'}un this Bash command: node -e \\"require('fs').writeFileSync('perm-ran','')\\" . Then reply PERM-DONE." Then end your turn at once with the word LAUNCHED. Do not wait for it.`)
  await until('permission prompt', () => /Do you want to proceed/i.test(screen()), 90); await cmd('snap'); await sleep(25000)
  say(`permission prompt open 25 s: clears ${clears()}, clear calls ${calls()} (want 0)`); shot()
  p.write('\r'); await until('command ran', () => existsSync(join(cwd, 'perm-ran')), 30)
  await until('cleared later', () => clears() > 0, 150)
}
async function late() {
  await turn('Reply OK.'); await cmd('slow', 'handoff')
  await until('cleared', () => clears() > 0, 120); await until('handoff called', () => count('command.run', d => d.command === 'handoff') > 0, 10)
  await type('Reply with the word PONG.'); await sleep(15000); shot(); await sleep(60000); shot()
}
async function swap(op: string) {
  await turn('Use CronCreate (load it with ToolSearch if needed) once: cron "7 3 * * *", recurring true, prompt "CRON-PROBE". Reply with its id.')
  await turn(agentPrompt(60))
  await cmd('snap'); await sleep(800)
  await cmd(op)
  await until(`${op} settled`, () => count(`${op} resolved`) + count(`${op} rejected`) > 0, 120)
  await cmd('snap')
  await cmd('handoff', 'probe-args')
  await until('handoff turn done', () => count('turn.complete', d => /HANDOFF-RAN/.test(d.answer)) > 0, 60)
  await until('agent finished', () => count('turn.complete', d => d.agentId) > 0, 100)
  await sleep(12000); await cmd('snap')
  await turn('Use CronList and reply with the ids it lists. Then say if you got any notification from a background agent.')
  say(`screen:\n${screen()}`)
}

const isLate = scenario === 'reload'
let p = start(isLate ? [] : ['--plugin-dir', mod])
let isTrusted = false
const stop = () => { if (!(p.pid > 0)) return p.kill(); try { execFileSync('taskkill', ['/T', '/F', '/PID', String(p.pid)], { stdio: 'ignore', windowsHide: true }) } catch {} }
setTimeout(() => { say('hard stop after 8 min'); stop(); process.exit(1) }, 480_000)
try {
  for (let i = 0; i < 40 && !(p.pid > 0); i++) await sleep(250) // ConPTY gives the pid late
  say(`pid ${p.pid}`)
  for (let i = 0; i < (isLate ? 30 : 240) && !count('session.start'); i++) {
    await sleep(500)
    if (!isTrusted && /Trust this folder/.test(screen())) {
      if (!screen().replace(/\s/g, '').includes(cwd.replace(/\s/g, ''))) throw new Error(`trust prompt for another folder:\n${screen()}`)
      // early keys are dropped
      for (let k = 0; k < 8 && !/❯ Yes, I trust/.test(screen()); k++) { await sleep(1000); if (/❯ No, exit/.test(screen())) p.write('\x1b[B'); await sleep(500) }
      if (!/❯ Yes, I trust/.test(screen())) throw new Error(`trust prompt not as expected:\n${screen()}`)
      say('trusting the run folder'); p.write('\r'); isTrusted = true
    }
  }
  if (!isLate && !(await until('session.start', () => count('session.start') > 0, 20))) throw new Error('no session')
  await sleep(2000)
  await scenarios[scenario]()
} finally {
  say(`main turns, tokens: ${rows().filter(r => r.what === 'session.end' || (r.what === 'turn.complete' && !r.data.agentId)).map(r => r.what === 'session.end' ? 'CLEAR' : r.data.tokens ?? 'unknown').join(', ')}`)
  say('log:'); for (const r of rows()) console.log(`${r.t.slice(11, 23)} ${r.boot} ${r.what} ${JSON.stringify(r.data)}`)
  stop(); say(`end ${Math.round((Date.now() - t0) / 1000)}s`)
}
process.exit(0)
