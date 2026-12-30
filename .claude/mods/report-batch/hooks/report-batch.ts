// Batched agent reports. Agents file a short report with `node tools/report.ts add` (one line in <root>/.claude/reports/<session>.jsonl);
// this mod holds their task notification and wakes the main session once per batch. Measured on engine 2.1.358: a prompt.submit hook that
// answers { drop } for origin task-notification starts no turn. A notification without a filed report passes as before (dead agent,
// background command, failure), so nothing depends on agents following the rule.
import type { Register } from 'claude-code'

export type Report = { at: number; agent: string; task: string; status: string; result: string; decisions: string; next: string; details: string; urgent: string; full?: string }
export type Item = { file: string; line: number; raw: string; r: Report | null }
export const DEFAULTS = { count: 3, waitMs: 120_000, orphanMs: 600_000, tickMs: 5_000 }

/** The reports after the first `done` lines. A line that is not a report (damaged file) is kept as raw text: it is delivered, not skipped. */
export function pending(file: string, text: string, done: number): Item[] {
  return text.split('\n').filter(l => l.trim()).map((raw, line) => {
    let r: Report | null = null
    try { const o = JSON.parse(raw); if (o && typeof o.agent === 'string' && typeof o.at === 'number') r = o } catch {}
    return { file, line, raw, r }
  }).slice(done)
}

/** What a task notification is: an agent that only waits on its own background work, an agent that finished, or anything else. */
export function kindOf(text: string): { kind: 'waiting' | 'finished' | 'other'; id: string } {
  const id = /<task-id>([^<]*)<\/task-id>/.exec(text)?.[1] ?? ''
  const summary = /<summary>([^<]*)/.exec(text)?.[1] ?? ''
  const ok = /<status>completed<\/status>/.test(text) && /^Agent "/.test(summary)
  return { kind: ok && / is waiting on its own background work$/.test(summary) ? 'waiting' : ok && / finished$/.test(summary) ? 'finished' : 'other', id }
}

/** Why the main session is woken now; '' = keep holding. `busy` = agents still running that have no pending report. */
export function due(items: readonly Item[], now: number, busy: number, cfg = DEFAULTS): string {
  if (!items.length) return ''
  const bad = items.find(i => !i.r)
  if (bad) return 'damaged report line'
  const urgent = items.find(i => i.r!.urgent)
  if (urgent) return `urgent: ${urgent.r!.urgent}`
  if (items.length >= cfg.count) return `${items.length} reports`
  if (busy === 0) return 'no other agent is running'
  if (now - Math.min(...items.map(i => i.r!.at)) >= cfg.waitMs) return `waited ${Math.round(cfg.waitMs / 1000)} s`
  return ''
}

/** Agents and briefs whose final message is read by a program or has a fixed form: they never get the rule. A brief matched by mistake only loses the batching. */
const OWN_TYPES = ['ts3-rule-reviewer', 'ts3-poster', 'ts3-test-auditor']
const OWN_BRIEF = /\bVERDICT\s*:|\b(last|final) line\b(?![^.\n]*Assisted with AI)|\bfinal (message|answer|reply|response|output)\b|\b(end|finish|close) (your \w+ )?with\b(?![^.\n]*Assisted with AI)|\b(answer|reply|respond|return|output|print|report)( back)?( with)? (only|exactly|just|nothing but)\b|\bjson\b[^.\n]{0,20}\bonly\b/i
export const hasOwnFormat = (type: string, brief: string): boolean => OWN_TYPES.includes(type) || OWN_BRIEF.test(brief)

/** The agent's final message is only the line that report.ts told it to give. Anything more, or no readable result, is content. */
export const isBareReported = (text: string): boolean => /^\W*Reported\b[.:]?([^\n]*\.jsonl)?\W*$/i.test(/<result>([\s\S]*)<\/result>/.exec(text)?.[1]?.trim() ?? '')

