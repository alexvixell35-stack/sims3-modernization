// The route readers of the clouding shells on a fake Route with several legs (docs/51: EA's segment calls see one leg only).
// The code is cut out of mods/ts3fixes/src and compiled with RouteLegsTest.cs. Called by the run.ts of each site's selftest.
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');

export function routeLegs(site: 'trigger' | 'born' | 'preload' | 'stamp' | 'household', srcDir = join(ROOT, 'mods', 'ts3fixes', 'src')): boolean {
  const cut = (f: string, a: string, b: string, from = ''): string => {
    const t = readFileSync(join(srcDir, f), 'utf8').replace(/\r\n/g, '\n'), i = t.indexOf(a, Math.max(0, t.indexOf(from))), j = t.indexOf(b, i);
    if (i < 0 || j < 0) throw new Error(`route-legs: "${a.trim()}" .. "${b.trim()}" not found in ${f}`);
    return t.slice(i, j);
  };
  const T = 'CloudedRecloudTrigger.cs';
  const body = [
    cut(T, '        static bool RtSelfRouted(', '        static bool RtDriven('),
    cut(T, "        static void RtRead(", '        // the stand-in for the last check'),
    cut(T, '        static void RtPair(', '        // only for a Sim that is not far'),
    cut(T, '        static bool RtCrosses(RtMover', '        // the planned route ends on the lot'),
    cut(T, '        static bool RtRouteTo(', '            List<object> roots') + '            return false;\n        }\n',
    cut(T, '        static List<Vector3> RtAnchors()', '        static bool RtSeen('),
    cut('CloudedHousehold.cs', '        static int HpSegCount(', '        // a clouded lot the scan found cloudable'),
    cut('CloudedRecloud.cs', '        static long RcGenSim(', '            bool targets = false;') + '            return end;\n        }\n',
    '        static bool Born(Sim s) { bool live = true; do {\n' + cut('CloudedBorn.cs', 'Route r = s.SimRoutingComponent.GetCurrentRoute();', '                        }', 'static void CbImposterGate(') + '} while (false); return live; }\n',
    '        static void Preload(Sim s, SimRoutingComponent rc, List<PlAnchor> anchors) { do {\n' + cut('CloudedPreload.cs', 'Route r = rc.GetCurrentRoute();', '                }', 'static void PlScan(') + '} while (false); }\n',
  ].join('');
  const out = join(ROOT, 'build', 'selftest');
  mkdirSync(out, { recursive: true });
  const f = join(out, `routelegs-${site}.cs`), exe = join(out, `routelegs-${site}.exe`);
  writeFileSync(f, 'using System;\nusing System.Collections.Generic;\nusing Sims3.SimIFace;\nnamespace Ts3Fixes\n{\n    public static partial class Fixes\n    {\n' + body + '    }\n}\n');
  const core = ['RecloudTriggerCore.cs', 'CloudedPreloadCore.cs', 'CloudedHouseholdCore.cs'].map(c => join(srcDir, c));
  execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414,0660,0661', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'RouteLegsTest.cs'), f, ...core], { stdio: 'inherit' });
  try { execFileSync(exe, [site], { stdio: 'inherit', timeout: 20000 }); return true; } catch { return false; } // selftest-pure-ok: only ends a hung test exe (then a FAIL), no assertion reads the time
}
