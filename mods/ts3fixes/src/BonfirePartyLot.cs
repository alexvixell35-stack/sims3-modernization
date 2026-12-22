using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // bonfirepartylot (tuning kBonfirePartyLot, ON by default, restores EA intent; docs/5402).
    //
    // [verified, decompiled BonfireParty] A bonfire party can be thrown at a venue or another owned lot (Phone
    // CallThrowOffLotParty offers kBonfire for every venue; BonfireParty(partyVenue, ...)). Its own checks look at the party
    // lot (CheckForBonfireOut: Queries.GetObjects<IBonfire>(Lot)), but the reactions use the host's home:
    //   - BonfireOutReaction: the "bonfire out" thought balloons go to Host.LotHome.GetSims();
    //   - BonfireOutSimsLeave / NoBonfireReaction: MakeEveryoneGoHome(Host, null) sends Host.LotHome.GetSims() home.
    // So for a party away from home the guests at the venue never react or leave, and the Sims at the host's house are
    // sent home instead (a homeless host throws). JuiceKeggerParty passes the party Lot for the same job.
    // Fix: when the party lot is not the host's home lot, the three methods run EA's body over Lot.GetSims() (same
    // balloons, same TNS, same leave call per Sim, same leave alarm). At home they run EA's body unchanged.
    //
    // Counters: [46020] would (switch off: a reaction went to the host's home, not the party lot), [46021] fixed (ran on
    // the party lot), [46022] errors, [46023] Sims sent home from the party lot, [46024] host had no home lot.
    // Check: BonfirePartyLotChecks.cs.
    public static partial class Fixes
    {
        const int kBflWould = 46020, kBflFixed = 46021, kBflErrors = 46022, kBflSent = 46023, kBflNoHome = 46024;

        static readonly FieldInfo sBflLeaveAlarm = typeof(BonfireParty).GetField("mBonfireOutSimsLeaveAlarm", kInstAll);
        static readonly FieldInfo sBflLeaveHours = typeof(BonfireParty).GetField("kTimeUntilSimsLeaveWhenBonfireOut", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sBflLeaveMethod = typeof(BonfireParty).GetMethod("BonfireOutSimsLeave", kInstAll, null, Type.EmptyTypes, null);

        static void ApplyBonfirePartyLot()
        {
            if (!ShortcutOn("bonfirepartylot")) return;
            if (sBflLeaveAlarm == null || sBflLeaveHours == null || sBflLeaveMethod == null) { AppliedLog().Add("bonfirepartylot: BonfireParty members not found, not patched"); return; }
            Patch(typeof(BonfireParty), "BonfireOutReaction", Type.EmptyTypes, typeof(BflHook), "OutHook", "OutOrig");
            Patch(typeof(BonfireParty), "BonfireOutSimsLeave", Type.EmptyTypes, typeof(BflHook), "LeaveHook", "LeaveOrig");
            Patch(typeof(BonfireParty), "NoBonfireReaction", Type.EmptyTypes, typeof(BflHook), "NoneHook", "NoneOrig");
        }

        // Pure (also used by the check): does EA's home-lot body miss the party lot?
        internal static bool BflAway(bool hasHome, bool homeIsPartyLot, bool hasPartyLot)
        {
            return hasPartyLot && (!hasHome || !homeIsPartyLot);
        }

        // Which way to go: 0 = EA's body, 1 = our party-lot body, 2 = EA's body counted as would (switch off).
        static int BflRoute(BonfireParty p)
        {
            Sim host = p == null ? null : p.Host;
            Lot lot = p == null ? null : p.Lot;
            if (host == null || !BflAway(host.LotHome != null, host.LotHome == lot, lot != null)) return 0;
            int[] c = PatchCounters();
            if (host.LotHome == null) c[kBflNoHome]++;
            if (!ShortcutOn("bonfirepartylot")) { c[kBflWould]++; return 2; }
            c[kBflFixed]++;
            return 1;
        }

        // EA's MakeEveryoneGoHome over the party lot.
        static void BflSendHome(Lot lot)
        {
            foreach (Sim sim in lot.GetSims())
            {
                if (!SocialCallback.IsSimValidForLeaving(sim)) continue;
                VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(sim);
                if (v != null) v.Reason = VisitSituation.GuestLeaveReason.AskedToLeave;
                Sim.MakeSimGoHome(sim, false, sim.ForcePushPriority(), Sim.WalkStyle.Run, null, null, null);
                PatchCounters()[kBflSent]++;
            }
        }

        public class BflHook
        {
            public void OutHook()
            {
                BonfireParty p = (BonfireParty)(object)this;
                int route = 0;
                try { route = BflRoute(p); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBflErrors]++; }
                if (route != 1) { OutOrig(); return; }
                foreach (Sim sim in p.Lot.GetSims())
                    if (RandomUtil.CoinFlip()) sim.ThoughtBalloonManager.ShowBalloon(new ThoughtBalloonManager.BalloonData("ep9_balloon_bonfireout"));
                if ((AlarmHandle)sBflLeaveAlarm.GetValue(p) == AlarmHandle.kInvalidHandle)
                {
                    AlarmTimerCallback cb = (AlarmTimerCallback)Fixes.Bind(typeof(AlarmTimerCallback), p, sBflLeaveMethod);
                    sBflLeaveAlarm.SetValue(p, AlarmManager.Global.AddAlarm((float)sBflLeaveHours.GetValue(null), TimeUnit.Hours, cb, "Bonfire Out Sims Leave", AlarmType.DeleteOnReset, p));
                }
            }
            public void OutOrig() { } // receives BonfireParty.BonfireOutReaction

            public void LeaveHook()
            {
                BonfireParty p = (BonfireParty)(object)this;
                int route = 0;
                try { route = BflRoute(p); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBflErrors]++; }
                if (route != 1) { LeaveOrig(); return; }
                p.Host.ShowTNSIfSelectable(TNSNames.BonfirePartySimsLeavingDueToBonfireOutTNS, null, p.Host, p.Host);
                BflSendHome(p.Lot);
            }
            public void LeaveOrig() { } // receives BonfireParty.BonfireOutSimsLeave

            public void NoneHook()
            {
                BonfireParty p = (BonfireParty)(object)this;
                int route = 0;
                try { route = BflRoute(p); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBflErrors]++; }
                if (route != 1) { NoneOrig(); return; }
                p.Host.ShowTNSIfSelectable(TNSNames.BonfirePartySimsLeavingDueToNoBonfireTNS, null, p.Host, p.Host);
                BflSendHome(p.Lot);
            }
            public void NoneOrig() { } // receives BonfireParty.NoBonfireReaction
        }
    }
}
