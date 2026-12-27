using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Couples (docs/10001). Four switches ON, one OFF. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    // EA's table of relationships has no "friendly" mark on Romantic Interest, Partner, Fiancee and Spouse. Where EA asks
    // "friends?" and means "close to each other", it forgets couples; in other places it asks "friends or romantic?".
    // Relationship.AreFriends answers yes for a couple while one of those places asks, and nowhere else.
    public static partial class Fixes
    {
        const int kCprqLoner = 87060, kCprqTopic = 87063, kCprqFriend = 87066, kCprqChase = 87069, kCprqWalls = 87072;

        const BindingFlags kCprqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CprqDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CprqTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CprqDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CprqHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static void ApplyCoupleRules()
        {
            bool loner = ShortcutOn("lonerspouse"), topic = ShortcutOn("spousetopic"), friend = ShortcutOn("couplesarefriends");
            if (loner || topic || friend)
                Patch(typeof(Relationship), "AreFriends", Type.EmptyTypes, typeof(CprqAskHook), "AskHook", "AskOrig");  // for couplesarefriends
            if (loner)
                Patch(typeof(SocialInteractionA.Definition), "CanSocializeWith", new Type[] { typeof(string), typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType(), typeof(bool), typeof(bool), typeof(bool) }, typeof(CprqLonerHook), "CanHook", "CanOrig");  // for lonerspouse
            if (topic)
                Patch(typeof(SocialTest), "TargetHatesTopic", new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(CprqTopicHook), "HatesHook", "HatesOrig");  // for spousetopic
            if (friend)
            {
                Patch(typeof(LongTermRelationship), "UpdateLiking", new Type[] { typeof(float) }, typeof(CprqShyHook), "LikingHook", "LikingOrig");  // for couplesarefriends
                Patch(typeof(LookAtManager), "LookAtPriority", new Type[] { typeof(GameObject), typeof(bool) }, typeof(CprqLookHook), "PriorityHook", "PriorityOrig");
                Patch(typeof(CarOwnable), "GetValidResidentialLots", new Type[] { typeof(Sim) }, typeof(CprqDriveHook), "LotsHook", "LotsOrig");
                Patch(typeof(School), "FriendsAfterSchool", Type.EmptyTypes, typeof(CprqSchoolHook), "AfterHook", "AfterOrig");
                Patch(typeof(Sim), "PlayClothingReaction", null, typeof(CprqClothesHook), "ReactHook", "ReactOrig");
                Patch(typeof(KaraokeMachine), "IsFriend", new Type[] { typeof(Sim) }, typeof(CprqSingHook), "FriendHook", "FriendOrig");
            }
            if (ShortcutOn("betrayedchase"))
            {
                Patch(typeof(BuffBetrayed.BuffInstanceBetrayed), "BreakUpWithBetrayer", new Type[] { typeof(IMiniSimDescription), typeof(bool) }, typeof(CprqBreakHook), "BreakHook", "BreakOrig");
                Patch(typeof(BuffImminentRomance.BuffInstanceImminentRomance), "CreateInstantRomance", new Type[] { typeof(Sim), typeof(Sim) }, typeof(CprqInstantHook), "RomanceHook", "RomanceOrig");
            }
            // Installed also while the switch is off: a switch turned on later in the game must work.
            if (CprqOtherMod()) AppliedLog().Add("jealouswalls: off, simler90's core mod has its own jealousy rules");
            else
            {
                Patch(typeof(SocialInteractionA), "ReactToSocialCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(CprqTalkWallHook), "SeeHook", "SeeOrig");
                Patch(typeof(SocialComponent), "ReactToJealousEvent", new Type[] { typeof(Sim), typeof(ReactionBroadcaster), typeof(JealousyLevel) }, typeof(CprqActWallHook), "SeeHook", "SeeOrig");
            }
        }

        // ---- "friends?" asked for a couple -----------------------------------------------------------------------------------

        // Which place is asking now: the "would" counter of its switch, 0 = none. Set right before EA's question; the places that
        // ask once are closed by the answer, so nothing that runs later (events, waits) sees it.
        static int sCprqAsk;
        static bool sCprqOnce;

        static void CprqOpen(int would, bool once) { sCprqAsk = would; sCprqOnce = once; }

        static string CprqSwitch(int would) { return would == kCprqLoner ? "lonerspouse" : would == kCprqTopic ? "spousetopic" : "couplesarefriends"; }

        static bool CprqCouple(Relationship r)
        {
            LTRData d = r != null && r.LTR != null ? LTRData.Get(r.LTR.CurrentLTR) : null;
            return d != null && d.IsRomantic;  // what EA's AreRomantic reads
        }

        static bool CprqAnswer(Relationship r)
        {
            int would = sCprqAsk;
            if (sCprqOnce) sCprqAsk = 0;
            if (!CprqCouple(r) || !CprqTry(CprqSwitch(would), would)) return false;
            PatchCounters()[would + 1]++;
            return true;
        }

        public class CprqAskHook
        {
            public bool AskHook()
            {
                bool r = AskOrig();
                if (sCprqAsk == 0) return r;
                if (r) { if (sCprqOnce) sCprqAsk = 0; return true; }
                try { return CprqAnswer((Relationship)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprqFriend + 2]++; }
                return false;
            }
            public bool AskOrig() { return false; }
        }

        public class CprqLonerHook
        {
            public static InteractionTestResult CanHook(string social, Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool bAllowOnToddlers, bool interactionHasAlreadyStarted, bool isSyncCheck)
            {
                bool ask = isAutonomous && actor != null && actor.Conversation == null && actor.HasTrait(TraitNames.Loner);  // when EA asks
                if (!ask) return CanOrig(social, actor, target, isAutonomous, ref greyedOutTooltipCallback, bAllowOnToddlers, interactionHasAlreadyStarted, isSyncCheck);
                CprqOpen(kCprqLoner, true);
                try { return CanOrig(social, actor, target, isAutonomous, ref greyedOutTooltipCallback, bAllowOnToddlers, interactionHasAlreadyStarted, isSyncCheck); }
                finally { sCprqAsk = 0; }
            }
            public static InteractionTestResult CanOrig(string social, Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool bAllowOnToddlers, bool interactionHasAlreadyStarted, bool isSyncCheck) { return InteractionTestResult.Pass; }
        }

        // Does he grieve for this one? EA makes a widow or widower an "ex" when the partner dies, and gives the ones who were close
        // a moodlet with the name of the dead.
        static bool CprqMourns(Sim s, SimDescription dead)
        {
            if (s == null || dead == null) return false;
            BuffHeartBroken.BuffInstanceHeartBroken h = s.BuffManager.GetElement(BuffNames.HeartBroken) as BuffHeartBroken.BuffInstanceHeartBroken;
            BuffMourning.BuffInstanceMourning m = s.BuffManager.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            return h != null && h.BuffOrigin == Origin.FromWitnessingDeath && h.MissedSim == dead || m != null && m.MissedSim == dead;
        }

        public class CprqTopicHook
        {
            public static bool HatesHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool hates;
                CprqOpen(kCprqTopic, true);
                try { hates = HatesOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback); }
                finally { sCprqAsk = 0; }
                if (!hates) return false;
                try
                {
                    if (!CprqMourns(target, topic.Parameter) || !CprqTry("spousetopic", kCprqTopic)) return true;
                    PatchCounters()[kCprqTopic + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprqTopic + 2]++; }
                return true;
            }
            public static bool HatesOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        static bool CprqShy(SimDescription d) { return d != null && d.TraitManager != null && d.TraitManager.HasElement(TraitNames.Shy); }

        public class CprqShyHook
        {
            // EA slows down how a Shy Sim gets closer to people who are not friends yet, so the own husband or wife, too.
            public void LikingHook(float change)
            {
                bool ask = false;
                try
                {
                    Relationship r = sCprqPair != null ? sCprqPair.GetValue(this) as Relationship : null;
                    ask = r != null && CprqCouple(r) && (CprqShy(r.SimDescriptionA) || CprqShy(r.SimDescriptionB));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprqFriend + 2]++; }
                if (!ask) { LikingOrig(change); return; }
                CprqOpen(kCprqFriend, true);
                try { LikingOrig(change); }
                finally { sCprqAsk = 0; }
            }
            public void LikingOrig(float change) { }
        }

        static readonly FieldInfo sCprqPair = typeof(LongTermRelationship).GetField("mParent", kCprqAll);
        static readonly FieldInfo sCprqOwner = typeof(LookAtManager).GetField("mOwner", kCprqAll);

        public class CprqLookHook
        {
            public float PriorityHook(GameObject candidate, bool canLookBehind)
            {
                if (!(candidate is Sim)) return PriorityOrig(candidate, canLookBehind);
                Sim s = sCprqOwner != null ? sCprqOwner.GetValue(this) as Sim : null;
                if (s == null || !s.HasTrait(TraitNames.Shy)) return PriorityOrig(candidate, canLookBehind);
                CprqOpen(kCprqFriend, true);
                try { return PriorityOrig(candidate, canLookBehind); }
                finally { sCprqAsk = 0; }
            }
            public float PriorityOrig(GameObject candidate, bool canLookBehind) { return 0f; }
        }

        public class CprqDriveHook
        {
            public static ICollection<Lot> LotsHook(Sim actor)
            {
                CprqOpen(kCprqFriend, false);
                try { return LotsOrig(actor); }
                finally { sCprqAsk = 0; }
            }
            public static ICollection<Lot> LotsOrig(Sim actor) { return null; }
        }

        public class CprqSchoolHook
        {
            public void AfterHook()
            {
                CprqOpen(kCprqFriend, false);
                try { AfterOrig(); }
                finally { sCprqAsk = 0; }
            }
            public void AfterOrig() { }
        }

        public class CprqSingHook
        {
            public bool FriendHook(Sim sim)
            {
                CprqOpen(kCprqFriend, false);
                try { return FriendOrig(sim); }
                finally { sCprqAsk = 0; }
            }
            public bool FriendOrig(Sim sim) { return false; }
        }

        public class CprqClothesHook
        {
            // the last argument is EA's private enum ClothingReaction
            public static void ReactHook(Sim observer, Sim observee, int reaction)
            {
                CprqOpen(kCprqFriend, true);
                try { ReactOrig(observer, observee, reaction); }
                finally { sCprqAsk = 0; }
            }
            public static void ReactOrig(Sim observer, Sim observee, int reaction) { }
        }

        // ---- betrayedchase --------------------------------------------------------------------------------------------------

        // The angry visits end with the couple, the way EA ends them when the moodlet runs out.
        static void CprqLetGo(Sim victim, Sim ex)
        {
            if (victim == null || ex == null || victim.SocialComponent == null || victim.SocialComponent.ShortTermDesireToSocializeWith(ex) < SocialComponent.DesireToSocializeWithBetrayer) return;
            if (!CprqTry("betrayedchase", kCprqChase)) return;
            victim.SocialComponent.RemoveShortTermDesireToSocializeWith(ex);
            CprqDone(victim.SocialComponent.ShortTermDesireToSocializeWith(ex) == 0f, kCprqChase);
        }

        static Sim CprqSim(IMiniSimDescription d) { SimDescription s = d as SimDescription; return s != null ? s.CreatedSim : null; }

        public class CprqBreakHook
        {
            public void BreakHook(IMiniSimDescription betrayer, bool useInteraction)
            {
                BuffBetrayed.BuffInstanceBetrayed b = (BuffBetrayed.BuffInstanceBetrayed)(object)this;
                bool ran = b.mTimeoutCount < 0f;  // the moodlet ran out: EA takes the wish away itself after this
                BreakOrig(betrayer, useInteraction);
                try { if (!ran && betrayer != null && !b.IsBeingBetrayedBy(betrayer)) CprqLetGo(CprqSim(b.VictimDescription), CprqSim(betrayer)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprqChase + 2]++; }
            }
            public void BreakOrig(IMiniSimDescription betrayer, bool useInteraction) { }
        }

        static List<Sim> CprqBetrayers(Sim s)
        {
            List<Sim> l = new List<Sim>();
            BuffBetrayed.BuffInstanceBetrayed b = s != null ? s.BuffManager.GetElement(BuffNames.Betrayed) as BuffBetrayed.BuffInstanceBetrayed : null;
            if (b == null) return l;
            foreach (Relationship r in Relationship.Get(s))
            {
                SimDescription d = r.GetOtherSimDescription(s.SimDescription);
                if (d != null && d.CreatedSim != null && b.IsBeingBetrayedBy(d)) l.Add(d.CreatedSim);
            }
            return l;
        }

        static void CprqForget(Sim s, List<Sim> l)
        {
            if (l != null && !s.BuffManager.HasElement(BuffNames.Betrayed)) foreach (Sim x in l) CprqLetGo(s, x);
        }

        public class CprqInstantHook
        {
            // An instant romance takes the moodlet away from both, and with it the list of who is meant.
            public void RomanceHook(Sim actor, Sim target)
            {
                List<Sim> a = null, b = null;
                try { a = CprqBetrayers(actor); b = CprqBetrayers(target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprqChase + 2]++; }
                RomanceOrig(actor, target);
                try { CprqForget(actor, a); CprqForget(target, b); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprqChase + 2]++; }
            }
            public void RomanceOrig(Sim actor, Sim target) { }
        }

        // ---- jealouswalls ---------------------------------------------------------------------------------------------------

        // Can he notice it? The same question EA asks for best friends (LongTermRelationship.FindAndRemoveBFF).
        internal static bool CprqNotice(bool sameRoom, bool sees) { return sameRoom || sees; }

        static bool CprqHidden(Sim observer, ReactionBroadcaster rb)
        {
            Sim who = rb != null ? rb.BroadcastingObject as Sim : null;
            if (observer == null || who == null || observer == who) return false;
            bool same = observer.RoomId == who.RoomId && observer.LotCurrent == who.LotCurrent;
            return !CprqNotice(same, !same && observer.CanSeeObject(who)) && CprqTry("jealouswalls", kCprqWalls);
        }

        static bool CprqOtherMod()
        {
            foreach (AssemblyName n in typeof(SocialComponent).Assembly.GetReferencedAssemblies()) if (n.Name == "simler90Extras") return true;
            return false;
        }

        public class CprqTalkWallHook
        {
            public void SeeHook(Sim s, ReactionBroadcaster rb)
            {
                try { if (CprqHidden(s, rb)) { PatchCounters()[kCprqWalls + 1]++; return; } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprqWalls + 2]++; }
                SeeOrig(s, rb);
            }
            public void SeeOrig(Sim s, ReactionBroadcaster rb) { }
        }

        public class CprqActWallHook
        {
            public static void SeeHook(Sim s, ReactionBroadcaster rb, JealousyLevel level)
            {
                try { if (CprqHidden(s, rb)) { PatchCounters()[kCprqWalls + 1]++; return; } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprqWalls + 2]++; }
                SeeOrig(s, rb, level);
            }
            public static void SeeOrig(Sim s, ReactionBroadcaster rb, JealousyLevel level) { }
        }
    }
}
