using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using HudModel = Sims3.Gameplay.UI.HudModel;

namespace Ts3Fixes
{
    // Dates and "Meet at" by phone, a guest whose chat outside is broken off, and a jam the player cancelled (docs/12279). All ON by
    // default. No tuning value changes, no text of our own. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   datenoword       [116003-116005] a date by phone that cannot begin says why, with EA's own texts
    //   datetripcancel   [116006-116008] a trip to a date or "Meet at" (and the chat there) that the player cancelled is not started again
    //   datemovingon     [116009-116011] no "I'm thinking of leaving soon" when both are in the same group and go on together
    //   hostoutsidestuck [116012-116014] a guest whose chat outside is broken off goes on to EA's next step: asked in, or he leaves
    //   jamcancelstay    [116015-116017] a jam a played band member was called to and the player cancelled is not started again
    //   chat outside     [116018-116021] how it ended, counted with hostoutsidestuck on or off: well / no way there / by the player / otherwise
    public static partial class Fixes
    {
        const int kDtbWord = 116003, kDtbTrip = 116006, kDtbMove = 116009, kDtbHost = 116012, kDtbJam = 116015, kDtbEnds = 116018;
        const BindingFlags kDtbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kDtbTexts = "Gameplay/Situations/InviteToLotSituation:";
        const int kDtbNoMore = 1000;  // set as EA's count of failed tries: above every limit, so EA's body takes its own way out

        delegate GroupingSituation.SoftRejectReasons DtbReasonFn(Sim actor, Sim target);

        static readonly FieldInfo sDtbTripFails = typeof(InviteToLotSituation.BothGoToLot).GetField("mNumFails", kDtbAll);
        static readonly FieldInfo sDtbChatFails = typeof(InviteToLotSituation.MeetUp).GetField("mNumFails", kDtbAll);
        static readonly FieldInfo sDtbJamFails = typeof(BandInstrumentSituation.JoinJammingSession).GetField("mNumFails", kDtbAll);
        static readonly MethodInfo sDtbReason = typeof(GroupingSituation).GetMethod("GetSoftRejectReasons", kDtbAll, null, new Type[] { typeof(Sim), typeof(Sim) }, null);

