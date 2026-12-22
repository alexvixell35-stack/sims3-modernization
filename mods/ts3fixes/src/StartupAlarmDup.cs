using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // startupalarmdup (tuning kStartupAlarmDup, ON by default: it restores EA's intended behavior; docs/2179).
    //
    // [verified, decompiled Stadium / SolarPanel / AlarmManager / GameObject]
    // Two objects add daily alarms in their startup method, keep no handle and never remove them, with an alarm type that
    // is saved:
    //  - Stadium.OnStartupRabbitHole: 7 day alarms (RollForConcert, PrepareForConcert, UpdateSandwichBoardsForShow,
    //    UpdateSandwichBoardsForGame, StartSearchLights, ResetScore, StopScore), AlarmType.DeleteOnReset.
    //  - SolarPanel.OnStartup: TurnOn at sunrise and TurnOff at sunset, AlarmType.AlwaysPersisted.
    // AlarmManager writes every timer below NeverPersisted and adds them all back in Read; the startup method runs again at
    // every load and adds a new set. So each save and load leaves one more copy: after N loads each callback runs N+1
    // times a day (N+1 concert rolls, N+1 score resets, N+1 sandwich board updates), and the timer list grows for ever.
    // EA meant one set: its other startup alarms test a stored handle first (SpringDanceFloor, MagicGnome), and
    // AlarmManager.Read still carries EA's own purge of the same mistake for LightGameObject (PurgeClassTimers).
    // Fix: a swap of each startup method. After EA's body, the owner's alarms whose callback is one of the methods that
    // startup adds are grouped by callback; the newest of each group stays, the older copies go with EA's own
    // AlarmManager.RemoveAlarm. Both the world manager and the lot's manager are looked at (GameObject.AddAlarmDay picks one
    // by mLotCurrent). The swaps go in only when the switch is on at load. Not Sim-scoped: these are object alarms.
    // Counters: [29370] older copies removed, [29371] would (copies seen with the switch off, left), [29372] errors.
    // Check: StartupAlarmDupChecks.cs.
    public static partial class Fixes
    {
        const int kSadRemoved = 29370, kSadWould = 29371, kSadErrors = 29372;
        static readonly string[] kSadStadium = { "RollForConcert", "PrepareForConcert", "UpdateSandwichBoardsForShow",
            "UpdateSandwichBoardsForGame", "StartSearchLights", "ResetScore", "StopScore" };
        static readonly string[] kSadSolar = { "TurnOn", "TurnOff" };
        static FieldInfo sSadIndex, sSadTimers, sSadCallBack;

        static void ApplyStartupAlarmDup()
        {
            if (!ShortcutOn("startupalarmdup")) return;
            Patch(typeof(Stadium), "OnStartupRabbitHole", typeof(SadStadiumHook), "StartHook", "StartOrig");
            Patch(typeof(SolarPanel), "OnStartup", typeof(SadSolarHook), "StartHook", "StartOrig");
        }

        // Pure rule: of the alarms in `names` (callback method names, oldest first) the ones to remove are those in
        // `wanted` that have a later entry with the same name. The newest copy stays: it is the one startup just made,
        // with this session's fire time.
        internal static List<int> SadOlderCopies(IList<string> names, string[] wanted)
        {
            List<int> drop = new List<int>();
            for (int i = 0; i < names.Count; i++)
            {
                if (names[i] == null || Array.IndexOf(wanted, names[i]) < 0) continue;
                for (int j = i + 1; j < names.Count; j++) if (names[j] == names[i]) { drop.Add(i); break; }
            }
            return drop;
        }

        // The owner's alarm handles in one manager, with the name of the callback method when the owner itself is the
        // callback's target (null otherwise). AlarmManager's maps are private: mGameObjectIndex (owner -> handles) and
        // mTimers (handle -> timers).
        static void SadCollect(AlarmManager mgr, GameObject owner, List<AlarmHandle> handles, List<string> names)
        {
            if (sSadIndex == null) sSadIndex = typeof(AlarmManager).GetField("mGameObjectIndex", kInstAll);
            if (sSadTimers == null) sSadTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
            IDictionary index = (IDictionary)sSadIndex.GetValue(mgr), timers = (IDictionary)sSadTimers.GetValue(mgr);
            // The game's Dictionary throws KeyNotFoundException from IDictionary's indexer for an absent key. An object on a
            // lot keeps its alarms in the lot's manager only, so the world manager has no entry for it.
            List<AlarmHandle> mine = index.Contains(owner) ? index[owner] as List<AlarmHandle> : null;
            if (mine == null) return;
            foreach (AlarmHandle h in mine)
            {
                string name = null;
                IEnumerable list = timers.Contains(h) ? timers[h] as IEnumerable : null;
                if (list != null)
                    foreach (object t in list)
                    {
                        if (t == null) continue;
                        if (sSadCallBack == null) sSadCallBack = t.GetType().GetField("CallBack", kInstAll);
                        AlarmTimerCallback cb = sSadCallBack.GetValue(t) as AlarmTimerCallback;
                        if (cb != null && object.ReferenceEquals(cb.Target, owner)) { name = cb.Method.Name; break; }
                    }
                handles.Add(h); names.Add(name);
            }
        }

        // Older copies of the owner's startup alarms: counted, and removed when `remove`. The lot's manager comes last: an
        // object on a lot adds its new alarms there, so those count as the newest.
        static int SadOlder(GameObject owner, string[] wanted, bool remove)
        {
            List<AlarmManager> mgrs = new List<AlarmManager>();
            List<AlarmHandle> handles = new List<AlarmHandle>();
            List<string> names = new List<string>();
            Lot lot = owner.LotCurrent;
            AlarmManager lotMgr = lot != null ? lot.AlarmManager : null;
            List<AlarmManager> seen = new List<AlarmManager>();
            SadCollectOnce(AlarmManager.Global, owner, seen, mgrs, handles, names);
            SadCollectOnce(lotMgr, owner, seen, mgrs, handles, names);
            List<int> drop = SadOlderCopies(names, wanted);
            if (remove) foreach (int i in drop) mgrs[i].RemoveAlarm(handles[i]);
            return drop.Count;
        }

        static void SadCollectOnce(AlarmManager mgr, GameObject owner, List<AlarmManager> seen, List<AlarmManager> mgrs, List<AlarmHandle> handles, List<string> names)
        {
            if (mgr == null || seen.Contains(mgr)) return;
            seen.Add(mgr);
            SadCollect(mgr, owner, handles, names);
            while (mgrs.Count < handles.Count) mgrs.Add(mgr);
        }

        // After EA's startup body. The count is read-only and runs the same way on and off.
        static void SadAfterStartup(GameObject owner, string[] wanted)
        {
            int[] c = PatchCounters();
            try
            {
                bool on = ShortcutOn("startupalarmdup");
                int n = SadOlder(owner, wanted, on);
                if (n > 0) c[on ? kSadRemoved : kSadWould] += n;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kSadErrors]++; SadErrLog(e); }
        }

        // The text of an error, once per kind (type and message), so that [29372] says what threw.
        static readonly List<string> sSadErrSeen = new List<string>();
        static void SadErrLog(Exception e)
        {
            string kind = e.GetType().Name + ": " + e.Message;
            if (sSadErrSeen.Count >= 8 || sSadErrSeen.Contains(kind)) return;
            sSadErrSeen.Add(kind);
            DiagLine("startupalarmdup: error " + OwnBugsCore.Brief(kind, e.StackTrace));
        }

        public class SadStadiumHook
        {
            public void StartHook()
            {
                StartOrig();
                SadAfterStartup((GameObject)(object)this, kSadStadium);
            }
            public void StartOrig() { } // the original
        }

        public class SadSolarHook
        {
            public void StartHook()
            {
                StartOrig();
                SadAfterStartup((GameObject)(object)this, kSadSolar);
            }
            public void StartOrig() { } // the original
        }
    }
}
