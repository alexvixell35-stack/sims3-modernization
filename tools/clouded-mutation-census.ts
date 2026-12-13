// Static census of object- and lot-local time mutations on clouded lots (docs/clouded-mutations-objtime.md): every
// AddAlarm* call site in the decompiled lot-object classes, classified by manager (own lot / Global / other), alarm type,
// the method that sets it, and what a born and a re-clouded lot get today and with kCloudedAlarmCarry. Read only; no game run.
// Prints counts and a per-site CSV (method names only, never EA code).
//
//   node tools/clouded-mutation-census.ts [--decomp <decompiled script dir>] [--csv <out.csv>] [--top N]
//   node tools/clouded-mutation-census.ts --self-check        synthetic fixture, no game data
//
// Rules [verified in the decompile, docs/clouded-mutations-objtime.md §2]:
//   GameObject.AddAlarm* puts the alarm on the object's lot AlarmManager (Global when the object has no lot); Dispose clears
//   only the lot manager's timers of a lot object (AlarmManager.OnDispose); a re-cloud page-in runs PostLoad (OnLoad,
//   OnStartup), never OnCreation; NeverPersisted alarms are dropped by a save + load too, so the object re-arms them itself.
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

export type Site = { cls: string; file: string; line: number; method: string; mgr: 'own' | 'global' | 'other'; type: string; cb: string; owner: string };

const kStartup = /^(OnStartup|OnLoad|ImportContent|OnPostLoad|PostLoad|OnLoadFixup|OnWorldLoadFinished|OnPostWorldLoad|PersistPostLoad)$/;

// split the call's arguments at depth 0 (one line; a call that wraps gets the rest of the line only)
function args(s: string, open: number): string[] {
  const out: string[] = []; let d = 0, cur = '';
  for (let i = open + 1; i < s.length; i++) {
    const c = s[i];
    if (c === '(' || c === '[' || c === '{') d++;
    if (c === ')' || c === ']' || c === '}') { if (d === 0) { out.push(cur.trim()); return out; } d--; }
    if (c === ',' && d === 0) { out.push(cur.trim()); cur = ''; continue; }
    cur += c;
  }
  if (cur.trim()) out.push(cur.trim());
  return out;
}