        static bool DtbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static bool DtbHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyPhoneDates()
        {
            Type[] step = { typeof(Sim), typeof(float) };
            bool word = ShortcutOn("datenoword") && DtbHave("datenoword", sDtbReason, "GroupingSituation.GetSoftRejectReasons");
            bool stop = ShortcutOn("datetripcancel") && DtbHave("datetripcancel", sDtbTripFails, "BothGoToLot.mNumFails") && DtbHave("datetripcancel", sDtbChatFails, "MeetUp.mNumFails");
            if (word)
            {
                Patch(typeof(InviteToLotSituation.HangingOut), "Init", new Type[] { typeof(InviteToLotSituation) }, typeof(DtbBeginHook), "InitHook", "InitOrig");
                Patch(typeof(InviteToLotSituation), "Pulse", Type.EmptyTypes, typeof(DtbPulseHook), "PulseHook", "PulseOrig");
                Patch(typeof(InviteToLotSituation.BothGoToLot), "TimeOut", Type.EmptyTypes, typeof(DtbLateHook), "LateHook", "LateOrig");
            }
            if (word || stop) Patch(typeof(InviteToLotSituation.BothGoToLot), "OnRouteToLotFailed", step, typeof(DtbTripHook), "TripHook", "TripOrig");
            if (stop) Patch(typeof(InviteToLotSituation.MeetUp), "OnSocialFailed", step, typeof(DtbChatHook), "ChatHook", "ChatOrig");
            if (ShortcutOn("datemovingon"))
                Patch(typeof(InviteToLotSituation), "ShowMessageActorLeft", new Type[] { typeof(Sim), typeof(Sim) }, typeof(DtbLeftHook), "LeftHook", "LeftOrig");
            if (ShortcutOn("hostoutsidestuck"))
            {
                Patch(typeof(VisitSituation.HostOutside), "FailedToInteractWithHost", step, typeof(DtbHostHook), "HostHook", "HostOrig");
                Patch(typeof(VisitSituation.HostOutside), "SetStateVisitorWantsToComeIn", step, typeof(DtbWellHook), "WellHook", "WellOrig");
            }
            bool jam = ShortcutOn("jamcancelstay") && DtbHave("jamcancelstay", sDtbJamFails, "JoinJammingSession.mNumFails");
            if (jam) Patch(typeof(BandInstrumentSituation.JoinJammingSession), "OnFailure", step, typeof(DtbJamHook), "JamHook", "JamOrig");
            if ((stop || jam) && DtbHave("datetripcancel, jamcancelstay", sDtbOnFail, "IopWithCallbacks.mCallbackOnFailure"))
            {
                Patch(typeof(HudModel), "CancelInteraction", new Type[] { typeof(ulong) }, typeof(DtbClickHook), "ClickHook", "ClickOrig");
                Patch(typeof(HudModel), "CancelSocializing", Type.EmptyTypes, typeof(DtbTalkHook), "TalkHook", "TalkOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Did nobody say why the date did not begin? EA speaks up (or asks the player) itself once the two may form a group at all and the
        // player's Sim is the one who starts it; with the other one starting it, only when the player's Sim is in a group already.
        internal static bool DtbSilent(bool date, bool together, bool mayStart, bool playerStarts, bool playerHasGroup)
        {
            return date && !together && (!mayStart || !playerStarts && !playerHasGroup);
        }

        // Is a broken-off chat outside the end of the matter in EA's code? Only a failed way there has a next step.
        internal static bool DtbStuck(bool routeFailed, bool stillOutside, bool npc, bool onLot, bool greeted, bool leaving)
        {
            return !routeFailed && stillOutside && npc && onLot && !greeted && !leaving;
        }

        // ---- shared ------------------------------------------------------------------------------------------------------

        static bool DtbAlive(Sim s) { return s != null && !s.HasBeenDestroyed; }

        static bool DtbTogether(Sim a, Sim b)
        {
            GroupingSituation g = a.GetSituationOfType<GroupingSituation>();
            return g != null && g.IsSimInGroup(b);
        }

        // Which steps did the player click away? The exit reason does not tell: EA's own CancelAllInteractions and CancelInteraction(id) leave
        // the same UserCanceled. Only the queue on screen goes through HudModel, so a click is noted there, by the situation step whose
        // failure callback the order carries (the jam's order is not in Situation.Interactions).
        sealed class DtbClick
        {
            public object Step;
            public Sim Who;
        }

        static readonly FieldInfo sDtbOnFail = typeof(IopWithCallbacks).GetField("mCallbackOnFailure", kDtbAll);
        static readonly List<DtbClick> sDtbClicks = new List<DtbClick>();

        // id 0: the chat that is running (the click on the partner's picture)
        static void DtbNote(ulong id)
        {
            try
            {
                Sim s = Sim.ActiveActor;
                if (!DtbAlive(s) || s.InteractionQueue == null || sDtbOnFail == null) return;
                InteractionInstance head = id == 0 ? s.InteractionQueue.GetCurrentInteraction() : null;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    if (i == null || (id == 0 ? i != head : i.Id != id)) continue;
                    IopWithCallbacks iop = i.InteractionObjectPair as IopWithCallbacks;
                    Delegate fail = iop == null ? null : sDtbOnFail.GetValue(iop) as Delegate;
                    object step = fail == null ? null : fail.Target;
                    bool chat = step is InviteToLotSituation.MeetUp;
                    if (!chat && (id == 0 || !(step is InviteToLotSituation.BothGoToLot || step is BandInstrumentSituation.JoinJammingSession))) continue;
                    if (sDtbClicks.Count >= 8) sDtbClicks.RemoveAt(0);  // a step that ended well leaves its note behind
                    DtbClick c = new DtbClick();
                    c.Step = step; c.Who = s;
                    sDtbClicks.Add(c);
                    return;
                }
            }
            catch (Exception) { PatchCounters()[kDtbTrip + 2]++; }
        }

        // Was it the player who broke this step off? The note is used up by asking.
        static bool DtbByPlayer(object step, Sim who)
        {
            bool found = false;
            for (int i = sDtbClicks.Count - 1; i >= 0; i--)
                if (sDtbClicks[i].Step == step && sDtbClicks[i].Who == who) { sDtbClicks.RemoveAt(i); found = true; }
            return found;
        }

        public class DtbClickHook
        {
            public bool ClickHook(ulong id)
            {
                DtbNote(id);
                return ClickOrig(id);
            }
            public bool ClickOrig(ulong id) { return false; }
        }

        public class DtbTalkHook
        {
            public void TalkHook()
            {
                DtbNote(0);
                TalkOrig();
            }
            public void TalkOrig() { }
        }

        // One of EA's own texts of this situation, said by the Sim it is about.
        static void DtbSay(Sim who, string key)
        {
            StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString(who.IsFemale, kDtbTexts + key), who.ObjectId, StyledNotification.NotificationStyle.kSimTalking));
            PatchCounters()[kDtbWord + 1]++;
        }

