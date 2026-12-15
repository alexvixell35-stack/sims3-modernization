// Offline self-check of the household plan rules (mods/ts3fixes/src/CloudedHouseholdCore.cs + CloudedHousehold.cs, docs/376 §11.8).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedhousehold/run.ts            rules + source shape
//   node tools/selftest/cloudedhousehold/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, tag: string): boolean {
  const c = join(out, `cloudedhousehold-core${tag}.cs`), exe = join(out, `cloudedhousehold-test${tag}.exe`);
  writeFileSync(c, core);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'HouseholdTest.cs'), c], { stdio: tag ? 'ignore' : 'inherit' });
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}

const core = readFileSync(join(SRC, 'CloudedHouseholdCore.cs'), 'utf8');
const hp = readFileSync(join(SRC, 'CloudedHousehold.cs'), 'utf8');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'latin1');
const census = readFileSync(join(SRC, 'CloudedCensus.cs'), 'latin1');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
const rcl = readFileSync(join(SRC, 'CloudedRecloud.cs'), 'utf8');
const cpn = readFileSync(join(SRC, '..', '..', '..', 'native', 'ts3native', 'compaction.cpp'), 'utf8');
const shape: [string, boolean][] = [
  ['switch default on', /kCloudedHouseholdPlan = true;/.test(inst)],
  ['switch gate + cloudedborn', /Instantiator\.kCloudedHouseholdPlan && ShortcutOn\("cloudedborn"\)/.test(hp)],
  ['household scope = IsPlayerSim (unknown = household)', /if \(s == null \|\| !IsPlayerSim\(s\)\) continue;/.test(hp)],
  ['route read from EA segments', /GetNumSegments\(\)/.test(hp) && /GetSegmentStartPoint\(i, out a\)/.test(hp) && /GetSegmentEndPoint\(i, out b\)/.test(hp)],
  ['unreadable route holds (blind list)', /if \(blind\) sHpBlind\.Add\(at\);/.test(hp) && /sHpBlind\.Add\(haveAt \? at : s\.Position\)/.test(hp) && /why = "route unreadable"/.test(hp)],
  // hhplan-1209: a seated household Sim is carried by its vehicle's route (car, taxi, carpool, boat)
  ['vehicle route read for a seated Sim', /Vehicle v = s\.Parent as Vehicle;/.test(hp) && /v\.RoutingComponent\.GetCurrentRoute\(\)/.test(hp)
    && /CloudedHouseholdCore\.RoutePlan\(simRouting, HpSegCount\(sr\), v != null, vehRouting, HpSegCount\(vr\)\)/.test(hp)],
  ['blind position is the vehicle when seated', /if \(v != null\) \{ at = v\.Position;/.test(hp)],
  ['a segment that cannot be read = blind', /!HpAddRoute\(sr, s\.FullName\)\) blind = true;/.test(hp) && /!HpAddRoute\(vr, [^)]*\)\) blind = true;/.test(hp)
    && /if \(!r\.GetSegmentStartPoint\(i, out a\) \|\| !r\.GetSegmentEndPoint\(i, out b\)\) return false;/.test(hp)],
  ['harness picks only quiet lots', /sHpQuiet\[id\] = sHpScanNo;\s*\/\/[^\n]*\n\s*if \(!HpOn\(\)\) return CloudedCore\.kCloudable;/.test(hp) && /if \(!HpQuietNow\(l\.LotId\)\) continue;/.test(hp)],
  ['harness route goal on land, terrain height', /TerrainType\.WorldSea\) continue;/.test(hp) && /World\.GetTerrainHeight\(gx, gz\)/.test(hp) && !/c \+ \(c - sel\.Position\)/.test(hp)],
  ['harness re-cloud kind far', /kind == "far"\) k = HpFarLot\(lot\);/.test(rcl)],
  ['unreadable lot box holds', /why = "lot box unreadable"/.test(hp)],
  ['camera eye', /CameraController\.GetPosition\(\)/.test(hp)],
  ['page-in log line', /clouded-household: pagein lot=0x/.test(hp)],
  ['live scan computes routes once', /HpScanBegin\(sims\);/.test(born)],
  ['live scan asks HpMust after the proxy rules', /r = CbProxyMust\(lot, id\);[^\n]*\n\s*if \(r == CloudedCore\.kCloudable\) r = HpMust\(lot, id\);/.test(born)],
  ['GC-12 NPC car not picked', /d == null \|\| !HpCarPins\(d\) \? null : d\.GetPreferredVehicle\(\)/.test(census)],
  ['GC-12 reserved cars still pin', /GameObject r = s == null \? null : s\.GetReservedVehicle\(\);/.test(census)],
  ['memory gate op 0x20000 before the Compaction mode gate', /if \(lo == 0x20000\) return CpTightOp\(\);[^\n]*\n\s*if \(!g_cpMode\) return 0;/.test(cpn)],
  ['memory gate asks op 7 lo 0x20000, no answer = loose', /t = DiagSend\(7, 0x20000u\); \} catch \(Exception\) \{ t = false; \}/.test(hp)],
  ['NPC car cleanup: non-household, unseen, generated cars only', /bool player = UdPlayer\(s\);[^\n]*\n\s*if \(!CloudedHouseholdCore\.NpcCarDrop\(player, !player && HpClouded\(s\.LotHome\.LotId\), !player && UdOdd\(s, carriers\), !player && TownieUnseen\(s, null\),\s*s\.LotCurrent == LotManager\.ActiveLot, sel != null && CldNear\(/.test(hp)
    && /return !player && homeClouded && !odd && unseen && !onActiveLot && !nearSelected;/.test(core) && /c == null \|\| !c\.GeneratedOwnableForNpc/.test(hp)],
  ['GC-12 unknown description = household', /HpCarPins\(SimDescription d\) \{ return CloudedHouseholdCore\.CarPins\(HpOn\(\), d == null \|\| IsPlayerDesc\(d\), false\); \}/.test(hp)],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log(`FAIL source shape: ${n}`); bad++; }

// 12-10 (docs/376 §11.8 GC-10 removed): no clouding / far-Sim / de-sim shell cancels or edits a Sim's wishes. Every wish the
// old GC-10 forget touched belonged to the active household, so the household rule leaves no Sim it could act on.
const WISH_EDIT = /\.CancelDream\(|\bmDreamNodes\b|\bmDisplayedDreamNodes\b|\.RemoveActiveNode\(|\.BreakPromise\(/;
const wishEdits = (files: [string, string][]) => files.filter(([, t]) => WISH_EDIT.test(t)).map(([n]) => n);
const shells: [string, string][] = readdirSync(SRC).filter((n) => /^(Clouded|Recloud|FarSim|UnloadDesim)\w*\.cs$/.test(n)).map((n) => [n, readFileSync(join(SRC, n), 'utf8')]);
for (const n of wishEdits(shells)) { console.log(`FAIL household wishes edited by a clouding shell: ${n}`); bad++; }
// the guard itself: an injected wish cancel must be seen
if (wishEdits([['CloudedHousehold.cs', hp + '\n w.M.CancelDream(w.N);']]).length !== 1) { console.log('FAIL wish-edit guard misses an injected CancelDream'); bad++; }
if (wishEdits([['CloudedRecloud.cs', rcl.replace('RcReach(roots, 6, 60000, false, lots, via)', 'RcReach(roots, 6, 60000, false, lots, via); x.mDreamNodes')]]).length !== 1) { console.log('FAIL wish-edit guard misses mDreamNodes'); bad++; }

if (process.argv.includes('--mutate')) {
  const EOL = core.includes('\r\n') ? '\r\n' : '\n';
  const muts: [string, string, string][] = [
    ['NPC keeps route-around', 'return !(planOn && householdScope);', 'return !planOn;'],
    ['reserved car pins', '|| ownerPlayer || reservedNow;', '|| ownerPlayer;'],
    ['eye counts', 'return eyeDist < farM || targetDist < farM;', 'return targetDist < farM;'],
    ['segment clip', 'if (t > t1) return false;', ''],
    // hhplan-1209
    ['walking unreadable = blind', 'r |= simSegs > 0 ? kReadSim : kBlind;', 'r |= simSegs > 0 ? kReadSim : 0;'],
    ['own route read', 'if (simRouting) r |= ', 'if (!simRouting) r |= '],
    ['vehicle route read', 'vehRouting && vehSegs > 0 ? kReadVehicle', 'vehSegs > 0 ? kReadVehicle'],
    ['idle vehicle = blind', '? kReadVehicle : kBlind;', '? kReadVehicle : 0;'],
    ['seated Sim counted', 'if (inVehicle) r |= ', 'if (false) r |= '],
    ['box dist x', 'System.Math.Max(System.Math.Max(x0 - px, 0f), px - x1)', 'System.Math.Max(x0 - px, 0f)'],
    ['box dist z', 'System.Math.Max(System.Math.Max(z0 - pz, 0f), pz - z1)', 'System.Math.Max(z0 - pz, 0f)'],
    ['goal range', 'if (k < 0 || k >= kRouteGoals) return false;', 'if (k < 0) return false;'],
    ['goal direction', 'dx = cx - sx, dz = cz - sz', 'dx = sx - cx, dz = sz - cz'],
    ['goal past the half diagonal', 'float ext = half + (', 'float ext = ('],
    ['goal turn', 'k % 3 == 1 ? 15 : -15', 'k % 3 == 1 ? 15 : 15'],
    ['goal no direction', 'if (len < 1f) return false;' + EOL, EOL],   // EOL: an autocrlf checkout has CRLF
    ['camera no direction', 'if (len < 1f) return false;   // no direction', '//'],
    ['camera toward the Sim', 'dx = sx - cx, dz = sz - cz', 'dx = cx - sx, dz = cz - sz'],
    ['camera bisect', 'x0, z0, x1, z1) < nearM) lo = t; else hi = t;', 'x0, z0, x1, z1) < nearM) hi = t; else lo = t;'],
    ['camera target past the eye', 'tx = ex + dx * gapM; tz = ez + dz * gapM;', 'tx = ex; tz = ez;'],
  ];
  let survived = 0;
  muts.forEach(([n, a, b], i) => {
    const c2 = core.replace(a, b);
    if (c2 === core) { console.log(`FAIL mutation anchor missing: ${n}`); survived++; return; }
    const ok = run(c2, `-m${i}`);
    console.log(`${ok ? 'SURVIVED' : 'killed'} mutation: ${n}`);
    if (ok) survived++;
  });
  process.exit(survived ? 1 : 0);
}

if (process.argv.includes('--coverage')) {
  // statement coverage of CloudedHouseholdCore.cs (hhplan-1209): a hit mark before every statement line of a method body and
  // inside every one-line method; the test run writes the marks at exit. shortcut: line level, a one-line `if (a) return x;`
  // counts once whichever way it goes (the --mutate set covers those branches).
  const marks: number[] = [];
  const hitFile = join(out, 'cloudedhousehold-cov.txt');
  const inst = core.split('\n').map((l, i) => {
    const t = l.trim();
    const one = /^(public static [^{=]*\)\s*\{)(.*\}\s*)$/.exec(l);
    if (one) { marks.push(i + 1); return `${one[1]} HhCov.H[${marks.length - 1}] = true; ${one[2]}`; }
    if (!/;\s*(\/\/.*)?$/.test(t) || /^(public|static|const|\/\/|using)/.test(t)) return l;
    marks.push(i + 1);
    return l.replace(t, `HhCov.H[${marks.length - 1}] = true; ${t}`);
  }).join('\n') + `\nstatic class HhCov { public static bool[] H = new bool[${marks.length}]; static HhCov() { System.AppDomain.CurrentDomain.ProcessExit += (s, e) => { var b = new System.Text.StringBuilder(); foreach (bool x in H) b.Append(x ? '1' : '0'); System.IO.File.WriteAllText(@"${hitFile}", b.ToString()); }; } }\n`;
  if (!run(inst, '-cov')) { console.log('FAIL coverage build or run'); process.exit(1); }
  const hits = readFileSync(hitFile, 'utf8');
  const missed = marks.filter((_, k) => hits[k] !== '1');
  console.log(`cloudedhousehold statement coverage: ${marks.length - missed.length}/${marks.length} (${Math.round(100 * (marks.length - missed.length) / marks.length)}%)` + (missed.length ? `; missed lines ${missed.join(', ')}` : ''));
  process.exit(0);
}

if (!run(core, '') || bad) process.exit(1);
console.log(`cloudedhousehold source shape ok (${shape.length} checks)`);
