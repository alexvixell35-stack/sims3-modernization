using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Five small bugs of the game (docs/12724). All switches ON by default, read at every call. No tuning change, nothing new in a save. [decompiled]
    // Counters per switch: would (off) / done (on) / errors.
    //   triphouses        [123840-123842] on a trip (Oasis Landing, University) an ordinary house is not for sale as a second home and the family cannot move there.
    //                     Venues, and the holiday homes of a World Adventures town, have their own ways (IsPurchaseableVenue, GetPurchaseableLots) and stay.
    //   machinebaby       [123850-123852] a baby from the time machine also comes when only the father's home has a machine. It joins the mother's family, as in the game.
    //   arcadewatchers    [123860-123862] an order for an arcade game that never got to play does not send the watchers of the running game away.
    //   hopscotchleave    [123870-123872] a Sim who left a hopscotch game no longer counts in the round nor among the winners.
    //   lastparentpupil   [123880-123882] the pupil comes home from boarding school when only a roommate is left at home.
    public static partial class Fixes
    {
        const int kFvt = 123840, kFvm = 123850, kFva = 123860, kFvx = 123870, kFvp = 123880;
        static readonly Type sFvmAlarm = typeof(TimeMachine).GetNestedType("TryForBabyAlarm", kInstAll);
        static readonly FieldInfo sFvmFather = sFvmAlarm == null ? null : sFvmAlarm.GetField("mFatherID", kInstAll), sFvmMother = sFvmAlarm == null ? null : sFvmAlarm.GetField("mMotherID", kInstAll);
        static readonly Type sFvaPlay = typeof(ArcadeMachineBase).GetNestedType("PlayGame", kInstAll), sFvaTable = typeof(CocktailTableArcadeMachine).GetNestedType("PlayGame", kInstAll);
        static readonly Type sFvaWatch = typeof(ArcadeMachineBase).GetNestedType("WatchArcadeMachine", kInstAll), sFvaTableWatch = typeof(CocktailTableArcadeMachine).GetNestedType("Watch", kInstAll);
        static readonly FieldInfo sFvaPlayOn = FvaField(sFvaPlay, "mWillContinue"), sFvaTableOn = FvaField(sFvaTable, "mWillContinue"),
            sFvaPlaySkill = FvaField(sFvaPlay, "mArcadeSkill"), sFvaTableSkill = FvaField(sFvaTable, "mArcadeSkill"),
            sFvaPlayBuff = FvaField(sFvaPlay, "mTechnophobeBuffAdded"), sFvaTableBuff = FvaField(sFvaTable, "mTechnophobeBuffAdded"),
            sFvaRunning = typeof(Sims3.Gameplay.ActorSystems.InteractionQueue).GetField("mRunningInteractions", kInstAll);
        static readonly FieldInfo sFvxQueue = typeof(HopscotchCourt).GetField("mPlayerQueue", kInstAll), sFvxHopped = typeof(HopscotchCourt).GetField("mPlayersWhoHaveHopped", kInstAll),
            sFvxWon = typeof(HopscotchCourt).GetField("mWinningPlayers", kInstAll);

        static FieldInfo FvaField(Type t, string name) { return t == null ? null : t.GetField(name, kInstAll); }

        static void FvqMissing(string what) { AppliedLog().Add("fiveleft: not found: " + what); }

        static void ApplyFiveLeft()
        {
            // not GetPropertiesForSale itself: CloudedVenues swaps that one. PurchaseAdditionalHome, the other caller, is offered in Base and Downtown worlds only
            Patch(typeof(RealEstateData), "IsPurchaseablePrivateLot", new Type[] { typeof(Lot) }, typeof(FvtSaleHook), "SaleHook", "SaleOrig");
            Patch(typeof(RealEstateManager), "GetPrivateLotMoveToLots", Type.EmptyTypes, typeof(FvtMoveHook), "MoveHook", "MoveOrig");

            if (sFvmFather == null || sFvmMother == null) FvqMissing("TimeMachine.TryForBabyAlarm");
            else
            {
                Patch(sFvmAlarm, "FindTimeMachine", new Type[] { typeof(SimDescription) }, typeof(FvmFindHook), "FindHook", "FindOrig");
                Patch(typeof(TimeMachine), "AddTryForBabyAlarm", null, typeof(FvmTryHook), "TryHook", "TryOrig");
            }

            if (sFvaPlayOn == null || sFvaTableOn == null || sFvaPlaySkill == null || sFvaTableSkill == null || sFvaRunning == null
                || sFvaWatch == null || sFvaTableWatch == null) FvqMissing("a field of the arcade PlayGame, the order to watch or the running orders");
            else
            {
                Patch(sFvaPlay, "Cleanup", Type.EmptyTypes, typeof(FvaPlayHook), "CleanupHook", "CleanupOrig");
                Patch(sFvaTable, "Cleanup", Type.EmptyTypes, typeof(FvaTableHook), "CleanupHook", "CleanupOrig");
            }

            Type turn = typeof(HopscotchCourt).GetNestedType("TakeTurn", kInstAll);
            if (turn == null || sFvxQueue == null || sFvxHopped == null || sFvxWon == null) FvqMissing("HopscotchCourt.TakeTurn or a list of the court");
            else Patch(turn, "DoEndOfTurnChecks", Type.EmptyTypes, typeof(FvxTurnHook), "TurnHook", "TurnOrig");

            Patch(typeof(BoardingSchool), "ShouldSimsBeRemovedFromBoardingSchool", new Type[] { typeof(Household) }, typeof(FvpHook), "HomeHook", "HomeOrig");
        }

        // ---- triphouses

        // On a trip: a travel world, and somebody of the family is from elsewhere. Not "the selected Sim": a baby born on the trip belongs to the trip world.
        // A family that really lives in such a world (a mod can do that) is at home there.
        internal static bool FvtAway(Household h)
        {
            if (h == null || !GameUtils.IsAnyTravelBasedWorld()) return false;
            WorldName here = GameUtils.GetCurrentWorld();
            foreach (SimDescription d in h.SimDescriptions) if (d != null && d.HomeWorld != WorldName.Undefined && d.HomeWorld != here) return true;
            return false;
        }

        // May this answer stand? Counts.
        static bool FvtStop(Household h)
        {
            int[] c = PatchCounters();
            try
            {
                if (!FvtAway(h)) return false;
                if (!ShortcutOn("triphouses")) { c[kFvt]++; return false; }
                c[kFvt + 1]++;
                return true;
            }
            catch (Exception) { c[kFvt + 2]++; return false; }
        }

        public class FvtSaleHook
        {
            public static bool SaleHook(Lot l) { return SaleOrig(l) && !FvtStop(Household.ActiveHousehold); }
            public static bool SaleOrig(Lot l) { return false; } // receives RealEstateData.IsPurchaseablePrivateLot
        }

        public class FvtMoveHook
        {
            public List<Lot> MoveHook()
            {
                List<Lot> lots = MoveOrig();
                if (lots != null && lots.Count > 0 && FvtStop(((RealEstateManager)(object)this).OwningHousehold)) lots.Clear();  // a new list at every call
                return lots;
            }
            public List<Lot> MoveOrig() { return null; } // receives RealEstateManager.GetPrivateLotMoveToLots
        }

        // ---- machinebaby

        const int kFvmTries = 64;  // tries remembered, the oldest goes first
        static readonly List<ulong[]> sFvmTries = new List<ulong[]>();  // father, mother, the family played at the time. This session only, not saved.

        static ulong FvmPlayed() { Household h = Household.ActiveHousehold; return h == null ? 0 : h.HouseholdId; }

        static void FvmNote(ulong father, ulong mother, ulong played)
        {
            if (sFvmTries.Count >= kFvmTries) sFvmTries.RemoveAt(0);
            sFvmTries.Add(new ulong[] { father, mother, played });
        }

        // The family that is played gets a child from elsewhere only when it was played at the try. Not known (after a load): no, as the game itself.
        internal static bool FvmTheirs(ulong father, ulong mother, ulong mothersFamily, ulong played)
        {
            if (mothersFamily != played) return true;
            for (int i = sFvmTries.Count - 1; i >= 0; i--)
                if (sFvmTries[i][0] == father && sFvmTries[i][1] == mother) return sFvmTries[i][2] == played;
            return false;
        }

        // The machine at the father's home: a free one first, the callback waits for one in use. null: the game drops the alarm.
        static TimeMachine FvmAtFathers(object alarm, SimDescription mother)
        {
            if (mother == null || mother.Household == null || mother.LotHome == null) return null;
            ulong dad = (ulong)sFvmFather.GetValue(alarm);
            SimDescription father = SimDescription.Find(dad);
            if (father == null || father.LotHome == null || father.LotHome == mother.LotHome) return null;
            if (!FvmTheirs(dad, mother.SimDescriptionId, mother.Household.HouseholdId, FvmPlayed())) return null;
            TimeMachine first = null;
            foreach (TimeMachine m in father.LotHome.GetObjects<TimeMachine>())
            {
                if (m == null || m.HasBeenDestroyed) continue;
                if (!m.InUse) return m;
                if (first == null) first = m;
            }
            return first;
        }

        public class FvmFindHook
        {
            private TimeMachine FindHook(SimDescription motherDescription)
            {
                TimeMachine m = FindOrig(motherDescription);
                if (m != null) return m;
                int[] c = PatchCounters();
                try
                {
                    m = FvmAtFathers(this, motherDescription);
                    if (m == null) return null;
                    if (!ShortcutOn("machinebaby")) { c[kFvm]++; return null; }
                    c[kFvm + 1]++;
                    return m;
                }
                catch (Exception) { c[kFvm + 2]++; return null; }
            }
            private TimeMachine FindOrig(SimDescription motherDescription) { return null; } // receives TimeMachine.TryForBabyAlarm.FindTimeMachine
        }

        public class FvmTryHook
        {
            // timePeriod is TimeMachine.TravelTimePeriod, a private enum: int stands in for it
            private void TryHook(ulong fatherID, ulong motherID, int timePeriod)
            {
                try { FvmNote(fatherID, motherID, FvmPlayed()); } catch (Exception) { PatchCounters()[kFvm + 2]++; }
                TryOrig(fatherID, motherID, timePeriod);
            }
            private void TryOrig(ulong fatherID, ulong motherID, int timePeriod) { } // receives TimeMachine.AddTryForBabyAlarm
        }

        // ---- arcadewatchers

        static Stack<InteractionInstance> FvaRuns(Sim s) { return (Stack<InteractionInstance>)sFvaRunning.GetValue(s.InteractionQueue); }

        // Is another order, which got to play, at work on this machine? mArcadeSkill is set when the Sim stands or sits at the game, mWillContinue when that game is over.
        static bool FvaGameOn(InteractionInstance me, Type play, FieldInfo on, FieldInfo skill)
        {
            Sims3.Gameplay.Abstracts.GameObject machine = me.Target as Sims3.Gameplay.Abstracts.GameObject;
            if (machine == null) return false;
            foreach (Sim s in machine.ReferenceList)
            {
                if (s == null || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in FvaRuns(s))
                    if (i != null && i != me && i.Target == machine && play.IsInstanceOfType(i) && skill.GetValue(i) != null && !(bool)on.GetValue(i) && !i.StandardExitCalled) return true;
            }
            return false;
        }

        // Does this Sim play or watch by another order? That one lets the moodlet run again when it ends. A game that is over left this to the order it pushed.
        static bool FvaBusy(Sim s, InteractionInstance me)
        {
            foreach (InteractionInstance i in FvaRuns(s))
            {
                if (i == null || i == me) continue;
                if (sFvaWatch.IsInstanceOfType(i) || sFvaTableWatch.IsInstanceOfType(i)) return true;
                if (sFvaPlay.IsInstanceOfType(i) && !(bool)sFvaPlayOn.GetValue(i) || sFvaTable.IsInstanceOfType(i) && !(bool)sFvaTableOn.GetValue(i)) return true;
            }
            return false;
        }

        // An order that never played, while another one plays: the game's own mark "goes on" keeps its Cleanup from the watchers. The same mark keeps it from the
        // Technophobe moodlet, so that step is done here, unless the Sim of this order still plays or watches. His next order after a game can be refused with the moodlet still paused.
        static void FvaBefore(InteractionInstance me, Type play, FieldInfo on, FieldInfo skill)
        {
            int[] c = PatchCounters();
            try
            {
                if ((bool)on.GetValue(me) || skill.GetValue(me) != null || !FvaGameOn(me, play, on, skill)) return;
                if (!ShortcutOn("arcadewatchers")) { c[kFva]++; return; }
                Sim s = me.InstanceActor as Sim;
                if (s != null && s.BuffManager != null && (s.InteractionQueue == null || !FvaBusy(s, me))) s.BuffManager.UnpauseBuff(Sims3.Gameplay.ActorSystems.BuffNames.AntiTV);
                on.SetValue(me, true);
                c[kFva + 1]++;
            }
            catch (Exception) { c[kFva + 2]++; }
        }

        public class FvaPlayHook
        {
            public void CleanupHook()
            {
                FvaBefore((InteractionInstance)(object)this, sFvaPlay, sFvaPlayOn, sFvaPlaySkill);
                CleanupOrig();
            }
            public void CleanupOrig() { } // receives ArcadeMachineBase.PlayGame.Cleanup
        }

        public class FvaTableHook
        {
            public void CleanupHook()
            {
                FvaBefore((InteractionInstance)(object)this, sFvaTable, sFvaTableOn, sFvaTableSkill);
                CleanupOrig();
            }
            public void CleanupOrig() { } // receives CocktailTableArcadeMachine.PlayGame.Cleanup
        }

        // ---- hopscotchleave

        static bool FvxOnce(List<Sim> list, Queue<Sim> queue, bool change)
        {
            List<Sim> keep = new List<Sim>();
            foreach (Sim s in list) if (queue.Contains(s) && !keep.Contains(s)) keep.Add(s);
            if (keep.Count == list.Count) return false;
            if (change) { list.Clear(); list.AddRange(keep); }
            return true;
        }

        // Before the game compares the numbers. The Sim who hops is still in the queue here. With one Sim left there is no game to win, the round is void.
        static void FvxBefore(object court)
        {
            int[] c = PatchCounters();
            try
            {
                Queue<Sim> queue = (Queue<Sim>)sFvxQueue.GetValue(court);
                List<Sim> hopped = (List<Sim>)sFvxHopped.GetValue(court), won = (List<Sim>)sFvxWon.GetValue(court);
                bool on = ShortcutOn("hopscotchleave");
                bool left = FvxOnce(hopped, queue, on) | FvxOnce(won, queue, on);
                if (!left) return;
                if (on && queue.Count == 1) won.Clear();
                c[on ? kFvx + 1 : kFvx]++;
            }
            catch (Exception) { c[kFvx + 2]++; }
        }

        public class FvxTurnHook
        {
            private void TurnHook()
            {
                FvxBefore(((InteractionInstance)(object)this).Target);
                TurnOrig();
            }
            private void TurnOrig() { } // receives HopscotchCourt.TakeTurn.DoEndOfTurnChecks
        }

        // ---- lastparentpupil

        // The game's own count once more, without the roommates the game moved in. Only when somebody is at boarding school.
        static bool FvpOnlyRoommates(Household h)
        {
            bool pupil = false;
            // away: a pupil with a body is still being picked up, and the school car asks this same question when it drives off
            foreach (SimDescription d in h.SimDescriptions) if (d != null && d.IsEnrolledInBoardingSchool() && d.CreatedSim == null) { pupil = true; break; }
            if (!pupil) return false;
            foreach (Sim s in h.Sims)
            {
                SimDescription d = s.SimDescription;
                if (!d.ChildOrBelow && !d.IsEnrolledInBoardingSchool() && (!d.IsDead || d.IsPlayableGhost) && !s.IsDying() && !(s.CurrentInteraction is Sims3.Gameplay.Objects.Urnstone.ReturnToGrave)
                    && !Household.RoommateManager.IsNPCRoommate(d)) return false;
            }
            return true;
        }

        public class FvpHook
        {
            public static bool HomeHook(Household household)
            {
                if (HomeOrig(household)) return true;
                int[] c = PatchCounters();
                try
                {
                    if (!FvpOnlyRoommates(household)) return false;
                    if (!ShortcutOn("lastparentpupil")) { c[kFvp]++; return false; }
                    c[kFvp + 1]++;
                    return true;
                }
                catch (Exception) { c[kFvp + 2]++; return false; }
            }
            public static bool HomeOrig(Household household) { return false; } // receives BoardingSchool.ShouldSimsBeRemovedFromBoardingSchool
        }
    }
}
