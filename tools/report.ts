// Agent reports for the main session, batched by the report-batch mod (.claude/mods/report-batch).
//   node tools/report.ts add --task "<what>" --status ok|fail|partial --result "<one line>"
//        [--decisions "<question for Rodney>"] [--next "<next step>"] [--details <path>] [--urgent fail|crash|security|dataloss|question|slot]
//   node tools/report.ts --self-check
// The mod adds --file and --agent to the agent's call. Without them nothing is written and the agent is told to report in its final
// message (the normal notification). A field over its cap is cut in the line, the whole report then goes to a text file named in `full`.
// mutant: ["open decision not urgent", "? 'question' : ''", "? '' : ''"]
// mutant: ["bad status accepted", "if (!['ok', 'fail', 'partial'].includes(f.status ?? '')) throw", "if (false) throw"]
// mutant: ["field cap off", "t.length > n ?", "false ?"]
import { appendFileSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs'
import { spawn, spawnSync } from 'node:child_process'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { parseArgs } from 'node:util'

export const CAPS = { task: 120, result: 400, decisions: 300, next: 200, details: 200 } as const
export const URGENT = ['fail', 'crash', 'security', 'dataloss', 'question', 'slot'] as const
export type Report = { at: number; agent: string; task: string; status: string; result: string; decisions: string; next: string; details: string; urgent: string; full?: string }

const cut = (s: unknown, n: number) => { const t = String(s ?? '').replace(/\s+/g, ' ').trim(); return t.length > n ? `${t.slice(0, n - 1)}…` : t }

/** One report from the flags, each field cut to its cap; a failure or an open decision is urgent by itself. */
export function build(flags: Record<string, string>, agent: string, now: number): Report {
  const status = ['ok', 'fail', 'partial'].includes(flags.status ?? '') ? flags.status! : 'partial'
  const decisions = cut(flags.decisions, CAPS.decisions)
  const asked = (URGENT as readonly string[]).includes(flags.urgent ?? '') ? flags.urgent! : ''
  const urgent = asked || (status === 'fail' ? 'fail' : decisions && !/^(none|-|no)$/i.test(decisions) ? 'question' : '')
  return { at: now, agent: cut(agent, 40), task: cut(flags.task, CAPS.task), status, result: cut(flags.result, CAPS.result), decisions, next: cut(flags.next, CAPS.next), details: cut(flags.details, CAPS.details), urgent }
}

/** One line, one write call on a file opened for append: whole or absent, also with several writers (line is under 4 KB). */
export function append(file: string, r: Report, flags: Record<string, string> = {}): void {
  mkdirSync(dirname(file), { recursive: true })
  const texts = Object.keys(CAPS).filter(k => flags[k]?.trim())
  if (texts.some(k => cut(flags[k], Infinity).length > CAPS[k as keyof typeof CAPS])) {
    r = { ...r, full: `${file.replace(/\.jsonl$/, '')}-${r.agent.replace(/[^\w.@-]/g, '')}-${r.at}.txt` }
    writeFileSync(r.full!, texts.map(k => `${k}:\n${flags[k]}\n`).join('\n'), { flag: 'wx' }) // first: a line never names a missing file
  }
  appendFileSync(file, `${JSON.stringify(r)}\n`)
}

/** Throws on an unknown flag, a stray word or a bad status, so no part of a report is dropped unseen. A repeated flag adds a line. */
function flagsOf(args: string[]): Record<string, string> {
  const names = [...Object.keys(CAPS), 'status', 'urgent', 'file', 'agent']
  const { values } = parseArgs({ args, options: Object.fromEntries(names.map(n => [n, { type: 'string', multiple: true } as const])) })
  const f = Object.fromEntries(Object.entries(values).map(([k, v]) => [k, (v as string[]).join('\n')]))
  if (!['ok', 'fail', 'partial'].includes(f.status ?? '')) throw new Error('--status must be ok, fail or partial')
  if (f.urgent && !(URGENT as readonly string[]).includes(f.urgent)) throw new Error(`--urgent must be one of ${URGENT.join(', ')}`)
  if (!f.task?.trim() || !f.result?.trim()) throw new Error('--task and --result are needed')
  return f
}

async function selfCheck(): Promise<void> {
  const assert = (ok: boolean, what: string) => { if (!ok) throw new Error(`self-check failed: ${what}`); console.log(`ok ${what}`) }
  const dir = mkdtempSync(join(tmpdir(), 'ts3-report-'))
  const file = join(dir, 'reports', 's1.jsonl')
  // parallel appends: 12 processes, 25 reports each, every field at its cap
  const big = 'x'.repeat(2000)
  const kids = Array.from({ length: 12 }, (_, k) => new Promise<number>(done => {
    const code = `import('${import.meta.url}').then(async m => { for (let i = 0; i < 25; i++) m.append(process.env.F, m.build({ task: 'k${k} ' + i, status: 'ok', result: '${big}', next: '${big}', decisions: '' }, 'agent${k}', Date.now())) })` // selftest-slow-ok: stamps a record, nothing is timed
    spawn(process.execPath, ['--input-type=module', '-e', code], { env: { ...process.env, F: file }, stdio: 'inherit', windowsHide: true }).on('exit', c => done(c ?? 1))
  }))
  assert((await Promise.all(kids)).every(c => c === 0), 'parallel writers exit 0')
  const lines = readFileSync(file, 'utf8').split('\n').filter(Boolean)
  const parsed = lines.map(l => { try { return JSON.parse(l) as Report } catch { return null } })
  assert(lines.length === 300 && parsed.every(Boolean), `parallel appends: 300 whole lines (got ${lines.length})`)
  assert(new Set(parsed.map(r => `${r!.agent} ${r!.task}`)).size === 300, 'parallel appends: none lost, none doubled')
  assert(Math.max(...lines.map(l => Buffer.byteLength(l))) < 1500, 'size cap: a line stays under 1500 bytes')
  assert(build({ status: 'fail' }, 'a', 1).urgent === 'fail' && build({ status: 'ok', decisions: 'merge now?' }, 'a', 1).urgent === 'question', 'urgent: failure and open decision')
  assert(build({ status: 'ok', decisions: 'none' }, 'a', 1).urgent === '' && build({ status: 'ok', urgent: 'slot' }, 'a', 1).urgent === 'slot', 'urgent: none, and a free slot')
  const f2 = join(dir, 'reports', 's2.jsonl')
  const add = (...a: string[]) => spawnSync(process.execPath, [fileURLToPath(import.meta.url), 'add', '--task', 't', ...a], { encoding: 'utf8', windowsHide: true })
  const long = `line one\n${'finding '.repeat(200)}\nthe very last finding`
  const out = add('--status', 'ok', '--result', long, '--file', f2, '--agent', 'a1')
  const r2 = JSON.parse(readFileSync(f2, 'utf8')) as Report
  assert(out.status === 0 && r2.result.length === CAPS.result && readFileSync(r2.full!, 'utf8').includes(long), 'long report: cut in the line, whole in the file it names')
  assert(out.stdout.includes(`Reported: ${f2}`), 'the closing line names the report file')
  assert(add('--status', 'ok', '--result', 'short', '--file', f2, '--agent', 'a1').status === 0 && !(JSON.parse(readFileSync(f2, 'utf8').trim().split('\n')[1]!) as Report).full, 'short report: no extra file')
  assert(['--findings=x', 'stray', '--status=failed'].every(a => { const o = add('--status', 'ok', '--result', 'r', '--file', f2, '--agent', 'a1', a); return o.status === 2 && /Nothing was stored/.test(o.stderr) }) && readFileSync(f2, 'utf8').trim().split('\n').length === 2, 'unknown flag, stray word, bad status: refused, nothing stored')
  assert(/Nothing was stored/.test(add('--status', 'ok', '--result', 'r').stdout), 'no target: nothing stored, normal report asked')
  assert(readFileSync(new URL('../.claude/mods/auto-clear/hooks/auto-clear.ts', import.meta.url), 'utf8').includes("drop: 'auto-clear: kept"), 'auto-clear still words its hold the way report-batch reads it')
}

if (process.argv[1]?.replace(/\\/g, '/').endsWith('tools/report.ts')) {
  const [cmd, ...rest] = process.argv.slice(2)
  if (cmd === '--self-check') await selfCheck()
  else if (cmd === 'add') {
    try {
      const flags = flagsOf(rest)
      const { file, agent } = flags
      const r = build(flags, agent ?? '', Date.now()) // selftest-slow-ok: stamps a record, nothing is timed
      if (!file || !agent) console.log('report: batching is off here. Nothing was stored: give this report as your final message.')
      else { append(file, r, flags); console.log(`report: stored${r.urgent ? ` (urgent: ${r.urgent})` : ''}. End with this one line and do not repeat the report:\nReported: ${file}`) }
    } catch (err) {
      console.error(`report: ${err instanceof Error ? err.message : err}\nNothing was stored: correct the call, or give this report as your final message.`)
      process.exit(2)
    }
  } else { console.error('usage: node tools/report.ts add --task .. --status ok|fail|partial --result .. [--decisions ..] [--next ..] [--details <path>] [--urgent ..] | --self-check'); process.exit(2) }
}
