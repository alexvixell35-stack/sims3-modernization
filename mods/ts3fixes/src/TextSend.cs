using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.UI.CAS;
using Sims3.SimIFace.Enums;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.ShelvesStorage;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Three texts, the open dresser drawer and the hopscotch court (docs/12275). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   admirertext     [115883-115885] a secret admirer's text shows EA's secret admirer picture and does not name the sender
    //   woohootysent    [115886-115888] a WooHooty text counts as a sent text
    //   woohootyout     [115889-115891] the guest of a WooHooty text arrives while the texter is out: his orders stay
    //   drawerfootprint [115892-115894] the footprint of an open drawer goes off when the order ends without closing it
    //   hopscotchfootprint [115895-115897] the footprint of a hopscotch court goes off when a turn ends before the jump
    public static partial class Fixes
    {
        const int kTxsdAdmirer = 115883, kTxsdSent = 115886, kTxsdOut = 115889, kTxsdDrawer = 115892, kTxsdCourt = 115895;
        const string kTxsdCourtPrint = "rugHopscotch_ftp_pathingShape";
        const BindingFlags kTxsdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sTxsdOther = typeof(Phone.ViewText).GetField("mOtherIcon", kTxsdAll);
        static readonly Type sTxsdUniform = typeof(Dresser).GetNestedType("PutOnUniform", kTxsdAll), sTxsdRobes = typeof(Dresser).GetNestedType("PutOnGraduationRobes", kTxsdAll), sTxsdSpecial = typeof(Dresser).GetNestedType("WearSpecialUniform", kTxsdAll);
        static readonly Type sTxsdTurn = typeof(HopscotchCourt).GetNestedType("TakeTurn", kTxsdAll);
        static readonly uint[] kTxsdOpen =
        {
            ResourceUtils.HashString32("dresser1x1_ftp_pathing_drwrOpenShape"), ResourceUtils.HashString32("dresser2x1_ftp_pathing_drwrOpenShape"),
            ResourceUtils.HashString32("dresserWardrobe_ftp_pathingToggleShape")
        };

        static void ApplyTextSend()
        {
            if (ShortcutOn("admirertext"))
            {
                if (sTxsdOther == null) AppliedLog().Add("admirertext: not found: Phone+ViewText.mOtherIcon");
                else
                {
                    Patch(typeof(Phone.ViewText), "Init", new Type[] { typeof(IMiniSimDescription), typeof(PhoneTextingAnimStates), typeof(string), typeof(string), typeof(string), typeof(Sims3.Gameplay.ActorSystems.BuffNames) }, typeof(TxsdInitHook), "InitHook", "InitOrig");
                    Patch(typeof(Phone.ViewText), "GetInteractionName", Type.EmptyTypes, typeof(TxsdNameHook), "NameHook", "NameOrig");
                }
            }
            if (ShortcutOn("woohootysent")) Patch(typeof(Phone.SendWooHootyText), "OnCallFinished", Type.EmptyTypes, typeof(TxsdSentHook), "FinishedHook", "FinishedOrig");
            // after ApplyPhoneLogic: "the body before" is woohootywait's
            if (ShortcutOn("woohootyout")) Patch(typeof(Phone.SendWooHootyText), "GoToLotSuccess", new Type[] { typeof(Sim), typeof(float) }, typeof(TxsdOutHook), "ArriveHook", "ArriveOrig");
            if (ShortcutOn("drawerfootprint"))
            {
                Patch(typeof(Dresser.CreateAnOutfit), "Cleanup", Type.EmptyTypes, typeof(TxsdPlanHook), "CleanHook", "CleanOrig");
                Patch(typeof(Dresser.ChangeClothes), "Cleanup", Type.EmptyTypes, typeof(TxsdClothesHook), "CleanHook", "CleanOrig");
                if (sTxsdUniform != null) Patch(sTxsdUniform, "Cleanup", Type.EmptyTypes, typeof(TxsdUniformHook), "CleanHook", "CleanOrig");
                if (sTxsdRobes != null) Patch(sTxsdRobes, "Cleanup", Type.EmptyTypes, typeof(TxsdRobesHook), "CleanHook", "CleanOrig");
                if (sTxsdSpecial != null) Patch(sTxsdSpecial, "Cleanup", Type.EmptyTypes, typeof(TxsdSpecialHook), "CleanHook", "CleanOrig");
                if (sTxsdUniform == null || sTxsdRobes == null || sTxsdSpecial == null) AppliedLog().Add("drawerfootprint: not found: Dresser+PutOnUniform, PutOnGraduationRobes or WearSpecialUniform");
            }
            if (ShortcutOn("hopscotchfootprint"))
            {
                if (sTxsdTurn != null) Patch(sTxsdTurn, "Cleanup", Type.EmptyTypes, typeof(TxsdTurnHook), "TurnHook", "TurnOrig");
                else AppliedLog().Add("hopscotchfootprint: not found: HopscotchCourt+TakeTurn");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the picture that was asked for lost on the way?
        internal static bool TxsdLost(string asked) { return asked != null; }

        // Is the texter somewhere else than the lot the guest has come to? Without a lot of his own (travelling) he is.
        internal static bool TxsdIsOut(bool onSomeLot, bool onGuestsLot) { return !onSomeLot || !onGuestsLot; }

        // Does the footprint go off? This order got as far as using the object, the footprint is on, and nobody else needs it.
        internal static bool TxsdShuts(bool used, bool on, bool othersThere) { return used && on && !othersThere; }

        // ---- admirertext: EA's short Init takes the second picture and passes null on ------------------------------------

        public class TxsdInitHook
        {
            public void InitHook(IMiniSimDescription simDesc, PhoneTextingAnimStates animState, string balloonIcon, string otherIcon, string tnsText, Sims3.Gameplay.ActorSystems.BuffNames buff)
            {
                InitOrig(simDesc, animState, balloonIcon, otherIcon, tnsText, buff);
                if (!TxsdLost(otherIcon)) return;
                try
                {
                    if (!ShortcutOn("admirertext")) { PatchCounters()[kTxsdAdmirer]++; return; }
                    Phone.ViewText me = (Phone.ViewText)(object)this;
                    me.Init(simDesc, animState, balloonIcon, otherIcon, tnsText, buff, null);
                    PatchCounters()[(string)sTxsdOther.GetValue(me) == otherIcon ? kTxsdAdmirer + 1 : kTxsdAdmirer + 2]++;
                }
                catch (Exception) { PatchCounters()[kTxsdAdmirer + 2]++; }
            }
            public void InitOrig(IMiniSimDescription simDesc, PhoneTextingAnimStates animState, string balloonIcon, string otherIcon, string tnsText, Sims3.Gameplay.ActorSystems.BuffNames buff) { }
        }

        // The queue entry of a text with a second picture: EA's own name without a sender ("Receive Text").
        public class TxsdNameHook
        {
            public string NameHook()
            {
                try
                {
                    if (ShortcutOn("admirertext") && sTxsdOther.GetValue((object)this) != null) return Phone.TextingBase.LocalizeTextingString("ReceiveText");
                }
                catch (Exception) { PatchCounters()[kTxsdAdmirer + 2]++; }
                return NameOrig();
            }
            public string NameOrig() { return null; }
        }

        // ---- woohootysent: the only text whose OnCallFinished does not run the base method with the event -----------------

        public class TxsdSentHook
        {
            public void FinishedHook()
            {
                FinishedOrig();
                try
                {
                    Phone.SendWooHootyText me = (Phone.SendWooHootyText)(object)this;
                    if (me.mOtherSimDesc == null || me.Actor == null) return;
                    if (!ShortcutOn("woohootysent")) { PatchCounters()[kTxsdSent]++; return; }
                    EventTracker.SendEvent(new MiniSimDescriptionTargetEvent(EventTypeId.kSentText, me.Actor, me.mOtherSimDesc));
                    PatchCounters()[kTxsdSent + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTxsdSent + 2]++; }
            }
            public void FinishedOrig() { }
        }

        // ---- woohootyout: EA asks only for the relationship, then wipes the texter's queue wherever he is -----------------

        // The lot the guest was sent to. Not the texter's home of today: he can have moved, or have lost his home, since he sent the text.
        static Lot TxsdGoal(Sim texter, Sim guest)
        {
            Lot l = guest.LotCurrent;
            return l != null && !l.IsWorldLot ? l : texter.LotHome;
        }

        public class TxsdOutHook
        {
            public void ArriveHook(Sim sim, float f)
            {
                bool skip = false;
                try
                {
                    Phone.SendWooHootyText me = (Phone.SendWooHootyText)(object)this;
                    Sim actor = me.Actor;
                    if (actor != null && !actor.HasBeenDestroyed && sim != null && TxsdIsOut(actor.LotCurrent != null, actor.LotCurrent == TxsdGoal(actor, sim)))
                    {
                        if (!ShortcutOn("woohootyout")) PatchCounters()[kTxsdOut]++;
                        else
                        {
                            skip = true;
                            PatchCounters()[kTxsdOut + 1]++;
                            // EA's text for a WooHooty text that came to nothing, as a notification: a dialog would stop the game at some later moment
                            actor.ShowTNSIfSelectable(Phone.TextingBase.LocalizeTextingString("WooHootyFailed", actor), StyledNotification.NotificationStyle.kSimTalking, sim.ObjectId);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTxsdOut + 2]++; }
                if (!skip) ArriveOrig(sim, f);
            }
            public void ArriveOrig(Sim sim, float f) { }
        }

        // ---- drawerfootprint: only CloseDrawerAndExit turns it off; a cancelled wait and a reset do not get there ----------

        internal static bool TxsdDrawerOpen(Dresser d)
        {
            foreach (uint h in kTxsdOpen) if (d.IsFootprintEnabled(h)) return true;
            return false;
        }

        // The order of a Sim at the dresser has ended: a drawer footprint that is still on is his.
        static void TxsdShut(object order, bool on)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)order;
                Dresser d = i.Target as Dresser;
                if (d == null || d.HasBeenDestroyed) return;
                bool others = false;
                foreach (Sim s in d.ActorsUsingMe) if (s != i.InstanceActor && (d.PetSurfaceComponent == null || d.PetSurfaceComponent.GetPartSimIsIn(s) == null)) others = true;
                // StandardEntryCalled: a second order cancelled in the queue must not touch the drawer the first one has open
                if (!TxsdShuts(i.StandardEntryCalled, TxsdDrawerOpen(d), others)) return;
                if (!on) { PatchCounters()[kTxsdDrawer]++; return; }
                d.UpdateFootprint(false, i.InstanceActor);
                PatchCounters()[TxsdDrawerOpen(d) ? kTxsdDrawer + 2 : kTxsdDrawer + 1]++;
            }
            catch (Exception) { PatchCounters()[kTxsdDrawer + 2]++; }
        }

        public class TxsdPlanHook
        {
            public void CleanHook() { CleanOrig(); TxsdShut(this, ShortcutOn("drawerfootprint")); }
            public void CleanOrig() { }
        }

        public class TxsdClothesHook
        {
            public void CleanHook() { CleanOrig(); TxsdShut(this, ShortcutOn("drawerfootprint")); }
            public void CleanOrig() { }
        }

        public class TxsdUniformHook
        {
            public void CleanHook() { CleanOrig(); TxsdShut(this, ShortcutOn("drawerfootprint")); }
            public void CleanOrig() { }
        }

        public class TxsdRobesHook
        {
            public void CleanHook() { CleanOrig(); TxsdShut(this, ShortcutOn("drawerfootprint")); }
            public void CleanOrig() { }
        }

        public class TxsdSpecialHook
        {
            public void CleanHook() { CleanOrig(); TxsdShut(this, ShortcutOn("drawerfootprint")); }
            public void CleanOrig() { }
        }

        // ---- hopscotchfootprint: RouteToStart leaves it on for the jump; a turn that ends before the jump does not turn it off -----

        public class TxsdTurnHook
        {
            public void TurnHook()
            {
                TurnOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    HopscotchCourt h = i.Target as HopscotchCourt;
                    if (h == null || h.HasBeenDestroyed) return;
                    bool others = false;  // the waiting players use the court too: only one who has his turn counts
                    List<Sim> users = h.ActorsUsingMe;  // index loop: a hook may not hold an enumerator across a game call
                    for (int k = 0; k < users.Count; k++)
                    {
                        Sim s = users[k];
                        if (s != i.InstanceActor && s.CurrentInteraction != null && s.CurrentInteraction.GetType() == sTxsdTurn) others = true;
                    }
                    uint print = ResourceUtils.HashString32(kTxsdCourtPrint);
                    if (!TxsdShuts(i.StandardEntryCalled, h.IsFootprintEnabled(print), others)) return;
                    if (!ShortcutOn("hopscotchfootprint")) { PatchCounters()[kTxsdCourt]++; return; }
                    h.DisableFootprint(print);
                    PatchCounters()[h.IsFootprintEnabled(print) ? kTxsdCourt + 2 : kTxsdCourt + 1]++;
                }
                catch (Exception) { PatchCounters()[kTxsdCourt + 2]++; }
            }
            public void TurnOrig() { }
        }
    }
}
