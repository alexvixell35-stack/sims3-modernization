using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // npcpartytext (tuning kNpcPartyText, ON by default, EA bug fix; docs/3605).
    //
    // [verified, decompiled NpcParty.PartyStartingSoon.DoNpcInvitationPhoneCall / PlaceMissedNpcPartyPhoneCall,
    // PhoneService.ReceiveText, Phone.PushReceiveTextInteraction, Phone.ViewText, Phone.Call.Run]
    // With Generations (EP9) the NPC party's "starting soon" step goes out as a call or, on a coin flip, as a text. The call
    // (CallInvitationToNpcParty) runs the party's DoPartyStartingSoon when answered and also when missed after
    // kTimeoutForMissedNpcPartyPhoneCall (15 min): it shows the invitation, adds the map tag and dresses the host. The text
    // runs it only from ViewText.OnCallFinished, so:
    //   1. a ViewText the player cancels, or one that fails to start (phone busy: Call.Run returns at PlaceCall), or one
    //      that waits for hours behind a long order, drops or delays the invitation and the host's party outfit;
    //   2. ViewText.OnCallConnected reads (mOtherSimDesc as SimDescription).CreatedSim.IsFemale with no null test whenever a
    //      TNS text is set (the party texts): a host who is no longer instantiated when the text is read throws inside the
    //      interaction (the reading Sim is reset) and, for the "starting soon" text, loses the invitation as in 1.
    // Fix: (1) an invitation text gets EA's missed-call rule: if its ViewText has not started after EA's own
    // kTimeoutForMissedNpcPartyPhoneCall, the callback runs then (as CallInvitationToNpcParty.OnMissed does) and is cleared
    // from the ViewText, so a later read only shows the text. (2) With no instantiated sender, OnCallConnected shows the
    // same TNS with the sender's description (name and gender) instead of throwing. No Sim is moved, no tuning changed,
    // no player order overridden (a cancelled text stays cancelled; the party's own step runs, as for a missed call).
    //
    // Counters: [35250] would (an invitation text not started at the deadline, runtime switch off), [35251] invitations run
    // at the deadline, [35252] would (a TNS text read with no instantiated sender, switch off), [35253] such texts shown
    // from the description, [35254] invitation texts watched, [35255] errors.
    public static partial class Fixes
    {
        const int kNptWould = 35250, kNptFixed = 35251, kNptTnsWould = 35252, kNptTnsFixed = 35253, kNptWatched = 35254, kNptErrors = 35255;
        const BindingFlags kNptAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sNptCb = typeof(Phone.ViewText).GetField("mOnTextViewCallback", kNptAll);
        static readonly FieldInfo sNptTns = typeof(Phone.ViewText).GetField("mTNSText", kNptAll);
        static readonly FieldInfo sNptAnim = typeof(Phone.ViewText).GetField("mAnimState", kNptAll);
        static readonly FieldInfo sNptTimeout = typeof(NpcParty).GetField("kTimeoutForMissedNpcPartyPhoneCall", kNptAll);

        static void ApplyNpcPartyText()
        {
            if (!ShortcutOn("npcpartytext")) return;
            if (sNptCb == null || sNptTns == null || sNptAnim == null) { AppliedLog().Add("npcpartytext: Phone.ViewText fields not found, not patched"); return; }
            Patch(typeof(Phone), "PushReceiveTextInteraction", typeof(NpcPartyTextHook), "PushHook", "PushOrig");
            Patch(typeof(Phone.ViewText), "OnCallConnected", typeof(NpcPartyTextHook), "ConnectedHook", "ConnectedOrig");
        }

        // EA's call timeout for the party invitation (minutes), read, never changed.
        static float NptTimeoutMinutes()
        {
            try { if (sNptTimeout != null) return (float)sNptTimeout.GetValue(null); } catch (Exception) { }
            return 15f;
        }

        // Pure (also used by the check): at the deadline, run the callback when one is still set and the text never started.
        internal static bool NptRunAtDeadline(bool hasCallback, bool started)
        {
            return hasCallback && !started;
        }

        // Pure: the TNS line would throw (a TNS text whose sender has no Sim object).
        internal static bool NptTnsThrows(bool hasTns, bool senderIsFullDescription, bool senderInstantiated)
        {
            return hasTns && (!senderIsFullDescription || !senderInstantiated);
        }

        // The deadline of one invitation text: EA's missed-call rule.
        internal static void NptDeadline(Phone.ViewText vt)
        {
            try
            {
                NpcParty.CallInvitationToNpcPartyCallback cb = sNptCb.GetValue(vt) as NpcParty.CallInvitationToNpcPartyCallback;
                if (!NptRunAtDeadline(cb != null, vt.StandardEntryCalled)) return;
                if (!ShortcutOn("npcpartytext")) { PatchCounters()[kNptWould]++; return; }
                sNptCb.SetValue(vt, null);  // a later read shows the text only, as after a missed call
                PatchCounters()[kNptFixed]++;
                cb();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNptErrors]++; }
        }

        // Watches the ViewText that EA just queued for this callback (the last one in the callee's queue).
        internal static Phone.ViewText NptWatch(Sim callee, NpcParty.CallInvitationToNpcPartyCallback cb)
        {
            if (callee == null || cb == null || callee.InteractionQueue == null) return null;
            List<InteractionInstance> list = new List<InteractionInstance>(callee.InteractionQueue.InteractionList);
            Phone.ViewText found = null;
            if (list != null) for (int i = list.Count - 1; i >= 0 && found == null; i--)
                {
                    Phone.ViewText vt = list[i] as Phone.ViewText;
                    if (vt != null && (object)(sNptCb.GetValue(vt) as Delegate) == (object)cb) found = vt;
                }
            if (found == null) return null;
            Phone.ViewText watched = found;
            PatchCounters()[kNptWatched]++;
            AlarmManager.Global.AddAlarm(NptTimeoutMinutes(), TimeUnit.Minutes, delegate { NptDeadline(watched); }, "Ts3Fixes.npcpartytext", AlarmType.NeverPersisted, null);
            return found;
        }

        public class NpcPartyTextHook
        {
            public void PushHook(SimDescription caller, Sim callee, PhoneTextingAnimStates state, string balloonIcon, string tnsText, NpcParty.CallInvitationToNpcPartyCallback viewTextCB)
            {
                PushOrig(caller, callee, state, balloonIcon, tnsText, viewTextCB);
                if (viewTextCB == null) return;
                try { NptWatch(callee, viewTextCB); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNptErrors]++; }
            }
            public void PushOrig(SimDescription caller, Sim callee, PhoneTextingAnimStates state, string balloonIcon, string tnsText, NpcParty.CallInvitationToNpcPartyCallback viewTextCB) { } // the original

            public Phone.Call.ConversationBehavior ConnectedHook()
            {
                Phone.ViewText vt = (Phone.ViewText)(object)this;
                string tns = null;
                IMiniSimDescription other = null;
                try
                {
                    tns = sNptTns.GetValue(vt) as string;
                    other = vt.mOtherSimDesc;
                    SimDescription sd = other as SimDescription;
                    if (!NptTnsThrows(tns != null, sd != null, sd != null && sd.CreatedSim != null)) tns = null;
                    else if (!ShortcutOn("npcpartytext")) { PatchCounters()[kNptTnsWould]++; tns = null; }
                    else sNptTns.SetValue(vt, null);  // EA's body skips its TNS line; the same TNS is shown below
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNptErrors]++; tns = null; }
                if (tns == null) return ConnectedOrig();
                Phone.Call.ConversationBehavior r;
                try { r = ConnectedOrig(); }
                finally { sNptTns.SetValue(vt, tns); }
                try
                {
                    Sim actor = vt.Actor;
                    PhoneTextingAnimStates anim = (PhoneTextingAnimStates)sNptAnim.GetValue(vt);
                    StyledNotification.NotificationStyle style = anim == PhoneTextingAnimStates.ReceiveJoy ? StyledNotification.NotificationStyle.kGameMessagePositive
                        : anim == PhoneTextingAnimStates.ReceiveFrustrated ? StyledNotification.NotificationStyle.kGameMessageNegative : StyledNotification.NotificationStyle.kSimTalking;
                    if (actor != null && other != null)
                    {
                        actor.ShowTNSIfSelectable(Phone.TextingBase.LocalizeReceiveTextTNSString(new bool[2] { other.IsFemale, actor.IsFemale }, tns, other, actor), style, ObjectGuid.InvalidObjectGuid);
                        PatchCounters()[kNptTnsFixed]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNptErrors]++; }
                return r;
            }
            public Phone.Call.ConversationBehavior ConnectedOrig() { return Phone.Call.ConversationBehavior.NoBehavior; } // the original
        }

        // NpcPartyTextCheck run: the pure rows; result: the counter line.
        public static object NpcPartyTextCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "npcpartytext result (switch " + (ShortcutOn("npcpartytext") ? "on" : "off") + "): would 35250=" + c[kNptWould]
                    + ", fixed 35251=" + c[kNptFixed] + ", tns would 35252=" + c[kNptTnsWould] + ", tns shown 35253=" + c[kNptTnsFixed]
                    + ", watched 35254=" + c[kNptWatched] + ", errors 35255=" + c[kNptErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "npcpartytext <run|result>";
            bool on = ShortcutOn("npcpartytext");
            bool rows = NptRunAtDeadline(true, false) && !NptRunAtDeadline(true, true) && !NptRunAtDeadline(false, false)
                && NptTnsThrows(true, true, false) && NptTnsThrows(true, false, false) && !NptTnsThrows(true, true, true) && !NptTnsThrows(false, true, false)
                && sNptCb != null && sNptTns != null && sNptAnim != null && sNptTimeout != null;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "npcpartytext check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", timeout " + NptTimeoutMinutes() + " min; verdict: " + verdict
                + "; would 35250=" + c[kNptWould] + ", fixed 35251=" + c[kNptFixed] + ", errors 35255=" + c[kNptErrors];
        }
    }
}
