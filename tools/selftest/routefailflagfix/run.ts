// Offline self-check of the game-independent part of routefailflagfix (mods/ts3fixes/src/RouteFailFlagCore.cs).
// Windows (.NET Framework csc).
//   node tools/selftest/routefailflagfix/run.ts
import { execFileSync } from 'node:child_process';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');

// Source guard: both call sites decide through the tested rules, with the switch as their "on" argument, and the mop
// run takes RouteFailed off only under it. Off, the rules answer as the old expressions did (the C# test's "off" rows).
{
  const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').split(/\r?\n/).map(l => l.replace(/\/\/.*$/, '').trim());
  const wd = src('RouteFixes.cs'), mop = src('MopUnreachable.cs');
  const want: [string[], string][] = [
    [wd, 'bool rff = sRouteFails.Count > 0 && ShortcutOn("routefailflagfix");'],
    [wd, 'if (sRouteFails.Count > 0 && RouteFailFlagCore.OkClears(rff, rff && RffTurn(follower.Target as Sim, route))) sRouteFails.Remove(follower.ObjectId.Value);'],
    [mop, 'bool rff = r == 1 && ShortcutOn("routefailflagfix");'],
    [mop, 'int step = MuStep(true, r == 1 || r == 2, RouteFailFlagCore.MopCancelled(rff, r == 1, actor.HasExitReason(), rff && actor.OnlyHasExitReason(ExitReason.RouteFailed)));'],
    [mop, 'if (rff) actor.RemoveExitReason(ExitReason.RouteFailed);'],
    [mop, 'bool bt = RouteFailFlagCore.RunLeavesLearnedOut(ShortcutOn("routefailflagfix"), ShortcutOn("burnttilefloor"), self is Terrain.MopBurnt, Autonomous);'],
    [mop, 'if (bt && BtWithhold(LotManager.GetLot(lotId), l)) { left++; continue; }'],
  ];
  const miss = want.filter(([code, line]) => code.filter(l => l === line).length !== 1).map(([, line]) => line);
  const stray = [...wd, ...mop].filter(l => l.includes('sRouteFails.Remove(follower') && !l.includes('OkClears(') || l.includes('RemoveExitReason(') && !l.startsWith('if (rff)'));
  if (miss.length > 0 || stray.length > 0) {
    console.error('routefailflagfix source guard FAILED:' + miss.map(l => `\n  missing or repeated: ${l}`).join('') + stray.map(l => `\n  outside the switch: ${l}`).join(''));
    process.exit(1);
  }
}
const CSC = 'C:/Windows/Microsoft.NET/Framework/v4.0.30319/csc.exe';
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'routefailflagfix-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RouteFailFlagTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'RouteFailFlagCore.cs')], { windowsHide: true, stdio: 'inherit' });
execFileSync(exe, [], { windowsHide: true, stdio: 'inherit' });
