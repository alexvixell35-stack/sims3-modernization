using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/12395 without a trip: a real three-step (or longer) quest of the tables gets the requirement "a nectar merchant is
    // here" on a LATER step, in a town that has none; then EA's own chained add is called as UpdateOpportunities calls it.
    // questchainkeep_force op run | undo. "questchainkeep force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". "setup:" says nothing about the fix.
    public static partial class Handlers
    {
        static void RegisterForceQuestChain() { Dispatcher.Register("questchainkeep_force", QckForce); }

        class QckWas { public Opportunity.OpportunitySharedData Data; public ArrayList List; }
        static readonly List<QckWas> sQckWas = new List<QckWas>();

        static int QckCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static object QckLine(string s) { Dictionary<string, object> r = Util.Obj(); r["line"] = s; return r; }

        static void QckUndo()
        {
            foreach (QckWas w in sQckWas) w.Data.mRequirementList = w.List;
            sQckWas.Clear();
        }

        static ArrayList QckOnly(object line) { ArrayList l = new ArrayList(); if (line != null) l.Add(line); return l; }

        static bool QckPlain(Opportunity o)
        {
            Opportunity.OpportunitySharedData d = o.SharedData;
            return d.mTargetWorldRequired == WorldName.Undefined && d.mRequirementList != null && d.mRequirementDelegate == null;
        }

        static object QckForce(Args a)
        {
            RequireLive();
            if (a.Str("op", "run") == "undo") { QckUndo(); return QckLine("undone"); }
            QckUndo();
            Sim me = Sim.ActiveActor;
            if (me == null || me.OpportunityManager == null) throw new McpException("setup: no played Sim");
            OpportunityManager m = me.OpportunityManager;
            Opportunity merchant = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP1_Quest_Necteaux20);
            object line = null;
            if (merchant != null)
                foreach (Opportunity.OpportunitySharedData.RequirementInfo r in merchant.SharedData.mRequirementList)
                    if (r.mType == RequirementType.WorldHasSimInRole) line = r;
            if (line == null) throw new McpException("setup: the nectar merchant line is not in the table (World Adventures missing?)");

            // a quest whose second step is free of a world and of a finished-before test, and which this Sim could take now
            Opportunity first = null, step = null, later = null;
            foreach (OpportunityNames g in Enum.GetValues(typeof(OpportunityNames)))
            {
                Opportunity p = OpportunityManager.GetStaticOpportunity(g);
                Opportunity s = p == null ? null : OpportunityManager.GetStaticOpportunity(p.SharedData.mCompletionTriggerOpportunity);
                Opportunity l = s == null ? null : OpportunityManager.GetStaticOpportunity(s.SharedData.mCompletionTriggerOpportunity);
                if (l == null || l == s || l == p || !QckPlain(s) || !QckPlain(l) || m.GetActiveOpportunity(s.OpportunityCategory) != null) continue;
                if (s.SharedData.mSourceType != OpportunityTargetTypes.Undefined || s.SharedData.mTargetType != OpportunityTargetTypes.Undefined || s.SetupObjectType != OpportunityObjectTypes.Undefined) continue;
                bool ok = true; int n = 0;
                for (Opportunity o = s; o != null && ok && n < 40; o = OpportunityManager.GetStaticOpportunity(o.SharedData.mCompletionTriggerOpportunity), n++)
                {
                    ok = o.SharedData.mRequirementList != null;
                    if (!ok) break;
                    QckWas w = new QckWas(); w.Data = o.SharedData; w.List = o.SharedData.mRequirementList; sQckWas.Add(w);
                    o.SharedData.mRequirementList = QckOnly(null);
                }
                if (ok && n < 40 && s.IsAvailable(me)) { first = p; step = s; later = l; break; }
                QckUndo();
            }
            if (step == null) throw new McpException("setup: no quest in the tables that this Sim could go on with (his opportunity slots may be taken)");
            OpportunityNames last = me.SimDescription.OpportunityHistory.GetLastOpportunity(step.OpportunityCategory);
            try
            {
                List<OpportunityNames> chain = new List<OpportunityNames>(); chain.Add(first.Guid);
                Opportunity added;
                int w0 = QckCount(119451), f0 = QckCount(119452), e0 = QckCount(119453);

                // control 1: the step's OWN merchant is missing: refused, switch on or off
                step.SharedData.mRequirementList = QckOnly(line);
                if (m.AddOpportunityNow(step.Guid, null, null, chain, false, out added)) { m.CancelOpportunity(step.Guid); throw new McpException("control failed: the step was added without the Sim it needs itself (or this town has a nectar merchant)"); }
                step.SharedData.mRequirementList = QckOnly(null);

                // control 2: a new offer with a later merchant missing: refused, switch on or off
                ArrayList planted = QckOnly(line);
                later.SharedData.mRequirementList = planted;
                if (m.AddOpportunityNow(step.Guid, null, null, null, false, out added)) { m.CancelOpportunity(step.Guid); throw new McpException("control failed: a new offer was accepted"); }
                if (QckCount(119451) != w0 || QckCount(119452) != f0) throw new McpException("control failed: a control was counted");

                // the case: the step follows a finished one
                bool got = m.AddOpportunityNow(step.Guid, null, null, chain, false, out added);
                bool holds = m.GetActiveOpportunity(step.OpportunityCategory) != null;
                if (holds) m.CancelOpportunity(step.Guid);
                if (later.SharedData.mRequirementList != planted || planted.Count != 1) throw new McpException("control failed: the later step's list was not put back");

                // control 3: with nothing missing EA adds it
                later.SharedData.mRequirementList = QckOnly(null);
                me.SimDescription.OpportunityHistory.SetLastOpportunityGiven(last, step.OpportunityCategory);
                if (!m.AddOpportunityNow(step.Guid, null, null, chain, false, out added)) throw new McpException("setup: EA refuses the step with nothing missing");
                m.CancelOpportunity(step.Guid);

                int w = QckCount(119451) - w0, f = QckCount(119452) - f0, e = QckCount(119453) - e0;
                string v = e != 0 ? "NOBUG" : !got && !holds && w == 1 && f == 0 ? "BROKEN" : got && holds && w == 0 && f == 1 ? "FIXED" : "NOBUG";
                return QckLine("questchainkeep force (switch " + (ModOn("questchainkeep") == true ? "on" : "off") + "): " + first.Guid + " -> " + step.Guid + ", merchant missing for " + later.Guid + ": the next step is "
                    + (holds ? "there" : "lost") + "; own merchant missing refused, new offer refused, nothing missing added: control ok; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + v);
            }
            finally
            {
                if (m.GetActiveOpportunity(step.OpportunityCategory) != null) m.CancelOpportunity(step.Guid);
                me.SimDescription.OpportunityHistory.SetLastOpportunityGiven(last, step.OpportunityCategory);
                QckUndo();
            }
        }
    }
}
