// Interactions that loop by design (a role job re-pushed while the Sim is idle), not stuck Sims: Late Night bouncers
// (VelvetRopes.WatchDoor re-routes to its slot every 5 sim-minutes until the role ends).
export const endlessJob = (interaction: string): boolean => /^Watch Door$/.test(interaction);

// States in which a Sim is meant to stand still for a long time (Rodney, 2026-10-17: a Sim "frozen solid" in Seasons
// winter was counted as stuck). Only when the Sim is not routing: a Sim in one of these that routes without moving is
// still a stuck route.
// 2026-10-21 bp-ut2-stuck-off/-on (docs/143 §8.12): 27 of 37 and 7 of 20 "stuck" Sims were shifts inside a work building
// ("Work Until End of Shift (6:30 PM)", left at shift end) or long venue activities (performances, dancing, reading,
// watching, playing an instrument, swings) that last longer than the 3 minutes of 6 checks; they stand still by design too.
// 2026-12-04 (docs/918): EA names a timed sleep "Sleep (7:00 AM)" / "Sleep Until Fully Rested (6:30 AM)" (the wake-up time), which
// the exact-name list missed: 60 such rows in the offline invariants scan.
// 2026-12-04 lead sweep (docs/955 §3): "Sleep Until Fully Rested" (bed, 2-8 sim-h) and "Work out until fatigued" (treadmill or
// bench until the fatigue motive runs out) were 'held > 120 sim-min' leads in 51 and 52 logs; both stand still by design.
export const stillByDesign = (interaction: string, routing: boolean): boolean =>
  !routing && (/^(Freeze Solid|Frozen Solid|Thaw|Thaw Out|Pass Out|Passed Out|Faint|Sleep|Sleep Until .+|Nap|Be Frozen)( \(\d{1,2}:\d\d [AP]M\))?$/i.test(interaction) ||
    /^(Work Until End of Shift\b.*|Performance|Perform For Tips|Watch|Swing|Blues|Jam|Slow Dance|Dance\b.*|(Re)?[Rr]ead\b.*|Work [Oo]ut until fatigued( \(.*\))?)$/.test(interaction));

// The one rule every stuck check uses: an interaction that neither loops by design nor stands still by design.
// inTransit (sims_activity in_transit): a ts3fixes unseenfbpre walk-time hold (docs/202 §3.7), standing still on purpose
// until its end (the agent drops it from the table after the end, so a hold that never ends is judged normally).
export const mayBeStuck = (interaction: string | null | undefined, routing: boolean, inTransit = false): boolean =>
  !inTransit && !!interaction && !endlessJob(interaction) && !stillByDesign(interaction, routing);

// The trigger action that recreates what the Sim was doing (extend with every new repro action).
export function trigger(s: { interaction?: string | null; name: string }): object | null {
  const i = String(s.interaction ?? '');
  if (/^Go Home$/i.test(i)) return { cmd: 'sim_go_home', args: { sim: s.name } };
  const visit = /^Visit (?:the )?(.+?)(?: household)?$/i.exec(i);
  if (visit) return { cmd: 'sim_visit_lot', args: { sim: s.name, lot: visit[1] }, optional: true };
  return null;
}

// A draft repro entry for a stuck Sim (stuck-scan.ts candidates, invariants.ts stuck rows): place_sim at its spot plus the
// trigger that matches what it was doing.
export function draftRepro(s: { name: string; interaction?: string | null; lot?: string | null; x: number; z: number; routing?: boolean },
  world: string, moved?: string, tag = ''): object {
  const t = trigger(s);
  return {
    id: `cand-${s.name.toLowerCase().replace(/\W+/g, '-')}${tag ? '-' + tag : ''}`,
    bug: `${s.name} stuck on "${s.interaction}" at ${s.lot ?? 'street'}${s.routing ? ' (routing)' : ''}${moved ? `; moved by a shortcut: ${moved}` : ''}`,
    fix: 'to investigate', save: world.replace(/\.sims3$/, '') || 'Baseline-BP', area: [s.x, s.z],
    steps: [{ cmd: 'place_sim', args: { sim: s.name, x: s.x, z: s.z } }, ...(t ? [t] : [])],
    watch: { kind: 'stuck', sims: [s.name], minutes: 5 }, expect: 'the Sim finishes or gives up (not stuck)',
  };
}

// self-check: node tools/harness/stuck-rule.ts
if (process.argv[1]?.endsWith('stuck-rule.ts')) {
  const ok = !mayBeStuck('Freeze Solid', false) && mayBeStuck('Freeze Solid', true) && !mayBeStuck('Watch Door', true) &&
    mayBeStuck('Go Home', false) && !mayBeStuck(null, false) && !mayBeStuck('Sleep', false) &&
    !mayBeStuck('Work Until End of Shift (6:30 PM)', false) && !mayBeStuck('Dance Wildly Together', false) &&
    !mayBeStuck('Reread "I\'m Still Cool"', false) && !mayBeStuck('Read "Zombies? Zombies!"', false) &&
    mayBeStuck('Work Until End of Shift (6:30 PM)', true) && !mayBeStuck('Sleep (7:00 AM)', false) &&
    !mayBeStuck('Sleep Until Fully Rested (11:30 AM)', false) && mayBeStuck('Sleep Until Fully Rested (6:30 AM)', true) && mayBeStuck('Visit Banzai Lounge', true) && mayBeStuck('Ready', false) &&
    !mayBeStuck('Go Home', false, true) && mayBeStuck('Go Home', false, false) &&
    !mayBeStuck('Sleep Until Fully Rested (4:30 AM)', false) && !mayBeStuck('Work out until fatigued (4:30 PM)', false) &&
    mayBeStuck('Sleep Until Fully Rested', true) && mayBeStuck('Work Late', false) &&
    JSON.stringify((draftRepro({ name: 'Al Bo', interaction: 'Go Home', x: 1, z: 2 }, 'Baseline-BP.sims3') as any).steps[1]) === '{"cmd":"sim_go_home","args":{"sim":"Al Bo"}}';
  console.log(ok ? 'stuck-rule ok' : 'stuck-rule FAIL');
  if (!ok) process.exit(1);
}
