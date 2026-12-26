using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // groupieclear_force (repro groupieclear-force, docs/5006): GroupingSituation.mExcellentGroupieId is never cleared when
    // the Excellent Groupie leaves, so the group keeps the bonus.
    //   {op: "setup"}   the selected Sim starts a group (EA's StartGroupingSituation, not a date) with two NPC young
    //                   adults or adults (EA's CanStartGroupingSituation); mExcellentGroupieId is set to the first one (the value the group
    //                   check sets for a Sim with the ExcellentGroupie trait).
    //   {op: "trigger"} that Sim leaves (EA's LeaveGroup, UserDirected).
    //   {op: "read"}    line "groupieclear force (switch off|on): ...; verdict: BROKEN|FIXED|NOCASE". BROKEN = the group
    //                   still names the gone Sim and would up; FIXED = cleared, fixed up.
    //   {op: "undo"}    the group ends (EA's RemoveSimFromGroupSituation for every member left).
    public static partial class Handlers
    {
        static void RegisterForceGroupieClear() { Dispatcher.Register("groupieclear_force", ForceGroupieClear); }

        const int kGcfFixed = 43660, kGcfWould = 43661, kGcfErr = 43662;
        static GroupingSituation sGcfGroup;
        static Sim sGcfLeader, sGcfGroupie, sGcfOther;
        static int[] sGcfBase;

        static int[] GcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kGcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo GcfField() { return typeof(GroupingSituation).GetField("mExcellentGroupieId", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }

        static object ForceGroupieClear(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                GcfUndo();
                sGcfLeader = PlumbBob.SelectedActor;
                if (sGcfLeader == null) throw new McpException("groupieclear_force: no selected Sim");
                sGcfGroupie = sGcfOther = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman || !(s.SimDescription.YoungAdult || s.SimDescription.Adult)) continue;
                    if (!s.InWorld || s.Household == sGcfLeader.Household || !GroupingSituation.CanStartGroupingSituation(sGcfLeader, s)) continue;
                    if (sGcfGroupie == null) sGcfGroupie = s; else if (sGcfOther == null) sGcfOther = s;
                }
                if (sGcfGroupie == null || sGcfOther == null) throw new McpException("groupieclear_force: need two NPC young adults or adults EA lets the selected Sim group with");
                sGcfGroup = GroupingSituation.StartGroupingSituation(sGcfLeader, sGcfGroupie, false);
                if (sGcfGroup != null) GroupingSituation.StartGroupingSituation(sGcfLeader, sGcfOther, false);
                if (sGcfGroup == null || !sGcfGroup.IsSimInGroup(sGcfGroupie) || !sGcfGroup.IsSimInGroup(sGcfOther)) throw new McpException("groupieclear_force: EA refused the group");
                GcfField().SetValue(sGcfGroup, sGcfGroupie.SimDescription.SimDescriptionId);
                sGcfBase = (int[])GcfCounters().Clone();
                Dictionary<string, object> r = Util.Obj(); r["groupie"] = sGcfGroupie.FullName; r["other"] = sGcfOther.FullName; return r;
            }
            if (op == "undo") { bool had = GcfUndo(); Dictionary<string, object> u = Util.Obj(); u["ended"] = had; return u; }
            if (sGcfGroup == null || sGcfBase == null) throw new McpException("groupieclear_force: run op setup first");
            if (op == "trigger")
            {
                sGcfGroup.LeaveGroup(sGcfGroupie);  // EA: the groupie leaves, the group goes on
                Dictionary<string, object> t = Util.Obj(); t["in_group"] = sGcfGroup.IsSimInGroup(sGcfGroupie); t["other_in_group"] = sGcfGroup.IsSimInGroup(sGcfOther); return t;
            }
            if (op != "read") throw new McpException("groupieclear_force: op setup|trigger|read|undo");
            int[] c = GcfCounters();
            int would = c[kGcfWould] - sGcfBase[kGcfWould], fixd = c[kGcfFixed] - sGcfBase[kGcfFixed], err = c[kGcfErr] - sGcfBase[kGcfErr];
            ulong id = (ulong)GcfField().GetValue(sGcfGroup);
            bool stale = id != 0 && id == sGcfGroupie.SimDescription.SimDescriptionId, gone = !sGcfGroup.IsSimInGroup(sGcfGroupie);
            bool? on = ModOn("groupieclear");
            string verdict = err > 0 || !gone ? "NOCASE" : stale && would >= 1 && fixd == 0 ? "BROKEN" : id == 0 && fixd >= 1 && would == 0 ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "groupieclear force (switch " + (on == true ? "on" : "off") + "): " + sGcfGroupie.FullName + " left " + gone + "; group still names the gone groupie "
                + stale + "; seen " + would + ", cleared " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_43661"] = would; res["fixed_43660"] = fixd; res["errors_43662"] = err;
            return res;
        }

        static bool GcfUndo()
        {
            bool had = false;
            foreach (Sim s in new Sim[] { sGcfOther, sGcfGroupie, sGcfLeader })
            {
                if (s == null || s.HasBeenDestroyed || s.GetSituationOfType<GroupingSituation>() == null) continue;
                GroupingSituation.RemoveSimFromGroupSituation(s);
                had = true;
            }
            sGcfGroup = null;
            return had;
        }
    }
}
