using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;

namespace Ts3Fixes
{
    // docs/2060, one EA opportunity bug, default on, with a ...hh twin on (EA bug: household Sims too).
    // Rules in OppFix1215Core.cs; EA's code stays EA's, the hooks wrap it. Verified against the decompile.
    //  oppshareditems  An accepted Opportunity keeps mSharedData = the static opportunity's OpportunitySharedData (Clone and
    //                  PersistPostLoad share it). OpportunityManager.SetupTargetItemsRequired rolls the required count into its
    //                  RequiredItem objects, NumValidTurnInItemsInInventory caches mNumItemsCollected there, and the import path
    //                  (SetTargetInteractionNumberItemsRequired) writes the saved counts back: two Sims with the same item-collecting
    //                  opportunity overwrite each other's count and progress. Before those three the opportunity gets its own
    //                  OpportunitySharedData (a shallow copy) with its own list of RequiredItem copies. Nothing in the decompile keys on the
    //                  SharedData reference (readers only read fields; Sim.cs tests it for null; delegates get the opportunity's own
    //                  RequiredItem through Pair<Opportunity, RequiredItem>), so the whole shared object is copied, not only the list.
    // Counters (block 23920-23959): [23920] would (an opportunity with required items kept the shared data: runtime switch off for
    // it; the check is read-only and runs the same way on and off), [23921] own data given (NPC or no actor), [23922] own data given
    // (household Sim), [23923] errors. OppFix1215Check status / result read them.
    public static partial class Fixes
    {
        static readonly FieldInfo sOp15Shared = typeof(Opportunity).GetField("mSharedData", kInstAll);
        static readonly MethodInfo sOp15Clone = typeof(object).GetMethod("MemberwiseClone", kInstAll);
        static int sOp15LogFrom = -1, sOp15LogTo = -1;
        const int kOp15Would = 23920, kOp15Npc = 23921, kOp15Hh = 23922, kOp15Errors = 23923;

        static void ApplyOppFix1215()
        {
            sOp15LogFrom = AppliedLog().Count;
            Patch(typeof(OpportunityManager), "SetupTargetItemsRequired", new Type[] { typeof(Opportunity) }, typeof(Op15ManagerHook), "SetupHook", "SetupOrig");
            Patch(typeof(Opportunity), "SetTargetInteractionNumberItemsRequired", new Type[] { typeof(List<int>) }, typeof(Op15OppHook), "SetHook", "SetOrig");
            Patch(typeof(Opportunity), "PersistPostLoad", Type.EmptyTypes, typeof(Op15OppHook), "LoadHook", "LoadOrig");
            sOp15LogTo = AppliedLog().Count;
        }

        // gives the opportunity its own shared data when it has required items
        static void Op15Own(Opportunity o)
        {
            int[] c = PatchCounters();
            try
            {
                if (o == null || sOp15Shared == null || sOp15Clone == null) return;
                Opportunity.OpportunitySharedData sd = sOp15Shared.GetValue(o) as Opportunity.OpportunitySharedData;
                if (sd == null || sd.mRequiredItems == null) return;
                Sim a = o.Actor;
                bool hh = a != null && IsPlayerDesc(a.SimDescription);
                if (!ShortcutOn("oppshareditems") || (hh && !ShortcutOn("oppshareditemshh"))) { c[kOp15Would]++; return; } // EA's shared data kept
                Opportunity.OpportunitySharedData own = (Opportunity.OpportunitySharedData)sOp15Clone.Invoke(sd, null);
                own.mRequiredItems = OppFix1215Core.OwnList<Opportunity.OpportunitySharedData.RequiredItem>(sd.mRequiredItems,
                    delegate(Opportunity.OpportunitySharedData.RequiredItem r) { return (Opportunity.OpportunitySharedData.RequiredItem)sOp15Clone.Invoke(r, null); });
                sOp15Shared.SetValue(o, own);
                c[hh ? kOp15Hh : kOp15Npc]++;
            }
            catch (Exception) { c[kOp15Errors]++; }
        }

        public class Op15ManagerHook
        {
            public void SetupHook(Opportunity toAdd)
            {
                Op15Own(toAdd);
                SetupOrig(toAdd);
            }
            public void SetupOrig(Opportunity toAdd) { } // receives OpportunityManager.SetupTargetItemsRequired's original body
        }

        public class Op15OppHook
        {
            public void SetHook(List<int> counts)
            {
                Op15Own((Opportunity)(object)this);
                SetOrig(counts);
            }
            public void SetOrig(List<int> counts) { } // receives Opportunity.SetTargetInteractionNumberItemsRequired's original body

            public void LoadHook()
            {
                LoadOrig();
                Op15Own((Opportunity)(object)this);
            }
            public void LoadOrig() { } // receives Opportunity.PersistPostLoad's original body
        }

        static string Op15Missed()
        {
            if (sOp15LogFrom < 0 || sOp15LogTo < sOp15LogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sOp15LogFrom; i < sOp15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (3 on a full install), refused ones, how often the fix gave an opportunity its own data
        // 'result': one line "oppshareditems result (switch on|off): would 23920=, fixed 23921=, fixed hh 23922=, errors 23923="
        //           (also to ts3native.log for the queue's logRequire)
        public static string OppFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "oppshareditems result (switch " + (ShortcutOn("oppshareditems") ? "on" : "off") + "): would 23920=" + c[kOp15Would]
                    + ", fixed 23921=" + c[kOp15Npc] + ", fixed hh 23922=" + c[kOp15Hh] + ", errors 23923=" + c[kOp15Errors];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "oppfix1215 <status|result>";
            return "oppfix1215: status hooks=" + (EpSwapCount(typeof(Op15ManagerHook)) + EpSwapCount(typeof(Op15OppHook))) + "/3 missed=" + Op15Missed()
                + " owned=" + (c[kOp15Npc] + c[kOp15Hh]) + " would=" + c[kOp15Would] + " errors=" + c[kOp15Errors]
                + " not-found=" + (sOp15Shared == null || sOp15Clone == null ? "field" : "none")
                + " switches=" + (ShortcutOn("oppshareditems") ? "1" : "0");
        }
    }
}
