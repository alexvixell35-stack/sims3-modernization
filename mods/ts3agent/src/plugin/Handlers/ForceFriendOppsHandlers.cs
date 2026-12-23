using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repro for docs/12390: EA's own step that picks the Sim of an opportunity, many times, with a planted set of relationships.
    // friendopps_force op run | undo. "friendopps force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". "setup:" errors say nothing about the fix.
    public static partial class Handlers
    {
        static void RegisterForceFriendOpps() { Dispatcher.Register("friendopps_force", FopForce); }

        const BindingFlags kFopAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kFopDraws = 600, kFopFriends = 4;
        delegate GameObject FopPick(Sim sim, string[] data, LongTermRelationshipTypes targetLTR, Sim disallowed, Opportunity toAdd);
        class FopWas { public Relationship R; public bool Made; public object Ltr, Liking, Bits; }
        static readonly List<FopWas> sFopWas = new List<FopWas>();
        static readonly FieldInfo sFopLtr = typeof(LongTermRelationship).GetField("mCurrentLtr", kFopAll), sFopLiking = typeof(LongTermRelationship).GetField("mLiking", kFopAll),
            sFopBits = typeof(LongTermRelationship).GetField("mInteraction", kFopAll);

        static int FopCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static object FopLine(string s) { Dictionary<string, object> r = Util.Obj(); r["line"] = s; return r; }
        static int FopRelations(Sim s) { int n = 0; foreach (Relationship r in s.SocialComponent.Relationships) n++; return n; }

        static void FopUndo()
        {
            foreach (FopWas w in sFopWas)
            {
                if (w.Made) { Relationship.RemoveRelationship(w.R); continue; }
                sFopLtr.SetValue(w.R.LTR, w.Ltr); sFopLiking.SetValue(w.R.LTR, w.Liking); sFopBits.SetValue(w.R.LTR, w.Bits);
            }
            sFopWas.Clear();
        }

        // The state is written into the fields: no events, no wishes, no notices.
        static void FopSet(Sim me, Sim other, LongTermRelationshipTypes t, float liking)
        {
            Relationship r = Relationship.Get(me, other, false);
            FopWas w = new FopWas(); w.Made = r == null;
            if (r == null) r = Relationship.Get(me, other, true);
            if (r == null) throw new McpException("setup: no relationship could be made");
            w.R = r; w.Ltr = sFopLtr.GetValue(r.LTR); w.Liking = sFopLiking.GetValue(r.LTR); w.Bits = sFopBits.GetValue(r.LTR);
            sFopWas.Add(w);
            sFopLtr.SetValue(r.LTR, t); sFopLiking.SetValue(r.LTR, liking);
            sFopBits.SetValue(r.LTR, r.LTR.LTRInteractionBits | LongTermRelationship.InteractionBits.HasMet);
        }

        static object FopForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op == "undo") { FopUndo(); return FopLine("undone"); }
            if (sFopLtr == null || sFopLiking == null || sFopBits == null) throw new McpException("setup: a field of LongTermRelationship is gone");
            MethodInfo m = typeof(OpportunityManager).GetMethod("GetSimOfRelationshipType", kFopAll);
            FopPick pick = m == null ? null : (FopPick)Delegate.CreateDelegate(typeof(FopPick), m); // bind-ok: a delegate on EA's static step
            Sim me = Sim.ActiveActor;
            if (pick == null || me == null || me.SocialComponent == null || me.Household == null) throw new McpException("setup: no played Sim or EA's step is gone");
            FopUndo();
            try
            {
                WorldName world = GameUtils.GetCurrentWorld();
                List<Sim> town = new List<Sim>();
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.Household == null || s.Household == me.Household || s.SimDescription.ToddlerOrBelow || s.SimDescription.IsGhost || s.SimDescription.IsMummy
                        || s.SimDescription.HomeWorld != world || s.Genealogy == null || me.Genealogy.IsBloodRelated(s.Genealogy)) continue;
                    if (town.Count < 30) town.Add(s);
                }
                if (town.Count < 16) throw new McpException("setup: only " + town.Count + " neighbours in town, 16 needed");
                List<Sim> friends = new List<Sim>(); Sim disliked = town[kFopFriends];
                // the rest of the town becomes acquaintances, two stay as they are made strangers for the control
                for (int i = 0; i < town.Count - 2; i++)
                {
                    if (i < kFopFriends) { FopSet(me, town[i], LongTermRelationshipTypes.GoodFriend, 70f); friends.Add(town[i]); }
                    else if (i == kFopFriends) FopSet(me, disliked, LongTermRelationshipTypes.Disliked, -30f);
                    else FopSet(me, town[i], LongTermRelationshipTypes.Acquaintance, 10f);
                }
                Opportunity plain = OpportunityManager.GetStaticOpportunity(OpportunityNames.WritingSkill_SciFi), known = OpportunityManager.GetStaticOpportunity(OpportunityNames.CharismaSkill_GetToKnow);
                if (plain == null || known == null) throw new McpException("setup: the two opportunities are not in the table");
                string[] met = new string[] { "AcquaintanceOrHigher" };
                List<Sim> all = me.SocialComponent.FindAllSimsOfRelationshipType(OpportunityRelationshipTypes.AcquaintanceOrHigher, null, LongTermRelationshipTypes.Undefined, null);
                // Sims met before the test count too: whoever EA's list holds and is a friend by EA's levels
                List<Sim> ok = new List<Sim>(); int fr = 0;
                foreach (Sim s in all)
                    if (!s.IsPet && s.SimDescription.HomeWorld == world) { ok.Add(s); if (Relationship.Get(me, s, false).AreFriendsOrRomantic()) { fr++; if (!friends.Contains(s)) friends.Add(s); } }
                if (fr == 0 || fr * 3 > ok.Count) throw new McpException("setup: " + fr + " friends among " + ok.Count + " Sims met: too many to see a difference");

                int rel = FopRelations(me), w = FopCount(119291), f = FopCount(119292), e0 = FopCount(119293), odd = FopCount(119295);
                int nf = 0, nd = 0, twice = 0, outside = 0; Sim last = null;
                for (int i = 0; i < kFopDraws; i++)
                {
                    Sim s = pick(me, met, LongTermRelationshipTypes.Undefined, null, plain) as Sim;
                    if (s == null || !ok.Contains(s)) { outside++; continue; }
                    if (friends.Contains(s)) nf++;
                    if (s == disliked) nd++;
                    if (s == last) twice++;
                    last = s;
                }
                w = FopCount(119291) - w; f = FopCount(119292) - f;

                // controls: these draws stay EA's, with the switch on too
                string control = null; int f2 = FopCount(119292), w2 = FopCount(119291), strangers = 0, nots = 0, target = 0;
                for (int i = 0; i < 60; i++)
                {
                    Sim s = pick(me, new string[] { "Stranger" }, LongTermRelationshipTypes.Undefined, null, plain) as Sim;
                    if (s != null) { strangers++; if (!Relationship.AreStrangers(me, s)) nots++; }
                    s = pick(me, met, LongTermRelationshipTypes.GoodFriend, null, plain) as Sim;
                    if (s != null) { target++; if (friends.IndexOf(s) >= 0 && friends.IndexOf(s) < kFopFriends) control = "a target relationship: a Sim who has it already was drawn"; }
                    pick(me, met, LongTermRelationshipTypes.Undefined, null, known);
                }
                if (outside > 0) control = outside + " draws outside EA's list";
                if (nots > 0) control = "the stranger kind gave a Sim who is no stranger";
                if (strangers == 0 || target == 0) throw new McpException("setup: strangers drawn " + strangers + ", target relationship drawn " + target);
                if (FopCount(119292) != f2 || FopCount(119291) != w2) control = "a kind that is EA's was drawn by weight";
                if (FopRelations(me) != rel) control = "relationships before " + rel + ", after " + FopRelations(me);
                if (control != null) throw new McpException("control failed: " + control);
                e0 = FopCount(119293) - e0; odd = FopCount(119295) - odd;
                float share = 100f * nf / kFopDraws, even = 100f * fr / ok.Count;
                string v = e0 != 0 || odd != 0 ? "NOBUG" : w == kFopDraws && f == 0 && share < even * 1.4f ? "BROKEN" : f == kFopDraws && w == 0 && share > even * 1.4f && twice == 0 ? "FIXED" : "NOBUG";
                return FopLine("friendopps force (switch " + (ModOn("friendopps") == true ? "on" : "off") + "): " + fr + " friends among " + ok.Count + " Sims met, " + kFopDraws + " draws: friends " + share.ToString("0.0") + "% (an even draw gives " + even.ToString("0.0")
                    + "%), the disliked one " + nd + " times, the same Sim twice running " + twice + "; control ok; would " + w + ", fixed " + f + ", errors " + e0 + "; verdict: " + v);
            }
            finally { FopUndo(); }
        }
    }
}
