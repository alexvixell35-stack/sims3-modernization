using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // comicregalarm (tuning kComicRegAlarm, ON by default, restores EA intent; docs/5401).
    //
    // [verified, decompiled HobbyShopRegister] OnStartup runs for every comic register instance (each one at world load, a
    // newly bought one at once) and does sMagicHourAlarm = AlarmManager.Global.AddAlarmDay(kTimeOfMagicHour, all days,
    // OnMagicHourAlarm, ..., NeverPersisted, no owner). The handle is static and the callback is static: one alarm is meant
    // for the whole shop stock (bookList is static), and the static Shutdown() removes only the handle it holds (and has no
    // caller). With N registers N alarms run every day, so CreateComicList clears and rebuilds the vintage comic stock N
    // times at 17:00 (new random issues and prices each time); a register bought in buy mode adds one more. The alarms have
    // no owner, so they stay after the last register is deleted.
    // Fix: before EA's OnStartup body adds its alarm, every live global alarm whose callback is OnMagicHourAlarm is removed,
    // so there is one alarm in total; when the last comic register in the world is disposed, the alarm is removed.
    // (BotShopRegister and PotionShopConsignmentRegister keep the same static handles but add them once in a static
    // Startup(): not affected.)
    //
    // Counters: [46010] would (switch off: a register startup added a second alarm), [46011] fixed (old alarms removed at a
    // startup), [46012] errors, [46013] alarm removed when the last register went, [46014] alarms removed in all.
    // Check: ComicRegAlarmChecks.cs.
    public static partial class Fixes
    {
        const int kCraWould = 46010, kCraFixed = 46011, kCraErrors = 46012, kCraLast = 46013, kCraRemovedN = 46014;

        static readonly MethodInfo sCraCallback = typeof(HobbyShopRegister).GetMethod("OnMagicHourAlarm", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sCraTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);

        static void ApplyComicRegAlarm()
        {
            if (!ShortcutOn("comicregalarm")) return;
            if (sCraCallback == null || sCraTimers == null) { AppliedLog().Add("comicregalarm: HobbyShopRegister.OnMagicHourAlarm / AlarmManager.mTimers not found, not patched"); return; }
            Patch(typeof(HobbyShopRegister), "OnStartup", Type.EmptyTypes, typeof(CraStartHook), "StartHook", "StartOrig");
            Patch(typeof(ShoppingRegister), "Dispose", Type.EmptyTypes, typeof(CraDisposeHook), "DisposeHook", "DisposeOrig");
        }

        // Pure (also used by the check): remove the live magic-hour alarms now?
        //   start: a register starts (EA adds one more next); dispose: a comic register goes and none is left.
        internal static bool CraRemoveAtStart(bool on, int live) { return on && live > 0; }
        internal static bool CraRemoveAtDispose(bool on, bool isComic, int othersLeft, int live) { return on && isComic && othersLeft == 0 && live > 0; }

        // By name: the MethodInfo of a live callback is not the same object as the one kept from the start of the game.
        static bool CraIs(MethodInfo m) { return m != null && m.Name == sCraCallback.Name && m.DeclaringType == typeof(HobbyShopRegister); }

        // Handles of live global alarms whose callback is HobbyShopRegister.OnMagicHourAlarm.
        internal static List<AlarmHandle> CraLive()
        {
            List<AlarmHandle> hs = new List<AlarmHandle>();
            AlarmManager m = AlarmManager.Global;
            IDictionary d = m == null || sCraTimers == null ? null : sCraTimers.GetValue(m) as IDictionary;
            if (d == null) return hs;
            foreach (DictionaryEntry kv in d)
            {
                IEnumerable list = kv.Value as IEnumerable;
                if (list == null) continue;
                foreach (object t in list)
                {
                    FieldInfo cb = t == null ? null : t.GetType().GetField("CallBack", kInstAll);
                    Delegate del = cb == null ? null : cb.GetValue(t) as Delegate;
                    if (del != null && CraIs(del.Method)) { hs.Add((AlarmHandle)kv.Key); break; }
                }
            }
            return hs;
        }

        static int CraRemoveAll()
        {
            List<AlarmHandle> hs = CraLive();
            foreach (AlarmHandle h in hs) AlarmManager.Global.RemoveAlarm(h);
            PatchCounters()[kCraRemovedN] += hs.Count;
            return hs.Count;
        }

        internal static int CraOthers(object self)
        {
            int n = 0;
            foreach (HobbyShopRegister r in Sims3.Gameplay.Queries.GetObjects<HobbyShopRegister>())
                if (r != null && !ReferenceEquals(r, self) && !r.HasBeenDestroyed) n++;
            return n;
        }

        public class CraStartHook
        {
            public void StartHook()
            {
                int[] c = PatchCounters();
                try
                {
                    int live = CraLive().Count;
                    bool on = ShortcutOn("comicregalarm");
                    if (CraRemoveAtStart(on, live)) { CraRemoveAll(); c[kCraFixed]++; }
                    else if (!on && live > 0) c[kCraWould]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCraErrors]++; }
                StartOrig();
            }
            public void StartOrig() { } // receives HobbyShopRegister.OnStartup
        }

        public class CraDisposeHook
        {
            public void DisposeHook()
            {
                try { DisposeOrig(); }
                finally
                {
                    try
                    {
                        if ((object)this is HobbyShopRegister && ShortcutOn("comicregalarm"))
                        {
                            int live = CraLive().Count;
                            if (CraRemoveAtDispose(true, true, CraOthers(this), live) && CraRemoveAll() > 0) PatchCounters()[kCraLast]++;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kCraErrors]++; }
                }
            }
            public void DisposeOrig() { } // receives ShoppingRegister.Dispose (all registers; acts only for a HobbyShopRegister)
        }
    }
}
