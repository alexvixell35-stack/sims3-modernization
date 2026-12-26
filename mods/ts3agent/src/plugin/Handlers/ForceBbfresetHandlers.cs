using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;
using Sims3.Gameplay.Utilities;
using System.Collections.Generic;
using System.Reflection;
using System;
using Bits = Sims3.Gameplay.Socializing.LongTermRelationship.InteractionBits;

namespace Ts3Agent
{
    // Forced repro for docs/12533: one command sets up, calls, reads and puts everything back. It prints
    // "bbfreset force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". "setup:" errors say nothing about the fix,
    // "control failed" ends the run. The pairs are new ones, so undo is removing them. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceBbfreset() { Dispatcher.Register("bbfreset_force", BbfForce); }

        const BindingFlags kBbfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const Bits kBbfFriend = Bits.HasMet | Bits.HaveBeenFriends | Bits.HaveBeenBestFriends | Bits.WooHoo;

        static bool BbfUsable(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && !s.SimDescription.IsCelebrity
                && s.SkillManager.GetSkill<Charisma>(SkillNames.Charisma) == null && !s.BuffManager.HasElement(BuffNames.NewFriend);
        }

        static void BbfSet(LongTermRelationship ltr, string field, object value) { typeof(LongTermRelationship).GetField(field, kBbfAll).SetValue(ltr, value); }

        // A new pair as it is after some time: in the given state, with a WooHoo mark, best friends once before.
        static LongTermRelationship BbfPair(Sim a, Sim b, LongTermRelationshipTypes state, List<Relationship> made)
        {
            Relationship r = Relationship.Get(a.SimDescription, b.SimDescription, true, false);
            if (r == null) throw new McpException("setup: the pair could not be made");
            made.Add(r);
            BbfSet(r.LTR, "mInteraction", kBbfFriend);
            BbfSet(r.LTR, "mCurrentLtr", state);
            BbfSet(r.LTR, "mLiking", (float)LTRData.Get(state).Liking);
            BbfSet(r.LTR, "mWhenStateStarted", SimClock.CurrentTime());
            return r.LTR;
        }

        static int BbfCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }

        static object BbfForce(Args args)
        {
            RequireLive();
            const int slot = 120456;
            Sim a = null;
            List<Sim> others = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (a == null && s.IsSelectable && BbfUsable(s)) a = s;
            if (a == null) throw new McpException("setup: no grown-up household Sim without Charisma, fame and a new-friend moodlet");
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (others.Count < 2 && !s.IsSelectable && s.LotHome != null && s.Household != a.Household && BbfUsable(s)
                    && Relationship.Get(a.SimDescription, s.SimDescription, false, false) == null && !a.Genealogy.IsBloodRelated(s.Genealogy)) others.Add(s);
            if (others.Count < 2) throw new McpException("setup: not two residents the household Sim has not met");
            Sim b = others[0], c = others[1];
            Sim[] all = { a, b, c };
            int[] friends = new int[3], best = new int[3], known = new int[3];
            for (int i = 0; i < 3; i++)
            {
                friends[i] = all[i].SimDescription.CharismaStats.FriendSims;
                best[i] = all[i].SimDescription.CharismaStats.BestFriendSims;
                known[i] = all[i].SimDescription.CharismaStats.KnownSims;
            }
            List<Relationship> made = new List<Relationship>();
            try
            {
                if (a.SkillManager.AddElement(SkillNames.Charisma) == null) throw new McpException("setup: no Charisma skill");
                a.SimDescription.CharismaStats.BestFriendSims = 1000;  // the reward's number is reached
                int w = BbfCount(slot), f = BbfCount(slot + 1), e = BbfCount(slot + 2);

                // control: the way Create a Sim and cheats set a pair up, from the same state
                LongTermRelationship cas = BbfPair(a, c, LongTermRelationshipTypes.GoodFriend, made);
                cas.ForceChangeState(LongTermRelationshipTypes.BestFriend);
                if (cas.CurrentLTR != LongTermRelationshipTypes.BestFriend || cas.HasInteractionBit(Bits.WooHoo) || BbfCount(slot) != w || BbfCount(slot + 1) != f)
                    throw new McpException("control failed: a direct ForceChangeState did not give EA's result");
                a.BuffManager.RemoveElement(BuffNames.NewFriend);

                LongTermRelationship ltr = BbfPair(a, b, LongTermRelationshipTypes.Friend, made);
                int fa = a.SimDescription.CharismaStats.FriendSims, fb = b.SimDescription.CharismaStats.FriendSims;
                float liking = LTRData.Get(LongTermRelationshipTypes.GoodFriend).Liking + 1f;
                ltr.SetLiking(liking);
                if (ltr.CurrentLTR != LongTermRelationshipTypes.BestFriend) throw new McpException("setup: the reward did not run, the state is " + ltr.CurrentLTR);
                fa = a.SimDescription.CharismaStats.FriendSims - fa;
                fb = b.SimDescription.CharismaStats.FriendSims - fb;
                bool mark = ltr.HasInteractionBit(Bits.WooHoo), moodlet = a.BuffManager.HasElement(BuffNames.NewFriend) || b.BuffManager.HasElement(BuffNames.NewFriend);
                w = BbfCount(slot) - w; f = BbfCount(slot + 1) - f; e = BbfCount(slot + 2) - e;
                string verdict = !mark && fa == 1 && fb == 1 && w == 1 && f == 0 && e == 0 ? "BROKEN"
                    : mark && fa == 0 && fb == 0 && !moodlet && ltr.Liking >= liking && w == 1 && f == 1 && e == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> r = Util.Obj();
                r["line"] = "bbfreset force (switch " + (ModOn("bbfreset") == true ? "on" : "off") + "): WooHoo mark " + (mark ? "kept" : "gone") + ", friends counted again " + fa + "/" + fb
                    + ", new-friend moodlet " + (moodlet ? "yes" : "no") + ", liking " + liking + " -> " + ltr.Liking + ", ltrhistorybits " + (ModOn("ltrhistorybits") == true ? "on" : "off")
                    + "; control ok; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
                return r;
            }
            finally
            {
                foreach (Relationship r in made) Relationship.RemoveRelationship(r);
                a.SkillManager.RemoveElement(SkillNames.Charisma);
                for (int i = 0; i < 3; i++)
                {
                    all[i].SimDescription.CharismaStats.FriendSims = friends[i];
                    all[i].SimDescription.CharismaStats.BestFriendSims = best[i];
                    all[i].SimDescription.CharismaStats.KnownSims = known[i];
                    all[i].BuffManager.RemoveElement(BuffNames.NewFriend);
                }
            }
        }
    }
}
