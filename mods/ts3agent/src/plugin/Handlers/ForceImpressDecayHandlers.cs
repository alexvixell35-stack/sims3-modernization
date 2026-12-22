using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // impressdecayonce_force (repro impressdecayonce-force, docs/2054): CelebrityManager.TryGetImpressCelebrityPoints(..., true)
    // charges (hours since the last impress attempt - kMinimumTime) * rate on every call, so a second meter show drains the
    // same hours again.
    //   {op: "setup"}   two NPC Sims (not selectable, not in the active household): attempter and celebrity. Relationship made with
    //                   EA's Relationship.Get(create), impress points set to 500, one attempt added with EA's AddImpressAttempt
    //                   and its stamp moved EA's live minimum + 10 sim hours back (game tuning min 3, rate 5: 50 points). Remembers the counters.
    //   {op: "trigger"} calls EA's TryGetImpressCelebrityPoints(attempter, celebrity, true) twice in a row (two meter shows,
    //                   no sim time between them); records the points before, after the first and after the second call.
    //   {op: "read"}    line "impressdecayonce force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = both calls charged (second drop > 0, would up); FIXED = first charged, second 0 (fixed up).
    //   {op: "undo"}    puts the relationship's impress points back.
    public static partial class Handlers
    {
        static void RegisterForceImpressDecay() { Dispatcher.Register("impressdecayonce_force", ForceImpressDecay); }

        static Sim sIdfA, sIdfC;
        static Relationship sIdfRel;
        static uint sIdfOldPts;
        static bool sIdfHave;
        static long[] sIdfPts;
        static float sIdfHours;
        static int[] sIdfBase, sIdfAfter;
        const int kIdfWould = 23680, kIdfWouldHh = 23681, kIdfFixed = 23682, kIdfCharged = 23683, kIdfErr = 23684;

        static int[] IdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kIdfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceImpressDecay(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                IdfUndo();
                Sim at = null, ce = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.TeenOrAbove || s.CelebrityManager == null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (at == null) at = s; else if (ce == null) { ce = s; break; }
                }
                if (at == null || ce == null) throw new McpException("impressdecayonce_force: need two NPC Sims (teen or older) in the world");
                Relationship rel = Relationship.Get(at, ce, true);
                if (rel == null || rel.LTR == null) throw new McpException("impressdecayonce_force: EA's Relationship.Get(create) gave no relationship");
                sIdfA = at; sIdfC = ce; sIdfRel = rel; sIdfOldPts = rel.LTR.ImpressCelebrityPoints; sIdfHave = true;
                rel.LTR.ImpressCelebrityPoints = 500u;
                ce.CelebrityManager.AddImpressAttempt(at.SimDescription, false, default(CelebrityManager.CelebrityImpressType), 0UL);
                FieldInfo fa = typeof(CelebrityManager).GetField("mImpressAttempts", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                IDictionary d = fa == null ? null : fa.GetValue(ce.CelebrityManager) as IDictionary;
                ulong id = at.SimDescription.SimDescriptionId;
                IList list = d != null && d.Contains(id) ? d[id] as IList : null;
                if (list == null || list.Count == 0) throw new McpException("impressdecayonce_force: EA's AddImpressAttempt left no attempt");
                object last = list[list.Count - 1];
                FieldInfo ft = last.GetType().GetField("Timestamp", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (ft == null) throw new McpException("impressdecayonce_force: ImpressAttempt.Timestamp not found");
                // past EA's live tuning (kMinimumTimeToDecayImpressCelebrityPoints is 3 h in the game's XML, 1 in code): a stamp
                // only min hours old charges (min - min) * rate = 0, which made the 12-21 off arm read NOBUG
                FieldInfo fm = typeof(CelebrityManager).GetField("kMinimumTimeToDecayImpressCelebrityPoints", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                sIdfHours = (fm == null ? 3f : (float)fm.GetValue(null)) + 10f;
                ft.SetValue(last, SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, sIdfHours));
                sIdfBase = (int[])IdfCounters().Clone();
                sIdfPts = null; sIdfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["attempter"] = at.FullName; r["celebrity"] = ce.FullName; r["points"] = 500; r["attempt_hours"] = sIdfHours;
                return r;
            }
            if (op == "undo") { bool had = sIdfHave; IdfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sIdfA == null || sIdfBase == null) throw new McpException("impressdecayonce_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(CelebrityManager).GetMethod("TryGetImpressCelebrityPoints", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (m == null) throw new McpException("impressdecayonce_force: CelebrityManager.TryGetImpressCelebrityPoints not found");
                sIdfBase = (int[])IdfCounters().Clone();
                long p0 = sIdfRel.LTR.ImpressCelebrityPoints;
                m.Invoke(null, new object[] { sIdfA, sIdfC, true, 0u });
                long p1 = sIdfRel.LTR.ImpressCelebrityPoints;
                m.Invoke(null, new object[] { sIdfA, sIdfC, true, 0u });
                long p2 = sIdfRel.LTR.ImpressCelebrityPoints;
                sIdfAfter = (int[])IdfCounters().Clone();
                sIdfPts = new long[] { p0, p1, p2 };
                Dictionary<string, object> t = Util.Obj();
                t["points"] = p0 + " -> " + p1 + " -> " + p2;
                return t;
            }
            if (op != "read") throw new McpException("impressdecayonce_force: op setup|trigger|read|undo");
            if (sIdfAfter == null || sIdfPts == null) throw new McpException("impressdecayonce_force: run op trigger before read");
            int[] c = sIdfAfter;
            int would = c[kIdfWould] - sIdfBase[kIdfWould] + c[kIdfWouldHh] - sIdfBase[kIdfWouldHh];
            int fixedN = c[kIdfFixed] - sIdfBase[kIdfFixed], charged = c[kIdfCharged] - sIdfBase[kIdfCharged], err = c[kIdfErr] - sIdfBase[kIdfErr];
            long d1 = sIdfPts[0] - sIdfPts[1], d2 = sIdfPts[1] - sIdfPts[2];
            bool? on = ModOn("impressdecayonce");
            string verdict = err > 0 || d1 <= 0 ? "NOBUG" : d2 > 0 && would > 0 && fixedN == 0 ? "BROKEN" : d2 == 0 && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "impressdecayonce force (switch " + (on == true ? "on" : "off") + "): " + sIdfA.FullName + " -> " + sIdfC.FullName
                + ", attempt " + sIdfHours + " h old, two meter shows: points " + sIdfPts[0] + " -> " + sIdfPts[1] + " -> " + sIdfPts[2] + " (first drop " + d1
                + ", second drop " + d2 + "); re-charge kept " + would + ", re-charge avoided " + fixedN + ", charged " + charged + ", errors " + err
                + "; verdict: " + verdict;
            res["would_23680"] = would; res["fixed_23682"] = fixedN; res["errors_23684"] = err;
            return res;
        }

        static void IdfUndo()
        {
            if (sIdfHave && sIdfRel != null && sIdfRel.LTR != null) sIdfRel.LTR.ImpressCelebrityPoints = sIdfOldPts;
            sIdfHave = false;
        }
    }
}
