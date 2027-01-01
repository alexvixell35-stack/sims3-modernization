using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Packs that forget each other (docs/12719). Four switches, all ON by default (EA bugs). No tuning change, nothing new in a save.
    //
    //   stakeouthuman   Ambitions + Pets: the two a private investigator watches on a stakeout are drawn from all residents, cats, dogs and horses too
    //   dreampodrest    Into the Future: a night in the dream pod gives no Well Rested, no morning moodlet of a trait and no sore muscles
    //   broomfriend     Supernatural: the hidden broom of a witch counts as her own vehicle, so she never brings a classmate home and is never invited
    //   notentmonster   Supernatural + tents, igloo: the list of beds without monsters names a class no real tent has
    //
    // Applied before ApplyCarpoolRides on purpose: there PickUpYoungsters is swapped too, and that hook has to see the finished list.
    public static partial class Fixes
    {
        const int kShu = 123620;  // stakeouts with an animal (off) / with the animals left out (on) / errors
        const int kDpr = 123630;  // Well Rested refused, mornings with something due (off) / Well Rested given, such mornings served (on) / errors
        const int kBrfdqc = 123640;  // times the friends were not asked about (off) / asked about (on) / errors
        const int kNtm = 123650;  // tents with monsters (off) / without (on) / errors
        const BindingFlags kRgsStat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        delegate bool RgsShouldAdd(BuffManager bm, MoodAxis axis, int mood);
        static readonly MethodInfo sDprBase = typeof(Buff).GetMethod("ShouldAdd", kInstAll);
        static readonly FieldInfo sDprStart = typeof(BedDreamPod.DreamPodSleep).GetField("mInteractionStartTime", kInstAll),
            sBrfdqcAsked = typeof(School).GetField("mCheckedForVisitingToday", kInstAll);
        static readonly Type sNtmOrder = typeof(Bed).Assembly.GetType("Sims3.Gameplay.Objects.Beds.CheckForMonsters");
        static readonly string[] kDprNumbers = { "kBadNightSleepBuffChance", "kUnluckyTraitHoursToGainBuff", "kFeelingUnluckySleepBuffChance", "kLuckyTraitHoursToGainBuff", "kFeelingLuckySleepBuffChance",
            "kGrumpyTraitHoursToGainBuff", "kOutOfSortsSleepBuffChance", "kUnstableTraitHoursToGainBuff", "kUnstableSleepBuffChanceCeiling" };

        static void ApplyRightSims()
        {
            if (Patch(typeof(Household), "AllSimsLivingInWorld", Type.EmptyTypes, typeof(ShuListHook), "ListHook", "ListOrig"))
                Patch(typeof(PrivateEyeInteractions.Stakeout), "InitiateCrimeToWitness", new Type[] { typeof(StakeoutInteractionCompleteListener) }, typeof(ShuHook), "CrimeHook", "CrimeOrig");

            bool numbers = true;
            foreach (string n in kDprNumbers) if (typeof(BedSleep).GetField(n, kRgsStat) == null) { numbers = false; AppliedLog().Add("dreampodrest: not found: BedSleep." + n); }
            if (sDprBase == null || sDprStart == null) AppliedLog().Add("dreampodrest: not found: Buff.ShouldAdd or DreamPodSleep.mInteractionStartTime");
            else if (numbers)
            {
                Patch(typeof(BuffWellRested), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(DprRestHook), "ShouldHook", "ShouldOrig");
                Patch(typeof(BuffWellRested), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(DprRestHook), "AddHook", "AddOrig");
                Patch(typeof(TeenMoodSwings), "TryToGiveMoodSwing", new Type[] { typeof(Sim) }, typeof(DprWakeHook), "SwingHook", "SwingOrig");
            }

            if (sBrfdqcAsked == null) AppliedLog().Add("broomfriend: not found: School.mCheckedForVisitingToday");
            else Patch(typeof(School), "PickUpYoungsters", new Type[] { typeof(Lot), typeof(Lot), typeof(bool), typeof(CASAgeGenderFlags) }, typeof(BrfdqcHook), "PickHook", "PickOrig");

            if (sNtmOrder == null) AppliedLog().Add("notentmonster: not found: CheckForMonsters");
            else Patch(sNtmOrder, "TypeIsRestricted", new Type[] { typeof(Type) }, typeof(NtmTypeHook), "TypeHook", "TypeOrig");
            Patch(typeof(Bed), "IsSimScaredOfThisBed", new Type[] { typeof(Sim), typeof(Bed), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(NtmScaredHook), "ScaredHook", "ScaredOrig");
        }

        // ---- stakeouthuman -----------------------------------------------------------------------------------------------

        static bool sShuDraws;     // the two are drawn right now, by the task sShuTask; EA's draw never waits
        static ulong sShuTask;
        static bool sShuLeftOut;   // an animal was left out of this draw

        public class ShuHook
        {
            // A Sim the case asks for, and its rule about jobs, stay EA's. With nobody left EA's own "no candidate" follows.
            public bool CrimeHook(StakeoutInteractionCompleteListener listener)
            {
                bool r;
                sShuLeftOut = false;
                try
                {
                    if (ShortcutOn("stakeouthuman")) { sShuTask = Simulator.CurrentTask.Value; sShuDraws = true; }
                    r = CrimeOrig(listener);
                }
                finally { sShuDraws = false; }
                try
                {
                    PrivateEyeInteractions.BeSketchy b = ((PrivateEyeInteractions.Stakeout)(object)this).Sketchy;
                    if (sShuLeftOut) PatchCounters()[kShu + 1]++;
                    else if (!ShortcutOn("stakeouthuman") && b != null && (!b.Actor.IsHuman || !b.Target.IsHuman)) PatchCounters()[kShu]++;
                }
                catch (Exception) { PatchCounters()[kShu + 2]++; }
                return r;
            }
            public bool CrimeOrig(StakeoutInteractionCompleteListener listener) { return false; } // receives Stakeout.InitiateCrimeToWitness (or the hook of privateeyecase)
        }

        static List<SimDescription> ShuPeople(List<SimDescription> all)
        {
            List<SimDescription> people = new List<SimDescription>(all.Count);
            foreach (SimDescription d in all) if (d.IsHuman) people.Add(d); else if (d.CreatedSim != null && d.TeenOrAbove) sShuLeftOut = true;
            return people;
        }

        public class ShuListHook
        {
            public static List<SimDescription> ListHook()
            {
                List<SimDescription> all = ListOrig();
                if (!sShuDraws || all == null || Simulator.CurrentTask.Value != sShuTask) return all;
                try { return ShuPeople(all); }
                catch (Exception) { PatchCounters()[kShu + 2]++; return all; }
            }
            public static List<SimDescription> ListOrig() { return null; } // receives Household.AllSimsLivingInWorld
        }

        // ---- dreampodrest ------------------------------------------------------------------------------------------------

        static BedDreamPod.DreamPodSleep DprSleep(Sim s) { return s == null ? null : s.CurrentInteraction as BedDreamPod.DreamPodSleep; }

        static float DprNumber(string name) { return Convert.ToSingle(typeof(BedSleep).GetField(name, kRgsStat).GetValue(null)); }

        // BedSleep.GetChanceToBeUnstable: the worse the mood, the likelier.
        internal static float DprUnstable(int mood, float top, float bottom) { return mood >= top ? 0f : 1f - (mood + Math.Abs(bottom)) / (top + Math.Abs(bottom)); }

        // EA's own list from BedSleep.Run.
        static GrantBuffChance[] DprChances(Sim a, BedDreamPod pod)
        {
            return new GrantBuffChance[]
            {
                new GrantBuffChance(BuffNames.BadNightSleep, pod.GetOriginForBuff(BuffNames.BadNightSleep), 0f, pod.TuningBed.GivesBadNightsSleep ? DprNumber("kBadNightSleepBuffChance") : 0f,
                    new BuffNames[] { BuffNames.WellRested, BuffNames.BadNightSleep }),
                new GrantBuffChance(TraitNames.Unlucky, BuffNames.FeelingUnlucky, Origin.FromUnluckyTrait, DprNumber("kUnluckyTraitHoursToGainBuff"), DprNumber("kFeelingUnluckySleepBuffChance")),
                new GrantBuffChance(TraitNames.Lucky, BuffNames.FeelingLucky, Origin.FromLuckyTrait, DprNumber("kLuckyTraitHoursToGainBuff"), DprNumber("kFeelingLuckySleepBuffChance")),
                new GrantBuffChance(TraitNames.Grumpy, BuffNames.OutOfSorts, Origin.FromGrumpyTrait, DprNumber("kGrumpyTraitHoursToGainBuff"), DprNumber("kOutOfSortsSleepBuffChance")),
                new GrantBuffChance(TraitNames.Unstable, BuffNames.FeelingOutOfSorts, Origin.FromUnstableTrait, DprNumber("kUnstableTraitHoursToGainBuff"),
                    DprUnstable(a.MoodManager.MoodValue, DprNumber("kUnstableSleepBuffChanceCeiling"), MoodManager.kMoodMinValue))
            };
        }

        public class DprRestHook
        {
            public bool ShouldHook(BuffManager bm, MoodAxis axis, int mood)
            {
                if (ShouldOrig(bm, axis, mood)) return true;
                try
                {
                    // refused: only because the order in the pod does not carry EA's mark for sleeping?
                    if (DprSleep(bm.Actor) == null || bm.Actor.SimDescription.IsMummy || !((RgsShouldAdd)Bind(typeof(RgsShouldAdd), this, sDprBase))(bm, axis, mood)) return false;
                    if (ShortcutOn("dreampodrest")) return true;
                    PatchCounters()[kDpr]++;
                }
                catch (Exception) { PatchCounters()[kDpr + 2]++; }
                return false;
            }
            public bool ShouldOrig(BuffManager bm, MoodAxis axis, int mood) { return false; } // receives BuffWellRested.ShouldAdd

            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                try
                {
                    BedDreamPod.DreamPodSleep i = DprSleep(bm.Actor);
                    if (i != null && i.Target != null && ShortcutOn("dreampodrest"))
                    {
                        i.Target.UpdateWellRestedBuffBase(bm.Actor, bi);  // the strength of this bed, as for a Sim in any other
                        PatchCounters()[kDpr + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpr + 2]++; }
                AddOrig(bm, bi, travelReaddition);
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffWellRested.OnAddition
        }

        // For the counters: sore muscles to come, or a moodlet whose trait and hours are there (EA's tests, without the roll of the dice).
        static bool DprDue(Sim s, float slept, GrantBuffChance[] chances)
        {
            if (s.AddSoreBuff) return true;
            foreach (GrantBuffChance g in chances)
            {
                if (g.ChanceToGrant <= 0f || slept < g.HoursToGrant * 60f || (g.HasRequiredTrait && !s.TraitManager.HasElement(g.RequiredTrait))) continue;
                bool barred = false;
                if (g.ExcludedBuffs != null) foreach (BuffNames b in g.ExcludedBuffs) if (s.BuffManager.HasElement(b)) barred = true;
                if (!barred) return true;
            }
            return false;
        }

        static void DprWake(Sim s)
        {
            BedDreamPod.DreamPodSleep i = DprSleep(s);
            if (i == null || i.Target == null) return;
            float slept = SimClock.ElapsedTime(TimeUnit.Minutes, (DateAndTime)sDprStart.GetValue(i));
            GrantBuffChance[] chances = DprChances(s, i.Target);
            bool due = DprDue(s, slept, chances);
            if (!ShortcutOn("dreampodrest")) { if (due) PatchCounters()[kDpr]++; return; }
            s.GrantBuffsAfterSleeping(slept, chances);
            if (due) PatchCounters()[kDpr + 1]++;
        }

        // A bed gives the morning moodlets right before it asks for the mood swing of a teen. DreamPodSleep.Run asks too, once, after the sleep, and only there.
        public class DprWakeHook
        {
            public static bool SwingHook(Sim sim)
            {
                try { DprWake(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpr + 2]++; }
                return SwingOrig(sim);
            }
            public static bool SwingOrig(Sim sim) { return false; } // receives TeenMoodSwings.TryToGiveMoodSwing
        }

        // ---- broomfriend -------------------------------------------------------------------------------------------------

        // The broom of the witch trait, when the pupil carries no other vehicle. A broom or bike one can see is the player's choice.
        static IOwnableVehicle BrfdqcBroom(Sim s)
        {
            if (s.Inventory == null || s.Inventory.Find<IOwnableVehicle>(delegate(IGameObject v, object data) { return !(v is BoatOwnable) && !(v is IHiddenInInventory); }) != null) return null;
            return s.Inventory.Find<IOwnableVehicle>(delegate(IGameObject v, object data) { return !(v is BoatOwnable) && v is IHiddenInInventory; });
        }

        static InteractionInstance BrfdqcRide(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is CarOwnable.GoHome) return i;
            return null;
        }

        static List<Sim> BrfdqcHaveRide()
        {
            List<Sim> have = new List<Sim>();
            if (Sim.ActiveActor != null && Sim.ActiveActor.Household != null)
                foreach (Sim s in Sim.ActiveActor.Household.Sims) if (s.School != null && BrfdqcRide(s) != null) have.Add(s);
            return have;
        }

        // Is this a pupil EA has just told to fly home, and still without an answer about friends? paired: her guest is waiting for the bus.
        static bool BrfdqcDue(Sim s, Lot start, bool here, CASAgeGenderFlags age, List<Sim> list, List<Sim> had, out bool paired)
        {
            School c = s.School;
            paired = c != null && c.SimToBringOver != null;
            if (c == null || s.SimDescription.Age != age || (s.LotCurrent != start && here) || c.SimToVisit != null || list.Contains(s) || had.Contains(s) || BrfdqcBroom(s) == null) return false;
            if (AfterschoolActivity.HasAfterschoolActivityOnDays(s, SimClock.CurrentDayOfWeek)) return false;
            return paired || !((bool)sBrfdqcAsked.GetValue(c) || c.CurentDetentionStatus != School.DetentionStatus.NoDetention || s.BuffManager.HasElement(BuffNames.Grounded)
                || s.CurrentInteraction is Sims3.Gameplay.Core.GoHome);
        }

        // Takes back the ride EA has just put in her queue. It has not begun: the bus asks from its own task.
        static bool BrfdqcStay(Sim s)
        {
            InteractionInstance i = BrfdqcRide(s);
            if (i == null) return false;
            s.InteractionQueue.CancelInteraction(i, false);
            return true;
        }

        public class BrfdqcHook
        {
            public List<Sim> PickHook(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age)
            {
                List<Sim> had = null;  // who was to ride home before the bus asked: an order of the player, or the broom of a day without friends
                try { had = BrfdqcHaveRide(); }
                catch (Exception) { PatchCounters()[kBrfdqc + 2]++; }
                List<Sim> list = PickOrig(startLot, destLot, bCheckCurrentLot, age);
                try
                {
                    if (list == null || had == null || Sim.ActiveActor == null || Sim.ActiveActor.Household == null) return list;
                    List<Sim> sims = Sim.ActiveActor.Household.Sims;  // by index: no enumerator in a frame that can be saved asleep (the invitation asks the player)
                    for (int n = 0; n < sims.Count; n++)
                    {
                        Sim s = sims[n];
                        bool paired;
                        if (!BrfdqcDue(s, startLot, bCheckCurrentLot, age, list, had, out paired)) continue;
                        if (!ShortcutOn("broomfriend")) { if (!paired) PatchCounters()[kBrfdqc]++; continue; }
                        School school = s.School;
                        bool rode = BrfdqcStay(s);
                        if (!paired)
                        {
                            school.FriendsAfterSchool();
                            PatchCounters()[kBrfdqc + 1]++;
                        }
                        if (school.SimToVisit != null || s.HasBeenDestroyed) continue;  // she goes along with her friend
                        if (school.SimToBringOver != null)
                        {
                            list.Add(s);
                            list.Add(school.SimToBringOver);
                        }
                        else if (rode)  // no friend today: home on the broom, as EA has it
                            s.InteractionQueue.AddAfterCheckingForDuplicates(CarOwnable.GoHome.Singleton.CreateInstance(BrfdqcBroom(s), s, s.InheritedPriority(), false, true));
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBrfdqc + 2]++; }
                return list;
            }
            public List<Sim> PickOrig(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age) { return null; } // receives School.PickUpYoungsters
        }

        // ---- notentmonster -----------------------------------------------------------------------------------------------

        // EA's list (upper bunk, loft bed, tent) with the kinds made from them, and the igloo, which came later.
        internal static bool NtmNoMonsters(Type t) { return t != null && (typeof(Tent).IsAssignableFrom(t) || typeof(Igloo).IsAssignableFrom(t) || typeof(BunkBedUpper).IsAssignableFrom(t) || typeof(LoftBed).IsAssignableFrom(t)); }

        static bool NtmOut(Type t)
        {
            try
            {
                if (!NtmNoMonsters(t)) return false;
                bool on = ShortcutOn("notentmonster");
                PatchCounters()[on ? kNtm + 1 : kNtm]++;
                return on;
            }
            catch (Exception) { PatchCounters()[kNtm + 2]++; return false; }
        }

        public class NtmTypeHook
        {
            public static bool TypeHook(Type toCheck) { return TypeOrig(toCheck) || NtmOut(toCheck); }
            public static bool TypeOrig(Type toCheck) { return false; } // receives CheckForMonsters.TypeIsRestricted
        }

        public class NtmScaredHook
        {
            // A Sim who found one under a tent before this fix may sleep there again.
            public static bool ScaredHook(Sim actor, Bed target, ref GreyedOutTooltipCallback greyedOutCallback)
            {
                GreyedOutTooltipCallback was = greyedOutCallback;
                if (!ScaredOrig(actor, target, ref greyedOutCallback)) return false;
                if (!NtmOut(target.GetType())) return true;
                greyedOutCallback = was;
                return false;
            }
            public static bool ScaredOrig(Sim actor, Bed target, ref GreyedOutTooltipCallback greyedOutCallback) { return false; } // receives Bed.IsSimScaredOfThisBed
        }
    }
}
