using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of RestSpots.cs (docs/12732). Real: EA's scan from the order to its end, a dog and a horse lying down by themselves, a ride with free rein.
    // Forced: the Sims and animals (made for the test, in the family, taken away again), the old sleeping spot, its chance at 100 %, an idea of the horse that cannot be reached.
    public static partial class Fixes
    {
        delegate string RtkStep(string what, Sim me);

        static readonly List<SimDescription> sRtkMade = new List<SimDescription>();
        static string sRtkSaid;  // a verdict once given is given again until the next other word

        static object RtkCheck(string sw, string what, int slot, RtkStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "look" && sRtkSaid != null) return sRtkSaid;
                else
                {
                    if (what != "look") sRtkSaid = null;
                    line += step(what, me);
                    if (what == "look" && line.IndexOf("verdict: SETUP", StringComparison.Ordinal) < 0) sRtkSaid = line;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static void RtkZero(int slot) { int[] c = PatchCounters(); for (int i = 0; i < 3; i++) c[slot + i] = 0; }

        static string RtkVerdict(string sw, int slot, int least, bool bad, bool good)
        {
            int[] c = PatchCounters();
            return "; verdict: " + (c[slot + 2] != 0 ? "WRONG" : bad && !ShortcutOn(sw) && c[slot] >= least && c[slot + 1] == 0 ? "BROKEN"
                : good && ShortcutOn(sw) && c[slot + 1] >= least && c[slot] == 0 ? "FIXED" : "WRONG");
        }

        // A free place outside on the home lot, near its middle.
        static bool RtkPlace(Sim s, Lot home)
        {
            Vector3 from = home.EntryPoint(), pos, fwd;
            for (int r = 0; r <= 40; r += 4)
                for (int k = 0; k < (r == 0 ? 1 : 8); k++)
                {
                    Vector3 p = from + new Vector3(r * (float)Math.Cos(k * Math.PI / 4), 0f, r * (float)Math.Sin(k * Math.PI / 4));
                    if (LotManager.GetLotAtPoint(p) != home) continue;
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(p);
                    f.RequiredRoomID = 0;
                    f.MaximumSearchRadius = 4f;
                    if (!World.FindGoodLocation(s.ObjectId, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != home) continue;
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    return true;
                }
            return false;
        }

        // Into the family, so that the lot is its home; no free will, so that only the test gives orders.
        static Sim RtkMake(SimDescription d, Sim me)
        {
            if (d == null) return null;
            d.FirstName = "Case"; d.LastName = "Rest";
            me.Household.Add(d);
            sRtkMade.Add(d);
            Sim s = d.Instantiate(me.LotHome.EntryPoint());
            if (s == null || !RtkPlace(s, me.LotHome)) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            return s;
        }

        static Sim RtkPerson(Sim me) { return RtkMake(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), me); }
        static Sim RtkPet(Sim me, CASAgeGenderFlags species) { return RtkMake(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species), me); }

        static void RtkAway()
        {
            foreach (SimDescription d in sRtkMade)
            {
                Sim s = d.CreatedSim;
                if (s != null && !s.HasBeenDestroyed) { s.UnParent(); s.Destroy(); }
                if (d.Household != null) d.Household.Remove(d);
            }
            sRtkMade.Clear();
        }

        static bool RtkThere(Sim s, Sim me) { return s != null && !s.HasBeenDestroyed && s.LotCurrent == me.LotHome; }
        static bool RtkQueued(Sim s, InteractionInstance i) { return i != null && (s.InteractionQueue.HasInteraction(i) || s.InteractionQueue.IsRunning(i, true)); }

        // ---- scandone: make (a Plumbot, a Sim), start (the scan), look (10 minutes after its end), clean ----------------

        static Sim sRtksBot, sRtksSim;
        static InteractionInstance sRtksScan;
        static bool sRtksGone, sRtksOther;
        static DateAndTime sRtksSince;

        static Sim.BeRobotScanned RtksMake(SocialJigTwoPerson jig)
        {
            Sim.BeRobotScanned b = (Sim.BeRobotScanned)Sim.BeRobotScanned.Singleton.CreateInstance(sRtksBot, sRtksSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            b.Jig = jig;
            sRtksSim.InteractionQueue.Add(b);
            return b;
        }

        static InteractionInstance RtksScan() { return Sim.RobotScan.Singleton.CreateInstance(sRtksSim, sRtksBot, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true); }

        // Two such orders wait; the scan of the first is cleaned up. The second must stay in both arms.
        static bool RtksOthersStay()
        {
            SocialJigTwoPerson one = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson, two = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson;
            InteractionInstance a = RtksMake(one), b = RtksMake(two), scan = RtksScan();
            sRtksJig.SetValue(scan, one);
            bool both = sRtksSim.InteractionQueue.HasInteraction(a) && sRtksSim.InteractionQueue.HasInteraction(b);
            scan.Cleanup();  // destroys the first jig
            bool r = both && sRtksSim.InteractionQueue.HasInteraction(b) && sRtksSim.InteractionQueue.HasInteraction(a) != ShortcutOn("scandone");
            sRtksSim.InteractionQueue.CancelAllInteractions();
            two.Destroy();
            return r;
        }

        static string RtksForce(string what, Sim me)
        {
            if (what == "clean" || what == "make")
            {
                RtkAway();
                sRtksBot = sRtksSim = null; sRtksScan = null; sRtksGone = sRtksOther = false;
                if (what == "clean") return "taken away";
                sRtksBot = RtkMake(OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid), me);
                sRtksSim = RtkPerson(me);
                return "Plumbot and Sim ready " + (sRtksBot != null && sRtksSim != null);
            }
            if (what == "start")
            {
                if (!RtkThere(sRtksBot, me) || !RtkThere(sRtksSim, me)) return "Plumbot or Sim not on the home lot; verdict: SETUP";
                sRtksSim.InteractionQueue.CancelAllInteractions();
                sRtksBot.InteractionQueue.CancelAllInteractions();
                sRtksOther = RtksOthersStay();
                RtkZero(kRtks);
                sRtksScan = RtksScan();
                return "scan ordered " + sRtksBot.InteractionQueue.Add(sRtksScan);
            }
            if (sRtksScan == null || sRtksSim == null || sRtksSim.HasBeenDestroyed || sRtksBot.HasBeenDestroyed) return "no scan; verdict: SETUP";
            if (RtkQueued(sRtksBot, sRtksScan)) return "the scan goes on; verdict: SETUP";
            if (!sRtksGone) { sRtksGone = true; sRtksSince = SimClock.CurrentTime(); }
            // The hook counts only when it finds the order with this scan's jig, so a count proves the order was there, whenever the first look comes.
            int[] c = PatchCounters();
            bool had = c[kRtks] + c[kRtks + 1] + c[kRtks + 2] > 0;
            if (!sRtksScan.StandardEntryCalled || !had) return "the scan played " + sRtksScan.StandardEntryCalled + ", the other Sim had the order at its end " + had + "; verdict: SETUP";
            if (SimClock.ElapsedTime(TimeUnit.Minutes, sRtksSince) < 10f) return "the scan is over since a moment; verdict: SETUP";
            bool waits = RtksOrder(sRtksSim, sRtksJig.GetValue(sRtksScan)) != null;  // Cleanup destroys the jig but keeps the field
            return "the scan played True; 10 minutes after it the other Sim still waits to be scanned " + waits + "; the order of another scan stays " + sRtksOther
                + RtkVerdict("scandone", kRtks, 1, waits && sRtksOther, !waits && sRtksOther);
        }

        public static object ScanDoneCheck(string what) { return RtkCheck("scandone", what, kRtks, RtksForce); }

        // ---- petnewbed: make (a dog, a horse), start (the spot, both lie down), look (where), clean ----------------------

        static Sim sRtkbDog, sRtkbHorse;
        static string sRtkbDogAt, sRtkbHorseAt;
        static bool sRtkbSet;
        static float sRtkbChance;
        static readonly FieldInfo sRtkbSimA = typeof(SocialJig).GetField("SimA", kInstAll);

        static void RtkbClean()
        {
            if (sRtkbSet) PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot = sRtkbChance;
            sRtkbSet = false;
            // An animal taken away on its way there leaves its jig behind: only the running code knows it.
            List<SocialJigOnePerson> jigs = new List<SocialJigOnePerson>();
            if (sRtkbSimA != null && (sRtkbDog != null || sRtkbHorse != null))
                foreach (SocialJigOnePerson j in Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>())
                {
                    object a = sRtkbSimA.GetValue(j);
                    if (a != null && (a == sRtkbDog || a == sRtkbHorse)) jigs.Add(j);
                }
            RtkAway();
            foreach (SocialJigOnePerson j in jigs) if (!j.HasBeenDestroyed) j.Destroy();
            sRtkbDog = sRtkbHorse = null; sRtkbDogAt = sRtkbHorseAt = null;
        }

        // A place on the nearest other lot: the house the family has left.
        static Vector3 RtkbOld(Lot home)
        {
            Vector3 best = Vector3.Invalid;
            float near = float.MaxValue;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == home || l.IsWorldLot || l.IsHouseboatLot()) continue;
                Vector3 p = l.EntryPoint();
                float d = (p - home.Position).LengthSqr();
                if (d < near && LotManager.GetLotAtPoint(p) == l) { near = d; best = p; }
            }
            return best;
        }

        // Where the animal's own jig stands while it walks there and lies on it.
        static string RtkbWhere(Sim pet, Lot home)
        {
            foreach (SocialJigOnePerson j in Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>())
                if (j.InWorld && sRtkbSimA.GetValue(j) == pet) return LotManager.GetLotAtPoint(j.Position) == home ? "at home" : "at the old house";
            return null;
        }

        static string RtkbForce(string what, Sim me)
        {
            if (what == "clean") { RtkbClean(); return "taken away"; }
            if (what == "make")
            {
                RtkbClean();
                sRtkbDog = RtkPet(me, CASAgeGenderFlags.Dog);
                sRtkbHorse = RtkPet(me, CASAgeGenderFlags.Horse);
                return "dog and horse ready " + (sRtkbDog != null && sRtkbHorse != null);
            }
            if (what == "start")
            {
                if (!RtkThere(sRtkbDog, me) || !RtkThere(sRtkbHorse, me)) return "dog or horse not on the home lot; verdict: SETUP";
                Vector3 old = RtkbOld(me.LotHome);
                if (old == Vector3.Invalid || sRtkbSimA == null) return "no other lot, or SocialJig.SimA not found; verdict: SETUP";
                if (!sRtkbSet) { sRtkbChance = PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot; sRtkbSet = true; }
                PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot = 100f;
                sRtkbDog.SimDescription.PetManager.ChangeSleepingSpot(null, old);
                sRtkbHorse.SimDescription.PetManager.ChangeSleepingSpot(null, old);
                sRtkbHorse.Motives.SetValue(CommodityKind.Energy, -50f);
                RtkZero(kRtkb);
                bool dog = sRtkbDog.InteractionQueue.Add(new PetSurfacePosture.LayDownHere.Definition().CreateInstance(sRtkbDog, sRtkbDog, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true));
                bool horse = sRtkbHorse.InteractionQueue.Add(Sim.HorseNap.Singleton.CreateInstance(sRtkbHorse, sRtkbHorse, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                return "both told to lie down " + (dog && horse);
            }
            if (sRtkbDog == null || sRtkbHorse == null || sRtkbDog.HasBeenDestroyed || sRtkbHorse.HasBeenDestroyed) return "no dog or horse; verdict: SETUP";
            if (sRtkbDogAt == null) sRtkbDogAt = RtkbWhere(sRtkbDog, me.LotHome);
            if (sRtkbHorseAt == null) sRtkbHorseAt = RtkbWhere(sRtkbHorse, me.LotHome);
            if (sRtkbDogAt == null || sRtkbHorseAt == null) return "place of the dog " + (sRtkbDogAt ?? "not seen") + ", of the horse " + (sRtkbHorseAt ?? "not seen") + "; verdict: SETUP";
            return "the dog lies down " + sRtkbDogAt + ", the horse naps " + sRtkbHorseAt
                + RtkVerdict("petnewbed", kRtkb, 2, sRtkbDogAt != "at home" && sRtkbHorseAt != "at home", sRtkbDogAt == "at home" && sRtkbHorseAt == "at home");
        }

        public static object PetNewBedCheck(string what) { return RtkCheck("petnewbed", what, kRtkb, RtkbForce); }

        // ---- freerein: make (rider, horse), mount, ride (the order), idea (one that fails), look, cancel, over, clean -----

        static Sim sRtkrRider, sRtkrHorse;
        static InteractionInstance sRtkrRein, sRtkrIdea;
        static GameObject sRtkrFar;
        static bool sRtkrDone;
        static DateAndTime sRtkrSince;

        static string RtkrForce(string what, Sim me)
        {
            if (what == "clean" || what == "make")
            {
                if (sRtkrRider != null && !sRtkrRider.HasBeenDestroyed && sRtkrRider.Posture is RidingPosture) { sRtkrRider.UnParent(); RidingPosture.PostDismount(sRtkrRider, sRtkrHorse); }
                RtkAway();
                if (sRtkrFar != null && !sRtkrFar.HasBeenDestroyed) sRtkrFar.Destroy();
                sRtkrRider = sRtkrHorse = null; sRtkrRein = sRtkrIdea = null; sRtkrFar = null; sRtkrDone = false;
                if (what == "clean") return "taken away";
                sRtkrHorse = RtkPet(me, CASAgeGenderFlags.Horse);
                sRtkrRider = RtkPerson(me);
                return "rider and horse ready " + (sRtkrRider != null && sRtkrHorse != null);
            }
            if (sRtkrRider == null || sRtkrHorse == null || sRtkrRider.HasBeenDestroyed || sRtkrHorse.HasBeenDestroyed) return "no rider or horse; verdict: SETUP";
            InteractionPriority order = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            if (what == "mount")
            {
                sRtkrRider.InteractionQueue.CancelAllInteractions();
                return "mounting ordered " + sRtkrRider.InteractionQueue.Add(Sim.Debug_Mount.Singleton.CreateInstance(sRtkrHorse, sRtkrRider, order, false, true));
            }
            if (!RtkrMounted(sRtkrRider, sRtkrHorse)) return "the rider is not on the horse; verdict: SETUP";
            if (what == "ride")
            {
                if (AutonomyRestrictions.GetLevel(false) != AutonomyLevel.Three) return "free will of pets is not at its highest, the game then has no free rein; verdict: SETUP";
                sRtkrRein = Sim.GiveFreeRein.Singleton.CreateInstance(sRtkrHorse, sRtkrRider, order, false, true);
                return "free rein ordered " + sRtkrRider.InteractionQueue.Add(sRtkrRein);
            }
            bool rides = sRtkrRein != null && RtkQueued(sRtkrRider, sRtkrRein);
            if (what == "idea")
            {
                if (!rides || !sRtkrHorse.SimDescription.HorseManager.InFreeReign()) return "no free rein; verdict: SETUP";
                FieldInfo goal = typeof(Sim.HorseInvestigate).GetField("mObject", kInstAll);
                sRtkrFar = GlobalFunctions.CreateObjectOutOfWorld("SocialJigOnePerson") as GameObject;  // no way leads there
                if (goal == null || sRtkrFar == null) return "HorseInvestigate.mObject or the jig not found; verdict: SETUP";
                RtkZero(kRtkr);
                sRtkrIdea = Sim.HorseInvestigate.Singleton.CreateInstance(sRtkrHorse, sRtkrHorse, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                goal.SetValue(sRtkrIdea, sRtkrFar);
                return "idea given " + sRtkrHorse.InteractionQueue.Add(sRtkrIdea);
            }
            if (what == "cancel")
            {
                if (rides) sRtkrRider.InteractionQueue.CancelInteraction(sRtkrRein.Id);  // as the player's click on the picture
                return "cancelled by the player";
            }
            if (what == "over") return "free rein over " + !rides;
            if (sRtkrIdea == null || RtkQueued(sRtkrHorse, sRtkrIdea)) return "the idea goes on; verdict: SETUP";
            if (!sRtkrDone) { sRtkrDone = true; sRtkrSince = SimClock.CurrentTime(); }
            if (SimClock.ElapsedTime(TimeUnit.Minutes, sRtkrSince) < 3f) return "the idea is over since a moment; verdict: SETUP";
            bool goes = rides && !sRtkrRein.Cancelled && !sRtkrRider.HasExitReason(ExitReason.Default);
            return "the horse's idea failed; free rein goes on " + goes + ", the rider is on the horse True" + RtkVerdict("freerein", kRtkr, 1, !rides, goes);
        }

        public static object FreeReinCheck(string what) { return RtkCheck("freerein", what, kRtkr, RtkrForce); }
    }
}
