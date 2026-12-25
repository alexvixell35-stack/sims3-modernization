using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // aptpushedout, aptfamilywarn: tunings kAptPushedOut, kAptFamilyWarn, both ON by default; docs/12500. [verified, decompiled]
    //
    // aptpushedout (EA bug fix): part of a family moves into an apartment with residents. For every Sim above 8 EA takes a random
    // resident out of the household (AddSelectableSimsToApartmentHousehold) and gives him no new one. At the next load
    // SimDescription.OnWorldLoadFinished disposes every living Sim without a household. Fix: he goes into the townie pool with EA's own
    // PutRoommateInTowniePool, as in the sibling for a whole family (Lot.MoveSelectableIntoRoommateLot). He keeps his body and walks off.
    //
    // aptfamilywarn: a whole family moves into an apartment with residents, and EA dissolves the household that lives there without a word.
    // Fix: if the player has played that household, a question follows EA's own "do you want to move". "No" is EA's "no".
    //
    // Counters (would = switch off): [120351-120353] aptpushedout would, Sims given a household, errors; [120361-120363] aptfamilywarn
    // would, questions asked, errors.
    public static partial class Fixes
    {
        const int kAptqPushWould = 120351, kAptqPushFixed = 120352, kAptqPushErrors = 120353, kAptqAskWould = 120361, kAptqAskFixed = 120362, kAptqAskErrors = 120363;
        const BindingFlags kAptqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sAptqPool = typeof(RoommateManager).GetField("mLastHouseholdId", kAptqAll),
            sAptqMover = typeof(GameEntryMovingModel).GetField("mSourceHousehold", kAptqAll),
            sAptqSell = typeof(GameEntryMovingModel).GetField("mSellHome", kAptqAll),
            sAptqLot = typeof(GameEntryMovingModel).GetField("mTargetLot", kAptqAll);
        static int sAptqPushSwaps, sAptqAskSwaps;
        internal static int sAptqAnswer = -1;  // forced repro only: 0 = No, 1 = Yes, without the dialog

        static void ApplyAptMove()
        {
            if (sAptqPool == null) AppliedLog().Add("aptpushedout: RoommateManager.mLastHouseholdId not found");
            else if (Patch(typeof(Household), "AddSelectableSimsToApartmentHousehold", new Type[] { typeof(List<Sim>), typeof(Household), typeof(bool), typeof(bool) }, typeof(AptqPushHook), "AddHook", "AddOrig")) sAptqPushSwaps++;
            // the overload with the position: the short one only calls it and is small enough to be inlined
            if (sAptqMover == null || sAptqSell == null || sAptqLot == null) AppliedLog().Add("aptfamilywarn: fields of GameEntryMovingModel not found");
            else if (Patch(typeof(MoveConfirmDialog), "Show", new Type[] { typeof(string), typeof(IMovingModel), typeof(Vector2) }, typeof(AptqAskHook), "ShowHook", "ShowOrig")) sAptqAskSwaps++;
        }

        // ---- aptpushedout ----

        // Who lives in the apartment before EA's method; null: not an apartment, EA does nothing.
        static List<SimDescription> AptqResidents(Household h)
        {
            try { return h.LotHome == null || !h.LotHome.IsApartmentLot ? null : new List<SimDescription>(h.SimDescriptions); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAptqPushErrors]++; return null; }
        }

        // The household EA noted last can be a family with a home by now (towniepoolid, #1903): then EA is to make a new one.
        static void AptqPoolCheck()
        {
            Household h = Household.Find((ulong)sAptqPool.GetValue(null));
            if (h != null && (h.LotHome != null || h.VirtualLotHome != null || h.IsActive || h.IsTravelHousehold || h.IsSpecialHousehold)) sAptqPool.SetValue(null, 0UL);
        }

        static void AptqRehouse(List<SimDescription> residents)
        {
            if (residents == null) return;
            foreach (SimDescription d in residents)
            {
                try
                {
                    if (d == null || d.Household != null || !d.IsValidDescription) continue;
                    if (!ShortcutOn("aptpushedout")) { PatchCounters()[kAptqPushWould]++; continue; }
                    AptqPoolCheck();
                    RoommateManager.PutRoommateInTowniePool(d);
                    PatchCounters()[d.Household != null ? kAptqPushFixed : kAptqPushErrors]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAptqPushErrors]++; }
            }
        }

        public class AptqPushHook
        {
            public void AddHook(List<Sim> simsToAdd, Household oldHousehold, bool bDeleteHouseholdIfEmpty, bool isActive)
            {
                List<SimDescription> residents = AptqResidents((Household)(object)this);
                try { AddOrig(simsToAdd, oldHousehold, bDeleteHouseholdIfEmpty, isActive); }
                finally { AptqRehouse(residents); }  // also when EA's method throws half way
            }
            public void AddOrig(List<Sim> simsToAdd, Household oldHousehold, bool bDeleteHouseholdIfEmpty, bool isActive) { }
        }

        // ---- aptfamilywarn ----

        // The played household that this move dissolves, or null. Apply's own condition for the branch that calls MoveSelectableIntoRoommateLot.
        static Household AptqDissolved(Household mover, bool sellHome, Lot target)
        {
            if (!sellHome || mover == null || mover != Household.ActiveHousehold || target == null || !target.IsApartmentLot) return null;
            Household h = target.Household;
            return h == null || h == mover || !HouseholdPlayed(h) ? null : h;
        }

        // After EA's "yes": may the move go on?
        internal static bool AptqAllow(Household mover, bool sellHome, Lot target)
        {
            try
            {
                Household h = AptqDissolved(mover, sellHome, target);
                if (h == null) return true;
                if (!ShortcutOn("aptfamilywarn")) { PatchCounters()[kAptqAskWould]++; return true; }
                PatchCounters()[kAptqAskFixed]++;
                if (sAptqAnswer >= 0) return sAptqAnswer == 1;
                return TwoButtonDialog.Show("You have played the " + h.Name + " household, which lives in this apartment. If you move in, that household ends: "
                    + "its money, family inventory, fridge contents and properties are lost. Some of its members stay as roommates if there is room, the others move out.\n\nMove in anyway?",
                    LocalizationHelper.Yes, LocalizationHelper.No);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAptqAskErrors]++; return true; }  // the move goes on as in EA
        }

        static bool AptqAllowModel(IMovingModel model)
        {
            GameplayMovingModel m = model as GameplayMovingModel;
            return m == null || AptqAllow((Household)sAptqMover.GetValue(m), (bool)sAptqSell.GetValue(m), (Lot)sAptqLot.GetValue(m));
        }

        public static class AptqAskHook
        {
            public static bool ShowHook(string promptText, IMovingModel model, Vector2 position) { return ShowOrig(promptText, model, position) && AptqAllowModel(model); }
            public static bool ShowOrig(string promptText, IMovingModel model, Vector2 position) { return false; }
        }

        // ---- checks (read-only) ----

        static object AptqReport(string name, string what, bool hooks, int would)
        {
            int[] c = PatchCounters();
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            string counters = "would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1] + ", errors " + (would + 2) + "=" + c[would + 2];
            if (what == "result") { string line = head + counters; DiagLine(line); return line; }
            if (what != "run") return name + " <run|result>";
            return head + "hooks " + hooks + "; verdict: " + (hooks ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object AptPushedOutCheck(string what) { return AptqReport("aptpushedout", what, sAptqPushSwaps == 1, kAptqPushWould); }
        public static object AptFamilyWarnCheck(string what) { return AptqReport("aptfamilywarn", what, sAptqAskSwaps == 1, kAptqAskWould); }
    }
}
