using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of OppGone.cs (docs/12599). force: one of EA's opportunities with a hand-in building, once on EA's "missing after a trip" list without a building (then
    // UpdateOpportunities three times), once cancelled without a building, once cancelled with a real one (its hand-in choice must go in both arms).
    public static partial class Fixes
    {
        public static object OppgoneCheck(string what)
        {
            string line;
            int[] c = PatchCounters();
            try { line = what == "result" ? "oppgone result (switch " + OgSw() + "): would " + kOgSlot + "=" + c[kOgSlot] + ", ended " + (kOgSlot + 1) + "=" + c[kOgSlot + 1] + ", errors " + (kOgSlot + 2) + "=" + c[kOgSlot + 2] : what == "force" ? OgForce() : "oppgone <force|result>"; }
            catch (Exception ex) { line = "oppgone " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string OgSw() { return ShortcutOn("oppgone") ? "on" : "off"; }

        static Opportunity OgMake(Sim a, Opportunity plan, RabbitHole at)
        {
            Opportunity op = plan.Clone();
            op.Actor = a;
            op.TargetObject = at;
            op.TargetType = OpportunityTargetTypes.RabbitHole;
            return op;
        }

        static int OgHandIns(RabbitHole at)
        {
            int n = 0;
            foreach (InteractionObjectPair p in at.Interactions) if (p.InteractionDefinition is RabbitHole.TurnInAtRabbitHole.Definition) n++;
            return n;
        }

        static string OgForce()
        {
            string head = "oppgone force (switch " + OgSw() + "): ";
            Sim a = PlumbBob.SelectedActor;
            if (a == null || a.OpportunityManager == null) return head + "no Sim with opportunities; verdict: UNKNOWN";
            FieldInfo dict = typeof(OpportunityManager).GetField("sDictionary", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.FlattenHierarchy);
            FieldInfo waiting = typeof(OpportunityManager).GetField("mOppsRemovedDuringTravelBecauseOfNullSourceOrTarget", BindingFlags.Instance | BindingFlags.NonPublic);
            if (dict == null || waiting == null) return head + "fields not found; verdict: UNKNOWN";
            Opportunity plan = null;
            int kinds = 0;
            foreach (KeyValuePair<ulong, Opportunity> kv in (Dictionary<ulong, Opportunity>)dict.GetValue(null))
            {
                if (kv.Value.GetType() != typeof(Opportunity) || kv.Value.TargetType != OpportunityTargetTypes.RabbitHole || kv.Value.SharedData.mTargetInteractionName == null) continue;
                kinds++;
                if (plan == null) plan = kv.Value;
            }
            RabbitHole real = null;
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (h.InWorld) { real = h; break; }
            if (plan == null || real == null) return head + "no plan or no building; verdict: UNKNOWN";
            List<Opportunity> list = (List<Opportunity>)waiting.GetValue(a.OpportunityManager);
            list.Clear();
            list.Add(OgMake(a, plan, null));
            int threw = 0;
            for (int i = 0; i < 3; i++)
                try { a.OpportunityManager.UpdateOpportunities(); }
                catch (NullReferenceException) { threw++; }
            int left = list.Count;
            list.Clear();
            string cancel = "ok";
            try { OgMake(a, plan, null).OnCanceled(false, false); }
            catch (NullReferenceException) { cancel = "threw"; }
            int before = OgHandIns(real);
            Opportunity well = OgMake(a, plan, real);
            real.AddTurnInAtRabbitHoleInteractionForSim(a, well, "test", 1f, 0f, 24f);
            int with = OgHandIns(real);
            well.OnCanceled(false, false);
            int after = OgHandIns(real);
            bool good = with == before + 1 && after == before;
            string v = good && threw == 3 && left == 1 && cancel == "threw" ? "BROKEN" : good && threw == 0 && left == 0 && cancel == "ok" ? "FIXED" : "WRONG";
            return head + "3 updates: threw " + threw + ", entries left " + left + "; cancel without a building " + cancel + "; with a building: hand-in choices " + before + " " + with + " " + after + "; kinds at risk " + kinds + "; verdict: " + v;
        }
    }
}
