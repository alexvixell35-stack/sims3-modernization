using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // A guest whose hosts are out, a mail carrier with nothing to bring (docs/12193). Two switches, both ON by default.
    // No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   stayoveralone   [113130-113132] a guest who may stay the night is not sent home when the hosts go out
    //   mailwaitletter  [113133-113135] the mail carrier does not come for a love letter that may not be delivered yet
    public static partial class Fixes
    {
        const int kEhlStay = 113130, kEhlMail = 113133;
        const BindingFlags kEhlAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void EhlHostFn(Sim host);
        delegate bool EhlAskFn();

        static readonly FieldInfo sEhlHosts = typeof(VisitSituation).GetField("mHosts", kEhlAll);
        static readonly FieldInfo sEhlClear = typeof(VisitSituation).GetField("kStayOverClearTime", kEhlAll);
        static readonly FieldInfo sEhlClearDesc = typeof(VisitSituation).GetField("kStayOverClearTime_Descendants", kEhlAll);
        static readonly MethodInfo sEhlRemove = typeof(VisitSituation).GetMethod("RemoveHost", kEhlAll);
        static readonly MethodInfo sEhlAlone = typeof(VisitSituation).GetMethod("GuestIsAllowedToStayAlone", kEhlAll);
        static readonly Type sEhlLeftAlone = typeof(VisitSituation).GetNestedType("GuestLeftAlone", kEhlAll);
        static readonly Type sEhlLeaving = typeof(VisitSituation).GetNestedType("TimeForGuestToLeave", kEhlAll);
        static readonly Type sEhlCarrier = typeof(MailCarrierSituation).Assembly.GetType("Sims3.Gameplay.Services.MailCarrier");  // internal class
        static readonly FieldInfo sEhlLastDay = typeof(Service).GetField("mWhenLastAssignedToLot", kEhlAll);

        // Counts only "would" when the switch is off.
        static bool EhlTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static bool EhlHave(string sw, bool there)
        {
            if (!there) AppliedLog().Add(sw + ": members not found, not patched");
            return there;
        }

        static void ApplyEmptyHouse()
        {
            if (ShortcutOn("stayoveralone") && EhlHave("stayoveralone", sEhlHosts != null && sEhlClear != null && sEhlClearDesc != null && sEhlRemove != null && sEhlAlone != null && sEhlLeftAlone != null && sEhlLeaving != null))
                Patch(typeof(VisitSituation), "CheckForArrivingAndLeaving", Type.EmptyTypes, typeof(EhlVisitHook), "VisitHook", "VisitOrig");
            if (ShortcutOn("mailwaitletter") && EhlHave("mailwaitletter", sEhlCarrier != null && sEhlLastDay != null))
                Patch(sEhlCarrier, "NeedsAssignment", new Type[] { typeof(Lot) }, typeof(EhlMailHook), "MailHook", "MailOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Nobody at home, a guest with permission, and it is still the night the permission is for.
        internal static bool EhlStays(int hosts, bool permission, bool night) { return hosts == 0 && permission && night; }

        // There is mail, and none of it may be delivered yet.
        internal static bool EhlEmptyBag(int mail, int waiting) { return mail > 0 && waiting == mail; }

        // ---- stayoveralone -----------------------------------------------------------------------------------------------

        // EA's hours for staying over, from the question in the evening to the end of the permission in the morning.
        static bool EhlNight(VisitSituation v)
        {
            float from = v.IsVisitingDescendants ? VisitSituation.AskToStayOverTimeStart_Descendants : VisitSituation.AskToStayOverTimeStart;
            float to = (float)(v.IsVisitingDescendants ? sEhlClearDesc : sEhlClear).GetValue(null);
            return SimClock.IsTimeBetweenTimes(SimClock.HoursPassedOfDay, from, to);
        }

        // The hosts who are still there once EA's method has taken out those who left.
        static int EhlHostsLeft(VisitSituation v, List<Sim> hosts)
        {
            int n = 0;
            foreach (Sim s in v.Lot.Household.Sims) if (s != null && s.IsAtHome) n++;
            foreach (Sim s in hosts) if (s != null && s.Household != v.Lot.Household) n++;
            return n;
        }

        // True: this check is done here, because EA's method would send the guest home.
        static bool EhlKeep(VisitSituation v)
        {
            try
            {
                Sim guest = v.Guest;
                if (guest == null || guest.HasBeenDestroyed || v.Lot == null || v.Lot.Household == null) return false;
                Situation now = v.Child;
                if (now != null && (now.GetType() == sEhlLeftAlone || now.GetType() == sEhlLeaving)) return false;
                List<Sim> hosts = (List<Sim>)sEhlHosts.GetValue(v);
                if (!EhlStays(EhlHostsLeft(v, hosts), v.AllowedToStayOver, EhlNight(v))) return false;
                if (ForeignVisitorsSituation.TryGetForeignVisitorsSituation(guest) != null) return false;
                if (((EhlAskFn)Bind(typeof(EhlAskFn), v, sEhlAlone))()) return false;
                Sim body = guest;
                BeingCarriedPosture carried = guest.Posture as BeingCarriedPosture;
                if (carried != null) body = carried.Parent;
                if (body.RoutingComponent.GetDestinationLot() != v.Lot && guest.LotCurrent != v.Lot) return false;  // gone already: EA ends the visit
                if (!EhlTry("stayoveralone", kEhlStay)) return false;
                EhlHostFn remove = (EhlHostFn)Bind(typeof(EhlHostFn), v, sEhlRemove);
                foreach (Sim s in new List<Sim>(hosts)) remove(s);
                PatchCounters()[kEhlStay + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEhlStay + 2]++; return false; }
        }

        public class EhlVisitHook
        {
            public void VisitHook()
            {
                if (!EhlKeep((VisitSituation)(object)this)) VisitOrig();
            }
            public void VisitOrig() { }
        }

        // ---- mailwaitletter ----------------------------------------------------------------------------------------------

        static bool EhlOnlyWaiting(Mailbox box)
        {
            if (box == null || box.InvisibleObjectList == null) return false;
            int waiting = 0;
            foreach (IGameObject o in box.InvisibleObjectList)
            {
                IAmPutInMailbox mail = o as IAmPutInMailbox;
                if (mail != null && !mail.CanTransferToVisibleList()) waiting++;
            }
            return EhlEmptyBag(box.InvisibleObjectList.Count, waiting);
        }

        // EA says that he comes today. True: he has nothing to bring and stays away. The day counts as his visit, as in EA's
        // game, and what a visit does before the mail is put in (the chance of a new love letter) is done once.
        static bool EhlStaysAway(Service carrier, Lot lot)
        {
            bool marked = false;
            try
            {
                Mailbox box = lot.FindMailbox();
                if (!EhlOnlyWaiting(box) || !EhlTry("mailwaitletter", kEhlMail)) return false;
                ((Dictionary<ulong, int>)sEhlLastDay.GetValue(carrier))[lot.LotId] = SimClock.ElapsedCalendarDays();
                marked = true;
                box.PutMailPreTasks();
                PatchCounters()[kEhlMail + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEhlMail + 2]++; }
            return marked;
        }

        public class EhlMailHook
        {
            public bool MailHook(Lot lot) { return MailOrig(lot) && !EhlStaysAway((Service)(object)this, lot); }
            public bool MailOrig(Lot lot) { return false; }
        }
    }
}
