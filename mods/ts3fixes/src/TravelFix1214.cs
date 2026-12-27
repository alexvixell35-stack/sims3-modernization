using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Travel fixes (docs/2052). Eight EA defects around World Adventures, University and Into the Future trips; simler90's
    // core has the same code [verified, decompiled]. One switch each, default on. Only the active household travels, so
    // every hook here acts on household Sims only and a base switch without them would be dead code: each fix is its own
    // single switch (docs/2052 "Switches"). Rules: TravelFix1214Core.cs, tools/selftest/travelfix1214. No counters,
    // nothing saved; the numbers are statics read by TravelFix1214Check.
    //
    // 1. earlydepcap: GameStates' two "household members not in the world" counts read only the ids EA stores when the
    //    trip ends, so during a trip the Sims who went home early (World Adventures "Return Home", University drop-outs)
    //    count nowhere: a household of 8 can add a 9th. Early leavers out of the active household are added by EA's rule.
    // 2. vachomerezone: on arrival EA refunds a vacation home whose lot was rezoned but removes it from a copy of the list
    //    only: the deed stays, is refunded on every trip and keeps adding to the home bills. After EA's refund it is
    //    removed from the household's properties.
    // 3. tripbillsmerge: Household.MergeTravelData copies the funds, not the unpaid bills: restaurant, bar and Eiffel
    //    Tower charges made on a trip are lost (their notices say they go on the bills). The travel copy's value is kept.
    // 4. midlifetripmerge: SimDescription.MergeTravelInformation never touches the MidlifeCrisisManager: marriage, kids,
    //    move, break-up, divorce and death records of the trip are lost, and a repeat visit keeps the last trip's stale
    //    copy. The imported fields are copied in (McTravelMerge, Batch582hLogic.cs, next to midlifewishsave).
    // 5. lasttriptime: VisaManager.UpdateDaysSpentInWorld sets mLastTimeOnVacation only in its default case, which no
    //    World Adventures world reaches, and MergeVisaData drops it: the "N days since last trip" wish and challenge nodes
    //    are always thrown away. On a World Adventures return the merge sets it to the home day.
    // 6. tripcostreset: the vacation car and the University van take the trip cost (tuition) at the start of Run, then
    //    route; only a failed boarding refunds. A reset while routing ends Run with no trip and no refund. The trigger
    //    hook marks the Run; a Run that throws before its trigger refunds the cost.
    // 7. dyingtripend: on the trip-over night with a dying household member EA adds the days spent, shows "trip over",
    //    and refuses the return; the next night adds the (larger) day count again. That night is left to EA's next call.
    // 8. portalboarding: TimePortal.TravelToFuture runs the final boarding check on the followers only (a solo trip passes
    //    an empty list); its siblings add the actor. The actor is checked too, with EA's own failure branch.
    public static partial class Fixes
    {
        static readonly FieldInfo sTrvLastTrip = typeof(VisaManager).GetField("mLastTimeOnVacation", kInstAll);
        static readonly List<object> sTrvRuns = new List<object>();  // travel Runs that took the cost and have not reached their trigger
        static int sTrvLogFrom = -1, sTrvLogTo = -1;  // ApplyTravelFix1214's Patch lines in the applied log
        static int sTrvEarly, sTrvRezone, sTrvBills, sTrvMidlife, sTrvLast, sTrvRefunds, sTrvDying, sTrvPortal, sTrvErrors;

        static void ApplyTravelFix1214()
        {
            if (sTrvLastTrip == null) AppliedLog().Add("lasttriptime: not found: VisaManager.mLastTimeOnVacation");
            if (sMcEaFields == null) AppliedLog().Add("midlifetripmerge: not found: a MidlifeCrisisManager field");
            Type car = typeof(TravelUtil.SitInCarToTriggerTravel), van = typeof(TravelUtil.SitInMovingVanToTriggerTravelToUniversity);
            Type[] counts = new Type[] { typeof(int).MakeByRefType(), typeof(int).MakeByRefType() };
            sTrvLogFrom = AppliedLog().Count;
            Patch(typeof(GameStates), "get_NumHouseholdMembersNotInWorldCountingPregnant", Type.EmptyTypes, typeof(TrvCountHook), "CountHook", "CountOrig");
            Patch(typeof(GameStates), "GetNumHouseholdMembersSimsAndPetsNotInWorldCountingPregnant", counts, typeof(TrvCountHook), "SplitHook", "SplitOrig");
            Patch(typeof(TravelUtil), "ProcessDeedsAndMoveInHousehold", new Type[] { typeof(Household) }, typeof(TrvDeedsHook), "DeedsHook", "DeedsOrig");
            Patch(typeof(Household), "MergeTravelData", new Type[] { typeof(Household) }, typeof(TrvBillsHook), "MergeHook", "MergeOrig");
            Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(TrvMergeHook), "MergeHook", "MergeOrig");
            Patch(car, "Run", Type.EmptyTypes, typeof(TrvCarHook), "RunHook", "RunOrig");
            Patch(car, "TriggerTravelToVacationWorld", Type.EmptyTypes, typeof(TrvCarHook), "TriggerHook", "TriggerOrig");
            Patch(van, "Run", Type.EmptyTypes, typeof(TrvVanHook), "RunHook", "RunOrig");
            Patch(van, "TriggerTravelToUniversityWorld", Type.EmptyTypes, typeof(TrvVanHook), "TriggerHook", "TriggerOrig");
            Patch(typeof(Household), "OneDayPassedVacationUpdates", Type.EmptyTypes, typeof(TrvDayHook), "DayHook", "DayOrig");
            Patch(typeof(TimePortal), "TravelToFuture", new Type[] { typeof(Sim), typeof(InteractionInstance), typeof(Skill), typeof(List<Sim>), typeof(List<ulong>) }, typeof(TrvPortalHook), "FutureHook", "FutureOrig");
            sTrvLogTo = AppliedLog().Count;
        }

        // ---- 1. earlydepcap ----------------------------------------------------------------------------------------
        // Early leavers who are out of the active household (EA adds an id only when the trip ends).
        static void TrvEarly(out int sims, out int pets)
        {
            sims = 0; pets = 0;
            List<Sim> early = GameStates.GetEarlyDepartureSims();
            if (early == null || early.Count == 0 || !ShortcutOn("earlydepcap")) return;
            Household h = Household.ActiveHousehold;
            foreach (Sim s in early)
            {
                SimDescription d = s == null ? null : s.SimDescription;
                if (d == null) continue;
                int n = TravelFix1214Core.EarlyCount(h != null && d.Household == h, d.IsPregnant);
                if (d.IsHuman) sims += n; else pets += n;
            }
            if (sims + pets > 0) sTrvEarly++;
        }

        public class TrvCountHook
        {
            public static int CountHook()
            {
                int n = CountOrig();
                try { int s, p; TrvEarly(out s, out p); n += s + p; } catch (Exception) { sTrvErrors++; }
                return n;
            }
            public static int CountOrig() { return 0; } // receives GameStates.get_NumHouseholdMembersNotInWorldCountingPregnant

            public static void SplitHook(out int simCount, out int petCount)
            {
                SplitOrig(out simCount, out petCount);
                try { int s, p; TrvEarly(out s, out p); simCount += s; petCount += p; } catch (Exception) { sTrvErrors++; }
            }
            public static void SplitOrig(out int simCount, out int petCount) { simCount = 0; petCount = 0; } // receives GameStates.GetNumHouseholdMembersSimsAndPetsNotInWorldCountingPregnant
        }

        // ---- 2. vachomerezone --------------------------------------------------------------------------------------
        // The deeds EA's arrival step refunds as rezoned (its own test), null when none or off.
        static List<PropertyData> TrvRezoned(Household h)
        {
            if (!ShortcutOn("vachomerezone") || h == null || h.RealEstateManager == null) return null;
            List<PropertyData> gone = null;
            foreach (PropertyData p in h.RealEstateManager.GetAllVacationHomesInWorld(GameUtils.GetCurrentWorld()))
            {
                Lot lot = LotManager.GetLot(p.LotId);
                if (!TravelFix1214Core.Rezoned(lot != null, lot != null && lot.ResidentialLotSubType == ResidentialLotSubType.kEP1_PlayerOwnable)) continue;
                if (gone == null) gone = new List<PropertyData>();
                gone.Add(p);
            }
            return gone;
        }

        public class TrvDeedsHook
        {
            public static void DeedsHook(Household household)
            {
                List<PropertyData> gone = null;
                try { gone = TrvRezoned(household); } catch (Exception) { sTrvErrors++; }
                DeedsOrig(household);  // refunds them; an exception here leaves the deeds as EA does
                if (gone == null) return;
                try { foreach (PropertyData p in gone) if (household.RealEstateManager.RemoveFromProperties(p)) sTrvRezone++; }
                catch (Exception) { sTrvErrors++; }
            }
            public static void DeedsOrig(Household household) { } // receives TravelUtil.ProcessDeedsAndMoveInHousehold
        }

        // ---- 3. tripbillsmerge -------------------------------------------------------------------------------------
        public class TrvBillsHook
        {
            public void MergeHook(Household travelHouse)
            {
                MergeOrig(travelHouse);
                try
                {
                    Household home = (Household)(object)this;
                    if (travelHouse == null || !ShortcutOn("tripbillsmerge")) return;
                    int want = TravelFix1214Core.MergedBills(true, home.UnpaidBills, travelHouse.UnpaidBills);
                    if (want == home.UnpaidBills) return;
                    home.UnpaidBills = want;
                    sTrvBills++;
                }
                catch (Exception) { sTrvErrors++; }
            }
            public void MergeOrig(Household travelHouse) { } // receives Household.MergeTravelData
        }

        // ---- 4. midlifetripmerge / 5. lasttriptime -----------------------------------------------------------------
        static void TrvAfterMerge(SimDescription home, SimDescription imported)
        {
            if (home == null || imported == null) return;
            if (ShortcutOn("midlifetripmerge") && McTravelMerge(home, imported)) sTrvMidlife++;
            if (!ShortcutOn("lasttriptime") || sTrvLastTrip == null || home.VisaManager == null) return;
            int stored = (int)sTrvLastTrip.GetValue(home.VisaManager);
            int want = TravelFix1214Core.LastTrip(true, GameStates.ReturningFromWorld == WorldType.Vacation, SimClock.ElapsedCalendarDays(), stored);
            if (want == stored) return;
            sTrvLastTrip.SetValue(home.VisaManager, want);
            sTrvLast++;
        }

        public class TrvMergeHook
        {
            public void MergeHook(SimDescription importedDescription)
            {
                MergeOrig(importedDescription);
                try { TrvAfterMerge((SimDescription)(object)this, importedDescription); } catch (Exception) { sTrvErrors++; }
            }
            public void MergeOrig(SimDescription importedDescription) { } // receives SimDescription.MergeTravelInformation(SimDescription)
        }

        // ---- 6. tripcostreset --------------------------------------------------------------------------------------
        // A Run that takes the cost now is listed; its trigger takes it off. True when listed.
        static bool TrvRunStart(object run, Sim actor, bool alwaysCharged, int cost)
        {
            if (!ShortcutOn("tripcostreset") || actor == null || !TravelFix1214Core.Paid(alwaysCharged, actor.FamilyFunds, cost)) return false;
            sTrvRuns.Add(run);
            return true;
        }

        // never throws: it runs in the hook's finally
        static void TrvRunEnd(object run, Sim actor, bool paid, bool threw, int cost)
        {
            try
            {
                bool triggered = !sTrvRuns.Remove(run);
                if (actor == null || !TravelFix1214Core.Refund(ShortcutOn("tripcostreset"), paid, triggered, threw)) return;
                actor.ModifyFunds(cost);
                sTrvRefunds++;
            }
            catch (Exception) { sTrvErrors++; }
        }

        public class TrvCarHook
        {
            public bool RunHook()
            {
                TravelUtil.SitInCarToTriggerTravel me = (TravelUtil.SitInCarToTriggerTravel)(object)this;
                bool paid = false, done = false;
                try { paid = TrvRunStart(this, me.Actor, false, me.TravelCost); } catch (Exception) { sTrvErrors++; }
                try { bool r = RunOrig(); done = true; return r; }
                finally { TrvRunEnd(this, me.Actor, paid, !done, me.TravelCost); }
            }
            public bool RunOrig() { return false; } // receives TravelUtil.SitInCarToTriggerTravel.Run

            public void TriggerHook()
            {
                sTrvRuns.Remove(this);  // from here EA travels or refunds itself
                TriggerOrig();
            }
            public void TriggerOrig() { } // receives TravelUtil.SitInCarToTriggerTravel.TriggerTravelToVacationWorld
        }

        public class TrvVanHook
        {
            public bool RunHook()
            {
                TravelUtil.SitInMovingVanToTriggerTravelToUniversity me = (TravelUtil.SitInMovingVanToTriggerTravelToUniversity)(object)this;
                bool paid = false, done = false;
                try { paid = TrvRunStart(this, me.Actor, true, me.TravelCost); } catch (Exception) { sTrvErrors++; }
                try { bool r = RunOrig(); done = true; return r; }
                finally { TrvRunEnd(this, me.Actor, paid, !done, me.TravelCost); }
            }
            public bool RunOrig() { return false; } // receives TravelUtil.SitInMovingVanToTriggerTravelToUniversity.Run

            public void TriggerHook()
            {
                sTrvRuns.Remove(this);
                TriggerOrig();
            }
            public void TriggerOrig() { } // receives TravelUtil.SitInMovingVanToTriggerTravelToUniversity.TriggerTravelToUniversityWorld
        }

        // ---- 7. dyingtripend ---------------------------------------------------------------------------------------
        static bool TrvDyingSkip(Household h)
        {
            if (!ShortcutOn("dyingtripend") || GameStates.CurrentDayOfTrip <= GameStates.TripLength) return false;
            bool dying = false;
            foreach (Sim s in h.AllActors) if (s != null && s.IsDying()) { dying = true; break; }
            return TravelFix1214Core.SkipTripOver(true, GameStates.CurrentDayOfTrip, GameStates.TripLength, GameStates.IsTravelling, dying);
        }

        public class TrvDayHook
        {
            public void DayHook()
            {
                bool skip = false;
                try { skip = TrvDyingSkip((Household)(object)this); } catch (Exception) { sTrvErrors++; }
                if (skip) { sTrvDying++; return; }  // EA's next midnight call ends the trip and adds the days once
                DayOrig();
            }
            public void DayOrig() { } // receives Household.OneDayPassedVacationUpdates
        }

        // ---- 8. portalboarding -------------------------------------------------------------------------------------
        static bool TrvPortalRefuse(Sim actor)
        {
            if (!ShortcutOn("portalboarding") || actor == null) return false;
            List<Sim> one = new List<Sim>();
            one.Add(actor);
            return TravelFix1214Core.PortalRefuse(true, TravelUtil.FinalBoardingCall(actor.Household, one, WorldName.FutureWorld, false));
        }

        public class TrvPortalHook
        {
            public bool FutureHook(Sim actor, InteractionInstance ii, Skill futureSkill, List<Sim> followers, List<ulong> simGuids)
            {
                bool refuse = false;
                try { refuse = TrvPortalRefuse(actor); } catch (Exception) { sTrvErrors++; }
                if (!refuse) return FutureOrig(actor, ii, futureSkill, followers, simGuids);
                sTrvPortal++;
                try  // EA's failed-boarding branch of TravelToFuture
                {
                    actor.ShowTNSIfSelectable(Localization.LocalizeString(actor.IsFemale, "Gameplay/Visa/TravelUtil:CantTravelFutureTNS"), StyledNotification.NotificationStyle.kSystemMessage, ObjectGuid.InvalidObjectGuid);
                }
                catch (Exception) { sTrvErrors++; }
                return false;
            }
            public bool FutureOrig(Sim actor, InteractionInstance ii, Skill futureSkill, List<Sim> followers, List<ulong> simGuids) { return false; } // receives TimePortal.TravelToFuture
        }

        // ---- check -------------------------------------------------------------------------------------------------
        // the swaps Patch refused, with its reason ("Target.Method: reason"; "; " between them)
        static string TrvMissed()
        {
            if (sTrvLogFrom < 0 || sTrvLogTo < sTrvLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sTrvLogFrom; i < sTrvLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        static string TrvSw(string name) { return ShortcutOn(name) ? "1" : "0"; }

        // 'status': hooks in place (11 on a full install: the 11 Patch calls of ApplyTravelFix1214), the swaps refused
        // (missed=, with Patch's reason) and, per fix, how often it acted this session: count reads that added early
        // leavers, rezoned deeds removed, bill merges, midlife merges, last-trip days set, trip costs refunded, trip-over
        // nights left to EA's next call, portal trips refused.
        public static string TravelFix1214Check(string op)
        {
            if (op != "status") return "travelfix1214 <status>";
            int hooks = EpSwapCount(typeof(TrvCountHook)) + EpSwapCount(typeof(TrvDeedsHook)) + EpSwapCount(typeof(TrvBillsHook)) + EpSwapCount(typeof(TrvMergeHook))
                + EpSwapCount(typeof(TrvCarHook)) + EpSwapCount(typeof(TrvVanHook)) + EpSwapCount(typeof(TrvDayHook)) + EpSwapCount(typeof(TrvPortalHook));
            string missing = (sTrvLastTrip == null ? " VisaManager.mLastTimeOnVacation" : "") + (sMcEaFields == null ? " MidlifeCrisisManager-fields" : "");
            return "travelfix1214: status hooks=" + hooks + "/11 missed=" + TrvMissed()
                + " earlydepcap=" + sTrvEarly + " vachomerezone=" + sTrvRezone + " tripbillsmerge=" + sTrvBills + " midlifetripmerge=" + sTrvMidlife
                + " lasttriptime=" + sTrvLast + " tripcostreset=" + sTrvRefunds + " dyingtripend=" + sTrvDying + " portalboarding=" + sTrvPortal
                + " runs-open=" + sTrvRuns.Count + " errors=" + sTrvErrors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + TrvSw("earlydepcap") + TrvSw("vachomerezone") + TrvSw("tripbillsmerge") + TrvSw("midlifetripmerge")
                + TrvSw("lasttriptime") + TrvSw("tripcostreset") + TrvSw("dyingtripend") + TrvSw("portalboarding");
        }
    }
}
