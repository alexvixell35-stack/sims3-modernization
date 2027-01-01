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
    // Harness checks of RightSims.cs (docs/12719). Real: EA's draw of a stakeout, a sleep in a dream pod from the order to the morning, the bus asking for its
    // pupils, real tents. Forced: pets in town, Energy, one trait, chances of 100 %, a pupil and a classmate who count as standing on one lot away from home. Test game only, never saved.
    public static partial class Fixes
    {
        delegate bool RgsCrime(StakeoutInteractionCompleteListener listener);
        delegate List<Sim> RgsPick(Lot start, Lot dest, bool here, CASAgeGenderFlags age);
        delegate bool RgsType(Type t);
        delegate string RgsStep(string what, Sim me);

        static object RgsCheck(string sw, string what, int slot, RgsStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else line += step(what, me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static void RgsZero(int slot) { int[] c = PatchCounters(); for (int i = 0; i < 3; i++) c[slot + i] = 0; }
        static string RgsVerdict(string sw, int slot, bool bad, bool good)
        {
            int[] c = PatchCounters();
            return "; verdict: " + (c[slot + 2] != 0 ? "WRONG" : bad && !ShortcutOn(sw) && c[slot] > 0 && c[slot + 1] == 0 ? "BROKEN" : good && ShortcutOn(sw) && c[slot + 1] > 0 && c[slot] == 0 ? "FIXED" : "WRONG");
        }

        // ---- stakeouthuman: 100 stakeouts are set up by EA's own method, each crime is called off at once ----------------

        static readonly List<SimDescription> sShuPets = new List<SimDescription>();

        static int ShuGrownPets(Household mine)
        {
            int n = 0;
            foreach (SimDescription d in Household.AllSimsLivingInWorld()) if (d.Household != mine && !d.IsHuman && d.CreatedSim != null && d.TeenOrAbove) n++;
            return n;
        }

        static void ShuClean()
        {
            foreach (SimDescription d in sShuPets)
            {
                if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) d.CreatedSim.Destroy();
                if (d.Household != null) d.Household.Remove(d);
            }
            sShuPets.Clear();
        }

        static string ShuForce(string what, Sim me)
        {
            if (what != "force") { ShuClean(); return "pets taken away"; }
            ShuClean();
            try
            {
                foreach (Household h in Household.GetHouseholdsLivingInWorld())
                {
                    if (sShuPets.Count >= 6) break;
                    if (h == me.Household || h.LotHome == null || h.AllSimDescriptions.Count > 6) continue;
                    SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                    if (d == null) return "the game makes no pets (Pets not installed?); verdict: SETUP";
                    d.FirstName = "Case"; d.LastName = h.Name;
                    h.Add(d);
                    sShuPets.Add(d);
                    d.Instantiate(h.LotHome.EntryPoint());
                }
                int pets = ShuGrownPets(me.Household);
                if (pets < 4) return "only " + pets + " grown pets of other households in town; verdict: SETUP";
                RgsZero(kShu);
                PrivateEyeInteractions.Stakeout st = PrivateEyeInteractions.Stakeout.Singleton.CreateInstance(me.LotHome, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as PrivateEyeInteractions.Stakeout;
                if (st == null) return "no stakeout order; verdict: SETUP";
                RgsCrime crime = (RgsCrime)Bind(typeof(RgsCrime), st, typeof(PrivateEyeInteractions.Stakeout).GetMethod("InitiateCrimeToWitness", kInstAll));
                int drawn = 0, animals = 0;
                for (int i = 0; i < 100; i++)
                {
                    st.Sketchy = null;
                    crime(null);
                    PrivateEyeInteractions.BeSketchy b = st.Sketchy;
                    if (b == null) continue;
                    drawn++;
                    if (!b.Actor.IsHuman || !b.Target.IsHuman) animals++;
                    b.Actor.InteractionQueue.CancelInteraction(b, false);
                }
                int after = ShuGrownPets(me.Household);
                string line = "pets to choose from True, in EA's list for others still all of them " + (after == pets) + "; 100 stakeouts: two to watch " + (drawn == 100 ? "every time" : drawn + " times") + ", an animal among them " + (animals > 0);
                return line + RgsVerdict("stakeouthuman", kShu, drawn == 100 && animals > 0 && after == pets, drawn == 100 && animals == 0 && after == pets);
            }
            finally { ShuClean(); }
        }

        public static object StakeoutHumanCheck(string what) { return RgsCheck("stakeouthuman", what, kShu, ShuForce); }

        // ---- dreampodrest: make (pod, lie down), start (sleep at Energy 90), look (in the morning; a broken night is slept again), clean ---

        static BedDreamPod sDprPod;
        static Sim sDprSim;
        static int sDprAgain;
        static InteractionInstance sDprOrder;
        static bool sDprGaveTrait, sDprSet, sDprHeld;
        static float sDprChance, sDprHours, sDprWoke;   // Energy at the moment the sleep ended, -1 before
        static string sDprEnd = "";                     // how the last sleep ended

        static FieldInfo DprField(string n) { return typeof(BedSleep).GetField(n, kRgsStat); }
        static Dictionary<ulong, Trait> DprTraits(Sim s) { return (Dictionary<ulong, Trait>)typeof(TraitManager).BaseType.GetField("mValues", kInstAll).GetValue(s.TraitManager); }

        static void DprLie()
        {
            sDprSim.InteractionQueue.CancelAllInteractions();
            if (!sDprHeld) { sDprSim.Autonomy.IncrementAutonomyDisabled(); sDprHeld = true; }   // nothing of her own between the orders
            sDprSim.Motives.MaxEverything();
            GlobalFunctions.PlaceAtGoodLocation(sDprSim, new World.FindGoodLocationParams(sDprPod.Position), false);
            InteractionDefinition lie = (InteractionDefinition)typeof(BedDreamPod).Assembly.GetType("Sims3.Gameplay.Objects.Beds.EnterRelaxing").GetField("Singleton", kRgsStat).GetValue(null);
            sDprSim.InteractionQueue.Add(lie.CreateInstance(sDprPod, sDprSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }

        // The night from the start, also after one that was broken off: that one may have given a part of the moodlets already.
        static bool DprSleepNow(Sim a)
        {
            a.BuffManager.RemoveElement(BuffNames.WellRested);
            a.BuffManager.RemoveElement(BuffNames.FeelingLucky);
            a.BuffManager.RemoveElement(BuffNames.FeelingUnlucky);
            a.BuffManager.RemoveElement(BuffNames.Sore);
            a.AddSoreBuff = true;
            a.Motives.SetValue(CommodityKind.Energy, 90f);
            RgsZero(kDpr);
            sDprWoke = -1f;
            sDprEnd = "never begun";
            DateAndTime told = SimClock.CurrentTime();
            sDprOrder = BedDreamPod.DreamPodSleep.Singleton.CreateInstanceWithCallbacks(sDprPod, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true,
                delegate { sDprEnd = "began after " + SimClock.ElapsedTime(TimeUnit.Minutes, told).ToString("0") + " min"; },
                delegate(Sim s, float x) { DprEnded(s, "slept out", told); }, delegate(Sim s, float x) { DprEnded(s, "broken off", told); });
            if (a.InteractionQueue.Add(sDprOrder)) return true;
            sDprOrder = null;
            return false;
        }

        // EA calls this while the queue takes the order out: the reason of the end is still there.
        static void DprEnded(Sim s, string how, DateAndTime told)
        {
            if (s == null || s != sDprSim || sDprPod == null) return;
            sDprWoke = s.Motives.GetValue(CommodityKind.Energy);
            sDprEnd += ", " + how + " after " + SimClock.ElapsedTime(TimeUnit.Minutes, told).ToString("0") + " min at Energy " + sDprWoke.ToString("0.0") + ", reason " + s.ExitReason
                + ", in the pod " + (sDprPod.GetPartContaining(s) != null) + ", posture " + (s.Posture == null ? "none" : s.Posture.GetType().Name)
                + ", pod at " + sDprPod.Position.x.ToString("0") + "/" + sDprPod.Position.z.ToString("0") + " level " + sDprPod.Level + " room " + sDprPod.RoomId + ", does " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name)
                + ", light sleeper " + s.TraitManager.HasElement(TraitNames.LightSleeper) + ", next order " + DprNext(s);
            DiagLine("dreampodrest sleep: " + sDprEnd);
        }

        static string DprNext(Sim s)
        {
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q != sDprOrder) return q.GetType().Name;
            return "none";
        }

        static bool DprGoing(Sim a)
        {
            foreach (InteractionInstance q in a.InteractionQueue.InteractionList) if (q.Target == sDprPod) return true;
            return false;
        }

        static void DprClean()
        {
            if (sDprSet)
            {
                DprField("kFeelingLuckySleepBuffChance").SetValue(null, sDprChance);
                DprField("kLuckyTraitHoursToGainBuff").SetValue(null, sDprHours);
            }
            sDprSet = false;
            if (sDprSim != null && !sDprSim.HasBeenDestroyed)
            {
                if (sDprHeld) sDprSim.Autonomy.DecrementAutonomyDisabled();
                if (sDprGaveTrait) DprTraits(sDprSim).Remove((ulong)TraitNames.Lucky);
                sDprSim.InteractionQueue.CancelAllInteractions();
                sDprSim.AddSoreBuff = false;
                sDprSim.BuffManager.RemoveElement(BuffNames.Sore);
                sDprSim.BuffManager.RemoveElement(BuffNames.FeelingLucky);
                sDprSim.BuffManager.RemoveElement(BuffNames.WellRested);
                if (sDprPod != null && sDprPod.GetPartContaining(sDprSim) != null) sDprSim.SetObjectToReset();
            }
            sDprGaveTrait = sDprHeld = false;
            sDprOrder = null;
            sDprAgain = 0;
            sDprEnd = "";
            if (sDprPod != null && !sDprPod.HasBeenDestroyed) sDprPod.Destroy();
            sDprPod = null;
            sDprSim = null;
        }

        static string DprForce(string what, Sim me)
        {
            if (what == "clean") { DprClean(); return "pod taken away"; }
            if (what == "make")
            {
                DprClean();
                foreach (Sim s in me.Household.Sims)
                    if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsMummy && s.LotCurrent == s.LotHome && (sDprSim == null || s == me)) sDprSim = s;
                if (sDprSim == null) return "no grown Sim of the family at home; verdict: SETUP";
                sDprPod = GlobalFunctions.CreateObjectOutOfWorld("dreamPod", ProductVersion.EP11) as BedDreamPod;
                if (sDprPod == null) return "no dream pod (Into the Future not installed?); verdict: SETUP";
                if (!GlobalFunctions.PlaceAtGoodLocation(sDprPod, new World.FindGoodLocationParams(me.LotHome.GetRandomPosition(false, true)), false)) return "no room for the pod; verdict: SETUP";
                DprLie();
                return "pod ready True";
            }
            if (sDprSim == null || sDprPod == null) return "run make first; verdict: SETUP";
            Sim a = sDprSim;
            if (what == "start")
            {
                if (sDprOrder != null) return "at the pod: sleep ordered True";
                if (sDprPod.GetPartContaining(a) == null)
                {
                    bool going = DprGoing(a);
                    if (!going)
                    {
                        if (!sDprPod.InUse) GlobalFunctions.PlaceAtGoodLocation(sDprPod, new World.FindGoodLocationParams(a.LotHome.GetRandomPosition(false, true)), false);
                        DprLie();
                    }
                    return "at the pod: lies in it False, told again " + !going + "; does now: " + (a.CurrentInteraction == null ? "nothing" : a.CurrentInteraction.GetType().Name);
                }
                if (!a.TraitManager.HasElement(TraitNames.Lucky))
                {
                    DprTraits(a).Add((ulong)TraitNames.Lucky, TraitManager.GetTraitFromDictionary(TraitNames.Lucky));  // past the limit of traits, which refuses without a word
                    sDprGaveTrait = true;
                }
                if (!sDprSet)   // not the test's own numbers, when the order was refused the first time
                {
                    sDprChance = (float)DprField("kFeelingLuckySleepBuffChance").GetValue(null);
                    sDprHours = (float)DprField("kLuckyTraitHoursToGainBuff").GetValue(null);
                }
                sDprSet = true;
                DprField("kFeelingLuckySleepBuffChance").SetValue(null, 1f);
                DprField("kLuckyTraitHoursToGainBuff").SetValue(null, 0f);
                bool taken = DprSleepNow(a), lucky = a.TraitManager.HasElement(TraitNames.Lucky);
                return "at the pod: sleep ordered " + taken + (lucky ? "" : ", Lucky False");
            }
            if (!sDprSet) return "the sleep was never ordered; verdict: SETUP";
            if (sDprOrder != null && (a.InteractionQueue.HasInteraction(sDprOrder) || a.CurrentInteraction == sDprOrder))
                return "still asleep " + a.IsSleeping + ", Energy " + a.Motives.GetValue(CommodityKind.Energy).ToString("0") + ", tries before " + sDprAgain;
            if (sDprOrder != null && sDprWoke < 93f)
            {
                // somebody or something got her up, or she never fell asleep: out of everything first, then into the pod again as in make
                string line = "woke up at Energy " + sDprWoke.ToString("0") + " (" + sDprEnd + "), reset " + ++sDprAgain;
                sDprOrder = null;
                a.SetObjectToReset();
                return line + "; verdict: SETUP";
            }
            if (sDprOrder == null)
            {
                bool lies = sDprPod.GetPartContaining(a) != null, told = false;
                if (lies) told = DprSleepNow(a);
                else if (!DprGoing(a))
                {
                    if (!sDprPod.InUse) GlobalFunctions.PlaceAtGoodLocation(sDprPod, new World.FindGoodLocationParams(a.LotHome.GetRandomPosition(false, true)), false);   // another place
                    DprLie();
                }
                return "back to bed " + sDprAgain + ": lies in the pod " + lies + ", sleep ordered " + told + ", last: " + sDprEnd + "; verdict: SETUP";
            }
            BuffInstance rest = a.BuffManager.GetElement(BuffNames.WellRested);
            bool strong = rest != null && rest.EffectValue == sDprPod.TuningBed.WellRestedStrength, luck = a.BuffManager.HasElement(BuffNames.FeelingLucky), sore = a.BuffManager.HasElement(BuffNames.Sore);
            return "woke up rested True: Well Rested " + (rest != null) + ", as strong as the bed " + strong + ", Feeling Lucky " + luck + ", sore muscles " + sore + ", still to come " + a.AddSoreBuff
                + RgsVerdict("dreampodrest", kDpr, rest == null && !luck && !sore && a.AddSoreBuff, strong && luck && sore && !a.AddSoreBuff && PatchCounters()[kDpr + 1] == 2);
        }

        public static object DreamPodRestCheck(string what) { return RgsCheck("dreampodrest", what, kDpr, DprForce); }

        // ---- broomfriend: the bus asks three times: no vehicle, the hidden broom, the hidden broom and a bicycle ------------

        static string BrfdqcAsk(Sim kid, Sim mate, Lot away, out bool friend, out bool bus, out bool ride)
        {
            School c = kid.School;
            c.SimToBringOver = null; c.SimToVisit = null;
            mate.School.SimToBringOver = null; mate.School.SimToVisit = null;
            sBrfdqcAsked.SetValue(c, false);
            List<Sim> list = ((RgsPick)Bind(typeof(RgsPick), c, typeof(School).GetMethod("PickUpYoungsters", kInstAll)))(away, null, true, kid.SimDescription.Age);  // true: only who is on that lot, so no brother or sister
            InteractionInstance r = BrfdqcRide(kid);
            friend = c.SimToBringOver == mate && mate.School.SimToVisit == kid;
            bus = list != null && list.Contains(kid) && (!friend || list.Contains(mate));
            ride = r != null;
            if (r != null) kid.InteractionQueue.CancelInteraction(r, false);
            return "friend " + friend + " bus " + bus + " rides " + ride;
        }

        // A lot that is home to neither of them and where nobody of the family is: at home the game refuses the order to ride home.
        static Lot BrfdqcAway(Sim kid, Sim mate)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l == kid.LotHome || l == mate.LotHome) continue;
                bool taken = false;
                foreach (Sim s in kid.Household.Sims) if (s.LotCurrent == l) taken = true;
                if (!taken) return l;
            }
            return null;
        }

        // Would the game take the order to ride home that PickUpYoungsters gives?
        static bool BrfdqcCanRide(Sim kid, GameObject v)
        {
            return CarOwnable.GoHome.Singleton.CreateInstance(v, kid, kid.InheritedPriority(), false, true).Test();
        }

        static string BrfdqcForce(string what, Sim me)
        {
            Sim kid = null, mate = null;
            string why = "";
            foreach (Sim s in me.Household.Sims)
            {
                if (s.School == null || kid != null) continue;
                if (s.Inventory.Find<IOwnableVehicle>() != null) { why += " has a vehicle already;"; continue; }
                if (s.School.CurentDetentionStatus != School.DetentionStatus.NoDetention) { why += " detention;"; continue; }
                if (s.BuffManager.HasElement(BuffNames.Grounded)) { why += " grounded;"; continue; }
                if (AfterschoolActivity.HasAfterschoolActivityOnDays(s, SimClock.CurrentDayOfWeek)) { why += " club today;"; continue; }
                if (BrfdqcRide(s) != null || s.CurrentInteraction is Sims3.Gameplay.Core.GoHome || s.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.Core.GoHome.Singleton)) { why += " on the way home;"; continue; }
                kid = s;
            }
            if (kid == null) return "no pupil in the family who can be used:" + why + " verdict: SETUP";
            foreach (SimDescription d in Household.AllSimsLivingInWorld())
                if (d.IsHuman && d.CreatedSim != null && d.Household != me.Household && d.LotHome != null && d.LotHome != kid.LotHome && d.CreatedSim.School != null) { mate = d.CreatedSim; break; }
            if (mate == null) return "no pupil of another household in the world; verdict: SETUP";

            Lot away = BrfdqcAway(kid, mate);
            if (away == null) return "no lot without the family; verdict: SETUP";

            School c = kid.School, m = mate.School;
            FieldInfo lot = typeof(GameObject).GetField("mLotCurrent", kInstAll);
            object lotWas = lot.GetValue(mate), kidLotWas = lot.GetValue(kid), askedWas = sBrfdqcAsked.GetValue(c);
            Sim over = c.SimToBringOver, visit = c.SimToVisit, mOver = m.SimToBringOver, mVisit = m.SimToVisit;
            float chance = c.SchoolTuning.BringSomeoneHomeChance;
            List<SimDescription> mates = new List<SimDescription>(c.Coworkers);
            List<GameObject> made = new List<GameObject>();
            try
            {
                lot.SetValue(kid, away);
                lot.SetValue(mate, away);
                if (kid.LotCurrent != away || mate.LotCurrent != away || kid.LotCurrent == kid.LotHome) return "the two pupils do not count as being on one lot away from home; verdict: SETUP";
                c.Coworkers.Clear();
                c.Coworkers.Add(mate.SimDescription);
                c.SchoolTuning.BringSomeoneHomeChance = 100f;
                RgsZero(kBrfdqc);
                bool f0, b0, r0, f1, b1, r1, f2 = false, b2 = false, r2 = false;
                string line = "no vehicle: " + BrfdqcAsk(kid, mate, away, out f0, out b0, out r0);
                kid.GrantWitchTraitBroom(true);
                GameObject broom = BrfdqcBroom(kid) as GameObject;
                if (broom == null) return line + "; the game gave no hidden broom (Supernatural not installed?); verdict: SETUP";
                made.Add(broom);
                if (!BrfdqcCanRide(kid, broom)) return line + "; the pupil may not ride the broom; verdict: SETUP";  // ridehomeveh has that case
                line += "; hidden broom: " + BrfdqcAsk(kid, mate, away, out f1, out b1, out r1);
                GameObject bike = GlobalFunctions.CreateObjectOutOfWorld(kid.SimDescription.Child ? "BicycleChildStreet" : "BicycleAdultStreet",
                    "Sims3.Gameplay.Objects.Vehicles." + (kid.SimDescription.Child ? "ChildBicycle" : "AdultBicycle"), null) as GameObject;
                if (!(bike is IOwnableVehicle) || !kid.Inventory.TryToAdd(bike)) { if (bike != null) bike.Destroy(); return line + "; no bicycle; verdict: SETUP"; }
                made.Add(bike);
                if (!BrfdqcCanRide(kid, bike)) return line + "; the pupil may not ride the bicycle; verdict: SETUP";
                line += "; broom and bicycle: " + BrfdqcAsk(kid, mate, away, out f2, out b2, out r2);
                bool rest = f0 && b0 && !r0 && !f2 && !b2 && r2;
                return line + RgsVerdict("broomfriend", kBrfdqc, rest && !f1 && !b1 && r1, rest && f1 && b1 && !r1);
            }
            finally
            {
                c.SchoolTuning.BringSomeoneHomeChance = chance;
                c.Coworkers.Clear();
                c.Coworkers.AddRange(mates);
                lot.SetValue(mate, lotWas);
                lot.SetValue(kid, kidLotWas);
                sBrfdqcAsked.SetValue(c, askedWas);
                c.SimToBringOver = over; c.SimToVisit = visit; m.SimToBringOver = mOver; m.SimToVisit = mVisit;
                foreach (GameObject o in made) { kid.Inventory.TryToRemove(o); o.Destroy(); }
            }
        }

        public static object BroomFriendCheck(string what) { return RgsCheck("broomfriend", what, kBrfdqc, BrfdqcForce); }

        // ---- notentmonster: make (a tent and a bed like the bought ones start up under this arm's switch), look, clean -----

        static readonly List<Bed> sNtmMade = new List<Bed>();

        static Bed NtmLike<T>() where T : Bed
        {
            foreach (T b in Sims3.Gameplay.Queries.GetObjects<T>())
            {
                // a bunk is a part of its bunk bed, and the upper one has no search by EA's rule either; the plain bed must be one that has it
                if (sNtmMade.Contains(b) || b is BunkBedBunk || (!(b is Tent) && !NtmOffered(b))) continue;
                Bed n = GlobalFunctions.CreateObjectOutOfWorld(b.GetResourceKey()) as Bed;
                if (n == null) continue;
                sNtmMade.Add(n);
                return n;
            }
            return null;
        }

        static bool NtmOffered(Bed b)
        {
            foreach (InteractionObjectPair p in b.Interactions) if (p.InteractionDefinition.GetType().DeclaringType == sNtmOrder) return true;
            return false;
        }

        static void NtmClean()
        {
            foreach (Bed b in sNtmMade) if (b != null && !b.HasBeenDestroyed) b.Destroy();
            sNtmMade.Clear();
        }

        static string NtmForce(string what, Sim me)
        {
            if (what == "clean") { NtmClean(); return "tent and bed taken away"; }
            if (what == "make")
            {
                NtmClean();
                RgsZero(kNtm);
                Bed t = NtmLike<Tent>(), b = NtmLike<BedSingle>();
                if (b == null) b = NtmLike<BedDouble>();
                return "a tent like the bought one " + (t != null) + ", a bed like a plain one in town " + (b != null) + (t == null || b == null ? "; verdict: SETUP" : "");
            }
            if (sNtmMade.Count != 2) return "run make first; verdict: SETUP";
            Bed tent = sNtmMade[0], bed = sNtmMade[1];
            if (tent.Interactions.Count == 0 || bed.Interactions.Count == 0) return "the tent or the bed has not started up; verdict: SETUP";
            BuffInstance was = me.BuffManager.GetElement(BuffNames.MonstersUnderTheBed);
            if (was != null) return "the selected Sim is afraid already; verdict: SETUP";
            bool offTent = NtmOffered(tent), offBed = NtmOffered(bed), igloo, twin, scTent, scBed, text;
            RgsType ask = (RgsType)Delegate.CreateDelegate(typeof(RgsType), sNtmOrder.GetMethod("TypeIsRestricted", kRgsStat));  // bind-ok: static
            igloo = !ask(typeof(Igloo));
            twin = !ask(bed.GetType());
            me.BuffManager.AddElement(BuffNames.MonstersUnderTheBed, Origin.FromCheckingUnderBed);
            try
            {
                BuffMonstersUnderTheBed.BuffInstanceMonstersUnderTheBed mark = me.BuffManager.GetElement(BuffNames.MonstersUnderTheBed) as BuffMonstersUnderTheBed.BuffInstanceMonstersUnderTheBed;
                if (mark == null) return "the Sim does not get the moodlet; verdict: SETUP";
                GreyedOutTooltipCallback grey = null, greyBed = null;
                mark.BedThatGaveBuff = tent;
                scTent = Bed.IsSimScaredOfThisBed(me, tent, ref grey);
                text = grey != null;
                mark.BedThatGaveBuff = bed;
                scBed = Bed.IsSimScaredOfThisBed(me, bed, ref greyBed);
            }
            finally { me.BuffManager.RemoveElement(BuffNames.MonstersUnderTheBed); }
            string line = "monsters: tent " + offTent + ", igloo " + igloo + ", bed " + offBed + "; afraid of it from before: tent " + scTent + " (greyed " + text + "), bed " + scBed;
            return line + RgsVerdict("notentmonster", kNtm, offTent && igloo && scTent && text && offBed && twin && scBed, !offTent && !igloo && !scTent && !text && offBed && twin && scBed);
        }

        public static object NoTentMonsterCheck(string what) { return RgsCheck("notentmonster", what, kNtm, NtmForce); }
    }
}
