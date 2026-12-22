import type { Register } from 'claude-code'

// Throwaway probe. The driver drops probe-cmd.json in the session's folder; every event and answer goes to probe.log.
const boot = Math.random().toString(36).slice(2, 6)
let tail: Promise<unknown> = Promise.resolve()
let isVeto = false
let isPolling = false
let slow = '' // hold a mod's call of this command for 4 s, so something can happen before it runs
function log($: any, what: string, data: unknown = {}) {
  const line = JSON.stringify({ t: new Date().toISOString(), boot, what, data })
  tail = tail.then(async () => {
    const old = (await $.fs.exists('probe.log')) ? await $.fs.read('probe.log') : ''
    await $.fs.write('probe.log', `${old}${line}\n`)
  }).catch(() => {})
  return tail
}
async function snap($: any) {
  return {
    id: (await $.session.id()).slice(0, 8),
    state: (await $.session.info()).state,
    agents: (await $.agent.list()).map((a: any) => `${a.description ?? a.name ?? a.id}:${a.status}`),
    draft: (await $.prompt.read()).text,
  }
}
async function call($: any, op: string, args?: string) {
  void log($, `${op} called`, await snap($))
  try {
    const r = op === 'load' ? await $.session.load({ messages: [] }) : await $.command.run({ command: op, args })
    void log($, `${op} resolved`, { r: JSON.stringify(r)?.slice(0, 300), ...(await snap($)) })
  } catch (err) {
    void log($, `${op} rejected`, { err: String(err).slice(0, 400), ...(await snap($)) })
  }
}
async function poll($: any) {
  if (isPolling) return
  isPolling = true
  try {
    if (!(await $.fs.exists('probe-cmd.json'))) return
    const { op, args } = JSON.parse(await $.fs.read('probe-cmd.json'))
    await $.fs.remove('probe-cmd.json')
    if (op === 'veto') { isVeto = args; void log($, 'veto set', { isVeto }) }
    else if (op === 'slow') { slow = args; void log($, 'slow set', { slow }) }
    else if (op === 'snap') void log($, 'snap', await snap($))
    else if (op === 'load') void call($, 'load')
    else void call($, op, args)
  } catch (err) {
    void log($, 'poll error', String(err))
  } finally {
    isPolling = false
  }
}

export const register: Register = on => {
  on('session.start', async ($, e, next) => {
    const r = await next(e)
    void log($, 'session.start', { id: await $.session.id() })
    $.clock.every(400, () => void poll($))
    return r
  })
  on('session.load', async ($, e, next) => {
    void log($, 'session.load', { isVeto, e: JSON.stringify(e).slice(0, 200), origin: (next as any).origin })
    if (isVeto) return { skip: 'probe veto' }
    const r = await next(e)
    void log($, 'session.load done', r)
    return r
  }).catch(() => ({ skip: 'probe guard failed' }))
  on('session.end', ($, e, next) => { void log($, 'session.end', { reason: e.reason, id: e.sessionId }); return next(e) })
  on('command.run', async ($, e, next) => {
    void log($, 'command.run', { command: e.command, args: e.args, origin: e.origin })
    if (slow === e.command && e.origin.kind === 'plugin') await $.clock.sleep(4000)
    return next(e)
  })
  on('session.stop', ($, e, next) => { void log($, 'session.stop', e); return next(e) })
  on('ui.key', { component: 'Prompt', key: 'escape' }, ($, e, next) => { void log($, 'ui.key', e); return next(e) })
  on('prompt.submit', ($, e, next) => { void log($, 'prompt.submit', { origin: e.origin, text: String(e.text).slice(0, 300) }); return next(e) })
  on('turn.start', ($, e, next) => { void log($, 'turn.start', { agentId: e.agentId, text: String(e.text).slice(0, 300) }); return next(e) })
  on('turn.complete', async ($, e, next) => { void log($, 'turn.complete', { tokens: e.agentId ? undefined : (await $.session.usage()).context?.tokens, agentId: e.agentId, reason: (e as any).reason, answer: String((e as any).answer).slice(0, 200) }); return next(e) })
  on('tool.call', async ($, e, next) => { // main session only, with refusals
    const res = await next(e)
    if (!e.agentId) void log($, 'tool.call', { tool: e.tool, input: JSON.stringify(e).slice(0, 260), deny: res.deny, error: res.isError })
    return res
  })
  on('classic.Stop', ($, e, next) => { void log($, 'classic.Stop', { id: e.session_id, crons: (e as any).session_crons, tasks: (e as any).background_tasks }); return next(e) })
  on('classic.SessionStart', ($, e, next) => { void log($, 'classic.SessionStart', { source: e.source, id: e.session_id }); return next(e) })
}
