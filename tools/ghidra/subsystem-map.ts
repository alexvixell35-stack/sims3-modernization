// Subsystem map of TS3W.exe 1.67 (docs/1047). Reads FnFacts.java's output, snaps the hand-set range starts below to the
// nearest gap that few calls and shared globals cross, counts functions and evidence, writes the map CSV.
//   node tools/ghidra/subsystem-map.ts <facts.tsv> [out.csv]
import { readFileSync, writeFileSync } from 'node:fs';
import assert from 'node:assert';

// start (hex), subsystem, detail, confidence, stutter rank (1 = first, 9 = leave), evidence beyond the counted columns
const SEEDS: [number, string, string, string, number, string][] = `
401000|resource system|low-level async file streaming (RWFS)|medium|4|verified RWFS names
4050A8|script/config text|ArgScript parser|high|8|Services/ArgScript tags
410000|platform|window canvas, mouse, IME|high|7|Services/EAApp tags
4150F0|unknown||none|9|no strings or names
419CE0|middleware|JPEG codec|medium|8|JPEGMEM string
430400|middleware|zlib and PNG|high|6|zlib and libpng messages, verified zlib_inflate
441E20|middleware|EAGimex image library|high|8|UI/EAGimex tags
4462B0|platform|locale and message server|high|8|Services/EALocale, EAMessage tags
44D000|UI|EAText: fonts, styles, typesetter|high|5|UI/EAText tags
467EE0|unknown||none|9|no strings or names
470B70|script/config text|XML reader (EA)|medium|7|verified XmlReader names
4723F0|unknown||none|9|font code follows; no direct evidence
47A2C0|middleware|font rasteriser (Type 1 / TrueType)|medium|8|Type 1 font keywords
49BA30|platform|input manager, XInput|high|7|Services/InputMan tags
4A1000|resource system|ResourceMan, DBPF packages, resource config|high|2|ResourceSystem and ResourceLoad tags
4B4000|script/config text|UTFXML DOM and reader|high|7|Services/UTFXML tags
4CC810|debug/crash|call stack, asserts, profiler|high|8|Services/EACallStack tags
4D9000|platform|EAIO files, directory watch|high|4|Services/EAIO tags
4DF000|memory/threads|EAThread, general allocator, zone objects|high|2|verified GeneralAllocator and EAThread names
4E8000|platform|UTFFoundation: command line, ini, shared libraries, timers|high|7|Services/UTFFoundation tags
500000|UI|UTFWin window manager and controls|high|4|UI/UTFWin tags
556000|animation|clips, controllers, rigs, IK|high|3|Animation tags
588000|platform|service manager, config, crash reporter|high|7|Services tags
591000|platform|job manager, frame database, game input, string tables|high|2|Services/JobManager tags, verified JobManager names
5A1000|CAS|part caches, search, compositor, model and Sim builder|high|3|CAS tags, verified SimService names
60B000|online|user log, message pipe|medium|9|SIGS tags
60E000|renderer|D3D9 device, textures, buffers|high|1|Services/Device tags, verified Device and Texture names
61A000|routing|cell A*, lot path planner, footprints, room graph|high|1|Routing tags; docs/669: 61% of sim CPU in hitch windows lies in 0x618000-0x680000
67E000|routing|terrain rays, physics quadtree and shapes|medium|2|Physics tags; docs/669: terrain rays 20-23% of routing samples
687000|renderer|instances, materials, text rendering|high|1|Renderer tags
69D000|renderer|lighting: rooms, solver, probes|high|1|Lighting tags
6C9000|renderer|materials, models, render system, scene manager|high|1|Renderer tags, verified Renderer and Scene names
70E000|renderer|SpeedTree renderer|high|3|SpeedTree tags
71A000|renderer|Swarm glue, render services, UI renderer|medium|2|Renderer and Swarm tags
726000|resource system|async loader, factories, memory DB, resource cache|high|1|ResourceLoad tags, verified AsyncLoader and ResourceCache names
73A000|script glue|animation, online and general script hosts|high|3|Scripting tags, internal calls
74A800|script glue|routing host: routes, goals, destinations|high|1|Routing tags, verified Route names
767000|script glue|script, UI and world hosts|high|3|Scripting tags, internal calls
799000|renderer|shader system|high|1|Shader tags
7A3000|middleware|SpeedTree library|high|7|SpeedTree tags
7C4400|online|cookies, CSV files|high|9|SIGS and CsvFile tags
7CC000|platform|product info, ini, registry, streams|high|8|Services tags
7DD000|UI|game UI: collections, layouts, IME, cursor|high|4|UI tags
7F3600|animation|SACS state machines|high|3|SACS tags
806700|routing|routing world, options, jobs, path results|high|1|Routing tags, verified RoutingWorld names
838600|locomotion|route following, vehicles, avoidance|high|1|Locomotion tags, verified RouteFollow names
860800|audio|ambience, music, playlists|high|5|Audio tags
873000|online|downloads, web services|high|9|SIGS tags
89F000|audio|sound resources, emitters, submixes|high|5|Audio tags
8C3000|effects|Swarm particles and effect scripts|high|3|Swarm tags
92B000|objects|object service, components|high|2|Objects tags, verified ObjectService names
969000|camera|camera controllers|high|3|Misc/Camera tags, verified CameraCtl names
982000|content install|download content, exports, store items|high|9|DownloadContent tags
9D7000|audio/video|video textures, video capture|high|8|Video and VideoRecording tags
9E4000|online|ads, web browser, SOAP, wall posts, passport|high|9|SIGS and SOAP strings
A44000|world/lot|build surfaces: ceilings, columns, fences, floors|high|3|Lot and LotRenderer tags
AAB000|world/lot|save, lots, LOD creation, impostors, terrain, water|high|1|World and Lot tags, verified Lot and LotLODCreator names
B0A000|world/lot|walls, stairs, placement tests, pools|high|3|Lot and World tags
B70000|world/lot|roads|high|4|RoadNetwork tags
B90000|world/lot|roofs, rooms|high|4|Roof and RoomManager tags
C0E000|renderer|sky, sea life, weather|medium|3|Misc/Weather and Renderer tags
C21000|world/lot|terrain data, blend maps, wall geometry|high|3|Terrain and WallGeometry tags
C5D000|world/lot|world manager, lot grid, object manager|high|1|World tags, verified WorldManager names
C7E000|world/lot|terrain LOD and chunks|high|3|Terrain tags
C90000|world/lot|catalog and build tools|high|6|UserTool and Catalog tags
D49000|UI|thumbnail manager and renderer|high|2|ThumbnailManager tags
D65000|world/lot|precipitation|medium|4|World/Weather tags
D70000|Mono VM|script host|high|1|Scripting/MonoScriptHost tags, verified ScriptHost names
D9D2D0|Mono VM|natively compiled class library bodies|medium|2|docs/130: native body range 0xD9D2D0-0xE3A530
E3A530|Mono VM|garbage collector|high|1|collector messages, verified GC names
E53000|Mono VM|interpreter, metadata, eglib|high|1|Mono source paths, verified mono names
EC0000|game shell|app start, main loop, load states|high|2|Services/GameHost tags, verified App names
ECCBD0|audio|rw::audio core, sound and movie players|high|5|rw::audio strings
F20010|audio/video|video and audio codecs|high|8|encoder and decoder names, codec messages
F48DE0|online|telemetry beacon, embedded Lua and sockets|high|9|rad_ and Lua messages
F6D670|online|UPnP, HTTP client|medium|9|UPnP and HTTP strings
F7CCDC|CRT|C runtime glue, import thunks, exception handlers|medium|9|verified entry point; unwind bodies after 0xF7F000
`.trim().split('\n').map(l => { const p = l.split('|'); assert.equal(p.length, 6, l); return [parseInt(p[0], 16), p[1], p[2], p[3], +p[4], p[5]]; });

