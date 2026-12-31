using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of PromGrown.cs (docs/12632). Forced: a prom without a place (only its list of dates) and the two pairs in it, two teens, and a teen
    // with a young adult as after his birthday. Real: PromSituation.AddPromDate and HasPromDate. Nobody goes anywhere.
    public static partial class Fixes
    {
        static bool PgrFit(Sim s) { return s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription != null && s.Household != null && !s.Household.IsSpecialHousehold; }
        static string PgrForce()
        {
            SimDescription a = null, b = null, c = null, grown = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (!PgrFit(s)) continue;
                SimDescription d = s.SimDescription;
                if (d.Teen) { if (a == null) a = d; else if (b == null) b = d; else if (c == null) c = d; }
                else if (d.YoungAdult && grown == null) grown = d;
            }
            if (c == null || grown == null) return "teens " + (a != null) + " " + (b != null) + " " + (c != null) + ", young adult " + (grown != null) + "; verdict: SETUP";
            BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo now = typeof(PromSituation).GetField("sInstance", any), dates = typeof(PromSituation).GetField("mDates", any);
            object was = now.GetValue(null);
            object prom = typeof(PromSituation).GetConstructor(any, null, Type.EmptyTypes, null).Invoke(null);
            dates.SetValue(prom, Activator.CreateInstance(dates.FieldType));
            now.SetValue(null, prom);
            try
            {
                PromSituation.AddPromDate(a, b);
                PromSituation.AddPromDate(c, grown);
                bool teens = PromSituation.HasPromDate(a) && PromSituation.HasPromDate(b), old = PromSituation.HasPromDate(c), other = PromSituation.HasPromDate(grown);
                return "two teens are dates: " + teens + ", a date who grew up still counts: " + (old || other) + "; verdict: " + (!teens || old != other ? "SETUP" : old ? "BROKEN" : "FIXED");
            }
            finally
            {
                now.SetValue(null, was);
                Sims3.Gameplay.Autonomy.Situation.sAllSituations.Remove((PromSituation)prom);
            }
        }

        public static object PromGrownCheck(string what)
        {
            string line = "promgrown " + what + " (switch " + (ShortcutOn("promgrown") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kPgrWould + "=" + (c[kPgrWould] > 0 ? 1 : 0) + ", done " + (kPgrWould + 1) + "=" + (c[kPgrWould + 1] > 0 ? 1 : 0) + ", errors " + (kPgrWould + 2) + "=" + c[kPgrWould + 2];
                else
                {
                    for (int i = 0; i < 3; i++) c[kPgrWould + i] = 0;
                    line += PgrForce();
                }
            }
            catch (Exception ex) { line += "failed: " + (ex.InnerException ?? ex).GetType().Name + " " + (ex.InnerException ?? ex).Message; }
            DiagLine(line);
            return line;
        }
    }
}
