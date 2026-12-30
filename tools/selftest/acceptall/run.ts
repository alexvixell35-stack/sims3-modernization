// Offline self-check: a dialog_expect accept_all window accepts only dialogs the step names; all others get their rule or the safe default.
//   node tools/selftest/acceptall/run.ts [repo root, to check another tree]
// The C# runs in the game only, so this checks the gate in the source and replays kDialogRules/kSafeWords on button lists.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = process.argv[2] ?? resolve(import.meta.dirname, '..', '..', '..');
const read = (p: string): string => readFileSync(join(ROOT, p), 'utf8');
const H = read('mods/ts3agent/src/plugin/Handlers/HarnessHandlers.cs');
const P = read('mods/ts3agent/src/plugin/Handlers/AutopilotHandlers.cs');

// the gate: an unnamed dialog leaves the accept_all branch before the rules-off click
assert.ok(!P.includes('sExpectRules = false'), 'accept_all turns the rules off for every dialog (unknown ones are accepted)');
const all = P.slice(P.indexOf('if (sExpectAll)', P.indexOf('static bool ApExpected')));
const gate = all.indexOf('if (!sExpectNames.Exists(n => low.IndexOf(n) >= 0)) return false;');
assert.ok(gate > 0 && gate < all.indexOf('args["rules"] = false'), 'unnamed dialogs must fall to the normal autopilot');
assert.ok(P.includes('if (sExpectTitle != null) sExpectNames.Add(sExpectTitle);'), 'the trigger title names its dialog');

const strings = (s: string): string[] => [...s.matchAll(/"((?:\\.|[^"\\])*)"/g)].map(m => m[1].replace(/\\(.)/g, '$1'));
const table = H.slice(H.indexOf('kDialogRules = {'), H.indexOf('};', H.indexOf('kDialogRules = {')));
const rules = [...table.matchAll(/new\[\] \{ new\[\] \{(.*?)\}, new\[\] \{(.*?)\} \},/g)].map(m => [strings(m[1]), strings(m[2])]);
const safe = strings(/kSafeWords = \{(.*?)\};/.exec(H)![1]);

// what the window does with a dialog: named = accepted; else rule, only button, safe default, or blocked (the job fails)
function answer(text: string, buttons: string[], names: string[] = [], trip = false): string {
  const low = text.toLowerCase();
  if (names.some(n => low.includes(n))) return 'named';
  const hit = rules.flatMap(([f, w]) => f.filter(x => low.includes(x)).map(x => ({ x, w })))[0];
  if (hit && !(trip && (hit.x === 'name your saved game' || hit.x.includes('travel ')))) {
    for (const w of hit.w) { const b = buttons.find(b => b.includes(w)); if (b) return `rule ${b}`; }
  }
  if (hit && trip && hit.x.includes('travel ')) return 'rule accept';
  if (buttons.length === 1) return `only ${buttons[0]}`;
  for (const w of safe) { const b = buttons.find(b => b === w || b.startsWith(w + ' ') || b.startsWith(w + ',') || (w.length > 2 && b.includes(w))); if (b) return `safe ${b}`; }
  return 'blocked';
}
assert.equal(answer('Mod Scripts Found', ['accept', 'quit']), 'rule accept');                                  // known harmless
assert.equal(answer('There are new towns available for your Sims', ['yes', 'no']), 'rule no');                 // known harmful
assert.equal(answer('Are you sure you would like to have this Sim travel to the Future?', ['accept', 'cancel']), 'rule cancel');
assert.equal(answer('Are you sure you would like to have this Sim travel to the Future?', ['accept', 'cancel'], [], true), 'rule accept'); // travel step
assert.equal(answer('Never seen before. Do it?', ['accept', 'cancel']), 'safe cancel');                        // unknown, two buttons
assert.equal(answer('Never seen before. Which one?', ['red', 'blue']), 'blocked');
assert.equal(answer('A plain notice', ['ok']), 'only ok');                                                     // one button
assert.equal(answer('Moving to a New Town', ['accept', 'cancel'], ['moving to a new town']), 'named');         // named in the step
assert.ok(read('tools/harness/vanilla-steps.ts').includes('names: MOVE_DIALOGS'), 'the move repro names its dialogs');
// every command that starts a trip arms the trip rules (the portal confirm and the travel save's name are accepted)
const T = read('mods/ts3agent/src/plugin/Handlers/TravelHandlers.cs');
const TRIPS = ['travel_vacation', 'travel_university', 'travel_future', 'travel_home'];
for (const c of TRIPS) {
  const fn = c.replace(/(^|_)(\w)/g, (_m, _u, ch) => ch.toUpperCase()), at = T.indexOf(`static object ${fn}(Args a)`);
  assert.ok(at > 0 && T.slice(at, T.indexOf('static object ', at + 20)).includes('sTripSaveUntil ='), `${fn} must set sTripSaveUntil`);
}

// lint: a travel, move or switch step inside an accept_all window without names needs a command that needs no name: a trip (rules above),
// or one that drives the game without its dialogs ("Switch anyway?" stays declined by rule)
const NO_NAME = [...TRIPS, 'travel_state', 'switch_household', 'move_household', 'move_active_household', 'move_active_household_status', 'et_move_lot'];
const unnamed = (steps: any[]): string[] => {
  let open = false;
  return steps.flatMap(s => {
    if (s.cmd === 'dialog_expect') open = !!s.args?.accept_all && !s.args.names && !s.args.title;
    return open && /^(travel_|switch_|move_.*household|et_move|quit)/.test(s.cmd) && !NO_NAME.includes(s.cmd) ? [s.cmd] : [];
  });
};
assert.deepEqual(unnamed([{ cmd: 'dialog_expect', args: { accept_all: true } }, { cmd: 'quit_game' }]), ['quit_game']);
assert.deepEqual(unnamed([{ cmd: 'dialog_expect', args: { accept_all: true, names: ['x'] } }, { cmd: 'quit_game' }]), []);
assert.deepEqual(JSON.parse(read('tools/harness/repros.json')).flatMap((r: any) => unnamed(r.steps ?? []).map(c => `${r.id}: ${c}`)), [], 'name the dialog in dialog_expect (names: [...]) or add a rule');
console.log('acceptall selftest OK');
