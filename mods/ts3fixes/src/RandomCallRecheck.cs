using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // randomcallrecheck (tuning kRandomCallRecheck, ON by default, EA bug fix; docs/3604).
    //
    // [verified, decompiled Phone.RandomChatCall / RandomInvitationCall / FindCallParticipants, PhoneCall, Phone.AnswerCall]
    // A random chat or invitation call picks its caller with Call.CanCallSim (caller dead, uncontactable, ...) when it is
    // placed, then rings for up to kRandomCallTimeout (25 sim-minutes) or longer while the Sim walks to the phone. Nothing
    // looks at the caller again when the phone is picked up: RandomChatCall.OnChat chats with (and creates a relationship
    // to) a caller who died or left town meanwhile; RandomInvitationCall.GetQueryResponse reads mCaller.Household.LotHome
    // and throws inside the Answer interaction when the caller's household is gone (invitecallreply, docs/573 section 5, only
    // guards the later OnAnswered step). Fix: at PhoneCall.Pickup (EA's own "picked up" step, called only from
    // Phone.AnswerCall) a random chat or invitation call whose caller fails CanCallSim's own caller rules (null, not a
    // valid description, dead and not a playable ghost, not contactable) or has no household is ended as EA ends a call
    // that stops ringing before the pick-up: Abort(callMissed: false) clears it from the phone, and AnswerCall then plays
    // EA's own JustHangup branch. No Sim is moved, no tuning changed, no player order overridden (the call is simply over).
    //
    // Counters: [35240] would (a gone caller picked up, runtime switch off), [35241] calls hung up, [35242] errors.
    public static partial class Fixes
    {
        const int kRcrWould = 35240, kRcrFixed = 35241, kRcrErrors = 35242;
        const BindingFlags kRcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sRcChat = typeof(Phone).GetNestedType("RandomChatCall", kRcAll);
        static readonly Type sRcInvite = typeof(Phone).GetNestedType("RandomInvitationCall", kRcAll);
        static readonly FieldInfo sRcChatCaller = sRcChat != null ? sRcChat.GetField("mCaller", kRcAll) : null;
        static readonly FieldInfo sRcInviteCaller = sRcInvite != null ? sRcInvite.GetField("mCaller", kRcAll) : null;

        static void ApplyRandomCallRecheck()
        {
            if (!ShortcutOn("randomcallrecheck")) return;
            if (sRcChatCaller == null || sRcInviteCaller == null) { AppliedLog().Add("randomcallrecheck: Phone.RandomChatCall / RandomInvitationCall.mCaller not found, not patched"); return; }
            Patch(typeof(PhoneCall), "Pickup", typeof(RandomCallRecheckHook), "PickupHook", "PickupOrig");
        }

        // Pure (also used by the check): CanCallSim's caller rules, plus a household (EA's invitation reads it).
        internal static bool RcCallerGone(bool isNull, bool valid, bool dead, bool playableGhost, bool contactable, bool hasHousehold)
        {
            return isNull || !valid || (dead && !playableGhost) || !contactable || !hasHousehold;
        }

        // The caller of a random chat / invitation call, or null when the call is another kind (found = false).
        internal static SimDescription RcCaller(PhoneCall call, out bool found)
        {
            found = false;
            if (call == null) return null;
            Type t = call.GetType();
            if (t == sRcChat) { found = true; return sRcChatCaller.GetValue(call) as SimDescription; }
            if (t == sRcInvite) { found = true; return sRcInviteCaller.GetValue(call) as SimDescription; }
            return null;
        }

        internal static bool RcGone(SimDescription c)
        {
            return RcCallerGone(c == null, c != null && c.IsValidDescription, c != null && c.IsDead, c != null && c.IsPlayableGhost,
                c != null && c.IsContactable, c != null && c.Household != null);
        }

        public class RandomCallRecheckHook
        {
            public bool PickupHook()
            {
                PhoneCall call = (PhoneCall)(object)this;
                try
                {
                    bool found;
                    SimDescription caller = RcCaller(call, out found);
                    if (found && call.IsPending && RcGone(caller))
                    {
                        if (!ShortcutOn("randomcallrecheck")) PatchCounters()[kRcrWould]++;
                        else
                        {
                            call.Abort(false);  // EA's own end of a call that stops ringing: the phone drops it, no OnMissed
                            PatchCounters()[kRcrFixed]++;
                            return false;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRcrErrors]++; }
                return PickupOrig();
            }
            public bool PickupOrig() { return false; } // the original
        }

        // RandomCallRecheckCheck run: the pure rows plus the random calls ringing now; result: the counter line.
        public static object RandomCallRecheckCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "randomcallrecheck result (switch " + (ShortcutOn("randomcallrecheck") ? "on" : "off") + "): would 35240=" + c[kRcrWould]
                    + ", fixed 35241=" + c[kRcrFixed] + ", errors 35242=" + c[kRcrErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "randomcallrecheck <run|result>";
            bool on = ShortcutOn("randomcallrecheck");
            bool rows = RcCallerGone(true, false, false, false, false, false) && RcCallerGone(false, true, true, false, true, true)
                && !RcCallerGone(false, true, true, true, true, true) && RcCallerGone(false, true, false, false, false, true)
                && RcCallerGone(false, true, false, false, true, false) && !RcCallerGone(false, true, false, false, true, true)
                && sRcChatCaller != null && sRcInviteCaller != null;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "randomcallrecheck check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict
                + "; would 35240=" + c[kRcrWould] + ", fixed 35241=" + c[kRcrFixed] + ", errors 35242=" + c[kRcrErrors];
        }
    }
}
