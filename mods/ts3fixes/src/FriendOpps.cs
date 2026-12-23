using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // friendopps (ON by default, docs/12390): opportunities come more often from friends. A choice of ours, not an EA bug.
    // EA: OpportunityManager.GetSimOfRelationshipType -> SocialComponent.FindSimOfRelationshipType draws evenly from everyone the Sim ever met.
    // Here, only for an opportunity that asks for "acquaintance or higher": EA draws first (nobody there stays nobody there), then one of
    // the same list is drawn by weight. The list is the installed FindAllSimsOfRelationshipType's (EA's or simler90's), filtered as EA filters it.
    // 119291 would, 119292 fixed (drawn by weight), 119293 errors, 119294 left to EA because of the text or a target relationship,
    // 119295 EA's Sim was not in our list (EA's Sim stays). 119296-119310 spare.
    public static partial class Fixes
    {
        const int kFop = 119291;
        // Our own numbers, chances relative to each other: close friends and partners, friends and relatives, distant friends, acquaintances, disliked.
        const int kFopClose = 32, kFopFriend = 20, kFopDistant = 8, kFopMet = 4, kFopDisliked = 1;
        // Who came last for each Sim (description ids): not twice running while somebody else is on the list. Cleared at every world load.
        static readonly Dictionary<ulong, ulong> sFopLast = new Dictionary<ulong, ulong>();

        static void ApplyFriendOpps()
        {
            Patch(typeof(OpportunityManager), "GetSimOfRelationshipType",
                new Type[] { typeof(Sim), typeof(string[]), typeof(LongTermRelationshipTypes), typeof(Sim), typeof(Opportunity) }, typeof(FopHook), "DrawHook", "DrawOrig");
            World.OnWorldLoadFinishedEventHandler -= FopWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += FopWorldLoaded;
        }

        static void FopWorldLoaded(object sender, EventArgs x) { sFopLast.Clear(); }

        static bool FopKind(OpportunityRelationshipTypes k)
        {
            return k == OpportunityRelationshipTypes.AcquaintanceOrHigher || k == OpportunityRelationshipTypes.YAAcquaintanceOrHigher
                || k == OpportunityRelationshipTypes.ChildOrTeenAcquaintanceOrHigher || k == OpportunityRelationshipTypes.GhostAcquaintanceOrHigher;
        }

        // Texts for somebody barely known: "get to know someone new", "your acquaintance ...".
        static bool FopBarelyKnown(Opportunity o)
        {
            return o != null && (o.Guid == OpportunityNames.CharismaSkill_GetToKnow || o.Guid == OpportunityNames.WritingSkill_Vaudeville);
        }

        internal static int FopWeight(Sim sim, Sim other)
        {
            Relationship r = Relationship.Get(sim, other, false);
            if (r == null) return kFopMet;
            LongTermRelationshipTypes t = r.LTR.CurrentLTR;
            if (r.LTR.Liking < 0f || t == LongTermRelationshipTypes.Disliked || t == LongTermRelationshipTypes.Enemy || t == LongTermRelationshipTypes.OldEnemies) return kFopDisliked;
            switch (t)
            {
                case LongTermRelationshipTypes.BestFriend: case LongTermRelationshipTypes.OldFriend: case LongTermRelationshipTypes.BestFriendsForever:
                case LongTermRelationshipTypes.RomanticInterest: case LongTermRelationshipTypes.Partner: case LongTermRelationshipTypes.Fiancee: case LongTermRelationshipTypes.Spouse:
                    return kFopClose;
                case LongTermRelationshipTypes.Friend: case LongTermRelationshipTypes.GoodFriend: return kFopFriend;
            }
            if (sim.Genealogy != null && other.Genealogy != null && sim.Genealogy.IsBloodRelated(other.Genealogy)) return kFopFriend;
            return t == LongTermRelationshipTypes.DistantFriend ? kFopDistant : kFopMet;
        }

        // EA's test in FindSimOfRelationshipType (mustLiveInCurrentWorld is always true for opportunities).
        static bool FopAllowed(Sim s, OpportunityRelationshipTypes kind, CASAgeGenderFlags gender, WorldName world)
        {
            if (s == null || s.SimDescription == null || s.IsPet) return false;
            SimDescription d = s.SimDescription;
            bool ghostKind = kind == OpportunityRelationshipTypes.GhostAcquaintanceOrHigher;
            if (d.IsGhost ? !d.IsPlayableGhost && !ghostKind : ghostKind) return false;
            return !(d.IsMummy && d.IsServicePerson) && (d.Gender & gender) != 0 && d.HomeWorld == world;
        }

        static GameObject FopDraw(Sim sim, string[] data, LongTermRelationshipTypes targetLTR, Sim disallowed, Opportunity opp, GameObject eas)
        {
            Sim ea = eas as Sim;
            if (ea == null || sim == null || data == null || data.Length == 0) return eas;
            CASAgeGenderFlags gender = CASAgeGenderFlags.GenderMask;
            int n = 0;
            if (data[0] == "Female") { gender = CASAgeGenderFlags.Female; n = 1; }
            else if (data[0] == "Male") { gender = CASAgeGenderFlags.Male; n = 1; }
            if (data.Length != n + 1) return eas;
            OpportunityRelationshipTypes kind;
            ParserFunctions.TryParseEnum(data[n], out kind, OpportunityRelationshipTypes.Undefined);
            if (!FopKind(kind)) return eas;
            int[] c = PatchCounters();
            if (targetLTR != LongTermRelationshipTypes.Undefined || FopBarelyKnown(opp)) { c[kFop + 3]++; return eas; }
            if (!ShortcutOn("friendopps")) { c[kFop]++; return eas; }

            WorldName world = GameUtils.GetCurrentWorld();
            List<Sim> list = new List<Sim>();
            foreach (Sim s in sim.SocialComponent.FindAllSimsOfRelationshipType(kind, null, targetLTR, disallowed))
                if (s != disallowed && FopAllowed(s, kind, gender, world)) list.Add(s);
            if (!list.Contains(ea)) { c[kFop + 4]++; return eas; }

            ulong me = sim.SimDescription.SimDescriptionId, last;
            if (sFopLast.TryGetValue(me, out last) && list.Count > 1) list.RemoveAll(delegate (Sim s) { return s.SimDescription.SimDescriptionId == last; });
            if (list.Count == 0) return eas;
            int total = 0;
            int[] w = new int[list.Count];
            for (int i = 0; i < w.Length; i++) total += w[i] = FopWeight(sim, list[i]);
            float at = RandomUtil.GetFloat(0f, total);
            int k = 0;
            while (k < w.Length - 1 && at >= w[k]) at -= w[k++];
            sFopLast[me] = list[k].SimDescription.SimDescriptionId;
            c[kFop + 1]++;
            return list[k];
        }

        public class FopHook
        {
            public static GameObject DrawHook(Sim sim, string[] data, LongTermRelationshipTypes targetLTR, Sim disallowedSim, Opportunity toAdd)
            {
                GameObject eas = DrawOrig(sim, data, targetLTR, disallowedSim, toAdd);
                try { return FopDraw(sim, data, targetLTR, disallowedSim, toAdd, eas); }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    if (PatchCounters()[kFop + 2]++ < 5) DiagLine("friendopps: error " + e.GetType().Name + ": " + e.Message);
                    return eas;
                }
            }
            public static GameObject DrawOrig(Sim sim, string[] data, LongTermRelationshipTypes targetLTR, Sim disallowedSim, Opportunity toAdd) { return null; } // receives EA's body
        }

        // run: is the hook in. result: the counters. forget: nobody came last (for the test).
        public static object FriendOppsCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "forget") { sFopLast.Clear(); return "friendopps: forgotten"; }
            if (what == "result")
            {
                string s = "friendopps result (switch " + (ShortcutOn("friendopps") ? "on" : "off") + "): would " + kFop + "=" + c[kFop] + ", fixed " + (kFop + 1) + "=" + c[kFop + 1] + ", errors " + (kFop + 2) + "=" + c[kFop + 2]
                    + ", left to EA " + c[kFop + 3] + ", not in our list " + c[kFop + 4];
                DiagLine(s);
                return s;
            }
            int n = EpSwapCount(typeof(FopHook));
            return "friendopps check: hooks " + n + " of 1; verdict: " + (n == 1 ? "OK" : "UNEXPECTED");
        }
    }
}
