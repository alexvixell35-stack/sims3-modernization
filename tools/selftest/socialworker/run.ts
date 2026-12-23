// Offline self-check of the social worker's wait (mods/ts3fixes/src/SwOnLot.cs, issue #87) for all four visit types, with
// small fakes of the game's situations and alarms. The mutants are marker lines in SwOnLot.cs:
//   node tools/harness/run-mutants.ts mods/ts3fixes/src/SwOnLot.cs --check "node tools/selftest/socialworker/run.ts"
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/socialworker/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
// In the game an InitOrig stub receives EA's body at the swap; here it calls the fake state's Ea.
let n = 0;
const hooks = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'SwOnLot.cs'), 'utf8').replace(/public void InitOrig\((\w+) parent\) \{ \}/g,
  (_, t) => `public void InitOrig(${t} parent) { ((${t}.${n++ < 4 ? 'RouteToLot' : 'WaitToRoute'})(object)this).Ea(parent); }`);
if (n !== 8) throw new Error(`expected 8 InitOrig stubs, found ${n}`);
const copy = join(out, 'SwOnLot.stubbed.cs');
writeFileSync(copy, hooks);
const visits = ['SocialWorkerChildAbuseSituation', 'SocialWorkerAdoptionSituation', 'SocialWorkerPetAdoptionSituation', 'SocialWorkerPetPutUpSituation'].map(t => `
    public class ${t} : SocialWorkerSituation
    {
        public ${t}(Sim worker, Lot lot, bool refuse) { Worker = worker; Lot = lot; Refuse = refuse; sAllSituations.Add(this); SetState(new WaitToRoute(this)); }
        public class WaitToRoute : WaitState
        {
            public WaitToRoute(${t} p) { Parent = p; }
            AlarmHandle mAlarmHandle;
            public override void Init(Visit p) { if (!Game.Call(this, p)) Ea((${t})p); }
            public void Ea(${t} p)
            {
                p.Checked++;
                if (p.Refuse) { Exit(); return; }
                if (p.Worker.LotCurrent != Lot) { mAlarmHandle = AlarmManager.Global.AddAlarm(60f, TimeUnit.Minutes, new AlarmTimerCallback(TimeToRoute), "EA", AlarmType.AlwaysPersisted, p.Worker); return; }
                p.SetState(new RouteToLot(p));
            }
            void TimeToRoute()
            {
                Parent.OffLot++;
                ${t.includes('Abuse') ? '' : `if (Parent.Inactive) { Exit(); return; }
                if (Parent.NoTeen) { mAlarmHandle = AlarmManager.Global.AddAlarm(60f, TimeUnit.Minutes, new AlarmTimerCallback(TimeToRoute), "EA", AlarmType.AlwaysPersisted, Parent.Worker); return; }`}
                Parent.SetState(new RouteToLot((${t})Parent));
            }
            public override void CleanUp() { AlarmManager.Global.RemoveAlarm(mAlarmHandle); base.CleanUp(); }
        }
        public class Later : State
        {
            public Later(${t} p) { Parent = p; }
            AlarmHandle mAlarmHandle;
            public override void Init(Visit p)
            {
                mAlarmHandle = AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, new AlarmTimerCallback(Tick), "EA", AlarmType.AlwaysPersisted, p.Worker);
                AlarmManager.Global.Timers[0].RepeatLength = 1f;
            }
            void Tick() { }
        }
        public class RouteToLot : RouteState
        {
            public RouteToLot(${t} p) { Parent = p; }
            public override void Init(Visit p) { if (!Game.Call(this, p)) Ea((${t})p); }
            public void Ea(${t} p) { Start(p, ${t.includes('Abuse')}); }
            public override void CleanUp() { ${t.includes('Abuse') ? 'Parent.Worker.SocialsOff++; ' : ''}base.CleanUp(); }
        }
    }`).join('\n');
const gen = join(out, 'SwVisits.cs');
writeFileSync(gen, `using Sims3.Gameplay.Actors; using Sims3.Gameplay.Autonomy; using Sims3.Gameplay.Core; using Sims3.Gameplay.Utilities; using Sims3.SimIFace;\nnamespace Sims3.Gameplay.Services\n{${visits}\n}\n`);
const exe = join(out, 'socialworker-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SocialWorkerTest.cs'), gen, copy], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
