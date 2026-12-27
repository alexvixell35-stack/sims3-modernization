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
    // Nothing saved. Counters (block 23680-23719): [23680] would (switch off: EA charged hours already charged), [23681] would hh
    // (household attempter, hh off), [23682] fixed (EA would have charged more than the hook did), [23683] charged (the hook
    // charged new hours), [23684] errors. The off-path detection is the same CfOwed read; its only write is our own
    // charged-up-to record (EA charged up to now), so a later switch-on starts from the right hours. CelFix1214Check reads them.
    public static partial class Fixes
    {
        static readonly FieldInfo sCfAttempts = typeof(CelebrityManager).GetField("mImpressAttempts", kInstAll);
        static readonly FieldInfo sCfMin = typeof(CelebrityManager).GetField("kMinimumTimeToDecayImpressCelebrityPoints", kStaticAll);
        static readonly FieldInfo sCfRate = typeof(CelebrityManager).GetField("kImpressCelebrityPointsLostPerSimHour", kStaticAll);
        static readonly MethodInfo sCfSub = typeof(Relationship).GetMethod("SubtractImpressCelebrityPoints", kInstAll);
        static FieldInfo sCfStamp;  // ImpressAttempt.Timestamp (internal class), found on first use
        static readonly Dictionary<string, KeyValuePair<long, float>> sCfCharged = new Dictionary<string, KeyValuePair<long, float>>();
        static int sCfLogFrom = -1, sCfLogTo = -1;
        const int kCfWould = 23680, kCfWouldHh = 23681, kCfFixed = 23682, kCfCharged = 23683, kCfErrors = 23684;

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
                if (!decayImpressPoints) return TryOrig(simAttemptingImpress, celebrity, decayImpressPoints, out impressPoints);
                int[] c = PatchCounters();
                int gate = CfGate(simAttemptingImpress);
                if (gate != 0)
                {
                    if (gate > 0)  // switch (or hh twin) off: EA's charge, count a re-charge of hours already charged
                        try
                        {
                            uint ea;
                            if (Relationship.Get(simAttemptingImpress, celebrity, false) != null && CfOwed(simAttemptingImpress, celebrity, out ea) < ea)
                                c[gate == 2 ? kCfWouldHh : kCfWould]++;
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { c[kCfErrors]++; }
                    return TryOrig(simAttemptingImpress, celebrity, decayImpressPoints, out impressPoints);
                }
                bool ok = TryOrig(simAttemptingImpress, celebrity, false, out impressPoints);
                if (!ok) return false;
                try
                {
                    uint ea;
                    uint owed = CfOwed(simAttemptingImpress, celebrity, out ea);
                    if (owed < ea) c[kCfFixed]++;
                    if (owed > 0u)
                    {
                        Relationship rel = Relationship.Get(simAttemptingImpress, celebrity, false);
                        if (rel != null)
                        {
                            sCfSub.Invoke(rel, new object[] { owed });
                            impressPoints = rel.LTR.ImpressCelebrityPoints;
                            c[kCfCharged]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCfErrors]++; }
                return true;
            }
            public static bool TryOrig(Sim simAttemptingImpress, Sim celebrity, bool decayImpressPoints, out uint impressPoints) { impressPoints = 0u; return false; } // receives CelebrityManager.TryGetImpressCelebrityPoints's original body
        }

        // 0 = the fix runs; 1 = switch off (would); 2 = household attempter with the hh twin off (would hh); -1 = members missing
        static int CfGate(Sim a)
        {
            try
            {
                if (sCfAttempts == null || sCfMin == null || sCfRate == null || sCfSub == null) return -1;
                if (!ShortcutOn("impressdecayonce")) return 1;
                return ShortcutOn("impressdecayoncehh") || !IsPlayerDesc(a.SimDescription) ? 0 : 2;
            }
            catch (Exception) { return -1; }
        }

        // points not yet charged for this attempter's newest attempt on the celebrity (EA's choice of attempt: the last one);
        // ea = what EA's own decay charges on this call ((elapsed - min) * rate, truncated)
        static uint CfOwed(Sim a, Sim c, out uint ea)
        {
            ea = 0u;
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
            if (e >= min) ea = (uint)((e - min) * rate);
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

        // 'status': swaps, counters, tracked records. 'result': one line "impressdecayonce result (switch on|off): would 23680=,
        // would hh 23681=, fixed 23682=, charged 23683=, errors 23684=" (also to ts3native.log for the queue's logRequire)
        public static string CelFix1214Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "impressdecayonce result (switch " + (ShortcutOn("impressdecayonce") ? "on" : "off") + "): would " + kCfWould + "=" + c[kCfWould]
                    + ", would hh " + kCfWouldHh + "=" + c[kCfWouldHh] + ", fixed " + kCfFixed + "=" + c[kCfFixed] + ", charged " + kCfCharged + "=" + c[kCfCharged]
                    + ", errors " + kCfErrors + "=" + c[kCfErrors];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "celfix1214 <status|result>";
            return "celfix1214: status hooks=" + EpSwapCount(typeof(CfHooks)) + "/1 missed=" + CfMissed() + " charged-less=" + c[kCfFixed] + " charged=" + c[kCfCharged]
                + " would=" + c[kCfWould] + " would_hh=" + c[kCfWouldHh] + " tracked=" + sCfCharged.Count + " errors=" + c[kCfErrors]
                + " not-found=" + (sCfAttempts == null || sCfMin == null || sCfRate == null || sCfSub == null ? "member" : "none") + " switches=" + (ShortcutOn("impressdecayonce") ? "1" : "0");
        }
    }
}
