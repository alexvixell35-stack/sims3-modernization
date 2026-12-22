using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Guests of the household (docs/9501). Three switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   invitedletin   [82030-82032] a guest the player called over is let in when he arrives
    //   callmealgroup  [82033-82035] calling to a meal: family and guests stay on the menu while the cook is in a group, and nobody is called across town
    //   callboxguests  [82036-82038] a guest the player called over is buzzed in at the callbox of a high-rise
    public static partial class Fixes
    {
        const int kGstLetIn = 82030, kGstMeal = 82033, kGstBuzz = 82036;
        const BindingFlags kGstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GstDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GstTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GstDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GstHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sGstDone = typeof(IopWithCallbacks).GetField("mCallbackOnCompletion", kGstAll), sGstPlayLot = typeof(PlayDateManager).GetField("mPlayDateLot", kGstAll),
            sGstPlayers = typeof(PlayDateManager).GetField("mPlayDateVisitors", kGstAll), sGstCalled = typeof(ServingContainerGroup.CallToMeal.Definition).GetField("SelectedSims", kGstAll);
        static readonly Type sGstCallbox = typeof(Sims3.Gameplay.Controllers.SimPhoneCall).Assembly.GetType("Sims3.Gameplay.Objects.Electronics.CallboxPhoneCall");
        static readonly FieldInfo sGstVisitor = sGstCallbox == null ? null : sGstCallbox.GetField("mCaller", kGstAll);
        static readonly MethodInfo sGstBuzzM = sGstCallbox == null ? null : sGstCallbox.GetMethod("OnBuzzIn", kGstAll);
        delegate void GstVoidFn();
        static readonly MethodInfo sGstInviteM = typeof(SocialCallback).GetMethod("InviteInSingleTarget", kGstAll);
        static readonly Type sGstChess = typeof(Phone).GetNestedType("CallInviteOverChessOpponent", kGstAll), sGstSpar = typeof(Phone).GetNestedType("CallInviteOverSparTournamentChallenger", kGstAll),
            sGstSoccer = typeof(Phone).GetNestedType("CallInviteOverSoccerOpponent", kGstAll);
        public static Sim sGstTestHost;  // forced repro: this Sim stands for the member of the household who is at home

        static void ApplyGuestRules()
        {
            if (ShortcutOn("invitedletin") && GstHave("invitedletin", sGstDone, "IopWithCallbacks.mCallbackOnCompletion") && GstHave("invitedletin", sGstInviteM, "SocialCallback.InviteInSingleTarget")
                && GstHave("invitedletin", sGstChess, "Phone+CallInviteOverChessOpponent") && GstHave("invitedletin", sGstSpar, "Phone+CallInviteOverSparTournamentChallenger")
                && GstHave("invitedletin", sGstSoccer, "Phone+CallInviteOverSoccerOpponent") && GstHave("invitedletin", sGstPlayLot, "PlayDateManager.mPlayDateLot") && GstHave("invitedletin", sGstPlayers, "PlayDateManager.mPlayDateVisitors"))
            {
                Patch(typeof(VisitSituation.VisitorWantsToComeIn), "Init", new Type[] { typeof(VisitSituation) }, typeof(GstWaitHook), "InitHook", "InitOrig");
                Patch(sGstChess, "OnCallFinished", Type.EmptyTypes, typeof(GstChessHook), "CallHook", "CallOrig");
                Patch(sGstSpar, "OnCallFinished", Type.EmptyTypes, typeof(GstSparHook), "CallHook", "CallOrig");
                Patch(sGstSoccer, "OnCallFinished", Type.EmptyTypes, typeof(GstSoccerHook), "CallHook", "CallOrig");
                Patch(typeof(PlayDateManager), "StartPlayDate", Type.EmptyTypes, typeof(GstPlayHook), "PlayHook", "PlayOrig");
                Patch(typeof(BandInstrumentSituation.GetMemberToLot), "PushGoToLot", Type.EmptyTypes, typeof(GstBandHook), "BandHook", "BandOrig");
            }
            if (ShortcutOn("callboxguests") && GstHave("callboxguests", sGstDone, "IopWithCallbacks.mCallbackOnCompletion") && GstHave("callboxguests", sGstVisitor, "CallboxPhoneCall.mCaller") && GstHave("callboxguests", sGstBuzzM, "CallboxPhoneCall.OnBuzzIn"))
                Patch(sGstCallbox, "OnAnswered", Type.EmptyTypes, typeof(GstBuzzHook), "BuzzHook", "BuzzOrig");
            if (ShortcutOn("callmealgroup") && GstHave("callmealgroup", sGstCalled, "ServingContainerGroup+CallToMeal+Definition.SelectedSims"))
                Patch(typeof(ServingContainerGroup.CallToMeal.Definition), "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(ServingContainerGroup), typeof(List<InteractionObjectPair>) }, typeof(GstMealHook), "MealHook", "MealOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this guest let in? He still waits, he was called over, somebody is there to let him in, and they do not dislike him (EA's
        // threshold for letting somebody in). The one who called has to be at home, as in EA's own greeting.
        internal static bool GstLetIn(bool waits, bool invited, bool host, float liking, float least) { return waits && invited && host && liking >= least; }

        // ---- invitedletin ------------------------------------------------------------------------------------------------

        // Who phoned for the trip this guest is on? The call puts its own callback on the trip.
        static Sim GstCaller(Sim guest)
        {
            if (guest.InteractionQueue == null) return null;
            foreach (InteractionInstance i in guest.InteractionQueue.InteractionList)
            {
                IopWithCallbacks p = i is VisitLot || i is GoToLot ? i.InteractionObjectPair as IopWithCallbacks : null;
                Callback c = p != null ? (Callback)sGstDone.GetValue(p) : null;
                InteractionInstance call = c != null ? c.Target as InteractionInstance : null;
                if (call != null && call.Target is Phone && call.InstanceActor != null) return call.InstanceActor;
            }
            return null;
        }

        static float GstLiking(Sim a, Sim b)
        {
            Relationship r = Relationship.Get(a, b, false);
            return r != null ? r.LTR.Liking : 0f;
        }

        // The member of the household who opens: the one who called, else the friendliest who is awake at home.
        static Sim GstHost(Lot lot, Sim guest, Sim caller)
        {
            if (sGstTestHost != null) return sGstTestHost;
            if (caller != null) return caller.IsAtHome && caller.LotHome == lot ? caller : null;
            Sim best = null;
            foreach (Sim s in lot.Household.Sims)
                if (s != null && s.IsSelectable && s.LotCurrent == lot && s.SimDescription.ChildOrAbove && !s.IsSleeping && (best == null || GstLiking(s, guest) > GstLiking(best, guest))) best = s;
            return best;
        }

        // Asked a minute after he rang: by then EA has greeted him itself when his call made a group.
        static void GstOpen(VisitSituation visit, Situation state, Sim caller)
        {
            try
            {
                Sim g = visit.Guest;
                Lot lot = visit.Lot;
                bool waits = g != null && !g.HasBeenDestroyed && !visit.SituationExited && visit.Child == state && lot != null && lot.Household != null && g.LotCurrent == lot && !g.IsGreetedOnLot(lot);
                if (!waits) return;
                Sim host = GstHost(lot, g, caller);
                if (!GstLetIn(true, true, host != null, host != null ? GstLiking(host, g) : 0f, VisitSituation.kLTRThresholdForInviteIn) || !GstTry("invitedletin", kGstLetIn)) return;
                // what "Invite In" of the player does: greeted, and he comes in to the host when he can. A locked door stays locked.
                ((GstInviteFn)Delegate.CreateDelegate(typeof(GstInviteFn), sGstInviteM))(host, g, null, null, null);  // bind-ok: static
                GstDone(g.IsGreetedOnLot(lot), kGstLetIn);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstLetIn + 2]++; }
        }

        delegate void GstInviteFn(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);

        static void GstArrived(VisitSituation visit, Situation state)
        {
            try
            {
                Sim g = visit.Guest;
                Lot lot = visit.Lot;
                if (visit.Child != state || g == null || g.IsSelectable || g.InteractionQueue == null || lot == null || lot.Household == null || !lot.Household.IsActive && sGstTestHost == null) return;
                if (lot.FindCallbox() != null || g.IsPerformingAService || ForeignVisitorsSituation.TryGetForeignVisitorsSituation(g) != null || DaycareSituation.GetDaycareSituationForSim(g) != null) return;  // the player buzzes them in; EA greets these
                Sim caller = GstCaller(g);
                if (caller != null && !caller.IsSelectable) return;
                if (caller == null && !g.SocialComponent.IsInvitedOver(lot)) return;
                // EA counts his hours of patience at the door from the call; they begin when he is here
                if (caller != null && ShortcutOn("invitedletin")) g.SocialComponent.SetInvitedOver(lot);
                g.AddAlarm(1f, TimeUnit.Minutes, delegate { GstOpen(visit, state, caller); }, "ts3fixes: invited guest at the door", AlarmType.NeverPersisted);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstLetIn + 2]++; }
        }

        public class GstWaitHook
        {
            public void InitHook(VisitSituation parent)
            {
                InitOrig(parent);
                GstArrived(parent, (Situation)(object)this);
            }
            public void InitOrig(VisitSituation parent) { }
        }

        // These calls send the guest without the note that he was invited.
        static void GstNote(Sim guest)
        {
            try
            {
                if (guest == null || guest.HasBeenDestroyed || guest.InteractionQueue == null || !ShortcutOn("invitedletin")) return;
                foreach (InteractionInstance i in guest.InteractionQueue.InteractionList)
                {
                    Lot lot = i is VisitLot && !i.Autonomous ? i.Target as Lot : null;
                    if (lot != null && lot.Household != null && lot.Household.IsActive) guest.SocialComponent.SetInvitedOver(lot);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstLetIn + 2]++; }
        }

        static SkillManager GstSkills(object call) { Sim s = ((InteractionInstance)call).InstanceActor; return s != null ? s.SkillManager : null; }

        static void GstNoteDesc(SimDescription d) { if (d != null) GstNote(d.CreatedSim); }

        public class GstChessHook
        {
            public void CallHook()
            {
                CallOrig();
                SkillManager m = GstSkills(this);
                LogicSkill k = m != null ? m.GetSkill<LogicSkill>(SkillNames.Logic) : null;
                if (k != null) GstNoteDesc(k.ChessRankingNextChallenger);
            }
            public void CallOrig() { }
        }

        public class GstSparHook
        {
            public void CallHook()
            {
                CallOrig();
                SkillManager m = GstSkills(this);
                MartialArts k = m != null ? m.GetSkill<MartialArts>(SkillNames.MartialArts) : null;
                if (k != null) GstNoteDesc(k.TournamentChallenger);
            }
            public void CallOrig() { }
        }

        public class GstSoccerHook
        {
            public void CallHook()
            {
                CallOrig();
                SkillManager m = GstSkills(this);
                Athletic k = m != null ? m.GetSkill<Athletic>(SkillNames.Athletic) : null;
                if (k != null) GstNoteDesc(k.GetSoccerOpponent());
            }
            public void CallOrig() { }
        }

        public class GstPlayHook
        {
            public static void PlayHook()
            {
                List<Sim> all = (List<Sim>)sGstPlayers.GetValue(null);
                Lot lot = (Lot)sGstPlayLot.GetValue(null);
                PlayOrig();  // empties both
                if (all != null && lot != null) foreach (Sim s in all) GstNote(s);
            }
            public static void PlayOrig() { }
        }

        // "Call band to location", "Get band here" and the invitation to a jam send the member by a situation of their own.
        public class GstBandHook
        {
            public void BandHook()
            {
                BandOrig();
                try
                {
                    BandInstrumentSituation b = ((BandInstrumentSituation.GetMemberToLot)(object)this).Parent;
                    Sim g = b != null && b.Invitee != null ? b.Invitee.CreatedSim : null;
                    if (g == null || b.Inviter == null || !b.Inviter.IsSelectable || g.InteractionQueue == null || !ShortcutOn("invitedletin")) return;
                    foreach (InteractionInstance i in g.InteractionQueue.InteractionList)
                        if (i is VisitLot && i.Target == b.Lot && b.Lot.Household != null && b.Lot.Household.IsActive) g.SocialComponent.SetInvitedOver(b.Lot);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGstLetIn + 2]++; }
            }
            public void BandOrig() { }
        }

        // ---- callboxguests -----------------------------------------------------------------------------------------------

        // The visitor pressed the callbox and somebody at home answers. Same conditions as invitedletin; "come on up" is EA's own step.
        static bool GstBuzz(Sims3.Gameplay.Controllers.SimPhoneCall call)
        {
            Sim home = call.TargetSim;
            SimDescription d = sGstVisitor.GetValue(call) as SimDescription;
            Sim g = d != null ? d.CreatedSim : null;
            Lot lot = home != null ? home.LotHome : null;
            if (g == null || g.HasBeenDestroyed || lot == null || !home.IsSelectable || g.IsGreetedOnLot(lot)) return false;
            Sim caller = GstCaller(g);
            bool invited = caller != null ? caller.IsSelectable : g.SocialComponent.IsInvitedOver(lot);
            Sim host = invited ? GstHost(lot, g, caller) : null;
            if (!GstLetIn(true, invited, host != null, host != null ? GstLiking(host, g) : 0f, VisitSituation.kLTRThresholdForInviteIn) || !GstTry("callboxguests", kGstBuzz)) return false;
            ((GstVoidFn)Bind(typeof(GstVoidFn), call, sGstBuzzM))();
            GstDone(g.IsGreetedOnLot(lot), kGstBuzz);
            return true;
        }

        public class GstBuzzHook
        {
            public void BuzzHook()
            {
                bool done = false;
                try { done = GstBuzz((Sims3.Gameplay.Controllers.SimPhoneCall)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGstBuzz + 2]++; }
                if (!done) BuzzOrig();
            }
            public void BuzzOrig() { }
        }

        // ---- callmealgroup -----------------------------------------------------------------------------------------------

        static string GstMealText(string key) { return Localization.LocalizeString("Gameplay/Objects/CookingObjects/ServingContainerGroup/CallToMeal:" + key); }

        static void GstOffer(List<InteractionObjectPair> results, ServingContainerGroup food, List<Sim> who, string key)
        {
            results.Add(new InteractionObjectPair(new ServingContainerGroup.CallToMeal.Definition(who, GstMealText(key), new string[] { GstMealText("CallToMeal") }), food));
        }

        static bool GstSame(List<Sim> a, List<Sim> b)
        {
            if (a.Count != b.Count) return false;
            foreach (Sim s in a) if (!b.Contains(s)) return false;
            return true;
        }

        public class GstMealHook
        {
            public void MealHook(InteractionObjectPair iop, Sim actor, ServingContainerGroup target, List<InteractionObjectPair> results)
            {
                int before = results != null ? results.Count : 0;
                MealOrig(iop, actor, target, results);
                try
                {
                    if (results == null || results.Count != before + 1 || actor == null || target == null || target.LotCurrent == null || actor.GetSituationOfType<GroupingSituation>() == null) return;
                    ServingContainerGroup.CallToMeal.Definition d = results[before].InteractionDefinition as ServingContainerGroup.CallToMeal.Definition;
                    List<Sim> group = d != null ? (List<Sim>)sGstCalled.GetValue(d) : null;
                    if (group == null) return;
                    Lot lot = target.LotCurrent;
                    // EA's own three lists for a cook who is in no group
                    List<Sim> here = new List<Sim>(), family = new List<Sim>(), guests = new List<Sim>(), all = new List<Sim>();
                    foreach (Sim s in group) if (s != null && s.LotCurrent == lot) here.Add(s);
                    foreach (Sim s in lot.GetSims())
                    {
                        if (s == actor || s.SimDescription.IsGhost && !s.SimDescription.IsPlayableGhost || !OccultImaginaryFriend.CanSimSocializeWithSim(actor, s)) continue;
                        if (s.Household == actor.Household) family.Add(s);
                        else if (s.Household != null && lot.IsResidentialLot && s.IsGreetedOnLot(lot) && s.Service == null) guests.Add(s);
                        else continue;
                        all.Add(s);
                    }
                    bool more = false;
                    foreach (Sim s in all) if (!here.Contains(s)) more = true;
                    if (here.Count == group.Count && !more || !GstTry("callmealgroup", kGstMeal)) return;
                    if (here.Count == 0) results.RemoveAt(before);
                    else { group.Clear(); group.AddRange(here); }
                    if (more)
                    {
                        if (family.Count > 0 && !GstSame(family, here)) GstOffer(results, target, family, "Family");
                        if (guests.Count > 0 && lot == actor.LotHome && !GstSame(guests, here)) GstOffer(results, target, guests, "Guests");
                        if (guests.Count > 0 && (family.Count > 0 || lot != actor.LotHome)) GstOffer(results, target, all, "Everyone");
                    }
                    GstDone(!more || results.Count > before + (here.Count == 0 ? 0 : 1), kGstMeal);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGstMeal + 2]++; }
            }
            public void MealOrig(InteractionObjectPair iop, Sim actor, ServingContainerGroup target, List<InteractionObjectPair> results) { }
        }
    }
}
