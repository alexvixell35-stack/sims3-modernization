using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of SpaMeals.cs (docs/9704). Read-only, but for DonatecancelCheck cancel (the family's money is put back).
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object EatoutsideeventsCheck(string what) { return SpmCheck("eatoutsideevents", what, kSpmMeal); }
        public static object SpacoupontravelCheck(string what) { return SpmCheck("spacoupontravel", what, kSpmTrip); }
        public static object SpacouponfreeCheck(string what) { return SpmCheck("spacouponfree", what, kSpmFree); }
        // DonatecancelCheck cancel: a donation of 10,000 by a family with 2,000, cancelled inside, and one of 10,000 by a family with 20,000
        // that runs to its end
        public static object DonatecancelCheck(string what)
        {
            if (what != "cancel") return SpmCheck("donatecancel", what, kSpmGive);
            string line = "donatecancel cancel (switch " + (ShortcutOn("donatecancel") ? "on" : "off") + "): ";
            try { line += SpmGiveTwo(); }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        delegate bool SpmStayFn();
        const int kSpmGift = 10000;

        static string SpmGiveTwo()
        {
            CityHall[] halls = Sims3.Gameplay.Queries.GetObjects<CityHall>();
            if (halls.Length == 0) return "no city hall in this town; verdict: UNKNOWN";
            Sim s = null;
            foreach (Sim m in Household.ActiveHousehold.Sims)
                if (m.SimDescription.YoungAdultOrAbove && !m.HasBeenDestroyed && (s == null || (!s.HasNoExitReason() && m.HasNoExitReason()))) s = m;
            if (s == null) return "no grown Sim in the family; verdict: UNKNOWN";
            int[] c = PatchCounters();
            int money = s.Household.FamilyFunds, heard, heardAll, e0 = c[kSpmGive + 2], f0 = c[kSpmGive + 1];
            ExitReason had = s.ExitReason;
            try
            {
                int left = SpmGiveOne(s, halls[0], 2000, ExitReason.UserCanceled, out heard);
                int fixd = c[kSpmGive + 1] - f0;
                int leftAll = SpmGiveOne(s, halls[0], 20000, ExitReason.StageComplete, out heardAll);
                bool whole = leftAll == 20000 - kSpmGift && heardAll == kSpmGift && c[kSpmGive + 1] - f0 == fixd;
                string v = !whole || c[kSpmGive + 2] != e0 ? "UNKNOWN" : left == 2000 && heard == 0 ? (fixd == 1 ? "FIXED" : "UNKNOWN") : "BROKEN";
                return "cancelled: money 2000 -> " + left + ", counted as given " + heard + "; finished: money 20000 -> " + leftAll + ", counted as given " + heardAll + "; verdict: " + v;
            }
            finally
            {
                s.Household.SetFamilyFunds(money);
                s.ClearExitReasons();
                if (had != ExitReason.None) s.AddExitReason(had);
            }
        }

        // EA's own stay inside city hall. The exit reason is set first, so the stay ends at once and nothing waits.
        static int SpmGiveOne(Sim s, CityHall hall, int money, ExitReason end, out int heard)
        {
            InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(sSpmDonate, new object[] { "donate", kSpmGift, new string[0] });
            InteractionInstance i = d.CreateInstance(hall, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            int sum = 0;
            EventListener ear = EventTracker.AddListener(EventTypeId.kDonatedToPlanTheFuture, delegate (Event e)
            {
                IncrementalEvent g = e as IncrementalEvent;
                if (g != null && e.Actor == s) sum += (int)g.Increment;
                return ListenerAction.Keep;
            });
            try
            {
                s.Household.SetFamilyFunds(money);
                s.ClearExitReasons();
                s.AddExitReason(end);
                ((SpmStayFn)Bind(typeof(SpmStayFn), i, typeof(CityHall.DonateToPlanTheFutureFund).GetMethod("InRabbitHole", kSpmAll)))();
            }
            finally { EventTracker.RemoveListener(ear); }
            heard = sum;
            return s.Household.FamilyFunds;
        }

        // would / fixed / errors are three slots in a row
        static object SpmCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + (sw == "donatecancel" ? " <run|result|cancel>" : " <run|result>");
            bool rows = SpmTable(0, new int[] { 2, 2 }) == 0 && SpmTable(3, new int[] { 2, 2 }) == 1 && SpmTable(4, new int[] { 2, 2 }) == -1 && SpmCancelled(Sims3.Gameplay.Actors.ExitReason.UserCanceled) && !SpmCancelled(Sims3.Gameplay.Actors.ExitReason.StageComplete);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
