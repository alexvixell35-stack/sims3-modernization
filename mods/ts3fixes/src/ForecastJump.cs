using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // forecastjump (tuning kForecastJump, ON: EA intent; docs/4702).
    //
    // [verified, decompiled 1.67 SeasonsManager.TemperatureManager] The day-to-day temperature variation is a random walk
    // (GetRandomNextVariationWeight). The forecast extends it ahead of time into mFutureVariations (GetVariationWeight),
    // and UpdateVariation consumes it as days pass: for a step of n days with at least n cached days it takes the n-th
    // cached value. For a step longer than the cache (2+ days in one update with a cached forecast) it reads the last
    // cached value and throws it away (the IL loads it and pops it), drops the cache and walks the remaining days on from
    // the stale mVariationWeight. EA plainly meant to continue from the last forecast day: the real temperatures then
    // leave the forecast the player was shown.
    // Fix: in that branch the walk's first step starts from the last cached value. The hook sits on
    // GetRandomNextVariationWeight (UpdateVariation takes a private struct): it notes the cache list while the forecast
    // extends it; when the walk is asked for with the cache field already dropped and the noted list still holding
    // values (only UpdateVariation's long-step branch does that), the first step uses the list's last value, once. The
    // hook goes in only when the switch is on at load.
    // Counters: [41820] walks continued from the last forecast day (on), [41821] would (switch off), [41822] errors,
    // [41823] forecast lists noted.
    public static partial class Fixes
    {
        const int kFjFixed = 41820, kFjWould = 41821, kFjErrors = 41822, kFjNoted = 41823;
        const BindingFlags kFjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sFjTemp = typeof(SeasonsManager).GetNestedType("TemperatureManager", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sFjFuture = sFjTemp != null ? sFjTemp.GetField("mFutureVariations", kFjAll) : null;
        static object sFjOwner;          // the TemperatureManager the noted list belongs to
        static List<float> sFjList;      // the last forecast list seen in its field
        static float sFjLastFrom = float.NaN;  // the value the last corrected walk started from (check)

        static void ApplyForecastJump()
        {
            if (!ShortcutOn("forecastjump")) return;
            if (sFjTemp == null || sFjFuture == null) { AppliedLog().Add("forecastjump: TemperatureManager members not found, not patched"); return; }
            Patch(sFjTemp, "GetRandomNextVariationWeight", new Type[] { typeof(float) }, typeof(FjHook), "NextHook", "NextOrig");
        }

        // Pure: 0 = note the list (forecast extending), 1 = start from the noted last value, 2 = leave EA's argument.
        internal static int FjAnswer(bool fieldSet, bool sameOwner, int notedCount)
        {
            if (fieldSet) return 0;
            return sameOwner && notedCount > 0 ? 1 : 2;
        }

        public class FjHook
        {
            public float NextHook(float lastVariation)
            {
                object tm = this;
                try
                {
                    List<float> field = sFjFuture.GetValue(tm) as List<float>;
                    int a = FjAnswer(field != null, ReferenceEquals(tm, sFjOwner), sFjList != null ? sFjList.Count : 0);
                    if (a == 0)
                    {
                        if (!ReferenceEquals(field, sFjList) || !ReferenceEquals(tm, sFjOwner)) PatchCounters()[kFjNoted]++;
                        sFjOwner = tm; sFjList = field;
                    }
                    else if (a == 1)
                    {
                        float last = sFjList[sFjList.Count - 1];
                        sFjList = null;
                        if (ShortcutOn("forecastjump")) { PatchCounters()[kFjFixed]++; sFjLastFrom = last; lastVariation = last; }
                        else PatchCounters()[kFjWould]++;
                    }
                }
                catch (Exception) { PatchCounters()[kFjErrors]++; }
                return NextOrig(lastVariation);
            }
            public float NextOrig(float lastVariation) { return 0f; } // receives TemperatureManager.GetRandomNextVariationWeight's original header
        }

        // ForecastJumpCheck run     rule rows
        //                   force   EA's own steps on the live TemperatureManager: GetVariationWeight 2 days ahead (the
        //                           forecast caches 2 days), then UpdateVariation for a time 5 days on (a 5-day step, longer
        //                           than the cache). "forecastjump force (switch on|off): cached 2, step 5 days, ...; verdict"
        //                           Side effect: the variation day moves 5 days on; EA's next update resets it to today.
        //                   result  "forecastjump result (switch on|off): would 41821=<n>, fixed 41820=<n>, noted 41823=<n>,
        //                           errors 41822=<n>"
        public static object ForecastJumpCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("forecastjump");
            if (what == "result")
            {
                string line = "forecastjump result (switch " + (on ? "on" : "off") + "): would 41821=" + c[kFjWould] + ", fixed 41820=" + c[kFjFixed]
                    + ", noted 41823=" + c[kFjNoted] + ", errors 41822=" + c[kFjErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = FjAnswer(true, false, 0) == 0 && FjAnswer(false, true, 3) == 1 && FjAnswer(false, false, 3) == 2 && FjAnswer(false, true, 0) == 2;
                return "forecastjump check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "forecastjump <run|result|force>";
            object sm = typeof(SeasonsManager).GetField("sInstance", kFjAll).GetValue(null);
            object tm = sm != null ? typeof(SeasonsManager).GetField("mTemperatureManager", kFjAll).GetValue(sm) : null;
            Type ud = typeof(SeasonsManager).GetNestedType("UpdateData", BindingFlags.Public | BindingFlags.NonPublic);
            if (tm == null || ud == null || sFjTemp == null) return "forecastjump force: no live TemperatureManager (Seasons off?); verdict: NOBUG";
            MethodInfo getW = sFjTemp.GetMethod("GetVariationWeight", kFjAll), upd = sFjTemp.GetMethod("UpdateVariation", kFjAll);
            FieldInfo lastDay = sFjTemp.GetField("mLastVariationUpdateDay", kFjAll);
            int day0 = (int)lastDay.GetValue(tm);
            long dayTicks = SimClock.ConvertToTicks(1f, TimeUnit.Days);
            DateAndTime baseT = new DateAndTime(SimClock.ConvertToTicks(day0, TimeUnit.Days));
            sFjFuture.SetValue(tm, null);  // start from EA's empty cache state (what a fresh day has after consuming)
            getW.Invoke(tm, new object[] { new DateAndTime(baseT.Ticks + 2 * dayTicks) });  // forecast: days +1 and +2 cached
            List<float> cached = sFjFuture.GetValue(tm) as List<float>;
            int n = cached != null ? cached.Count : 0;
            float lastCached = n > 0 ? cached[n - 1] : float.NaN;
            int f0 = c[kFjFixed], w0 = c[kFjWould], e0 = c[kFjErrors];
            sFjLastFrom = float.NaN;
            upd.Invoke(tm, new object[] { Activator.CreateInstance(ud, new DateAndTime(baseT.Ticks + 5 * dayTicks + dayTicks / 2), 0f) });
            int fixd = c[kFjFixed] - f0, would = c[kFjWould] - w0, err = c[kFjErrors] - e0;
            bool fromLast = on && sFjLastFrom == lastCached;
            string verdict = err > 0 || n < 2 ? "NOBUG" : on ? (fixd == 1 && fromLast ? "FIXED" : "NOBUG") : (would == 1 && fixd == 0 ? "BROKEN" : "NOBUG");
            string line2 = "forecastjump force (switch " + (on ? "on" : "off") + "): cached " + n + ", step 5 days; walk started from the last forecast day " + (on ? fromLast.ToString() : "n/a")
                + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
