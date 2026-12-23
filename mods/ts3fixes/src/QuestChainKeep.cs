using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // questchainkeep (ON by default, docs/12395): the next step of a quest is not lost because a Sim that only a LATER step needs is away right now.
    // EA: UpdateOpportunities removes the finished step (and its item), then AddOpportunityNow asks IsAvailable of the next one. That tests the
    // requirements of every later step in this world as well. A merchant or local not there yet = refused, nothing shown, the quest is gone.
    // Here, only for a step that follows a finished one (EA passes its chain): when EA's test refuses and accepts without the "is such a Sim
    // here" lines of the later steps, those lines are out of the later steps' lists while EA's method runs, and then back.
    // The step's own lines stay, and every later step is tested in full when its turn comes. New offers keep EA's full test.
    // 119451 would, 119452 fixed, 119453 errors, 119454 refused for another reason (left to EA), 119455 let through but still not added. 119456-119480 spare.
    public static partial class Fixes
    {
        const int kQck = 119451;
        class QckHeld { public Opportunity.OpportunitySharedData Data; public ArrayList Eas; }

        static void ApplyQuestChainKeep()
        {
            Patch(typeof(OpportunityManager), "AddOpportunityNow",
                new Type[] { typeof(OpportunityNames), typeof(OpportunityManager.OpportunityPropagateInfo), typeof(OpportunityManager.OpportunityPropagateInfo), typeof(List<OpportunityNames>), typeof(bool), typeof(Opportunity).MakeByRefType() },
                typeof(QckHook), "AddHook", "AddOrig");
        }

        static bool QckIsSimLine(object o)
        {
            Opportunity.OpportunitySharedData.RequirementInfo r = o as Opportunity.OpportunitySharedData.RequirementInfo;
            return r != null && (r.mType == RequirementType.WorldHasSimInRole || r.mType == RequirementType.HasVacationLocal);
        }

        // The lists of all steps after this one, without the lines about a Sim being here. Shared data, not saved.
        static List<QckHeld> QckTakeOut(Opportunity step)
        {
            List<QckHeld> held = new List<QckHeld>();
            List<OpportunityNames> seen = new List<OpportunityNames>();
            seen.Add(step.Guid);
            OpportunityNames next = step.SharedData.mCompletionTriggerOpportunity;
            while (next != OpportunityNames.Undefined && !seen.Contains(next))
            {
                seen.Add(next);
                Opportunity o = OpportunityManager.GetStaticOpportunity(next);
                if (o == null) break;
                ArrayList eas = o.SharedData.mRequirementList;
                if (eas != null && eas != step.SharedData.mRequirementList)
                {
                    ArrayList rest = new ArrayList();
                    foreach (object r in eas) if (!QckIsSimLine(r)) rest.Add(r);
                    if (rest.Count != eas.Count)
                    {
                        QckHeld h = new QckHeld(); h.Data = o.SharedData; h.Eas = eas;
                        held.Add(h);
                        o.SharedData.mRequirementList = rest;
                    }
                }
                next = o.SharedData.mCompletionTriggerOpportunity;
            }
            return held;
        }

        static void QckPutBack(List<QckHeld> held)
        {
            if (held == null) return;
            foreach (QckHeld h in held) h.Data.mRequirementList = h.Eas;
            held.Clear();
        }

        // The lists taken out, or null when EA's method is to run as it is.
        static List<QckHeld> QckOpen(OpportunityManager m, OpportunityNames guid)
        {
            Sim sim = m.Actor;
            Opportunity step = OpportunityManager.GetStaticOpportunity(guid);
            if (sim == null || step == null || m.GetActiveOpportunity(step.OpportunityCategory) != null) return null;
            WorldName world = step.TargetWorldRequired;
            if (world == WorldName.SunsetValley) world = sim.SimDescription.HomeWorld;
            if (world != WorldName.Undefined && world != GameUtils.GetCurrentWorld()) return null;
            if (step.IsAvailable(sim)) return null;
            List<QckHeld> held = QckTakeOut(step);
            bool keep = false;
            try
            {
                int[] c = PatchCounters();
                if (held.Count == 0 || !step.IsAvailable(sim)) { c[kQck + 3]++; return null; }
                if (!ShortcutOn("questchainkeep")) { c[kQck]++; return null; }
                keep = true;
                return held;
            }
            finally { if (!keep) QckPutBack(held); }
        }

        static void QckError(Exception e)
        {
            if (PatchCounters()[kQck + 2]++ < 5) DiagLine("questchainkeep: error " + e.GetType().Name + ": " + e.Message);
        }

        // Instance methods, as EA's is: with a static hook on an instance method no call from another assembly finds EA's method any more
        // (the swap brings the hook's signature along), and the caller ends without a result.
        public class QckHook
        {
            public bool AddHook(OpportunityNames guid, OpportunityManager.OpportunityPropagateInfo prevSource, OpportunityManager.OpportunityPropagateInfo prevTarget, List<OpportunityNames> opportunityChain, bool allowReject, out Opportunity opAdded)
            {
                OpportunityManager self = (OpportunityManager)(object)this;
                List<QckHeld> held = null;
                if (opportunityChain != null)
                {
                    try { held = QckOpen(self, guid); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { QckError(e); }
                }
                bool added;
                try
                {
                    added = AddOrig(guid, prevSource, prevTarget, opportunityChain, allowReject, out opAdded);
                    if (held != null) PatchCounters()[kQck + (added ? 1 : 4)]++;
                }
                finally { QckPutBack(held); }
                if (!added && opportunityChain != null)
                {
                    try { QswMissed(self, guid, prevSource, prevTarget, opportunityChain, allowReject); }  // questsimspawn: the step's own Sim is not here
                    catch (ResetException) { throw; }
                    catch (Exception e) { QswError(e); }
                }
                return added;
            }
            public bool AddOrig(OpportunityNames guid, OpportunityManager.OpportunityPropagateInfo prevSource, OpportunityManager.OpportunityPropagateInfo prevTarget, List<OpportunityNames> opportunityChain, bool allowReject, out Opportunity opAdded) { opAdded = null; return false; } // receives EA's body
        }

        // run: is the hook in. result: the counters.
        public static object QuestChainKeepCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string s = "questchainkeep result (switch " + (ShortcutOn("questchainkeep") ? "on" : "off") + "): would " + kQck + "=" + c[kQck] + ", fixed " + (kQck + 1) + "=" + c[kQck + 1] + ", errors " + (kQck + 2) + "=" + c[kQck + 2]
                    + ", refused for another reason " + c[kQck + 3] + ", still not added " + c[kQck + 4];
                DiagLine(s);
                return s;
            }
            int n = EpSwapCount(typeof(QckHook));
            return "questchainkeep check: hooks " + n + " of 1; verdict: " + (n == 1 ? "OK" : "UNEXPECTED");
        }
    }
}