        // ---- datenoword --------------------------------------------------------------------------------------------------

        // The date itself: EA does not look at the answer of StartGroupingSituation. The texts are those of the social "Ask on Date".
        static void DtbWhy(InviteToLotSituation v)
        {
            Sim a = v.SimA, b = v.SimB;
            if (!v.IsDate || !DtbAlive(a) || !DtbAlive(b) || !a.IsSelectable && !b.IsSelectable) return;
            Sim player = a.IsSelectable ? a : b, other = player == a ? b : a;
            if (!DtbSilent(true, DtbTogether(a, b), GroupingSituation.CanStartGroupingSituation(a, b), a.IsSelectable, player.GetSituationOfType<GroupingSituation>() != null)) return;
            if (!DtbTry("datenoword", kDtbWord)) return;
            // by the reason, not through SoftReject: a Loner would speak of "so many other Sims" there, whatever the reason is
            GroupingSituation.SoftRejectReasons why = ((DtbReasonFn)Bind(typeof(DtbReasonFn), null, sDtbReason))(a, b);
            if (why == GroupingSituation.SoftRejectReasons.OccupationStartSoon) player.ShowTNSIfSelectable(TNSNames.GroupingSoftRejectWork, other, null);
            else if (why == GroupingSituation.SoftRejectReasons.EnergyTooLow) player.ShowTNSIfSelectable(TNSNames.GroupingSoftRejectEnergy, other, null);
            else if (why == GroupingSituation.SoftRejectReasons.None && GroupingSituation.ShouldHardReject(player, other)) GroupingSituation.HardReject(player, other);
            else player.ShowTNSIfSelectable(TNSNames.GroupingSoftRejectDefault, other, null);
            PatchCounters()[kDtbWord + 1]++;
        }

        public class DtbBeginHook
        {
            public void InitHook(InviteToLotSituation parent)
            {
                InitOrig(parent);
                try { DtbWhy(parent); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDtbWord + 2]++; }
            }
            public void InitOrig(InviteToLotSituation parent) { }
        }

