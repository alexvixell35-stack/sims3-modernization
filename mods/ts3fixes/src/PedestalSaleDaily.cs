using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3904, switch pedestalsaledaily (tuning kPedestalSaleDaily, default ON; EA bug, intent restored).
    // [verified, decompiled ShoppingPedestal.SetupSaleAlarms] Every Into the Future shop pedestal (clothing, object and
    // servo-bot pedestals) adds AddAlarmRepeating(kSaleStartHour, TimeUnit.Minutes, OnSaleCallback) with kSaleStartHour =
    // 14: the sale roll repeats every 14 sim minutes, all day, on every pedestal. The tuning says the hour ("kSaleStartHour",
    // "Chance that a sale will happen today", kChanceOfSale = 50, a 2-hour sale): EA meant one roll a day at 14:00. With a
    // roll every 14 minutes a pedestal is on sale most of the day, and each pedestal runs ~100 alarms a sim day.
    // [inferred] The alarm's own TunableComment says "Range: Sim Minutes"; the name, the daily chance and the 2 h sale
    // duration all say a daily hour, so the minutes unit is read as the bug. Tuning values are unchanged.
    // The hook replaces the roll alarm with AddAlarmDay(kSaleStartHour, every day, OnSaleCallback), same name and alarm
    // type. OnStartup calls SetupSaleAlarms at creation and after every load, so an old save's 14-minute alarm (persisted
    // with the pedestal) is removed and replaced at load. Edit Town (HasEditInGameModeSwitch) and the runtime switch off:
    // EA's method. A save made with the fix and loaded without it keeps the daily alarm (EA's method keeps any valid handle).
    // Counters: [37032] calls given to EA's method (switch off: would), [37033] daily roll alarms set (fixed), [37034]
    // errors (EA's method ran), [37035] old roll alarms removed (an old save's 14-minute alarm or our own on reload).
    // 37036-37039 spare.
    public static partial class Fixes
    {
        delegate void PsdSetupFn();
        const int kPsdWould = 37032, kPsdFixed = 37033, kPsdErrors = 37034, kPsdRemoved = 37035;
        static readonly int kSwPsd = SwSlot("pedestalsaledaily");
        static FieldInfo sPsdHandle;
        static MethodInfo sPsdCallback;

        static void ApplyPedestalSaleDaily()
        {
            if (!ShortcutOn("pedestalsaledaily")) return;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
            sPsdHandle = typeof(ShoppingPedestal).GetField("mOnSaleAlarmHandle", inst);
            sPsdCallback = typeof(ShoppingPedestal).GetMethod("OnSaleCallback", inst, null, Type.EmptyTypes, null);
            if (sPsdHandle == null || sPsdCallback == null) { AppliedLog().Add("pedestalsaledaily: ShoppingPedestal members not found, not patched"); return; }
            Patch(typeof(ShoppingPedestal), "SetupSaleAlarms", Type.EmptyTypes, typeof(PsdHook), "SetupHook", "SetupOrig");
        }

        // Pure: minutes from a time of day to the next roll at rollHour (a roll exactly now counts as tomorrow's).
        internal static float PsdMinutesToRoll(float hourNow, float rollHour)
        {
            float d = rollHour - hourNow;
            if (d <= 0f) d += 24f;
            return d * 60f;
        }

        public class PsdHook
        {
            public void SetupHook()
            {
                int[] c = PatchCounters();
                if (!SwOn(kSwPsd) || Sims3.SimIFace.Environment.HasEditInGameModeSwitch) { c[kPsdWould]++; SetupOrig(); return; }
                ShoppingPedestal p = (ShoppingPedestal)(object)this;
                try
                {
                    AlarmHandle h = (AlarmHandle)sPsdHandle.GetValue(p);
                    if (h != AlarmHandle.kInvalidHandle) { p.RemoveAlarm(h); c[kPsdRemoved]++; }
                    AlarmTimerCallback cb = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), p, sPsdCallback);
                    h = p.AddAlarmDay(ShoppingPedestal.kSaleStartHour, DaysOfTheWeek.All, cb, "ShoppingPedestal-OnSale", AlarmType.AlwaysPersisted);
                    sPsdHandle.SetValue(p, h);
                    c[kPsdFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPsdErrors]++; SetupOrig(); }
            }
            public void SetupOrig() { } // receives ShoppingPedestal.SetupSaleAlarms's body
        }

        // PedestalSaleCheck (repro pedestalsaledaily-force, docs/3904):
        //   run     the roll-time rule (10:00 -> 240 min, 14:00 -> 1440 min, 20:00 -> 1080 min) and the members found
        //   force   for every ShoppingPedestal in the world: SetupSaleAlarms again (by reflection, as OnStartup calls it),
        //           then the roll alarm's time left. Off (EA): every roll <= 14 min away (or none). On: every roll at the next
        //           kSaleStartHour (time left within 2 min of the rule). Line "pedestalsale force (switch on|off): pedestals
        //           <n>, hour <h>, roll min <a>..<b>, daily <d>, minute <m>, would +<w>, fixed +<f>, removed +<r>, errors +<e>;
        //           verdict: BROKEN|FIXED|NOBUG" (NOBUG with pedestals 0: no pedestal in this world)
        //   result  "pedestalsale result (switch on|off): would 37032=, fixed 37033=, errors 37034=, removed 37035="
        public static object PedestalSaleCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("pedestalsaledaily");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "would 37032=" + c[kPsdWould] + ", fixed 37033=" + c[kPsdFixed] + ", errors 37034=" + c[kPsdErrors] + ", removed 37035=" + c[kPsdRemoved];
            if (what == "result") { string line = "pedestalsale result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                bool rows = PsdMinutesToRoll(10f, 14f) == 240f && PsdMinutesToRoll(14f, 14f) == 1440f && PsdMinutesToRoll(20f, 14f) == 1080f;
                return "pedestalsale check " + sw + ": rows=" + rows + ", members " + (sPsdHandle != null && sPsdCallback != null) + ", kSaleStartHour " + ShoppingPedestal.kSaleStartHour
                    + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "pedestalsale <run|force|result>";
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo setup = typeof(ShoppingPedestal).GetMethod("SetupSaleAlarms", inst, null, Type.EmptyTypes, null);
            FieldInfo hf = sPsdHandle ?? typeof(ShoppingPedestal).GetField("mOnSaleAlarmHandle", inst);
            if (setup == null || hf == null) return "pedestalsale force " + sw + ": members not found; verdict: NOBUG";
            List<ShoppingPedestal> ps = new List<ShoppingPedestal>();
            foreach (ShoppingPedestal p in Sims3.Gameplay.Queries.GetObjects<ShoppingPedestal>()) if (p != null && !p.HasBeenDestroyed) ps.Add(p);
            int w0 = c[kPsdWould], f0 = c[kPsdFixed], r0 = c[kPsdRemoved], e0 = c[kPsdErrors];
            float hour = SimClock.HoursPassedOfDay, want = PsdMinutesToRoll(hour, ShoppingPedestal.kSaleStartHour);
            float lo = float.MaxValue, hi = 0f;
            int daily = 0, minute = 0;
            foreach (ShoppingPedestal p in ps)
            {
                ((PsdSetupFn)Bind(typeof(PsdSetupFn), p, setup))();  // our own hook sits on it: MethodInfo.Invoke throws TargetException
                AlarmHandle h = (AlarmHandle)hf.GetValue(p);
                if (h == AlarmHandle.kInvalidHandle) continue;
                float left = p.GetTimeLeft(h, TimeUnit.Minutes);
                lo = Math.Min(lo, left); hi = Math.Max(hi, left);
                if (left <= 14.5f) minute++;
                if (Math.Abs(left - want) <= 2f) daily++;
            }
            int dw = c[kPsdWould] - w0, df = c[kPsdFixed] - f0, dr = c[kPsdRemoved] - r0, de = c[kPsdErrors] - e0;
            string v = ps.Count == 0 || de > 0 ? "NOBUG" : !on && minute > 0 && daily < ps.Count ? "BROKEN" : on && daily == ps.Count && df >= ps.Count ? "FIXED" : "NOBUG";
            return "pedestalsale force " + sw + ": pedestals " + ps.Count + ", hour " + hour.ToString("F2") + ", roll min " + (lo == float.MaxValue ? "-" : lo.ToString("F0")) + ".." + hi.ToString("F0")
                + ", want " + want.ToString("F0") + ", daily " + daily + ", minute " + minute + ", would +" + dw + ", fixed +" + df + ", removed +" + dr + ", errors +" + de + "; verdict: " + v;
        }
    }
}
