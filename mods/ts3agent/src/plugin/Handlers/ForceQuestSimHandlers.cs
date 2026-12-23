using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for docs/12396: two test elders far past their life span, one of them the target of a running quest of the played Sim. EA's daily
    // question (SimIsOldEnoughToTransition) is asked many times, then EA's own death alarm method runs for each, on a lot without a played Sim, so
    // that EA takes the quiet way (no Grim Reaper). questsimsafe_force op run (starts it, answers at once) | read (done, verdict) | undo. "...; verdict: BROKEN|FIXED|NOBUG". "setup:" says nothing about the fix.
    public static partial class Handlers
    {
        static void RegisterForceQuestSim() { Dispatcher.Register("questsimsafe_force", QssForce); }

        const int kQssAsks = 5000;
        static readonly List<SimDescription> sQssMade = new List<SimDescription>();
        static Household sQssHome;
        static OpportunityNames sQssQuest = OpportunityNames.Undefined;
        static bool sQssAgingWasOff;
        static string sQssUndoErr;

        static int QssCounter(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static object QssLine(string s) { Dictionary<string, object> r = Util.Obj(); r["line"] = s; return r; }
        static bool QssDead(SimDescription d) { return d.DeathStyle != SimDescription.DeathType.None || d.CreatedSim == null; }

        // EA's own end of the quest. A dead target is taken out first, as EA's "target gone" listener does (the test's target has none).
        static void QssEndQuest()
        {
            Sim me = Sim.ActiveActor;
            if (sQssQuest != OpportunityNames.Undefined && me != null && me.OpportunityManager != null)
            {
                foreach (Opportunity o in me.OpportunityManager.List)
                {
                    Sim t = o.Guid == sQssQuest ? o.TargetObject as Sim : null;
                    if (t != null && (t.HasBeenDestroyed || t.SimDescription == null || QssDead(t.SimDescription))) o.TargetObject = null;
                }
                QtjStep("CancelOpportunity " + sQssQuest);
                me.OpportunityManager.CancelOpportunity(sQssQuest);
            }
            sQssQuest = OpportunityNames.Undefined;
        }

        static void QssUndo()
        {
            try { QssEndQuest(); }
            finally { QtjGiveBack(Sim.ActiveActor); }
            foreach (SimDescription d in sQssMade)
            {
                try
                {
                    if (d.CreatedSim != null) d.CreatedSim.Destroy();
                    if (d.Household != null) { d.Household.Remove(d); d.Dispose(true, false, false); }
                }
                catch (Exception e) { sQssUndoErr = e.GetType().Name + ": " + e.Message; }
            }
            sQssMade.Clear();
            sQssHome = null;
            if (sQssAgingWasOff) { AgingManager.Singleton.Enabled = false; sQssAgingWasOff = false; }
        }

        static SimDescription QssElder(string first, CASAgeGenderFlags age, Vector3 at)
        {
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = age;
            spec.Normalize();
            SimDescription d = spec.Instantiate();
            d.FirstName = first; d.LastName = "Questtest";
            sQssHome.Add(d);
            sQssMade.Add(d);
            if (d.Instantiate(at) == null) throw new McpException("setup: the test Sim did not come into the world");
            if (age != CASAgeGenderFlags.Elder) return d;
            if (d.AgingState == null) throw new McpException("setup: the test elder has no aging state");
            d.AgingYearsSinceLastAgeTransition = 1000f; // EA's own number in its "make everybody old" test command
            return d;
        }

        // EA's alarm method, called as the alarm calls it
        static void QssAlarm(SimDescription d)
        {
            if (d.CreatedSim == null || d.CreatedSim.CanBeKilled()) throw new McpException("setup: the test elder is not on a lot without played Sims (the Grim Reaper would come)");
            MethodInfo m = typeof(AgingState).GetMethod("AgeTransitionWithoutCakeCallback", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Function f = (Function)Delegate.CreateDelegate(typeof(Function), d.AgingState, m);  // bind-ok: AgingState.AgeTransitionWithoutCakeCallback is concrete
            f();
        }

        static int QssAsk(SimDescription d)
        {
            int n = 0;
            for (int i = 0; i < kQssAsks; i++) if (AgingManager.Singleton.SimIsOldEnoughToTransition(d.AgingState)) n++;
            return n;
        }

        static object QssForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "read")
            {
                Dictionary<string, object> r = QtjRead();
                if (r == null) throw new McpException("setup: run op run first");
                return r;
            }
            if (op != "run" && op != "undo") throw new McpException("questsimsafe_force: op run|read|undo");
            QtjStop();
            QssUndo();
            return op == "undo" ? QssLine(sQssUndoErr == null ? "undone" : "undone, one error: " + sQssUndoErr) : QtjStart("questsimsafe force", QssRun);
        }

        static string QssRun()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.OpportunityManager == null) throw new McpException("setup: no played Sim");
            OpportunityManager m = me.OpportunityManager;
            OpportunityHistory history = me.SimDescription.OpportunityHistory;
            OpportunityCategory cat = OpportunityCategory.None;
            try
            {
                QtjStep("aging on");
                if (!AgingManager.Singleton.Enabled) { AgingManager.Singleton.Enabled = true; sQssAgingWasOff = true; }
                if (!AgingManager.Singleton.Enabled) throw new McpException("setup: aging cannot be on in this world");
                Lot lot = null;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l.IsWorldLot || l == me.LotCurrent) continue;
                    bool played = false;
                    foreach (Sim s in l.GetSims()) if (s.IsSelectable) played = true;
                    if (!played) { lot = l; break; }
                }
                if (lot == null) throw new McpException("setup: no lot without a played Sim");
                QtjStep("make the test Sims");
                sQssHome = Household.Create();
                sQssHome.SetName("Questtest");
                QssElder("Keeper", CASAgeGenderFlags.Adult, lot.EntryPoint()); // keeps the household from ending with the elders
                SimDescription needed = QssElder("Needed", CASAgeGenderFlags.Elder, lot.EntryPoint());
                SimDescription other = QssElder("Other", CASAgeGenderFlags.Elder, lot.EntryPoint());

                // a real quest without a source or target of its own; the elder becomes its target the way EA's accept notes one
                QtjStep("free the quest slots");
                QtjFreeSlots(me);
                QtjStep("pick a quest");
                Dictionary<string, int> why = new Dictionary<string, int>();
                Opportunity quest = null;
                foreach (OpportunityNames g in Enum.GetValues(typeof(OpportunityNames)))
                {
                    Opportunity p = OpportunityManager.GetStaticOpportunity(g);
                    if (p == null) continue;
                    if (p.SharedData.mSourceType != OpportunityTargetTypes.Undefined || p.SharedData.mTargetType != OpportunityTargetTypes.Undefined || p.SetupObjectType != OpportunityObjectTypes.Undefined) { QtjNo(why, "needs a source, target or object"); continue; }
                    if (p.TargetWorldRequired != WorldName.Undefined) { QtjNo(why, "bound to a world"); continue; }
                    if (m.GetActiveOpportunity(p.OpportunityCategory) != null) { QtjNo(why, "slot taken"); continue; }
                    if (!p.IsAvailable(me)) { QtjNo(why, "not available to this Sim"); continue; }
                    cat = p.OpportunityCategory;
                    QtjStep("AddOpportunityNow " + g);
                    if (m.AddOpportunityNow(g, null, null, null, false, out quest) && quest != null) { sQssQuest = g; break; }
                    history.SetLastOpportunityGiven(OpportunityNames.Undefined, cat);
                    QtjNo(why, "refused by EA's add");
                    quest = null;
                }
                OpportunityHistory.OpportunityExportInfo info = quest == null ? null : history.GetCurrentOpportunity(cat);
                if (info == null) throw QtjNone(why);
                quest.TargetObject = needed.CreatedSim;
                info.TargetSimDescriptionId = needed.SimDescriptionId;
                needed.GetMiniSimForProtection().AddProtection(MiniSimDescription.ProtectionFlag.FullFromOpportunities);

                int w0 = QssCounter(119481), f0 = QssCounter(119482), e0 = QssCounter(119483);
                QtjStep("ask EA's age check");
                int askNeeded = QssAsk(needed), askOther = QssAsk(other);
                if (askOther == 0) throw new McpException("control failed: EA never finds the elder without a quest old enough");
                float years = needed.AgingYearsSinceLastAgeTransition;

                // the case, and control 1: the elder without a quest
                QtjStep("death alarm, quest Sim");
                QssAlarm(needed);
                QtjStep("death alarm, other Sim");
                QssAlarm(other);
                bool lives = !QssDead(needed);
                if (!QssDead(other)) throw new McpException("control failed: the elder without a quest did not die");
                bool sameAge = lives && needed.AgingYearsSinceLastAgeTransition == years;
                int w = QssCounter(119481) - w0, f = QssCounter(119482) - f0;

                // control 2: EA's own end of the quest, then EA's next check and death
                QssEndQuest();
                int askAfter = 0;
                if (lives)
                {
                    askAfter = QssAsk(needed);
                    QtjStep("death alarm after the quest");
                    QssAlarm(needed);
                    if (askAfter == 0 || !QssDead(needed)) throw new McpException("control failed: the elder still lives on after the quest");
                }
                int e = QssCounter(119483) - e0;
                string v = e != 0 ? "NOBUG" : !lives && askNeeded > 0 && w > 0 && f == 0 ? "BROKEN" : lives && sameAge && askNeeded == 0 && f == 1 && w == 0 ? "FIXED" : "NOBUG";
                return "questsimsafe force (switch " + (ModOn("questsimsafe") == true ? "on" : "off") + "): quest " + quest.Guid + "; asked " + kQssAsks + " times, old enough to die: quest Sim " + askNeeded + ", other " + askOther
                    + "; death alarm: quest Sim " + (lives ? "lives" : "died") + ", other died; age unchanged " + sameAge + "; after the quest " + (lives ? "old enough " + askAfter + ", died" : "not asked") + "; control ok; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + v;
            }
            finally { QtjStep("undo"); QssUndo(); }
        }
    }
}