/** The report call with the file and agent as arguments: the command keeps its start, so permission rules on `node tools/report.ts` still match. */
export function withTarget(cmd: string, file: string, id: string): string {
  if (/['\n]/.test(file)) return cmd // not quotable the same way in both shells: report.ts then stores nothing and asks for the normal report
  return cmd.replace(/(^|[;&|\n]\s*)(node\s+["']?(?:[^\s"';&|]*[\\/])?report\.ts["']?\s+add)(?=\s)/, (_, a: string, b: string) => `${a}${b} --file '${file}' --agent '${id}'`)
}

export function compose(items: readonly Item[], why: string, held: { has(id: string): boolean }, newer: ReadonlySet<string> = new Set()): string {
  const row = (i: Item) => {
    if (!i.r) return `- unreadable report line (${i.file}): ${i.raw.slice(0, 600)}`
    const r = i.r
    return `- agent ${r.agent}${newer.has(r.agent) ? ' (OLDER than its notification you already got)' : held.has(r.agent) ? ' (finished)' : ' (may still run)'} | ${r.task} | ${r.status}${r.urgent ? ` | URGENT ${r.urgent}` : ''} | ${r.result}` +
      `${r.decisions ? ` | decisions: ${r.decisions}` : ''}${r.next ? ` | next: ${r.next}` : ''}${r.details ? ` | details: ${r.details}` : ''}${r.full ? ` | shortened here, full text: ${r.full}` : ''}`
  }
  return `<agent-reports count="${items.length}" why="${why}">\nBatched by the report-batch mod: each is delivered once, the agents' own notifications were held.\n${items.map(row).join('\n')}\n</agent-reports>`
}

export const RULE = '\n\nReporting (report-batch): when your work is done, file your report with `node tools/report.ts add --task "<what>" --status ok|fail|partial --result \'<outcome, branch and sha, then every finding the brief asks for>\' [--decisions "<question for Rodney>"] [--next "<next step>"] [--details <path of the full report or handoff>] [--urgent crash|security|dataloss|question|slot]` (run it from the repo or your worktree; `slot` = a game or selftest slot became free). Text over 400 characters is kept whole in a file, so leave nothing out. After a follow-up message with new results, file again. If it answers "stored", end with the single "Reported" line it prints and nothing else. If it answers anything else, or fails, give your normal final report.'

let files: string[] = [] // report files this session chain reads: the current one last
let held = new Map<string, string>() // agents whose notification was held, and the last report on file at that time
let newer = new Set<string>() // agents with a normal notification shown while an earlier report was pending
let ruled = new Set<string>() // agents that got the rule. Lost at a reload: their report call then stores nothing and they report normally.
let sent = new Map<string, number>() // delivered lines per file, also when the .done file cannot be written
let isBroken = false // the last delivery failed: hold nothing more until one works
let isBusy = false
let waits = 0
let cfg = DEFAULTS

const read = ($: any, p: string): Promise<string> => $.fs.read(p).then((v: unknown) => (v == null ? '' : String(v)), () => '')
async function current($: any): Promise<string> {
  const file = `${String(await $.session.root()).replace(/\\/g, '/')}/.claude/reports/${await $.session.id()}.jsonl`
  if (files.at(-1) !== file) files = [...files.filter(f => f !== file), file] // a clear gives a new id: the old file stays in the list
  return file
}
async function allPending($: any): Promise<Item[]> {
  await current($)
  const out: Item[] = []
  for (const f of files) out.push(...pending(f, await read($, f), Math.max(sent.get(f) ?? 0, Number(await read($, `${f}.done`)) || 0)))
  return out
}
async function check($: any): Promise<void> {
  if (isBusy) return
  isBusy = true
  try {
    const items = await allPending($)
    if (!items.length) {
      isBroken = false
      return
    }
    const filed = new Set(items.map(i => i.r?.agent))
    const busy = (await $.agent.list()).filter((a: any) => ['pending', 'running', 'waiting'].includes(a.status) && !filed.has(a.id)).length
    const why = due(items, Date.now(), busy, cfg)
    if (!why) return
    const r = await $.prompt.submit({ text: compose(items, why, held, newer) })
    // auto-clear keeps a prompt on disk during a hard clear and sends it itself: that is a delivery, a second submit would double it.
    if (r?.drop !== undefined && !String(r.drop).startsWith('auto-clear: kept')) { // refused: they stay pending and go out at a later tick
      isBroken = true
      return
    }
    // Marked only after the prompt entered. shortcut: a crash between these two lines delivers the batch a second time, never zero times.
    for (const i of items) {
      sent.set(i.file, Math.max(sent.get(i.file) ?? 0, i.line + 1))
      if (i.r) held.delete(i.r.agent), newer.delete(i.r.agent)
    }
    isBroken = false
    for (const f of new Set(items.map(i => i.file))) await $.fs.write(`${f}.done`, String(sent.get(f)))
  } catch (err) {
    isBroken = true
    $.ui.log(`report-batch: ${String(err).slice(0, 160)}`)
  } finally { isBusy = false }
}

export const register: Register = on => {
  on('session.start', async ($: any, e: any, next: any) => {
    const r = await next(e)
    if (!e.isInteractive || (await $.env.get('REPORT_BATCH')) === '0') return r
    cfg = { ...DEFAULTS, count: Number(await $.env.get('REPORT_BATCH_COUNT')) || DEFAULTS.count, waitMs: Number(await $.env.get('REPORT_BATCH_WAIT_MS')) || DEFAULTS.waitMs }
    const file = await current($)
    try { // reports a crashed or closed session never delivered: adopted once they are older than any live session would keep them
      const dir = file.replace(/\/[^/]*$/, '')
      for (const en of await $.fs.list(dir)) {
        const f = `${dir}/${en.name}`
        if (!en.name.endsWith('.jsonl') || files.includes(f)) continue
        const left = pending(f, await read($, f), Number(await read($, `${f}.done`)) || 0)
        if (left.length && Date.now() - en.mtimeMs >= cfg.orphanMs) files = [f, ...files]
      }
    } catch { /* no folder yet */ }
    $.clock.every(cfg.tickMs, () => void check($))
    return r
  })
  on('agent.spawn', async ($: any, e: any, next: any) => {
    // Only a new background agent of the main session: the report of any other goes to its parent, a script or the waiting call.
    if (!files.length || e.parentAgentId || e.workflow || e.isTeammate || e.resume || e.background === false || hasOwnFormat(e.subagentType, e.prompt)) return next(e)
    const r = await next({ ...e, prompt: e.prompt + RULE })
    if (r?.agentId) ruled.add(r.agentId)
    return r
  })
  on('tool.call', async ($: any, e: any, next: any) => {
    const cmd = String(e.command ?? '')
    if (!files.length || !ruled.has(e.agentId) || !/report\.ts\b/.test(cmd) || (e.tool !== 'Bash' && e.tool !== 'PowerShell')) return next(e)
    const [file, id] = [await current($), String(e.agentId).replace(/[^\w.@-]/g, '')]
    const r = await next({ ...e, command: withTarget(cmd, file, id) })
    void check($) // an urgent report wakes at once
    return r
  })
  on('prompt.submit', async ($: any, e: any, next: any) => {
    if (!files.length || e.origin?.kind !== 'task-notification') return next(e)
    const n = kindOf(e.text)
    if (n.kind === 'waiting' && ruled.has(n.id)) { // of another agent it can be the only copy of its result (a shell left running)
      $.ui.status(`report-batch: ${++waits} waiting notices not shown`)
      return { drop: 'report-batch: the agent only waits on its own background work' }
    }
    if (n.kind !== 'finished') return next(e) // failure, background command
    const own = (await allPending($).catch(() => [] as Item[])).filter(i => i.r?.agent === n.id)
    if (!own.length) return next(e) // dead agent, or already delivered
    const last = `${own.at(-1)!.file}:${own.at(-1)!.line}`
    if (!isBroken && isBareReported(e.text) && held.get(n.id) !== last) {
      held.set(n.id, last)
      newer.delete(n.id)
      void check($)
      return { drop: 'report-batch: held, its report comes with the next batch' }
    }
    newer.add(n.id) // the message has content of its own, or nothing was filed since the last one
    return next(e)
  })
}