export function scanText(text: string, cls: string, file: string): Site[] {
  const sites: Site[] = [];
  let method = '?';
  const lines = text.split(/\r?\n/);
  for (let i = 0; i < lines.length; i++) {
    const l = lines[i];
    const m = /^\t+(?:public|private|protected|internal)[^=;]*?\b([A-Za-z_]\w*)\s*\([^;]*$/.exec(l);
    if (m && !/\b(class|struct|delegate|new)\b/.test(l.split('(')[0])) method = m[1];
    const re = /((?:[\w.]+)\.)?(AddAlarm(?:Repeating|Day|DayNonRepeating)?)\s*\(/g;
    let c: RegExpExecArray | null;
    while ((c = re.exec(l))) {
      const pre = c[1] ?? '';
      if (/\bvoid\b|AlarmHandle\s+AddAlarm/.test(l)) continue;   // a declaration, not a call
      const a = args(l, c.index + c[0].length - 1);
      const mgr = /AlarmManager\.Global\.$/.test(pre) ? 'global' : pre === '' || pre === 'base.' || pre === 'this.' ? 'own' : 'other';
      const t = /AlarmType\.(\w+)/.exec(l);
      const cbRaw = (a[2] ?? '?').replace(/^new AlarmTimerCallback\((.*)\)$/, '$1');
      const cb = /^[\w.]+$/.test(cbRaw) ? cbRaw.replace(/^(this|base)\./, '') : /=>|delegate/.test(cbRaw) ? '<lambda>' : '?';
      // owner: GameObject.AddAlarm* on X puts it on X's lot manager with owner X (Global when X is a Sim) [verified GameObject.AddAlarm];
      // an AlarmManager's AddAlarm* takes the owner as its last argument
      const owner = mgr === 'own' ? 'this' : /AlarmManager(\.Global)?\.$/.test(pre) || pre === 'AlarmManager.' ? (a.length >= 6 ? a[a.length - 1] : '?') : pre.replace(/\.$/, '');
      sites.push({ cls, file, line: i + 1, method, mgr, type: t ? t[1] : '?', cb, owner });
    }
  }
  return sites;
}

// owner scope of a call site, by the owner expression [inferred from the names; the runtime counters are the proof]: Sims,
// households and situations are never paged (their alarms survive a re-cloud); a lot is never paged; anything else is an object
const kSimOwner = /^(Actor|actor|sim|Sim|mSim|Child|child|mActor|MyGhost|Bonehilda|Parent\.Bonehilda|Parent\.Worker|mHousehold|Household)$/;
export function ownerKind(o: string): 'object' | 'sim' | 'situation' | 'lot' | 'none' | '?' {
  if (o === 'null') return 'none';
  if (o === '?' || o === '') return '?';
  if (kSimOwner.test(o)) return 'sim';
  if (/^(parent|s|this\.Parent|Parent)$/.test(o)) return 'situation';
  if (/^(lotHome|lot|Lot|LotCurrent)$/.test(o)) return 'lot';
  return 'object';
}
// a callback on another field (x.Method): an object field is remapped by id; a helper class (closure, functor, instanceData) is
// cloned with its object fields remapped, and refused at runtime when it holds a Sim or an interaction (Sim-target exemption)
const kObjCb = /^(Target|Target\.\w+|mJig|mSetdownJig|mEmergencyJig|mFishTank|showStage|urnstone|bonehildaCoffin|mFlyJig)\.\w+$/;

// what a born lot and a re-clouded lot get at page-in for one site
export function classify(s: Site, allow: Set<string>): { born: string; rcNow: string; rcCarry: string } {
  const key = s.cls + '.' + s.cb;
  const startup = kStartup.test(s.method);
  const passive = startup || s.method === 'OnCreation';
  const born = !passive ? 'n/a (needs a Sim)' : allow.has(key) ? 'replayed' : s.mgr === 'own' ? 'once if local (AlarmPark)' : 'restarts at page-in';
  let rcNow: string, rcCarry: string;
  const ok = ownerKind(s.owner);
  const helperCb = s.cb.includes('.') && !kObjCb.test(s.cb);
  const dor = s.type === 'DeleteOnReset';
  if (s.type === 'NeverPersisted') { rcNow = rcCarry = 'n/a (save drops it too)'; }
  else if (startup) { rcNow = rcCarry = 're-armed by startup'; }
  else if (ok === 'sim' || ok === 'situation' || ok === 'lot') { rcNow = rcCarry = 'not lost (owner never paged)'; }
  else if (ok === '?') { rcNow = 'unknown owner'; rcCarry = 'open (owner unknown)'; }
  else {
    // an object owner (or none on Global): own / other land on the owner's lot manager, cleared by Dispose; Global keeps a dead timer
    rcNow = s.mgr === 'global' ? 'dropped at fire (owner gone)' : 'LOST';
    rcCarry = helperCb ? 'carried (all) unless the helper holds a Sim' : s.mgr === 'global' || dor || ok === 'none' ? 'carried (all)' : 'carried';
  }
  return { born, rcNow, rcCarry };
}

export function allowList(catchUpSrc: string): Set<string> {
  const s = new Set<string>();
  for (const m of catchUpSrc.matchAll(/"([A-Z]\w+\.[A-Z]\w+)"/g)) s.add(m[1]);
  return s;
}

function walk(dir: string, out: string[]) {
  for (const e of readdirSync(dir, { withFileTypes: true })) {
    const p = join(dir, e.name);
    if (e.isDirectory()) walk(p, out); else if (e.name.endsWith('.cs')) out.push(p);
  }
}

function isLotObjectDir(rel: string): boolean { return /Sims3\.Gameplay\.Objects|Sims3StoreObjects|Sims3\.Store\.Objects/.test(rel); }

function run(decomp: string, csv: string | null, top: number) {
  const files: string[] = [];
  for (const asm of ['Sims3GameplayObjects', 'Sims3GameplaySystems', 'Sims3StoreObjects']) if (existsSync(join(decomp, asm))) walk(join(decomp, asm), files);
  const here = new URL('.', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
  const allow = allowList(readFileSync(join(here, '..', 'mods', 'ts3fixes', 'src', 'CloudedCatchUp.cs'), 'utf8'));
  const sites: Site[] = [];
  for (const f of files) {
    const rel = f.slice(decomp.length + 1).replace(/\\/g, '/');
    if (!isLotObjectDir(rel)) continue;
    const cls = rel.split('/').pop()!.replace(/\.cs$/, '');
    sites.push(...scanText(readFileSync(f, 'utf8'), cls, rel));
  }
  const tally = (k: (s: Site) => string) => { const m = new Map<string, number>(); for (const s of sites) m.set(k(s), (m.get(k(s)) ?? 0) + 1); return [...m].sort((a, b) => b[1] - a[1]).map(([a, b]) => `${a}=${b}`).join(' '); };
  console.log(`census: files=${files.length} sites=${sites.length} classes=${new Set(sites.map(s => s.cls)).size}`);
  console.log(`mgr: ${tally(s => s.mgr)}`);
  console.log(`type: ${tally(s => s.type)}`);
  console.log(`born: ${tally(s => classify(s, allow).born)}`);
  console.log(`recloud-now: ${tally(s => classify(s, allow).rcNow)}`);
  console.log(`recloud-carry: ${tally(s => classify(s, allow).rcCarry)}`);
  console.log(`recloud-carry global+other (not NeverPersisted): ${tally(s => s.mgr === 'own' || s.type === 'NeverPersisted' ? '' : s.mgr + ':' + classify(s, allow).rcCarry).replace(/(^| )=\d+/, '')}`);
  const lost = sites.filter(s => classify(s, allow).rcNow === 'LOST');
  const byCls = new Map<string, number>(); for (const s of lost) byCls.set(s.cls, (byCls.get(s.cls) ?? 0) + 1);
  console.log(`lost-on-recloud classes=${byCls.size} top: ` + [...byCls].sort((a, b) => b[1] - a[1]).slice(0, top).map(([a, b]) => `${a}:${b}`).join(' '));
  console.log(`lost-passive (OnCreation): ` + lost.filter(s => s.method === 'OnCreation').map(s => s.cls + '.' + s.cb).join(' '));
  if (csv) {
    writeFileSync(csv, 'class,method,mgr,type,callback,owner,born,recloud_now,recloud_carry,file,line\n' + sites.map(s => { const c = classify(s, allow); return [s.cls, s.method, s.mgr, s.type, s.cb, s.owner.replace(/,/g, ';'), c.born, c.rcNow, c.rcCarry, s.file, s.line].join(','); }).join('\n') + '\n');
    console.log(`csv: ${csv}`);
  }
}

function selfCheck(): number {
  let fail = 0;
  const ok = (c: boolean, m: string) => { if (!c) { fail++; console.log('FAIL ' + m); } };
  const src = [
    'public class Plant : GameObject',
    '{',
    '\tpublic override void OnCreation()',
    '\t{',
    '\t\tmA = AddAlarmDay(5f + num, DaysOfTheWeek.All, EvaluatePlantGrowth, "PlantGrowth: " + ToString(), AlarmType.AlwaysPersisted);',
    '\t}',
    '\tpublic override void OnStartup()',
    '\t{',
    '\t\tAddAlarm(1f, TimeUnit.Hours, new AlarmTimerCallback(Tick), "t", AlarmType.AlwaysPersisted);',
    '\t\tAlarmManager.Global.AddAlarm(2f, TimeUnit.Minutes, Steam, "s", AlarmType.NeverPersisted, this);',
    '\t}',
    '\tprivate void Cook(int x)',
    '\t{',
    '\t\tmB = base.AddAlarm(f(1, 2), TimeUnit.Hours, delegate { Done(); }, "c", AlarmType.DeleteOnReset);',
    '\t\tAlarmManager.Global.AddAlarm(1f, TimeUnit.Hours, Fade, "f", AlarmType.AlwaysPersisted, this);',
    '\t\tsim.LotCurrent.AlarmManager.AddAlarm(1f, TimeUnit.Hours, X, "x", AlarmType.AlwaysPersisted, sim);',
    '\t}',
    '\tpublic AlarmHandle AddAlarm(float time, TimeUnit unit, AlarmTimerCallback callback, string name, AlarmType alarmType)',
    '}'].join('\n');
  const s = scanText(src, 'Plant', 'x/Plant.cs');
  ok(s.length === 6, 'six call sites, declaration skipped (' + s.length + ')');
  ok(s[0].method === 'OnCreation' && s[0].cb === 'EvaluatePlantGrowth' && s[0].mgr === 'own' && s[0].type === 'AlwaysPersisted', 'day alarm parsed');
  ok(s[1].cb === 'Tick' && s[1].method === 'OnStartup', 'wrapped callback + startup');
  ok(s[2].mgr === 'global' && s[2].type === 'NeverPersisted', 'global never-persisted');
  ok(s[3].cb === '<lambda>' && s[3].mgr === 'own' && s[3].method === 'Cook', 'lambda in interaction, base.');
  ok(s[5].mgr === 'other', 'another manager');
  const allow = allowList('static readonly string[] kCxAllow = { "Plant.EvaluatePlantGrowth", "TrashPile.Xy" };');
  ok(allow.has('Plant.EvaluatePlantGrowth') && allow.size === 2, 'allow list read');
  const c0 = classify(s[0], allow), c1 = classify(s[1], allow), c2 = classify(s[2], allow), c3 = classify(s[3], allow), c4 = classify(s[4], allow);
  ok(c0.born === 'replayed' && c0.rcNow === 'LOST' && c0.rcCarry === 'carried', 'plant growth: replayed born, lost on re-cloud, carried');
  ok(c1.rcNow === 're-armed by startup' && c1.born === 'once if local (AlarmPark)', 'startup alarm re-armed');
  ok(c2.rcNow.startsWith('n/a'), 'never-persisted not counted');
  ok(c3.born.startsWith('n/a') && c3.rcNow === 'LOST', 'interaction alarm: born n/a, lost on re-cloud');
  ok(c4.rcCarry === 'carried (all)' && c4.rcNow === 'dropped at fire (owner gone)', 'global object alarm: carried under kCloudedAlarmCarryAll');
  ok(s[5].owner === 'sim' && classify(s[5], allow).rcCarry === 'not lost (owner never paged)', 'Sim-owned alarm on another manager: never paged');
  ok(classify(s[3], allow).rcCarry === 'carried (all)', 'own DeleteOnReset: carried under kCloudedAlarmCarryAll');
  const t = scanText('\tpublic void Run()\n\t{\n\t\tTarget.AddAlarm(1f, TimeUnit.Hours, Target.Spoil, "x", AlarmType.AlwaysPersisted);\n\t\tActor.AddAlarm(1f, TimeUnit.Hours, Done, "y", AlarmType.AlwaysPersisted);\n\t\tAlarmManager.Global.AddAlarm(1f, TimeUnit.Hours, Fade, "f", AlarmType.AlwaysPersisted, null);\n\t\tTarget.AddAlarm(1f, TimeUnit.Hours, instanceData.Cb, "z", AlarmType.DeleteOnReset);\n\t}', 'Box', 'x/Box.cs');
  ok(t[0].owner === 'Target' && classify(t[0], allow).rcCarry === 'carried', 'object owner via X.AddAlarm: carried by the lot capture');
  ok(classify(t[1], allow).rcCarry.startsWith('not lost'), 'Actor owner: Global, Sim scope');
  ok(t[2].owner === 'null' && classify(t[2], allow).rcCarry === 'carried (all)', 'owner-less Global: carried by its anchor');
  ok(classify(t[3], allow).rcCarry === 'carried (all) unless the helper holds a Sim', 'helper callback target: runtime field check');
  console.log(fail === 0 ? 'clouded-mutation-census self-check: PASS' : `clouded-mutation-census self-check: ${fail} FAIL`);
  return fail;
}

const argv = process.argv.slice(2);
const opt = (k: string) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : null; };
if (argv.includes('--self-check')) process.exit(selfCheck() ? 1 : 0);
const decomp = opt('--decomp') ?? join(process.cwd(), 'game-copy', 'decompiled');
if (!existsSync(decomp)) { console.log(`clouded-mutation-census: no decompile at ${decomp} (local only; pass --decomp)`); process.exit(0); }
run(decomp, opt('--csv'), Number(opt('--top') ?? 25));