// index of the gap near i that the least weight crosses; each function of distance costs 0.05
// mutant: ["heaviest gap wins","< gap[best - 1]","> gap[best - 1]"]
// mutant: ["distance ignored","+ Math.abs(j - i) * 0.05 <","<"]
// mutant: ["window too small","i - 15","i - 1"]
function snap(gap: ArrayLike<number>, i: number): number {
  let best = i;
  for (let j = Math.max(1, i - 15); j <= Math.min(gap.length - 1, i + 15); j++) if (gap[j - 1] + Math.abs(j - i) * 0.05 < gap[best - 1] + Math.abs(best - i) * 0.05) best = j;
  return best;
}

if (process.argv.includes('--self-check')) {
  const flat = Array(40).fill(1);
  assert.equal(snap(flat, 20), 20, 'equal gaps: stay');
  const low = [...flat]; low[9] = 0; assert.equal(snap(low, 20), 10, 'a free gap 10 away wins');
  const near = [...flat]; near[9] = 0.9; assert.equal(snap(near, 20), 20, 'a small saving does not pay for 10 functions');
  const edge15 = [...flat]; edge15[34] = 0.9; assert.equal(snap(edge15, 20), 20, 'nor at the far edge of the window, where only the distance cost holds it back'); // the hand-set seeds stay in address order with a known confidence
  SEEDS.forEach(([a, sub, , conf, rank], k) => { assert(sub && a > (k ? SEEDS[k - 1][0] : 0), 'seed order ' + a.toString(16)); assert(/^(high|medium|none)$/.test(conf) && rank >= 1 && rank <= 9); });
  console.log('ok: ' + SEEDS.length + ' seeds'); process.exit(0);
}
const [factsFile, out = 'docs/data/subsystem-map-1224.csv'] = process.argv.slice(2);
const F = readFileSync(factsFile, 'utf8').split(/\r?\n/).filter(l => l && l[0] !== '#').map(l => l.split('\t')).filter(c => c.length > 6)
  .map(c => ({ a: parseInt(c[0], 16), size: +c[1], calls: c[3].split(' ').map(x => parseInt(x.replace(/^p/, ''), 16)), data: c[5].split(' ').filter(Boolean), tag: /(^|\|)[^|]*[A-Za-z]{4}/.test(c[6]) }))
  .sort((x, y) => x.a - y.a);
