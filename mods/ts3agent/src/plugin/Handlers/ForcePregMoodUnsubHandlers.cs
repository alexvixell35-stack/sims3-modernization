using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // pregmoodunsub_force (repro pregmoodunsub-force, docs/5007): a pregnancy cleared without a birth stays subscribed to
    // the mom's MoodManager.MoodChanged.
    //   {op: "setup"}   an NPC young adult or adult woman (not pregnant) gets EA's Pregnancy.Start with an NPC man
    //                   (Initialize subscribes the mood sample).
    //   {op: "trigger"} EA's SimDescription.ClearPregnancyData (an aborted pregnancy).
    //   {op: "read"}    line "pregmoodunsub force (switch off|on): ...; verdict: BROKEN|FIXED|NOCASE": is that cleared
    //                   Pregnancy still on her MoodChanged? BROKEN = yes and would up; FIXED = no, fixed up.
    //   {op: "undo"}    clears any pregnancy left.
    public static partial class Handlers
    {
        static void RegisterForcePregMoodUnsub() { Dispatcher.Register("pregmoodunsub_force", ForcePregMoodUnsub); }

        const int kPmfFixed = 43670, kPmfWould = 43671, kPmfErr = 43672;
        static Sim sPmfMom;
        static Pregnancy sPmfPreg;
        static int[] sPmfBase;

        static int[] PmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPmfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool PmfNpc(Sim s, bool female)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.IsFemale == female && (s.SimDescription.YoungAdult || s.SimDescription.Adult) && s.Household != null
                && s.Household != Household.ActiveHousehold && s.MoodManager != null;
        }

        // is the pregnancy setup started still on the mom's MoodManager.MoodChanged? (the event's backing field)
        static bool PmfStillSubscribed()
        {
            FieldInfo f = typeof(MoodManager).GetField("MoodChanged", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Delegate d = f != null && sPmfMom.MoodManager != null ? f.GetValue(sPmfMom.MoodManager) as Delegate : null;
            if (d == null) return false;
            foreach (Delegate x in d.GetInvocationList()) if (x.Target == sPmfPreg) return true;
            return false;
        }

        static object ForcePregMoodUnsub(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                PmfUndo();
                Sim mom = null, dad = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (mom == null && PmfNpc(s, true) && !s.SimDescription.IsPregnant) mom = s;
                    else if (dad == null && PmfNpc(s, false)) dad = s;
                }
                if (mom == null || dad == null) throw new McpException("pregmoodunsub_force: need an NPC young adult or adult woman (not pregnant) and man");
                sPmfMom = mom;
                if (!Pregnancy.Start(mom, dad) || mom.SimDescription.Pregnancy == null) throw new McpException("pregmoodunsub_force: EA's Pregnancy.Start refused");
                sPmfPreg = mom.SimDescription.Pregnancy;
                sPmfBase = (int[])PmfCounters().Clone();
                Dictionary<string, object> r = Util.Obj(); r["mom"] = mom.FullName; r["subscribed"] = PmfStillSubscribed(); return r;
            }
            if (op == "undo") { bool had = PmfUndo(); Dictionary<string, object> u = Util.Obj(); u["cleared"] = had; return u; }
            if (sPmfMom == null || sPmfBase == null) throw new McpException("pregmoodunsub_force: run op setup first");
            if (op == "trigger")
            {
                if (sPmfMom.SimDescription.Pregnancy == null) throw new McpException("pregmoodunsub_force: the pregnancy is already gone");
                sPmfMom.SimDescription.ClearPregnancyData();  // EA: an aborted pregnancy
                Dictionary<string, object> t = Util.Obj(); t["pregnant"] = sPmfMom.SimDescription.IsPregnant; return t;
            }
            if (op != "read") throw new McpException("pregmoodunsub_force: op setup|trigger|read|undo");
            int[] c = PmfCounters();
            int would = c[kPmfWould] - sPmfBase[kPmfWould], fixd = c[kPmfFixed] - sPmfBase[kPmfFixed], err = c[kPmfErr] - sPmfBase[kPmfErr];
            bool stale = PmfStillSubscribed();
            bool? on = ModOn("pregmoodunsub");
            string verdict = err > 0 || sPmfMom.SimDescription.IsPregnant ? "NOCASE" : stale && would >= 1 && fixd == 0 ? "BROKEN" : !stale && fixd >= 1 && would == 0 ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "pregmoodunsub force (switch " + (on == true ? "on" : "off") + "): " + sPmfMom.FullName + "; the cleared pregnancy still on her MoodChanged: " + stale
                + "; seen " + would + ", removed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_43671"] = would; res["fixed_43670"] = fixd; res["errors_43672"] = err;
            return res;
        }

        static bool PmfUndo()
        {
            if (sPmfMom == null || sPmfMom.HasBeenDestroyed || sPmfMom.SimDescription == null) return false;
            bool had = sPmfMom.SimDescription.Pregnancy != null;
            if (had) sPmfMom.SimDescription.ClearPregnancyData();
            return had;
        }
    }
}
