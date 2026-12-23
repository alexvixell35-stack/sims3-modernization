// Selection guard, static part (no game). Selecting a Sim of another household is not harmless: EA's PlumbBob.DoSelectActor
// marks that household protected and makes it the active one (a repro nearly did that on 2026-12-04). At run time ts3agent
// refuses it (Util.SelectGuard: set_active_sim, inventory_stress, PlumbBob.*SelectActor through reflect_call) unless the
// step passes allow_npc true; play_household / switch_household are the intended switches. This check keeps both ends honest:
//   1. every PlumbBob.*SelectActor call in mods/ts3agent/src sits in a method that calls Util.SelectGuard first (or is in
//      ALLOW_METHODS), and ReflectCall guards the reflection route;
//   2. no step of repros.json, feature-repros.json, release-check-repros.json or queues/*.json selects by an NPC target:
//      allow_npc, a "picked:N" Sim (pick_sims leaves the active household out by default) or a *SelectActor reflect_call.
//      A reviewed case goes in ALLOW_STEPS with its reason.
//   node tools/harness/select-guard.ts               gate (exit 1 on a problem)
//   node tools/harness/select-guard.ts --self-check  unit cases with mutations, then the gate
// shortcut: a Sim named by full name is not judged (the save decides its household); the run-time guard covers it.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..'), AGENT_SRC = join(ROOT, 'mods', 'ts3agent', 'src');
const ALLOW_METHODS: Record<string, string> = { PlayHousehold: 'the intended household switch (play_household)',
  FngSelect: 'the family switch is what autospeedswitch-force tests; FngSpeedTrigger switches back in its finally (docs/12305)' };
