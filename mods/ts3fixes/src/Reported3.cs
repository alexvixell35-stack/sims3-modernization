using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Plumbing.Mimics;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Four faults players reported and one side find, tubbrokenfx (docs/12213). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   digslope         [112600-112602] a dig site on a slope: a second search for a standing spot, with EA's AllowOnSlopes
    //   tubbrokenfx      [112603-112605] two Island Paradise hot tubs: the name of the "broken" effect without the typing error
    //   consignlistnull  [112606-112608] a consignment list that is null after a load is made new, as EA does for the bot shop
    //   treeorphan       [112609-112611] a Tree of Prosperity that is gone does not start its loop and alarm again
    //   oppskillmax      [112612-112614] a "gain a level" step counts as met at the top level, as EA's own wish does
    public static partial class Fixes
    {
        const int kRp3Dig = 112600, kRp3Tub = 112603, kRp3List = 112606, kRp3Tree = 112609, kRp3Skill = 112612;
        const BindingFlags kRp3All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). Rp3Done counts fixed, or an error when the changed state
        // read back is not there.
        static bool Rp3Try(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void Rp3Done(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool Rp3Have(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type kRp3Dig0 = typeof(DigSite).GetNestedType("ExcavateBase", kRp3All);
        static readonly FieldInfo sRp3Jig = kRp3Dig0 == null ? null : kRp3Dig0.GetField("mSimJig", kRp3All);
        static readonly FieldInfo sRp3Steps = typeof(Opportunity).GetField("mListenerList", kRp3All);
        static readonly FieldInfo sRp3Guid = typeof(GuidListener<SkillNames>).GetField("mGuid", kRp3All);
        static readonly Type[] kRp3Shops = { typeof(ConsignmentRegister), typeof(PotionShopConsignmentRegister) };

        static void ApplyReported3()
        {
            // Not behind the switches: both passes ask for them at each load.
            World.OnWorldLoadFinishedEventHandler -= Rp3Loaded;
            World.OnWorldLoadFinishedEventHandler += Rp3Loaded;
            if (ShortcutOn("digslope") && Rp3Have("digslope", sRp3Jig, "DigSite.ExcavateBase.mSimJig"))
                Patch(kRp3Dig0, "DoRoute", new Type[] { typeof(Route), typeof(Vector3).MakeByRefType() }, typeof(Rp3DigHook), "RouteHook", "RouteOrig");
            if (ShortcutOn("tubbrokenfx"))
                Patch(typeof(HotTubGrottoTIGranite), "get_BrokenFXName", Type.EmptyTypes, typeof(Rp3GraniteHook), "NameHook", "NameOrig");
            if (ShortcutOn("tubbrokenfx"))
                Patch(typeof(HotTubGrottoLightRim), "get_BrokenFXName", Type.EmptyTypes, typeof(Rp3RimHook), "NameHook", "NameOrig");
            if (ShortcutOn("treeorphan"))
                Patch(typeof(TreeOfProsperity), "DoReset", new Type[] { typeof(GameObject).GetNestedType("ResetInformation", kRp3All) }, typeof(Rp3TreeHook), "ResetHook", "ResetOrig");
            if (ShortcutOn("oppskillmax") && Rp3Have("oppskillmax", sRp3Steps, "Opportunity.mListenerList") && Rp3Have("oppskillmax", sRp3Guid, "GuidListener.mGuid"))
                Patch(typeof(OpportunityManager), "SetupOneListener", new Type[] { typeof(Sim), typeof(Opportunity), typeof(Opportunity.OpportunitySharedData.EventInfo), typeof(OpportunityManager.OpportunityPropagateInfo) }, typeof(Rp3StepHook), "StepHook", "StepOrig");
        }

        // ---- digslope ----------------------------------------------------------------------------------------------------

        // EA's three distances and flags, plus the one flag.
        public static bool Rp3Spot(IGameObject jig, Vector3 site, ref Vector3 pos, ref Vector3 fwd, FindGoodLocationBooleans more)
        {
            for (int i = 0; i < 3; i++)
            {
                pos = site;
                if (GlobalFunctions.FindGoodLocationNearby(jig, ref pos, ref fwd, DigSite.kRouteDistance + 0.5f * i, GlobalFunctions.FindGoodLocationStrategies.SamePosition,
                    FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.TemporaryPlacement | more)) return true;
            }
            return false;
        }

        public class Rp3DigHook
        {
            public bool RouteHook(Route r, out Vector3 fwd)
            {
                if (RouteOrig(r, out fwd)) return true;
                SocialJig jig = null;
                Sim actor = null;
                try
                {
                    Interaction<Sim, DigSite> dig = (Interaction<Sim, DigSite>)(object)this;
                    // EA gave up before the walk: the jig of the search is still there and was never put into the world.
                    SocialJig one = sRp3Jig.GetValue(this) as SocialJigOnePerson;
                    if (one == null || one.HasBeenDestroyed || one.InWorld || dig.Target.HasBeenDestroyed || dig.Target.LotCurrent.IsWorldLot) return false;
                    Vector3 pos = dig.Target.Position, look = (r.GetDestPoint() - pos).Normalize();
                    if (!Rp3Spot(one, dig.Target.Position, ref pos, ref look, FindGoodLocationBooleans.AllowOnSlopes) || !Rp3Try("digslope", kRp3Dig)) return false;
                    one.Destroy();
                    jig = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJig;
                    sRp3Jig.SetValue(this, jig);
                    jig.RegisterParticipants(dig.Actor, null);
                    jig.SetPosition(pos);
                    jig.SetForward(-look);
                    jig.SetOpacity(0f, 0f);
                    jig.AddToWorld();
                    fwd = look;
                    actor = dig.Actor;
                    Rp3Done(jig.InWorld, kRp3Dig);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRp3Dig + 2]++; }
                return actor != null && actor.DoRoute(jig.RouteToJigA(actor));
            }
            public bool RouteOrig(Route r, out Vector3 fwd) { fwd = Vector3.Zero; return false; }
        }

        // ---- tubbrokenfx -------------------------------------------------------------------------------------------------

        // The name their base class HotTubGrotto uses.
        static string Rp3Name(string ea)
        {
            if (ea != "ep3hottubgrottbroken" || !Rp3Try("tubbrokenfx", kRp3Tub)) return ea;
            Rp3Done(true, kRp3Tub);
            return "ep3hottubgrottobroken";
        }

        public class Rp3GraniteHook
        {
            public string NameHook() { return Rp3Name(NameOrig()); }
            public string NameOrig() { return null; }
        }

        public class Rp3RimHook
        {
            public string NameHook() { return Rp3Name(NameOrig()); }
            public string NameOrig() { return null; }
        }

        // ---- consignlistnull / the pass after a load ---------------------------------------------------------------------

        static void Rp3Loaded(object sender, EventArgs e)
        {
            Rp3Lists();
            Rp3Soon();
        }

        public static void Rp3Lists()
        {
            foreach (Type t in kRp3Shops)
            {
                try
                {
                    FieldInfo f = t.GetField("sConsignedObjects", kRp3All);
                    if (!Rp3Have("consignlistnull", f, t.Name + ".sConsignedObjects") || f.GetValue(null) != null || !Rp3Try("consignlistnull", kRp3List)) continue;
                    f.SetValue(null, Activator.CreateInstance(f.FieldType));
                    Rp3Done(f.GetValue(null) != null, kRp3List);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRp3List + 2]++; }
            }
        }

        // ---- treeorphan --------------------------------------------------------------------------------------------------

        public class Rp3TreeHook
        {
            public void ResetHook(object info)
            {
                try
                {
                    TreeOfProsperity tree = (TreeOfProsperity)(object)this;
                    if (tree.HasBeenDestroyed && Rp3Try("treeorphan", kRp3Tree))
                    {
                        tree.Cleanup();  // EA's own: ends the loop, the alarm and the effects
                        Rp3Done(true, kRp3Tree);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRp3Tree + 2]++; }
                ResetOrig(info);
            }
            public void ResetOrig(object info) { }
        }

        // ---- oppskillmax -------------------------------------------------------------------------------------------------

        // EA adds the listener to the opportunity after this method, so the step is looked at one minute later.
        static void Rp3Soon()
        {
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, Rp3Skills, "Ts3Fixes.OppSkillMax", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRp3Skill + 2]++; }
        }

        public class Rp3StepHook
        {
            public EventListener StepHook(Sim actor, Opportunity toAdd, Opportunity.OpportunitySharedData.EventInfo info, OpportunityManager.OpportunityPropagateInfo prev)
            {
                if (info.mEventId == EventTypeId.kSkillLevelUp) Rp3Soon();
                return StepOrig(actor, toAdd, info, prev);
            }
            public EventListener StepOrig(Sim actor, Opportunity toAdd, Opportunity.OpportunitySharedData.EventInfo info, OpportunityManager.OpportunityPropagateInfo prev) { return null; }
        }

        public static void Rp3Skills()
        {
            if (sRp3Steps == null || sRp3Guid == null || Household.ActiveHousehold == null) return;
            foreach (Sim s in new List<Sim>(Household.ActiveHousehold.Sims))
            {
                try
                {
                    if (s == null || s.OpportunityManager == null || s.SkillManager == null) continue;
                    foreach (Opportunity o in new List<Opportunity>(s.OpportunityManager.List))
                    {
                        List<EventListener> steps = new List<EventListener>();
                        foreach (EventListener l in (ArrayList)sRp3Steps.GetValue(o)) steps.Add(l);
                        steps.Add(o.CompletionListener);
                        foreach (EventListener l in steps) Rp3Step(s, l as GuidListener<SkillNames>);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRp3Skill + 2]++; }
            }
        }

        // The same three steps EventTracker takes when the event arrives, for this one listener only.
        static void Rp3Step(Sim s, GuidListener<SkillNames> l)
        {
            if (l == null || l.IsCompleted || l.EventId != EventTypeId.kSkillLevelUp) return;
            Skill skill = s.SkillManager.GetElement((SkillNames)sRp3Guid.GetValue(l));
            if (skill == null || !skill.ReachedMaxLevel() || !Rp3Try("oppskillmax", kRp3Skill)) return;
            Event e = new HasGuidEvent<SkillNames>(EventTypeId.kSkillLevelUp, s, skill);
            if (l.ProcessEvent(e) != ListenerAction.Remove) return;
            EventTracker.RemoveListener(l);
            l.CompletionEvent = e;
            Rp3Done(l.IsCompleted, kRp3Skill);
        }
    }
}
