using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.Opportunities;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // clouddesimopp: the way to a household opportunity's target while he has no body (map tag at his home lot, click wake),
    // and the hot mark on every resume. Nothing is written to the opportunity or a household Sim; only EA's suspend and resume are.
    public static partial class Fixes
    {
        // All or none: sOppHooks (FarSimSearch.cs) stays false if one patch fails, and every hook then only runs EA's body.
        static void ApplyCloudedOppTarget()
        {
            bool ok = Patch(typeof(OpportunityMapTag), "get_Target", Type.EmptyTypes, typeof(OppTagHooks), "TargetHook", "TargetOrig");
            ok &= Patch(typeof(OpportunityMapTag), "get_OpportunityTarget", Type.EmptyTypes, typeof(OppTagHooks), "NameHook", "NameOrig");
            ok &= Patch(typeof(OpportunityMapTag), "ClickedOn", new Type[] { typeof(UIMouseEventArgs) }, typeof(OppTagHooks), "ClickHook", "ClickOrig");
            ok &= Patch(typeof(OpportunityTrackerModel), "TriggerInteraction", new Type[] { typeof(int) }, typeof(OppPanelHook), "TriggerHook", "TriggerOrig");
            // EA's SimCreated (phone, invite, any make) and our OppResume both resume through this one method
            ok &= Patch(typeof(Opportunity), "TryResumeOpportunity", new Type[] { typeof(Sim) }, typeof(OppResumeHook), "ResumeHook", "ResumeOrig");
            sOppHooks = ok;
        }

        // the NPC target of an opportunity that EA suspended, else null
        static SimDescription OppAway(Opportunity o)
        {
            SimDescription d = o == null || o.TargetObject != null ? null : o.TargetSimDescription;
            return d == null || IsPlayerDesc(d) ? null : d;
        }

        static GameObject OppHomeTag(Opportunity o)
        {
            try { SimDescription d = OppNarrow() ? OppAway(o) : null; return d == null ? null : DsHome(d); }
            catch (Exception) { return null; }
        }

        // EA calls TargetObject.GetLocalizedName() with no null check
        static string OppName(Opportunity o)
        {
            try
            {
                if (!sOppHooks || o == null || o.TargetObject != null) return null;
                SimDescription d = o.TargetSimDescription;
                return d == null ? String.Empty : d.FullName;
            }
            catch (Exception) { return null; }
        }

        // hot first, then the wake: he is not taken again before the player gets to him. A failed wake leaves EA's click as it is.
        static void OppClick(Opportunity o)
        {
            try
            {
                SimDescription d = OppNarrow() ? OppAway(o) : null;
                if (d == null) return;
                OppMarkHot(d.SimDescriptionId);
                Ft4Wake(d, -1);
            }
            catch (Exception x) { DiagLine("opportunity: wake threw " + x.GetType().Name); }
        }

        static void OppPanelClick(int n)
        {
            try
            {
                Sim a = Sim.ActiveActor;
                if (!OppNarrow() || a == null || a.OpportunityManager == null || a.OpportunityManager.List == null) return;
                foreach (Opportunity o in a.OpportunityManager.List)
                    if (o != null && (ulong)o.Guid == unchecked((ulong)(long)n)) { OppClick(o); return; }   // EA's lookup sign-extends n
            }
            catch (Exception x) { DiagLine("opportunity: panel click " + x.GetType().Name); }
        }

        static void OppResumed(Opportunity o)
        {
            try { if (sOppHooks && o.TargetSimDescription != null) OppMarkHot(o.TargetSimDescription.SimDescriptionId); }
            catch (Exception) { }
        }

        public class OppTagHooks
        {
            public GameObject TargetHook()
            {
                GameObject r = TargetOrig();
                return r != null ? r : OppHomeTag(((OpportunityMapTag)(object)this).Opportunity);
            }
            public GameObject TargetOrig() { return null; } // OpportunityMapTag.get_Target

            public string NameHook()
            {
                string name = OppName(((OpportunityMapTag)(object)this).Opportunity);
                return name != null ? name : NameOrig();
            }
            public string NameOrig() { return null; } // OpportunityMapTag.get_OpportunityTarget

            public void ClickHook(UIMouseEventArgs e)
            {
                OppClick(((OpportunityMapTag)(object)this).Opportunity);
                ClickOrig(e);
            }
            public void ClickOrig(UIMouseEventArgs e) { } // OpportunityMapTag.ClickedOn
        }

        public class OppPanelHook
        {
            public PushInteractionErrorCode TriggerHook(int n)
            {
                OppPanelClick(n);
                return TriggerOrig(n);
            }
            public PushInteractionErrorCode TriggerOrig(int n) { return default(PushInteractionErrorCode); } // OpportunityTrackerModel.TriggerInteraction
        }

        public class OppResumeHook
        {
            public bool ResumeHook(Sim sim)
            {
                bool r = ResumeOrig(sim);
                if (r) OppResumed((Opportunity)(object)this);
                return r;
            }
            public bool ResumeOrig(Sim sim) { return false; } // Opportunity.TryResumeOpportunity
        }
    }
}
