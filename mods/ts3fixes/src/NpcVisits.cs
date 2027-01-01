using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // invitecomeover, partyanimalguest: a visit that was promised and does not happen. Tunings kInviteComeOver, kPartyAnimalGuest,
    // both ON by default; docs/12380.
    //
    // invitecomeover: a friend calls and asks to hang out. If he has a home the button reads "I'll Come Over", but
    // RandomInvitationCall.OnAnswered acts only for a caller without a home [verified, decompiled]. It sends him to the player, but
    // only if he has a body in town; FindCallParticipants wants a caller with a body to be at home, so the homeless ones it picks have
    // none, and nobody came. Such a caller now gets a body and EA's VisitLot for the player's home (NvsHeComes).
    // The Sim who answered now gets EA's own VisitLot for the caller's home, as an order of the player that he can cancel, at the end
    // of his queue. simler90's core queues the same visit in the same method [verified, its body read]: a visit that is already there
    // is left alone and none is added. EA picks only callers who are at home. If EA's test says no to the visit (too late, nobody
    // home), EA's own text for that is shown.
    //
    // partyanimalguest: CallThrowParty.WillSimComeToParty asks for the Party Animal trait of the host only. The trait's text says that
    // Party Animals never pass on a friendly get together. A guest with the trait now comes, unless he dislikes the family (EA's
    // relationship and its shipped liking). EA's own answer is asked first, so its draw of luck stays as it is.
    //
    // Both hooks wrap whatever body is installed. Counters: [119921] invitecomeover would (switch off), [119922] visits queued,
    // [119923] errors, [119924] the visit was already there, [119925] EA's test said no; [119931] partyanimalguest would,
    // [119932] guests who come after all, [119933] errors.
    public static partial class Fixes
    {
        const int kNvsOverWould = 119921, kNvsOverDone = 119922, kNvsOverErrors = 119923, kNvsOverThere = 119924, kNvsOverNo = 119925;
        const int kNvsPartyWould = 119931, kNvsPartyDone = 119932, kNvsPartyErrors = 119933;
        static int sNvsSwaps;

        static void ApplyNpcVisits()  // after ApplyPhoneLogic: invitecallreply's hook on the same method stays inside
        {
            if (sPiAccepted != null && sPiCaller != null
                && Patch(sPiType, "OnAnswered", Type.EmptyTypes, typeof(NvsOverHook), "OverHook", "OverOrig")) sNvsSwaps++;
            if (Patch(typeof(Phone.CallThrowParty), "WillSimComeToParty", new Type[] { typeof(SimDescription), typeof(Sim), typeof(float), typeof(bool) },
                typeof(NvsPartyHook), "ComeHook", "ComeOrig")) sNvsSwaps++;
        }

        static void NvsFail(string name, int at, Exception e)
        {
            if (PatchCounters()[at]++ < 5) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message);
        }

        // ---- invitecomeover ----------------------------------------------------------------------------------------------

        static bool NvsVisitQueued(Sim s, Lot home)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i is VisitLot && i.Target == home) return true;
            return false;
        }

        // EA's reason why this Sim cannot visit now, or null.
        static string NvsWhyNot(Sim s, Lot home)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(VisitLot.Singleton, home), s,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback why = null;
            VisitLot.Singleton.Test(ref p, ref why);
            return why == null ? null : why();
        }

        static void NvsComeOver(PhoneCall call)
        {
            if (!(bool)sPiAccepted.GetValue(call)) return;
            SimDescription caller = sPiCaller.GetValue(call) as SimDescription;
            Sim me = call.TargetSim;
            Lot home = caller == null || caller.Household == null ? null : caller.Household.LotHome;
            if (home == null || home == LotManager.GetWorldLot()) { NvsHeComes(caller, me); return; }
            if (me == null || me.HasBeenDestroyed || me.InteractionQueue == null || me.LotHome == home) return;
            if (NvsVisitQueued(me, home)) { PatchCounters()[kNvsOverThere]++; return; }
            if (!ShortcutOn("invitecomeover")) { PatchCounters()[kNvsOverWould]++; return; }
            if (me.InteractionQueue.Add(VisitLot.Singleton.CreateInstance(home, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true)))
            {
                PatchCounters()[kNvsOverDone]++;
                return;
            }
            PatchCounters()[kNvsOverNo]++;
            string why = NvsWhyNot(me, home);
            if (!string.IsNullOrEmpty(why)) me.ShowTNSIfSelectable(why, StyledNotification.NotificationStyle.kGameMessagePositive);
        }

        // A caller without a home: EA sends him to the player, but only if he has a body in town, and the call picks only homeless callers
        // without one. He gets it the way EA's own invitation call gives it (Phone.CallInviteOver.GetSimToLot), and the same visit.
        static void NvsHeComes(SimDescription caller, Sim me)
        {
            Lot to = me == null || me.HasBeenDestroyed ? null : me.LotHome;
            if (to == null || caller == null || caller.Household == null || !caller.IsValidDescription || caller.CreatedSim != null) return;  // with a body: EA has sent him
            if (!ShortcutOn("invitecomeover")) { PatchCounters()[kNvsOverWould]++; return; }
            Sim he = caller.Instantiate(to);
            // EA's set-up of a SimBot's body can wait a moment (Motives.UpdateMotives)
            if (he == null || he.HasBeenDestroyed || he.InteractionQueue == null) { PatchCounters()[kNvsOverErrors]++; return; }
            he.SocialComponent.SetInvitedOver(to);
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            if (he.InteractionQueue.Add(to.IsBaseCampLotType ? GoToLot.Singleton.CreateInstance(to, he, p, false, true) : VisitLot.Singleton.CreateInstance(to, he, p, false, true)))
            {
                PatchCounters()[kNvsOverDone]++;
                return;
            }
            PatchCounters()[kNvsOverNo]++;
            string why = NvsWhyNot(he, to);
            Sim.MakeSimGoHome(he, false);  // he does not stay in front of the house
            if (!string.IsNullOrEmpty(why) && !me.HasBeenDestroyed) me.ShowTNSIfSelectable(why, StyledNotification.NotificationStyle.kGameMessagePositive);
        }

        public class NvsOverHook
        {
            public void OverHook()
            {
                OverOrig();
                try { NvsComeOver((PhoneCall)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { NvsFail("invitecomeover", kNvsOverErrors, e); }
            }
            public void OverOrig() { }
        }

        // ---- partyanimalguest --------------------------------------------------------------------------------------------

        // Pure: is this somebody a Party Animal comes to? Everybody but an enemy and somebody he dislikes, by EA's shipped limit.
        internal static bool NvsFriendly(bool enemy, bool disliked, float liking, float dislikedAt) { return !enemy && !disliked && liking > dislikedAt; }

        static bool NvsComes(SimDescription guest, Sim host)
        {
            if (guest == null || host == null || guest.TraitManager == null || !guest.TraitManager.HasElement(TraitNames.PartyAnimal)) return false;
            Relationship r = HostedSituation.GetRelationshipToHostedSituation(host.SimDescription, guest);  // EA's: whom of the family he likes best
            LTRData d = LTRData.Get(LongTermRelationshipTypes.Disliked);
            return r != null && d != null && NvsFriendly(r.AreEnemies(), r.LTR.CurrentLTR == LongTermRelationshipTypes.Disliked, r.LTR.Liking, d.Liking);
        }

        public class NvsPartyHook
        {
            public bool ComeHook(SimDescription guest, Sim host, float fMaxLTR, bool bHostIsLegendary)
            {
                bool comes = ComeOrig(guest, host, fMaxLTR, bHostIsLegendary);
                if (comes) return true;
                try
                {
                    if (!NvsComes(guest, host)) return false;
                    if (!ShortcutOn("partyanimalguest")) { PatchCounters()[kNvsPartyWould]++; return false; }
                    PatchCounters()[kNvsPartyDone]++;
                    return true;
                }
                catch (Exception e) { NvsFail("partyanimalguest", kNvsPartyErrors, e); return false; }
            }
            public bool ComeOrig(SimDescription guest, Sim host, float fMaxLTR, bool bHostIsLegendary) { return false; }
        }
    }
}
