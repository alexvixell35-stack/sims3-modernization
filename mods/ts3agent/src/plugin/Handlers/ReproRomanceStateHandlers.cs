using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // repro_romancestate (repro romancestate-forced, docs/2083): a romantic relationship (Partner) whose
    // RomanceVisibilityState is missing, the state EA leaves when the romance starts while travelling or a save loads
    // without the saved child. AreRomantic() reads false then.
    //   {op: "setup"} two pairs of free adult Sims (no partner, no relationship yet): a household pair (the selected Sim and a
    //                 townie) and an NPC pair (two townies outside the active household). Each gets EA's
    //                 LongTermRelationship.ForceChangeState RomanticInterest then Partner (EA makes the state there), then
    //                 the state field is cleared: the broken state. Answer line "romancestate repro setup: ...".
    //   {op: "check"} line "romancestate repro: npc_state=True|False npc_romantic=... hh_state=... hh_romantic=..." for the
    //                 pairs of the last setup. The fix's pass is run by the repro (Ts3Fixes.Fixes.RomanceStatePassNow);
    //                 the switches are set by the repro's patches steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproRomanceState() { Dispatcher.Register("repro_romancestate", ReproRomanceState); }

        static readonly FieldInfo sRrsState = typeof(Relationship).GetField("RomanceVisibilityState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static ulong sRrsHhA, sRrsHhB, sRrsNpcA, sRrsNpcB;

        static bool RrsFree(SimDescription d, List<SimDescription> taken)
        {
            return d != null && d.IsHuman && d.YoungAdultOrAbove && !d.IsDead && d.Partner == null && !taken.Contains(d)
                && d.Household != null && d.Household != Household.ActiveHousehold;
        }

        static Relationship RrsBreak(SimDescription a, SimDescription b)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.ForceChangeState(Sims3.UI.Controller.LongTermRelationshipTypes.RomanticInterest);
            r.LTR.ForceChangeState(Sims3.UI.Controller.LongTermRelationshipTypes.Partner);
            sRrsState.SetValue(r, null);
            return r;
        }

        static string RrsPair(string tag, ulong a, ulong b)
        {
            SimDescription da = SimDescription.Find(a), db = SimDescription.Find(b);
            Relationship r = da != null && db != null ? Relationship.Get(da, db, false) : null;
            if (r == null) return tag + "_state=gone";
            return tag + "_state=" + (sRrsState.GetValue(r) != null) + " " + tag + "_romantic=" + r.AreRomantic() + " " + tag + "_ltr=" + r.LTR.CurrentLTR;
        }

        static object ReproRomanceState(Args a)
        {
            RequireLive();
            if (sRrsState == null) throw new McpException("romancestate repro: Relationship.RomanceVisibilityState not found");
            string op = a.Str("op", "check");
            Dictionary<string, object> res = Util.Obj();
            if (op == "setup")
            {
                Sim me = PlumbBob.SelectedActor;
                if (me == null || me.SimDescription == null) throw new McpException("romancestate repro: no selected Sim");
                List<SimDescription> taken = new List<SimDescription>();
                List<SimDescription> pick = new List<SimDescription>();
                foreach (SimDescription d in Household.AllTownieSimDescriptions())
                {
                    if (!RrsFree(d, taken)) continue;
                    bool fresh = Relationship.Get(me.SimDescription, d, false) == null;
                    foreach (SimDescription o in pick) if (Relationship.Get(o, d, false) != null) fresh = false;
                    if (!fresh) continue;
                    pick.Add(d); taken.Add(d);
                    if (pick.Count == 3) break;
                }
                if (pick.Count < 3) throw new McpException("romancestate repro: fewer than 3 free adult townies (" + pick.Count + ")");
                Relationship hh = RrsBreak(me.SimDescription, pick[0]);
                Relationship npc = RrsBreak(pick[1], pick[2]);
                sRrsHhA = me.SimDescription.SimDescriptionId; sRrsHhB = pick[0].SimDescriptionId;
                sRrsNpcA = pick[1].SimDescriptionId; sRrsNpcB = pick[2].SimDescriptionId;
                res["line"] = "romancestate repro setup: hh " + me.SimDescription.FullName + " + " + pick[0].FullName + " (romantic=" + hh.AreRomantic()
                    + "), npc " + pick[1].FullName + " + " + pick[2].FullName + " (romantic=" + npc.AreRomantic() + "), states cleared";
                return res;
            }
            if (sRrsHhA == 0) throw new McpException("romancestate repro: no setup");
            res["line"] = "romancestate repro: " + RrsPair("npc", sRrsNpcA, sRrsNpcB) + " " + RrsPair("hh", sRrsHhA, sRrsHhB);
            return res;
        }
    }
}
