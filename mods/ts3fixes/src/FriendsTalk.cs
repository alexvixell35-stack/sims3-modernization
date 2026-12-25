using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // friendstalk, talklonger (beyond EA: EA's own numbers where EA stopped halfway), divaask (contradictory EA data): tunings
    // kFriendsTalk, kTalkLonger, kDivaAsk, all ON by default, kFriendsTalkHh OFF; docs/12404.
    //
    // friendstalk [verified, decompiled SocialComponent.SocializeWithMultiplier]: party guests want to talk with a weight of at
    // least kSocialMultiplierForGuestAtParty; friends on the same community lot only get the relationship's own weight and lose
    // against every object. Now friends and closer on one community lot get that party weight too. Called from SreDislikes
    // (SocialRel.cs), the one hook on this method, before the Dislikes Children rule. No allocation for an NPC pair. The autonomy
    // worker never runs this method (it is on none of its lists), so its answers are not touched.
    //
    // talklonger [verified, decompiled Sim.ShouldConsiderExitingConversation]: when the count of socials is used up, the next social is
    // weighed against all objects and all but always loses: every talk ends after 2 to 4 socials. Now, once per talk, EA's
    // counter starts again with the relationship's own weight as the chance. An order, a job, a need in distress: as today.
    //
    // divaask [verified, shipped social data]: "Request Compliment" is marked for free will and for orders only at the same time;
    // the second wins. The second mark is taken off the loaded data.
    //
    // Counters: [119681] friendstalk would (switch off), [119682] raised, [119683] left alone (a played Sim), [119684] errors;
    // [119691] talklonger would, [119692] renewed, [119693] the draw was lost, [119694] not asked (order, job, need), [119695] errors;
    // [119701] divaask would, [119702] mark taken off, [119704] errors.
    public static partial class Fixes
    {
        const int kFrtWould = 119681, kFrtRaised = 119682, kFrtPlayed = 119683, kFrtErrors = 119684;
        const int kFrtTalkWould = 119691, kFrtTalkRenewed = 119692, kFrtTalkLost = 119693, kFrtTalkBusy = 119694, kFrtTalkErrors = 119695;
        const int kFrtDivaWould = 119701, kFrtDivaDone = 119702, kFrtDivaErrors = 119704;
        const string kFrtDivaKey = "Request Compliment";
        const int kFrtTalks = 32;  // ours: how many talks are remembered as already drawn; an older one could draw again
        const BindingFlags kFrtInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly WeakReference[] sFrtDrawn = new WeakReference[kFrtTalks];
        static int sFrtDrawnAt, sFrtTalkSwaps;
        static readonly MethodInfo sFrtReset = typeof(Conversation).GetMethod("ResetSocialCount", kFrtInst, null, Type.EmptyTypes, null);
        static readonly FieldInfo sFrtUdo = typeof(ActionDataBase).GetField("mUserDirectedOnly", kFrtInst);
        static ActionData sFrtDivaData;  // the loaded row whose mark we took off
        delegate void FrtReset();
        static readonly FieldInfo sFrtPartyField = typeof(SocialComponent).GetField("kSocialMultiplierForGuestAtParty", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static float sFrtParty = -1f;  // read once per world (a read by reflection allocates); 0 = not found, nothing is raised

        static void ApplyFriendsTalk()
        {
            if (sFrtReset != null && Patch(typeof(Sim), "ShouldConsiderExitingConversation", new Type[] { typeof(string).MakeByRefType() }, typeof(FrtExitHook), "ExitHook", "ExitOrig")) sFrtTalkSwaps++;
            World.OnWorldLoadFinishedEventHandler -= FrtWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += FrtWorldLoaded;
        }

        static void FrtWorldLoaded(object sender, EventArgs e)
        {
            Array.Clear(sFrtDrawn, 0, sFrtDrawn.Length);
            sFrtParty = -1f;
            FrtDivaSync();
        }

        static void FrtFail(string name, int at, Exception e)
        {
            if (PatchCounters()[at]++ < 5) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message);
        }

        // ---- friendstalk ----
        // Friends and closer; not old friends who drifted apart, exes or enemies.
        internal static bool FrtClose(LongTermRelationshipTypes t)
        {
            switch (t)
            {
                case LongTermRelationshipTypes.Friend:
                case LongTermRelationshipTypes.GoodFriend:
                case LongTermRelationshipTypes.BestFriend:
                case LongTermRelationshipTypes.BestFriendsForever:
                case LongTermRelationshipTypes.RomanticInterest:
                case LongTermRelationshipTypes.Partner:
                case LongTermRelationshipTypes.Fiancee:
                case LongTermRelationshipTypes.Spouse:
                    return true;
            }
            return false;
        }

        // A zero is one of EA's refusals and stays; a weight already at the party's is left alone.
        internal static float FrtWant(float ea, float party, bool close) { return close && ea > 0f && ea < party ? party : ea; }

        static float FrtParty()
        {
            if (sFrtParty < 0f) sFrtParty = sFrtPartyField == null ? 0f : (float)sFrtPartyField.GetValue(null);
            return sFrtParty;
        }

        static bool FrtWorks(Sim s) { return s.Service != null || s.SimDescription.HasActiveRole; }

        static bool FrtOrdered(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && !i.Autonomous) return true;
            return false;
        }

        // The weight of 'other' for the other Sim of r, after EA's method.
        static float FrtWeight(Sim other, Relationship r, float ea)
        {
            try
            {
                if (r == null || other == null) return ea;
                float want = FrtWant(ea, FrtParty(), FrtClose(r.LTR.CurrentLTR));
                if (want == ea) return ea;
                SimDescription o = other.SimDescription, a = r.SimDescriptionA, b = r.SimDescriptionB;
                if (o == null || a == null || b == null || (o != a && o != b)) return ea;
                Sim me = (o == a ? b : a).CreatedSim;
                Lot lot = other.LotCurrent;
                if (me == null || lot == null || me.LotCurrent != lot || lot.IsWorldLot || !lot.IsCommunityLot || !me.IsHuman || !other.IsHuman || FrtWorks(me) || FrtWorks(other)) return ea;
                if (me.BuffManager != null && me.BuffManager.HasElement(BuffNames.InnerBeauty)) return ea;  // sets its own weight, at parties too
                int[] c = PatchCounters();
                if ((IsPlayerSim(me) && !ShortcutOn("friendstalkhh")) || (IsPlayerSim(other) && FrtOrdered(other))) { c[kFrtPlayed]++; return ea; }
                if (!ShortcutOn("friendstalk")) { c[kFrtWould]++; return ea; }
                c[kFrtRaised]++;
                return want;
            }
            catch (Exception e) { FrtFail("friendstalk", kFrtErrors, e); return ea; }
        }

        // ---- talklonger ----
        static bool FrtNeedy(Sim s) { return s.Motives == null || s.Motives.MotiveInDistress != null || s.HasExitReason(ExitReason.MoodFailure); }

        // An order that waits (for an NPC: anything that is neither his own idea nor part of the talk) or work now.
        static bool FrtBusy(Sim s)
        {
            if (FrtWorks(s)) return true;
            bool played = IsPlayerSim(s);
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && !i.Autonomous && (played || !(i is SocialInteractionBase))) return true;
            Sims3.Gameplay.Careers.CareerManager m = s.CareerManager;
            return m != null && ((m.Occupation != null && m.Occupation.ShouldBeAtWork()) || (m.School != null && m.School.ShouldBeAtWork()));
        }

        static bool FrtDrawn(Conversation t)
        {
            for (int i = 0; i < sFrtDrawn.Length; i++) if (sFrtDrawn[i] != null && sFrtDrawn[i].Target == t) return true;
            return false;
        }

        // The warmest relationship weight between me and the others of the talk (EA's LTRData); -1 = somebody has to go.
        static float FrtTalkChance(Sim me, Conversation t)
        {
            float best = 0f;
            foreach (Sim s in t.Members)
            {
                if (s == null || s.HasBeenDestroyed || FrtNeedy(s) || FrtBusy(s)) return -1f;
                if (s != me) best = Math.Max(best, LTRData.Get(Relationship.GetLongTermRelationship(me, s)).AutonomyMultiplier);
            }
            return best;
        }

        // True = the talk goes on for another of EA's rounds.
        static bool FrtRenew(Sim me)
        {
            Conversation t = me.Conversation;
            if (t == null || t.NumMembers < 2 || t.NumSocialsLeftInConversationBeforeSimsConsiderAutonomouslyLeaving > 0 || FrtNeedy(me) || FrtDrawn(t)) return false;
            int[] c = PatchCounters();
            float chance = FrtTalkChance(me, t);
            if (chance < 0f) { c[kFrtTalkBusy]++; return false; }
            if (!ShortcutOn("talklonger")) { c[kFrtTalkWould]++; return false; }
            sFrtDrawn[sFrtDrawnAt] = new WeakReference(t);
            sFrtDrawnAt = (sFrtDrawnAt + 1) % sFrtDrawn.Length;
            if (!RandomUtil.RandomChance01(chance)) { c[kFrtTalkLost]++; return false; }
            ((FrtReset)Bind(typeof(FrtReset), t, sFrtReset))();
            if (t.NumSocialsLeftInConversationBeforeSimsConsiderAutonomouslyLeaving <= 0) return false;
            c[kFrtTalkRenewed]++;
            return true;
        }

        public class FrtExitHook
        {
            public bool ExitHook(ref string exitBalloon)
            {
                bool ea = ExitOrig(ref exitBalloon);
                if (!ea) return false;
                try { return !FrtRenew((Sim)(object)this); } catch (Exception e) { FrtFail("talklonger", kFrtTalkErrors, e); return true; }
            }
            public bool ExitOrig(ref string exitBalloon) { return false; } // receives Sim.ShouldConsiderExitingConversation's original header
        }

        // ---- divaask ----
        // Brings the loaded row in line with the switch. Runs at every world load and when the harness flips the switch. A row that
        // another mod has already repaired is left alone.
        public static void FrtDivaSync()
        {
            try
            {
                ActionData d = sFrtUdo == null ? null : ActionData.Get(kFrtDivaKey);
                if (d == null) return;  // no Showtime
                if (!ShortcutOn("divaask"))
                {
                    if (d == sFrtDivaData) { sFrtUdo.SetValue(d, true); sFrtDivaData = null; }
                    if (d.Autonomous && d.UserDirectedOnly) PatchCounters()[kFrtDivaWould]++;
                    return;
                }
                if (!d.Autonomous || !d.UserDirectedOnly) return;
                sFrtUdo.SetValue(d, false);
                sFrtDivaData = d;
                PatchCounters()[kFrtDivaDone]++;
            }
            catch (Exception e) { FrtFail("divaask", kFrtDivaErrors, e); }
        }
    }
}