const ix = new Map(F.map((f, i) => [f.a, i]));
// crossing weight per gap: local calls (rare callees count more) and neighbours that share a global
const indeg = new Map<number, number>();
for (const f of F) for (const t of f.calls) indeg.set(t, (indeg.get(t) ?? 0) + 1);
const d = new Float64Array(F.length + 1);
const edge = (i: number, j: number, w: number) => { if (i > j) [i, j] = [j, i]; if (j > i && j - i <= 120) { d[i] += w; d[j] -= w; } };
const glob = new Map<string, number[]>();
F.forEach((f, i) => {
  for (const t of f.calls) { const j = ix.get(t); if (j !== undefined) edge(i, j, 1 / (1 + indeg.get(t)! / 4)); }
  for (const g of f.data) { const v = glob.get(g); if (v) v.push(i); else glob.set(g, [i]); }
});
for (const v of glob.values()) if (v.length <= 12) for (let k = 1; k < v.length; k++) edge(v[k - 1], v[k], 0.7);
const gap = new Float64Array(F.length); let s = 0;
for (let i = 0; i < F.length; i++) { s += d[i]; gap[i] = s; } // weight crossing the gap after function i

const names = new Set(readFileSync(new URL('./symbols/ts3w-1.67.symbols.csv', import.meta.url), 'utf8').split('\n')
  .filter(l => /,(function|icall),/.test(l) && l.includes('[verified')).map(l => parseInt(l, 16)));
const starts = SEEDS.map(([a], k) => {
  if (!k) return 0;
  return snap(gap, F.findIndex(f => f.a >= a));
});
const hex = (n: number) => '0x' + n.toString(16).toUpperCase().padStart(8, '0');
const tot: Record<string, number> = {}; let sum = 0;
const rows = SEEDS.map(([, sub, det, conf, rank, ev], k) => {
  const i = starts[k], j = starts[k + 1] ?? F.length; assert(j > i, `empty range ${sub} ${det}`);
  const r = F.slice(i, j), last = r[r.length - 1]; sum += r.length; tot[conf] = (tot[conf] ?? 0) + r.length;
  return [hex(r[0].a), hex(last.a + last.size - 1), r.length, sub, det, conf, rank, r.filter(f => names.has(f.a)).length, r.filter(f => f.tag).length, ev]
    .map(v => /[,"]/.test(String(v)) ? `"${String(v).replaceAll('"', '""')}"` : v).join(',');
});
assert.equal(sum, F.length);
writeFileSync(out, 'start,end,functions,subsystem,detail,confidence,stutter_rank,verified_names,functions_with_strings,evidence\n' + rows.join('\n') + '\n');
console.log(`${F.length} functions, ${rows.length} ranges;`, Object.entries(tot).map(([k, v]) => `${k} ${v} (${(100 * v / sum).toFixed(1)}%)`).join(', '));