        // Every ten minutes EA looks whether one of the two is in distress or gone. In the chat before the date it ends the date without a word
        // when that is the player's Sim (distress) or a guest who is gone.
        public class DtbPulseHook
        {
            public void PulseHook()
            {
                InviteToLotSituation v = (InviteToLotSituation)(object)this;
                bool before = v.IsDate && v.Child is InviteToLotSituation.MeetUp;
                PulseOrig();
                if (!before || !v.SituationExited) return;
                try
                {
                    Sim a = v.SimA, b = v.SimB;
                    if (VisitSituation.IsTooLateToVisit() || !DtbAlive(a) || !DtbAlive(b)) return;  // EA has said so
                    Sim ill = a.Motives.InMotiveDistress ? a : b.Motives.InMotiveDistress ? b : null;  // EA's order
                    if (ill != null)
                    {
                        if (ill.IsSelectable && DtbTry("datenoword", kDtbWord)) DtbSay(ill, "MotivesLow");
                        return;
                    }
                    Sim gone = a.LotCurrent != v.Lot ? a : b.LotCurrent != v.Lot ? b : null;
                    if (gone != null && gone.IsNPC && DtbTry("datenoword", kDtbWord)) DtbSay(gone, "RouteFail");
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDtbWord + 2]++; }
            }
            public void PulseOrig() { }
        }

        // The two hours (four in a downtown world) for the way there are over. EA says so only for an NPC who is not even on his way.
        public class DtbLateHook
        {
            static bool Told(Sim s, Lot lot)
            {
                InteractionInstance i = s.CurrentInteraction;
                return s.IsNPC && s.LotCurrent != lot && (i == null || i.GetTargetLot() != lot);
            }

            public void LateHook()
            {
                InviteToLotSituation v = ((ChildSituation<InviteToLotSituation>)(object)this).Parent;
                Sim late = null;
                try
                {
                    if (v != null && v.IsDate && DtbAlive(v.SimA) && DtbAlive(v.SimB) && !Told(v.SimA, v.Lot) && !Told(v.SimB, v.Lot))
                        late = v.SimA.LotCurrent != v.Lot ? v.SimA : v.SimB.LotCurrent != v.Lot ? v.SimB : null;
                }
                catch (Exception) { PatchCounters()[kDtbWord + 2]++; }
                LateOrig();
                try { if (late != null && DtbTry("datenoword", kDtbWord)) DtbSay(late, "RouteFail"); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDtbWord + 2]++; }
            }
            public void LateOrig() { }
        }

        // ---- datetripcancel ----------------------------------------------------------------------------------------------

        // EA's failure step of the trip never asks who ended it: it starts the trip again, in front of everything that waits.
        public class DtbTripHook
        {
            public void TripHook(Sim actor, float x)
            {
                InviteToLotSituation.BothGoToLot me = (InviteToLotSituation.BothGoToLot)(object)this;
                InviteToLotSituation v = me.Parent;
                bool cancelled = false, away = false, stop = false;
                int fails = 0;
                try
                {
                    bool click = DtbByPlayer(me, actor);
                    // where a script may not wait (a click on an order that still waits, a reset) EA ends it at once itself
                    away = v != null && DtbAlive(actor) && actor.IsSelectable && actor.LotCurrent != v.Lot && Simulator.CheckYieldingContext(false);
                    cancelled = away && click;
                    if (cancelled && sDtbTripFails != null)
                    {
                        stop = ShortcutOn("datetripcancel");
                        fails = (int)sDtbTripFails.GetValue(me);
                        if (stop) sDtbTripFails.SetValue(me, kDtbNoMore);
                    }
                }
                catch (Exception) { PatchCounters()[kDtbTrip + 2]++; }
                TripOrig(actor, x);
                try
                {
                    if (cancelled)
                    {
                        if (stop) PatchCounters()[me.SituationExited ? kDtbTrip + 1 : kDtbTrip + 2]++;
                        else if (!me.SituationExited && (int)sDtbTripFails.GetValue(me) > fails) PatchCounters()[kDtbTrip]++;
                    }
                    // the tries are used up: EA has a word for this only when it is an NPC
                    else if (away && v.IsDate && v.SituationExited && DtbTry("datenoword", kDtbWord)) DtbSay(actor, "RouteFail");
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDtbTrip + 2]++; }
            }
            public void TripOrig(Sim actor, float x) { }
        }

        // The chat at a "Meet at": the same retry a minute later. Cancelled by the player, it goes on to what EA does after the last try.
        public class DtbChatHook
        {
            public void ChatHook(Sim actor, float x)
            {
                InviteToLotSituation.MeetUp me = (InviteToLotSituation.MeetUp)(object)this;
                bool cancelled = false, stop = false;
                int fails = 0;
                try
                {
                    InviteToLotSituation v = me.Parent;
                    cancelled = DtbByPlayer(me, actor) && v != null && !v.IsDate;
                    if (cancelled)
                    {
                        stop = ShortcutOn("datetripcancel");
                        fails = (int)sDtbChatFails.GetValue(me);
                        if (stop) sDtbChatFails.SetValue(me, kDtbNoMore);
                    }
                }
                catch (Exception) { PatchCounters()[kDtbTrip + 2]++; }
                ChatOrig(actor, x);
                try
                {
                    if (stop) PatchCounters()[kDtbTrip + 1]++;
                    else if (cancelled && (int)sDtbChatFails.GetValue(me) > fails) PatchCounters()[kDtbTrip]++;
                }
                catch (Exception) { PatchCounters()[kDtbTrip + 2]++; }
            }
            public void ChatOrig(Sim actor, float x) { }
        }

        // ---- jamcancelstay -----------------------------------------------------------------------------------------------

        // EA asks who ended it for the band member's trip (GetMemberToLot), but not for the jam after it: five minutes later the jam is ordered
        // again, and everything in the Sim's queue is cancelled for it.
        public class DtbJamHook
        {
            public void JamHook(Sim s, float x)
            {
                BandInstrumentSituation.JoinJammingSession me = (BandInstrumentSituation.JoinJammingSession)(object)this;
                bool cancelled = false, stop = false;
                try
                {
                    cancelled = DtbByPlayer(me, s) && Simulator.CheckYieldingContext(false);  // else EA ends it at once itself
                    stop = cancelled && ShortcutOn("jamcancelstay");
                    if (stop) sDtbJamFails.SetValue(me, kDtbNoMore);  // EA's last way out also gives the instrument back
                }
                catch (Exception) { PatchCounters()[kDtbJam + 2]++; }
                JamOrig(s, x);
                if (stop) PatchCounters()[me.SituationExited ? kDtbJam + 1 : kDtbJam + 2]++;
                else if (cancelled && !me.SituationExited) PatchCounters()[kDtbJam]++;
            }
            public void JamOrig(Sim s, float x) { }
        }

        // ---- datemovingon ------------------------------------------------------------------------------------------------

        public class DtbLeftHook
        {
            public void LeftHook(Sim leaver, Sim other)
            {
                bool quiet = false;
                try
                {
                    if (DtbAlive(leaver) && DtbAlive(other) && DtbTogether(leaver, other)) quiet = DtbTry("datemovingon", kDtbMove);
                    if (quiet) PatchCounters()[kDtbMove + 1]++;
                }
                catch (Exception) { PatchCounters()[kDtbMove + 2]++; }
                if (!quiet) LeftOrig(leaver, other);
            }
            public void LeftOrig(Sim leaver, Sim other) { }
        }

        // ---- hostoutsidestuck --------------------------------------------------------------------------------------------

        // For the count only: EA's own scripts leave this reason too.
        static bool DtbUserReason(Sim s) { return DtbAlive(s) && s.IsSelectable && s.HasExitReason(ExitReason.UserCanceled); }

        static readonly FieldInfo sDtbOutdoor = typeof(VisitSituation.HostOutside).GetField("mOutdoorHost", kDtbAll);

        // Is something on another lot waiting in his queue (his way home, for example)?
        static bool DtbLeaving(Sim guest, Lot lot)
        {
            foreach (InteractionInstance i in guest.InteractionQueue.InteractionList)
            {
                Lot to = i == null ? null : i.GetTargetLot();
                if (to != null && to != lot) return true;
            }
            return false;
        }

        // EA's failure step acts on a failed way to the host only. Any other end leaves the guest standing outside, in a state without a clock.
        public class DtbHostHook
        {
            public void HostHook(Sim actor, float x)
            {
                VisitSituation.HostOutside me = (VisitSituation.HostOutside)(object)this;
                VisitSituation v = me.Parent;
                bool noWay = actor != null && actor.HasExitReason(ExitReason.RouteFailed);
                try
                {
                    Sim host = sDtbOutdoor == null ? null : sDtbOutdoor.GetValue(me) as Sim;
                    int end = noWay ? 1 : DtbUserReason(actor) || DtbUserReason(host) ? 2 : 3;
                    PatchCounters()[kDtbEnds + end]++;
                    DiagLine("hostoutsidestuck: chat outside broken off, " + (end == 1 ? "no way to the host" : end == 2 ? "by the player" : "otherwise")
                        + "; guest's reason " + (actor == null ? "none" : actor.ExitReason.ToString()) + ", host's " + (host == null ? "none" : host.ExitReason.ToString()));
                }
                catch (Exception) { PatchCounters()[kDtbHost + 2]++; }
                HostOrig(actor, x);
                try
                {
                    Sim guest = v == null ? null : v.Guest;
                    if (!DtbAlive(guest) || guest.InteractionQueue == null || v.SituationExited || v.Lot == null) return;
                    if (!DtbStuck(noWay, v.Child == me, guest.IsNPC, guest.LotCurrent == v.Lot, guest.IsGreetedOnLot(v.Lot), DtbLeaving(guest, v.Lot))) return;
                    if (!DtbTry("hostoutsidestuck", kDtbHost)) return;
                    v.SetState(new VisitSituation.VisitorWantsToComeIn(v, me.Followers));  // EA's step after a chat that went well
                    PatchCounters()[kDtbHost + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDtbHost + 2]++; }
            }
            public void HostOrig(Sim actor, float x) { }
        }

        // Only counts.
        public class DtbWellHook
        {
            public void WellHook(Sim actor, float x)
            {
                PatchCounters()[kDtbEnds]++;
                WellOrig(actor, x);
            }
            public void WellOrig(Sim actor, float x) { }
        }
    }
}
