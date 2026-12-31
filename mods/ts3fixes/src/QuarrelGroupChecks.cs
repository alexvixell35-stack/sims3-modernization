using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of QuarrelGroup.cs (docs/12619). Real: EA's groups, talks and the way a Sim leaves a talk.
    // SIMULATED: the group and the talks are made by the test, the mood of the talk is set to insulting.
    public static partial class Fixes
    {
        static bool GtlIn(GroupingSituation g, Sim s) { return s.GetSituationOfType<GroupingSituation>() == g; }

        static GroupingSituation GtlGroup(Sim lead, Sim a, Sim b)
        {
            foreach (Sim s in new Sim[] { lead, a, b }) { GroupingSituation old = s.GetSituationOfType<GroupingSituation>(); if (old != null) old.Exit(); }
            GroupingSituation g = new GroupingSituation(lead, a, false);
            typeof(GroupingSituation).GetMethod("AddParticpant", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(g, new object[] { b });
            return g;
        }

        // `goes` walks away from an insulting talk with `stays`
        static void GtlQuarrel(Sim stays, Sim goes)
        {
            Relationship.Get(stays, goes, true).STC.Set(goes, stays, CommodityTypes.Insulting, 60f);
            Conversation talk = Conversation.Create(stays, goes);
            Relationship.Get(stays, goes, true).STC.Set(goes, stays, CommodityTypes.Insulting, 60f);
            talk.RemoveSim(goes);
            goes.SocialComponent.LeaveConversation();
        }

        static string GtlRun()
        {
            Sim lead = Sim.ActiveActor;
            if (lead == null) return "no played Sim; verdict: SETUP";
            List<Sim> t = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (t.Count < 3 && s.IsNPC && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove && s.Service == null && !s.SimDescription.HasActiveRole
                    && s.Household != null && s.Household.LotHome != null && s.SocialComponent != null && s.SocialComponent.Conversation == null && !s.IsSleeping) t.Add(s);
            if (t.Count < 3) return "too few townspeople; verdict: SETUP";
            if (lead.SocialComponent.Conversation != null) lead.SocialComponent.LeaveConversation();
            GroupingSituation g = GtlGroup(lead, t[0], t[1]);
            if (!GtlIn(g, lead) || !GtlIn(g, t[0]) || !GtlIn(g, t[1])) return "no group; verdict: SETUP";
            GtlQuarrel(lead, t[2]);
            bool stranger = g.Leader == lead && GtlIn(g, lead) && GtlIn(g, t[0]) && GtlIn(g, t[1]);
            g = GtlGroup(lead, t[0], t[1]);
            GtlQuarrel(lead, t[0]);
            bool member = g.Leader == lead && GtlIn(g, lead) && !GtlIn(g, t[0]) && GtlIn(g, t[1]);
            g = GtlGroup(lead, t[0], t[1]);
            GtlQuarrel(t[1], t[0]);
            bool plain = g.Leader == lead && GtlIn(g, lead) && GtlIn(g, t[0]) && !GtlIn(g, t[1]);
            if (GtlIn(g, lead)) g.Exit();
            return "the leader quarrels with a stranger and keeps the group: " + stranger + ", with a member and only that member leaves: " + member + ", two members quarrel and one leaves: " + plain
                + "; verdict: " + (!plain || stranger != member ? "WRONG" : stranger ? "FIXED" : "BROKEN");
        }

        public static object QuarrelGroupCheck(string what)
        {
            string line = "quarrelgroup " + what + " (switch " + (ShortcutOn("quarrelgroup") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kGtlWould + "=" + (c[kGtlWould] > 0 ? 1 : 0) + ", done " + (kGtlWould + 1) + "=" + (c[kGtlWould + 1] > 0 && c[kGtlWould + 2] > 0 ? 1 : 0) + ", errors " + (kGtlWould + 3) + "=" + c[kGtlWould + 3];
                else
                {
                    for (int i = 0; i < 4; i++) c[kGtlWould + i] = 0;
                    line += GtlRun();
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