// "<repro or job id>:<cmd>" -> why the step may select outside the household
const ALLOW_STEPS: Record<string, string> = {};
const SELECT = /\bPlumbBob\.\w*SelectActor\s*\(/, GUARD = /\bSelectGuard\s*\(/;
const DECL = /^[ \t]*(?:(?:public|private|internal|protected|static|unsafe|override)\s+)+[\w.<>\[\], ]+?\s+(\w+)\s*\([^)]*\)\s*(?:\{|\/\/|$)/gm;

// select calls of one C# file that no guard covers: the method's text up to the call must hold a SelectGuard call
export function unguardedSelects(src: string, file: string): string[] {
  const code = src.replace(/\/\/.*$/gm, m => ' '.repeat(m.length)), decls = [...code.matchAll(DECL)].map(m => ({ name: m[1], at: m.index! })), out: string[] = [];
  for (const m of code.matchAll(new RegExp(SELECT, 'g'))) {
    const d = [...decls].reverse().find(x => x.at <= m.index!), name = d?.name ?? '?';
    if (ALLOW_METHODS[name] || GUARD.test(code.slice(d?.at ?? 0, m.index))) continue;
    out.push(`${file}:${code.slice(0, m.index).split('\n').length} ${name}: ${m[0].replace(/\s*\($/, '')} without Util.SelectGuard before it (a Sim outside the active household would switch households)`);
  }
  return out;
}
// the reflection route: ReflectCall must test for PlumbBob *SelectActor and call the guard before it invokes
export function reflectGuarded(src: string): boolean {
  const at = src.search(/static object ReflectCall\s*\(/), inv = src.indexOf('mi.Invoke(', at), body = at < 0 || inv < 0 ? '' : src.slice(at, inv);
  return /"PlumbBob"/.test(body) && /"SelectActor"/.test(body) && GUARD.test(body);
}

// steps (any object with a string "cmd") under a JSON value that select by an NPC target
export function npcSelectSteps(json: unknown, where: string, allow = ALLOW_STEPS): string[] {
  const out: string[] = [];
  const walk = (o: any, id: string) => {
    if (Array.isArray(o)) { for (const x of o) walk(x, id); return; }
    if (!o || typeof o !== 'object') return;
    if (typeof o.id === 'string') id = o.id;
    if (typeof o.cmd === 'string' && !allow[`${id}:${o.cmd}`]) {
      const a = o.args ?? {}, path = typeof a.path === 'string' ? a.path : '';
      const why = a.allow_npc ? 'passes allow_npc'
        : o.cmd === 'set_active_sim' && /^picked:/i.test(String(a.sim ?? '')) ? `selects "${a.sim}" (pick_sims picks outside the active household)`
        : /^reflect_call/.test(o.cmd) && /SelectActor/.test(path) ? `selects through reflection (${path})` : '';
      if (why) out.push(`${where} ${id}: step ${o.cmd} ${why}: that makes the Sim's household the active one; select a household Sim, use play_household, or list it in select-guard.ts ALLOW_STEPS with the reason`);
    }
    for (const v of Object.values(o)) walk(v, id);
  };
  walk(json, '?');
  return out;
}

function csFiles(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap(e => e.isDirectory() ? csFiles(join(dir, e.name)) : e.name.endsWith('.cs') ? [join(dir, e.name)] : []);
}
export function gate(): string[] {
  const bad = csFiles(AGENT_SRC).flatMap(f => unguardedSelects(readFileSync(f, 'utf8'), f.slice(AGENT_SRC.length + 1).replace(/\\/g, '/')));
  if (!reflectGuarded(readFileSync(join(AGENT_SRC, 'plugin', 'Handlers', 'ReflectHandlers.cs'), 'utf8'))) bad.push('ReflectHandlers.cs ReflectCall: no Util.SelectGuard for PlumbBob *SelectActor before mi.Invoke');
  const H = import.meta.dirname, files = ['repros.json', 'feature-repros.json', 'release-check-repros.json'].map(f => join(H, f)).filter(existsSync)
    .concat(readdirSync(join(H, 'queues')).filter(f => f.endsWith('.json')).map(f => join(H, 'queues', f)));
  for (const f of files) { try { bad.push(...npcSelectSteps(JSON.parse(readFileSync(f, 'utf8')), f.slice(H.length + 1).replace(/\\/g, '/'))); } catch (e) { bad.push(`${f.slice(H.length + 1)}: not read (${(e as Error).message.slice(0, 80)})`); } }
  return bad;
}

function selfCheck(): void {
  // the handler shapes of SimHandlers.cs SetActiveSim, InventoryStressHandlers.cs and HarnessHandlers.cs PlayHousehold
  const set = `        static object SetActiveSim(Args a)
        {
            Sim s = Util.FindSim(a, "sim");
            Util.SelectGuard(s, a);
            if (!PlumbBob.SelectActor(s)) throw new McpException("the game refused to select " + s.FullName);
            return Util.SimSummary(s.SimDescription);
        }
        static object PlayHousehold(Args a)
        {
            RunAsync("play_household " + name, delegate { PlumbBob.ForceSelectActor(target.GetRandomNonRoommateSim()); });
        }
        static object Other(Args a)
        {
            // PlumbBob.SelectActor(x) in a comment is no call
            Sim was = PlumbBob.SelectedActor;
            return null;
        }`;
  assert.deepEqual(unguardedSelects(set, 'X.cs'), [], 'guarded select, the allowed switch, a comment, SelectedActor');
  const noGuard = unguardedSelects(set.replace('            Util.SelectGuard(s, a);\n', ''), 'X.cs'); // mutation: the guard line removed
  assert.equal(noGuard.length, 1); assert.match(noGuard[0], /^X\.cs:4 SetActiveSim: PlumbBob\.SelectActor without Util\.SelectGuard/);
  assert.match(unguardedSelects(set.replace('PlayHousehold', 'PlayOther'), 'X.cs')[0], /PlayOther: PlumbBob\.ForceSelectActor/, 'mutation: the same switch outside the allow list');
  assert.equal(unguardedSelects('static void A(Args a) { Util.SelectGuard(s, a); }\nstatic void B() { PlumbBob.DoSelectActor(s, true); }', 'X.cs').length, 1, 'a guard in another method does not count');
  const refl = 'static object ReflectCall(Args a)\n{\n  if (mi.DeclaringType.Name == "PlumbBob" && name.IndexOf("SelectActor", StringComparison.Ordinal) >= 0)\n    foreach (object o in conv) Util.SelectGuard(o as Sim, a);\n  result = mi.Invoke(null, conv);\n}';
  assert.equal(reflectGuarded(refl), true); assert.equal(reflectGuarded(refl.replace('Util.SelectGuard(o as Sim, a);', ';')), false, 'mutation: guard dropped');
  assert.equal(reflectGuarded(refl.replace('  result = mi.Invoke', '  x();\n}\nvoid Late() {\n  result = mi.Invoke').replace('static object ReflectCall', 'static object Other')), false, 'not in ReflectCall');
  // steps: repros.json shapes ({cmd, args, waitS, note}); the two set_active_sim steps on main name a household Sim
  const lib = [{ id: 'ok', steps: [{ cmd: 'set_active_sim', args: { sim: 'A Sim' }, waitS: 2 }, { cmd: 'reflect_call', args: { path: '@door.SetLockType', args: ['SelectedHousehold'] } }, { cmd: 'age_up', args: { sim: 'picked:1' } }, { cmd: 'play_household', args: { name: 'X' } }] },
    { id: 'npc', steps: [{ cmd: 'pick_sims', args: { age: 'teen', count: 1 } }, { cmd: 'set_active_sim', args: { sim: 'picked:1' } }], cleanup: [{ cmd: 'reflect_call_async', args: { path: 'Sims3.Gameplay.Core.PlumbBob.SelectActor', args: ['@npc'] } }] },
    { id: 'meant', steps: [{ cmd: 'set_active_sim', args: { sim: 'B Sim', allow_npc: true } }] }];
  const s = npcSelectSteps(lib, 'repros.json');
  assert.deepEqual(s.map(x => x.split(':')[0]), ['repros.json npc', 'repros.json npc', 'repros.json meant']);
  assert.match(s[0], /set_active_sim selects "picked:1"/); assert.match(s[1], /reflect_call_async selects through reflection \(Sims3\.Gameplay\.Core\.PlumbBob\.SelectActor\)/); assert.match(s[2], /passes allow_npc/);
  assert.equal(npcSelectSteps(lib, 'r', { 'meant:set_active_sim': 'reviewed' }).length, 2, 'ALLOW_STEPS');
  assert.equal(npcSelectSteps({ jobs: [{ id: 'j', run: { steps: [{ cmd: 'set_active_sim', args: { sim: 'picked:2' } }] } }] }, 'queues/q.json').length, 1, 'a queue job with inline steps');
  const bad = gate();
  assert.deepEqual(bad, [], 'repo gate');
  console.log('select-guard self-check ok');
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  if (process.argv.includes('--self-check')) selfCheck();
  else { const bad = gate(); for (const b of bad) console.log(`FAIL ${b}`); if (!bad.length) console.log('select-guard: every ts3agent select is guarded, no repro or queue step selects by an NPC target'); process.exitCode = bad.length ? 1 : 0; }
}
