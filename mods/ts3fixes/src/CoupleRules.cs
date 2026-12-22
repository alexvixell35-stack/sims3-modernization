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
        const int kCprLoner = 87060, kCprTopic = 87063, kCprFriend = 87066, kCprChase = 87069, kCprWalls = 87072;

        const BindingFlags kCprAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CprDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CprTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CprDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CprHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static void ApplyCoupleRules()
        {
            bool loner = ShortcutOn("lonerspouse"), topic = ShortcutOn("spousetopic"), friend = ShortcutOn("couplesarefriends");
            if (loner || topic || friend)
                Patch(typeof(Relationship), "AreFriends", Type.EmptyTypes, typeof(CprAskHook), "AskHook", "AskOrig");  // for couplesarefriends
            if (loner)
                Patch(typeof(SocialInteractionA.Definition), "CanSocializeWith", new Type[] { typeof(string), typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType(), typeof(bool), typeof(bool), typeof(bool) }, typeof(CprLonerHook), "CanHook", "CanOrig");  // for lonerspouse
            if (topic)
                Patch(typeof(SocialTest), "TargetHatesTopic", new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(CprTopicHook), "HatesHook", "HatesOrig");  // for spousetopic
            if (friend)
            {
                Patch(typeof(LongTermRelationship), "UpdateLiking", new Type[] { typeof(float) }, typeof(CprShyHook), "LikingHook", "LikingOrig");  // for couplesarefriends
                Patch(typeof(LookAtManager), "LookAtPriority", new Type[] { typeof(GameObject), typeof(bool) }, typeof(CprLookHook), "PriorityHook", "PriorityOrig");
                Patch(typeof(CarOwnable), "GetValidResidentialLots", new Type[] { typeof(Sim) }, typeof(CprDriveHook), "LotsHook", "LotsOrig");
                Patch(typeof(School), "FriendsAfterSchool", Type.EmptyTypes, typeof(CprSchoolHook), "AfterHook", "AfterOrig");
                Patch(typeof(Sim), "PlayClothingReaction", null, typeof(CprClothesHook), "ReactHook", "ReactOrig");
                Patch(typeof(KaraokeMachine), "IsFriend", new Type[] { typeof(Sim) }, typeof(CprSingHook), "FriendHook", "FriendOrig");
            }
            if (ShortcutOn("betrayedchase"))
            {
                Patch(typeof(BuffBetrayed.BuffInstanceBetrayed), "BreakUpWithBetrayer", new Type[] { typeof(IMiniSimDescription), typeof(bool) }, typeof(CprBreakHook), "BreakHook", "BreakOrig");
                Patch(typeof(BuffImminentRomance.BuffInstanceImminentRomance), "CreateInstantRomance", new Type[] { typeof(Sim), typeof(Sim) }, typeof(CprInstantHook), "RomanceHook", "RomanceOrig");
            }
            if (ShortcutOn("jealouswalls"))
            {
                if (CprOtherMod()) AppliedLog().Add("jealouswalls: off, simler90's core mod has its own jealousy rules");
                else
                {
                    Patch(typeof(SocialInteractionA), "ReactToSocialCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(CprTalkWallHook), "SeeHook", "SeeOrig");
                    Patch(typeof(SocialComponent), "ReactToJealousEvent", new Type[] { typeof(Sim), typeof(ReactionBroadcaster), typeof(JealousyLevel) }, typeof(CprActWallHook), "SeeHook", "SeeOrig");
                }
            }
        }

        // ---- "friends?" asked for a couple -----------------------------------------------------------------------------------

        // Which place is asking now: the "would" counter of its switch, 0 = none. Set right before EA's question; the places that
        // ask once are closed by the answer, so nothing that runs later (events, waits) sees it.
        static int sCprAsk;
        static bool sCprOnce;

        static void CprOpen(int would, bool once) { sCprAsk = would; sCprOnce = once; }

        static string CprSwitch(int would) { return would == kCprLoner ? "lonerspouse" : would == kCprTopic ? "spousetopic" : "couplesarefriends"; }

        static bool CprCouple(Relationship r)
        {
            LTRData d = r != null && r.LTR != null ? LTRData.Get(r.LTR.CurrentLTR) : null;
            return d != null && d.IsRomantic;  // what EA's AreRomantic reads
        }

        static bool CprAnswer(Relationship r)
        {
            int would = sCprAsk;
            if (sCprOnce) sCprAsk = 0;
            if (!CprCouple(r) || !CprTry(CprSwitch(would), would)) return false;
            PatchCounters()[would + 1]++;
            return true;
        }

        public class CprAskHook
        {
            public bool AskHook()
            {
                bool r = AskOrig();
                if (sCprAsk == 0) return r;
                if (r) { if (sCprOnce) sCprAsk = 0; return true; }
                try { return CprAnswer((Relationship)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprFriend + 2]++; }
                return false;
            }
            public bool AskOrig() { return false; }
        }

        public class CprLonerHook
        {
            public static InteractionTestResult CanHook(string social, Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool bAllowOnToddlers, bool interactionHasAlreadyStarted, bool isSyncCheck)
            {
                bool ask = isAutonomous && actor != null && actor.Conversation == null && actor.HasTrait(TraitNames.Loner);  // when EA asks
                if (!ask) return CanOrig(social, actor, target, isAutonomous, ref greyedOutTooltipCallback, bAllowOnToddlers, interactionHasAlreadyStarted, isSyncCheck);
                CprOpen(kCprLoner, true);
                try { return CanOrig(social, actor, target, isAutonomous, ref greyedOutTooltipCallback, bAllowOnToddlers, interactionHasAlreadyStarted, isSyncCheck); }
                finally { sCprAsk = 0; }
            }
            public static InteractionTestResult CanOrig(string social, Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool bAllowOnToddlers, bool interactionHasAlreadyStarted, bool isSyncCheck) { return InteractionTestResult.Pass; }
        }

        // Does he grieve for this one? EA makes a widow or widower an "ex" when the partner dies, and gives the ones who were close
        // a moodlet with the name of the dead.
        static bool CprMourns(Sim s, SimDescription dead)
        {
            if (s == null || dead == null) return false;
            BuffHeartBroken.BuffInstanceHeartBroken h = s.BuffManager.GetElement(BuffNames.HeartBroken) as BuffHeartBroken.BuffInstanceHeartBroken;
            BuffMourning.BuffInstanceMourning m = s.BuffManager.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            return h != null && h.BuffOrigin == Origin.FromWitnessingDeath && h.MissedSim == dead || m != null && m.MissedSim == dead;
        }

        public class CprTopicHook
        {
            public static bool HatesHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool hates;
                CprOpen(kCprTopic, true);
                try { hates = HatesOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback); }
                finally { sCprAsk = 0; }
                if (!hates) return false;
                try
                {
                    if (!CprMourns(target, topic.Parameter) || !CprTry("spousetopic", kCprTopic)) return true;
                    PatchCounters()[kCprTopic + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprTopic + 2]++; }
                return true;
            }
            public static bool HatesOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        static bool CprShy(SimDescription d) { return d != null && d.TraitManager != null && d.TraitManager.HasElement(TraitNames.Shy); }

        public class CprShyHook
        {
            // EA slows down how a Shy Sim gets closer to people who are not friends yet, so the own husband or wife, too.
            public void LikingHook(float change)
            {
                bool ask = false;
                try
                {
                    Relationship r = sCprPair != null ? sCprPair.GetValue(this) as Relationship : null;
                    ask = r != null && CprCouple(r) && (CprShy(r.SimDescriptionA) || CprShy(r.SimDescriptionB));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprFriend + 2]++; }
                if (!ask) { LikingOrig(change); return; }
                CprOpen(kCprFriend, true);
                try { LikingOrig(change); }
                finally { sCprAsk = 0; }
            }
            public void LikingOrig(float change) { }
        }

        static readonly FieldInfo sCprPair = typeof(LongTermRelationship).GetField("mParent", kCprAll);
        static readonly FieldInfo sCprOwner = typeof(LookAtManager).GetField("mOwner", kCprAll);

        public class CprLookHook
        {
            public float PriorityHook(GameObject candidate, bool canLookBehind)
            {
                if (!(candidate is Sim)) return PriorityOrig(candidate, canLookBehind);
                Sim s = sCprOwner != null ? sCprOwner.GetValue(this) as Sim : null;
                if (s == null || !s.HasTrait(TraitNames.Shy)) return PriorityOrig(candidate, canLookBehind);
                CprOpen(kCprFriend, true);
                try { return PriorityOrig(candidate, canLookBehind); }
                finally { sCprAsk = 0; }
            }
            public float PriorityOrig(GameObject candidate, bool canLookBehind) { return 0f; }
        }

        public class CprDriveHook
        {
            public static ICollection<Lot> LotsHook(Sim actor)
            {
                CprOpen(kCprFriend, false);
                try { return LotsOrig(actor); }
                finally { sCprAsk = 0; }
            }
            public static ICollection<Lot> LotsOrig(Sim actor) { return null; }
        }

        public class CprSchoolHook
        {
            public void AfterHook()
            {
                CprOpen(kCprFriend, false);
                try { AfterOrig(); }
                finally { sCprAsk = 0; }
            }
            public void AfterOrig() { }
        }

        public class CprSingHook
        {
            public bool FriendHook(Sim sim)
            {
                CprOpen(kCprFriend, false);
                try { return FriendOrig(sim); }
                finally { sCprAsk = 0; }
            }
            public bool FriendOrig(Sim sim) { return false; }
        }

        public class CprClothesHook
        {
            // the last argument is EA's private enum ClothingReaction
            public static void ReactHook(Sim observer, Sim observee, int reaction)
            {
                CprOpen(kCprFriend, true);
                try { ReactOrig(observer, observee, reaction); }
                finally { sCprAsk = 0; }
            }
            public static void ReactOrig(Sim observer, Sim observee, int reaction) { }
        }

        // ---- betrayedchase --------------------------------------------------------------------------------------------------

        // The angry visits end with the couple, the way EA ends them when the moodlet runs out.
        static void CprLetGo(Sim victim, Sim ex)
        {
            if (victim == null || ex == null || victim.SocialComponent == null || victim.SocialComponent.ShortTermDesireToSocializeWith(ex) < SocialComponent.DesireToSocializeWithBetrayer) return;
            if (!CprTry("betrayedchase", kCprChase)) return;
            victim.SocialComponent.RemoveShortTermDesireToSocializeWith(ex);
            CprDone(victim.SocialComponent.ShortTermDesireToSocializeWith(ex) == 0f, kCprChase);
        }

        static Sim CprSim(IMiniSimDescription d) { SimDescription s = d as SimDescription; return s != null ? s.CreatedSim : null; }

        public class CprBreakHook
        {
            public void BreakHook(IMiniSimDescription betrayer, bool useInteraction)
            {
                BuffBetrayed.BuffInstanceBetrayed b = (BuffBetrayed.BuffInstanceBetrayed)(object)this;
                bool ran = b.mTimeoutCount < 0f;  // the moodlet ran out: EA takes the wish away itself after this
                BreakOrig(betrayer, useInteraction);
                try { if (!ran && betrayer != null && !b.IsBeingBetrayedBy(betrayer)) CprLetGo(CprSim(b.VictimDescription), CprSim(betrayer)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprChase + 2]++; }
            }
            public void BreakOrig(IMiniSimDescription betrayer, bool useInteraction) { }
        }

        static List<Sim> CprBetrayers(Sim s)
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

        static void CprForget(Sim s, List<Sim> l)
        {
            if (l != null && !s.BuffManager.HasElement(BuffNames.Betrayed)) foreach (Sim x in l) CprLetGo(s, x);
        }

        public class CprInstantHook
        {
            // An instant romance takes the moodlet away from both, and with it the list of who is meant.
            public void RomanceHook(Sim actor, Sim target)
            {
                List<Sim> a = null, b = null;
                try { a = CprBetrayers(actor); b = CprBetrayers(target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprChase + 2]++; }
                RomanceOrig(actor, target);
                try { CprForget(actor, a); CprForget(target, b); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprChase + 2]++; }
            }
            public void RomanceOrig(Sim actor, Sim target) { }
        }

        // ---- jealouswalls (off by default) ----------------------------------------------------------------------------------

        // Can he notice it? The same question EA asks for best friends (LongTermRelationship.FindAndRemoveBFF).
        internal static bool CprNotice(bool sameRoom, bool sees) { return sameRoom || sees; }

        static bool CprHidden(Sim observer, ReactionBroadcaster rb)
        {
            Sim who = rb != null ? rb.BroadcastingObject as Sim : null;
            if (observer == null || who == null || observer == who) return false;
            bool same = observer.RoomId == who.RoomId && observer.LotCurrent == who.LotCurrent;
            return !CprNotice(same, !same && observer.CanSeeObject(who)) && CprTry("jealouswalls", kCprWalls);
        }

        static bool CprOtherMod()
        {
            foreach (AssemblyName n in typeof(SocialComponent).Assembly.GetReferencedAssemblies()) if (n.Name == "simler90Extras") return true;
            return false;
        }

        public class CprTalkWallHook
        {
            public void SeeHook(Sim s, ReactionBroadcaster rb)
            {
                try { if (CprHidden(s, rb)) { PatchCounters()[kCprWalls + 1]++; return; } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprWalls + 2]++; }
                SeeOrig(s, rb);
            }
            public void SeeOrig(Sim s, ReactionBroadcaster rb) { }
        }

        public class CprActWallHook
        {
            public static void SeeHook(Sim s, ReactionBroadcaster rb, JealousyLevel level)
            {
                try { if (CprHidden(s, rb)) { PatchCounters()[kCprWalls + 1]++; return; } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprWalls + 2]++; }
                SeeOrig(s, rb, level);
            }
            public static void SeeOrig(Sim s, ReactionBroadcaster rb, JealousyLevel level) { }
        }
    }
}
