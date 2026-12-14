using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // impressdecayonce (docs/2054, default on, impressdecayoncehh twin on): CelebrityManager.TryGetImpressCelebrityPoints with
    // decayImpressPoints = true (ShowImpressProgressMeterIfNecessary: selected-Sim change, every impress social) subtracts
    // (hours since the last attempt - min) * rate each time the meter is shown again; nothing moves the attempt's stamp until
    // the next AddImpressAttempt, so the same hours drain again on every re-show. The hook runs EA's method with decay off,
    // then charges only the hours past the ones already charged for that (attempter, celebrity) and attempt stamp.
    // shortcut: the charged-up-to hours are a static dictionary, not saved; after a reload the first re-show charges the whole
    // span once more (EA's own amount, so at worst the old bug once per load); upgrade by saving it with the manager.
    // No counters, nothing saved; numbers are statics read by CelFix1214Check.
    public static partial class Fixes
    {
        static readonly FieldInfo sCfAttempts = typeof(CelebrityManager).GetField("mImpressAttempts", kInstAll);
        static readonly FieldInfo sCfMin = typeof(CelebrityManager).GetField("kMinimumTimeToDecayImpressCelebrityPoints", kStaticAll);
        static readonly FieldInfo sCfRate = typeof(CelebrityManager).GetField("kImpressCelebrityPointsLostPerSimHour", kStaticAll);
        static readonly MethodInfo sCfSub = typeof(Relationship).GetMethod("SubtractImpressCelebrityPoints", kInstAll);
        static FieldInfo sCfStamp;  // ImpressAttempt.Timestamp (internal class), found on first use
        static readonly Dictionary<string, KeyValuePair<long, float>> sCfCharged = new Dictionary<string, KeyValuePair<long, float>>();
        static int sCfLogFrom = -1, sCfLogTo = -1;
        static int sCfCut, sCfErrors;

        static void ApplyCelFix1214()
        {
            sCfLogFrom = AppliedLog().Count;
            Patch(typeof(CelebrityManager), "TryGetImpressCelebrityPoints", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(uint).MakeByRefType() }, typeof(CfHooks), "TryHook", "TryOrig");
            sCfLogTo = AppliedLog().Count;
        }

        public static class CfHooks
        {
            public static bool TryHook(Sim simAttemptingImpress, Sim celebrity, bool decayImpressPoints, out uint impressPoints)
            {
                if (!decayImpressPoints || !CfGate(simAttemptingImpress)) return TryOrig(simAttemptingImpress, celebrity, decayImpressPoints, out impressPoints);
                bool ok = TryOrig(simAttemptingImpress, celebrity, false, out impressPoints);
                if (!ok) return false;
                try
                {
                    uint owed = CfOwed(simAttemptingImpress, celebrity);
                    if (owed > 0u)
                    {
                        Relationship rel = Relationship.Get(simAttemptingImpress, celebrity, false);
                        if (rel != null)
                        {
                            sCfSub.Invoke(rel, new object[] { owed });
                            impressPoints = rel.LTR.ImpressCelebrityPoints;
                            sCfCut++;
                        }
                    }
                }
                catch (Exception) { sCfErrors++; }
                return true;
            }
            public static bool TryOrig(Sim simAttemptingImpress, Sim celebrity, bool decayImpressPoints, out uint impressPoints) { impressPoints = 0u; return false; } // receives CelebrityManager.TryGetImpressCelebrityPoints's original body
        }

        static bool CfGate(Sim a)
        {
            try { return ShortcutOn("impressdecayonce") && (ShortcutOn("impressdecayoncehh") || !IsPlayerDesc(a.SimDescription)) && sCfAttempts != null && sCfMin != null && sCfRate != null && sCfSub != null; }
            catch (Exception) { return false; }
        }

        // points not yet charged for this attempter's newest attempt on the celebrity (EA's choice of attempt: the last one)
        static uint CfOwed(Sim a, Sim c)
        {
            IDictionary d = sCfAttempts.GetValue(c.CelebrityManager) as IDictionary;
            ulong id = a.SimDescription.SimDescriptionId;
            if (d == null || !d.Contains(id)) return 0u;
            IList list = d[id] as IList;
            if (list == null || list.Count == 0) return 0u;
            object last = list[list.Count - 1];
            if (sCfStamp == null) sCfStamp = last.GetType().GetField("Timestamp", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            DateAndTime ts = (DateAndTime)sCfStamp.GetValue(last);
            float e = SimClock.ElapsedTime(TimeUnit.Hours, ts);
            float min = (float)sCfMin.GetValue(null), rate = (float)sCfRate.GetValue(null);
            string key = id + ":" + c.SimDescription.SimDescriptionId;
            KeyValuePair<long, float> st;
            float applied = sCfCharged.TryGetValue(key, out st) && st.Key == (long)ts.Ticks ? st.Value : min;
            uint owed = CelFix1214Core.Owed(e, applied, min, rate);
            if (owed > 0u) sCfCharged[key] = new KeyValuePair<long, float>((long)ts.Ticks, e);
            return owed;
        }

        static string CfMissed()
        {
            if (sCfLogFrom < 0 || sCfLogTo < sCfLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sCfLogFrom; i < sCfLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        public static string CelFix1214Check(string op)
        {
            if (op != "status") return "celfix1214 <status>";
            return "celfix1214: status hooks=" + EpSwapCount(typeof(CfHooks)) + "/1 missed=" + CfMissed() + " charged-less=" + sCfCut + " tracked=" + sCfCharged.Count + " errors=" + sCfErrors
                + " not-found=" + (sCfAttempts == null || sCfMin == null || sCfRate == null || sCfSub == null ? "member" : "none") + " switches=" + (ShortcutOn("impressdecayonce") ? "1" : "0");
        }
    }
}
