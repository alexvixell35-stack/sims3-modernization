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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of OwnBowl.cs (docs/12755). Each makes its own Sims ("make"), runs the game's own code ("force") and takes everything away ("clean"). The three words run
    // in a task of their own; ask again until the answer is there. Stand-ins: the reaper is a test Sim and his walk and talk are left out; the mark that an old save has lost
    // is taken off by hand; the second order for the other bowl is the game's own test of it, as the menu asks it.
    public static partial class Fixes
    {
        delegate string ObwStep();
        delegate void ObwBack();

        static readonly List<SimDescription> sObwMade = new List<SimDescription>();
        static readonly List<ObjectGuid> sObwThings = new List<ObjectGuid>();
        static Household sObwFamily;
        static string sObwSaid = "", sObwAsked = "";
        static bool sObwBusy;
        static readonly FieldInfo sObwOwner = typeof(PetBowl).GetField("mOwner", kObwAll), sObwGrave = typeof(GrimReaperSituation.ReapSoul).GetField("mGrave", kObwAll),
            sObwSnack = sObwSnackDef == null ? null : sObwSnackDef.GetField("mSnack", kObwAll);

        static object ObwCheck(string sw, string what, int slot, ObwStep make, ObwStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (sObwBusy) return head + "running";
            if (sObwAsked == key) return head + sObwSaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, result or clean";
            sObwBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { ObwRun(head, key, what, slot, make, force); }
                finally { sObwBusy = false; }
            }));
            return head + "running";
        }

        static void ObwRun(string head, string key, string what, int slot, ObwStep make, ObwStep force)
        {
            string r;
            try
            {
                if (what == "clean") r = ObwClean();
                else if (what == "make") { ObwClean(); Simulator.Sleep(1u); r = make(); }
                else
                {
                    for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                    r = force();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sObwSaid = r;
            sObwAsked = key;
            DiagLine(head + r);
        }

        static Lot ObwHome() { return Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome; }

        static void ObwName(SimDescription d, string first)
        {
            if (sObwFamily == null) { sObwFamily = Household.Create(); sObwFamily.Name = "Obwbowl"; sObwFamily.SetFamilyFunds(1000); }
            d.FirstName = first;
            d.LastName = "Obwbowl";
            sObwFamily.Add(d);
            sObwMade.Add(d);
        }

        static Sim ObwPerson(string first, Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            ObwName(d, first);
            return ObwBorn(d, at);
        }

        static Sim ObwBorn(SimDescription d, Vector3 at)
        {
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Sim ObwSim(int i) { return i < sObwMade.Count ? sObwMade[i].CreatedSim : null; }
        static GameObject ObwThing(int i) { return i < sObwThings.Count ? GameObject.GetObject(sObwThings[i]) as GameObject : null; }
        static PetBowl ObwBowlAt(int i) { return ObwThing(i) as PetBowl; }

        // The game's own product by its key (group: the pack), out in the garden and really in the world: made "out of world" it is hidden and has no footprint until AddToWorld.
        static bool ObwBuy(ulong product, uint pack, Lot lot, GameObject beside)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(product, 0x319E4F1D, pack)) as GameObject;
            if (o == null) return false;
            sObwThings.Add(o.ObjectId);
            if (!(beside == null ? ObwGarden(o, lot) : ObwPut(o, lot, beside.Position))) return false;
            o.AddToWorld();
            return o.InWorld && o.LotCurrent == lot;
        }

        static string ObwClean()
        {
            string bad = "";
            int n = sObwMade.Count + sObwThings.Count;
            for (int i = sObwMade.Count - 1; i >= 0; i--)
                try
                {
                    SimDescription d = sObwMade[i];
                    Sim s = d.CreatedSim;
                    if (Household.RoommateManager != null && Household.RoommateManager.IsNPCRoommate(d)) Household.RoommateManager.MakeRoommateSelectable(d);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " Sim " + i + " " + e.GetType().Name; }
            sObwMade.Clear();
            foreach (ObjectGuid id in sObwThings)
                try
                {
                    GameObject o = GameObject.GetObject(id) as GameObject;
                    if (o is PetBowl) sObwOwner.SetValue(o, null);
                    if (o != null) o.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            sObwThings.Clear();
            sObwFamily = null;
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static bool ObwPut(GameObject o, Lot lot, Vector3 near)
        {
            Vector3 pos = near, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != lot || !World.IsPositionOutside(pos)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        // Somewhere in the garden of the lot: half way between the middle and a corner, then nearer to the corner.
        static bool ObwGarden(GameObject o, Lot lot)
        {
            Vector3 mid = lot.GetCenterPosition();
            for (int k = 0; k < 8; k++)
            {
                float f = k < 4 ? 0.5f : 0.75f, x = mid.x + (lot.Corners[k % 4].x - mid.x) * f, z = mid.z + (lot.Corners[k % 4].z - mid.z) * f;
                if (ObwPut(o, lot, new Vector3(x, World.GetTerrainHeight(x, z), z))) return true;
            }
            return false;
        }

        // ---- roommatestays -----------------------------------------------------------------------------------------------

        static string ObwMateMake()
        {
            Lot home = ObwHome();
            bool pack = GameUtils.IsInstalled(ProductVersion.EP9), list = Household.RoommateManager != null;
            if (home == null || !pack || !list) return "a played family with a home " + (home != null) + ", University Life " + pack + ", roommate list " + list + "; ready False";
            Sim mate = ObwPerson("Mate", home.GetCenterPosition()), hand = ObwPerson("Hand", home.GetCenterPosition());
            if (mate == null || hand == null) return "no test Sims; ready False";
            bool a = ObwGarden(mate, home), b = ObwGarden(hand, home);
            return "two test Sims in the garden " + (a && b) + "; ready " + (a && b);
        }

        // EA's steps of a rescue: cause of death, grave, ghost, and what the reaper does when the Sim is lucky. True when he was dead and lives.
        static bool ObwRescue(Sim s, Sim reaper)
        {
            SimDescription d = s.SimDescription;
            d.SetDeathStyle(SimDescription.DeathType.Drown, false);
            d.IsNeverSelectable = true;  // as KillSim.Run does
            Urnstone grave = Urnstone.CreateGrave(d, false, false);
            if (grave == null) return false;
            grave.GhostSetup(s, false);
            s.Autonomy.IncrementAutonomyDisabled();
            bool dead = d.IsDead;
            GrimReaperSituation.ReapSoul r = (GrimReaperSituation.ReapSoul)GrimReaperSituation.ReapSoul.Singleton.CreateInstance(s, reaper, new InteractionPriority(InteractionPriorityLevel.MaxDeath, 0f), false, false);
            sObwGrave.SetValue(r, grave);
            ((ObwBack)Bind(typeof(ObwBack), r, typeof(GrimReaperSituation.ReapSoul).GetMethod("EventCallbackResurrectSim", kObwAll)))();  // bind-ok: EA's own private step, or the hook on it
            return dead && !d.IsDead && !d.IsGhost;
        }

        static string ObwMateForce()
        {
            Sim s = ObwSim(0), hand = ObwSim(1);
            RoommateManager r = Household.RoommateManager;
            if (s == null || hand == null || r == null || sObwGrave == null) return "test Sims " + (s != null && hand != null) + ", grave field " + (sObwGrave != null) + "; verdict: SETUP";
            SimDescription d = s.SimDescription;
            int most = r.MaxNumRoommates;
            bool added;
            r.SetMaxRoommateNumber(most + 8);
            try { added = r.AddRoommate(d, Household.ActiveHousehold); }
            finally { r.SetMaxRoommateNumber(most); }
            bool mate = added && r.IsNPCRoommate(d) && d.Household == Household.ActiveHousehold, played = s.IsSelectable;
            string t = "roommate " + mate + ", played " + played;
            if (!mate || played) return t + "; verdict: SETUP";

            bool alive = ObwRescue(s, hand), one = s.IsSelectable;
            t += "; saved by the reaper: alive " + alive + ", roommate " + r.IsNPCRoommate(d) + ", played " + one;
            if (!alive || !r.IsNPCRoommate(d)) return t + "; verdict: SETUP";

            d.IsNeverSelectable = true;
            Urnstone.KillSim kill = (Urnstone.KillSim)Urnstone.KillSim.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.MaxDeath, 0f), false, false);
            d.SetDeathStyle(SimDescription.DeathType.Electrocution, true);
            s.Autonomy.IncrementAutonomyDisabled();
            bool dying = d.IsDead && kill.CancelDeath;
            kill.Cleanup();
            bool two = s.IsSelectable;
            t += "; a death broken off: was dying " + dying + ", alive " + !d.IsDead + ", played " + two;

            d.IsNeverSelectable = false;
            bool lost = s.IsSelectable;
            r.FixUp();  // EA's step at world load
            bool three = s.IsSelectable;
            t += "; an old save: mark lost " + lost + ", after the load played " + three;

            r.MakeRoommateSelectable(d);  // EA's step at a wedding
            bool family = !r.IsNPCRoommate(d) && d.Household == Household.ActiveHousehold, again = ObwRescue(s, hand), four = s.IsSelectable;
            t += "; one of the family " + family + ": saved by the reaper " + again + ", played " + four + "; verdict: ";
            if (!dying || d.IsDead || !lost || !family || !again) return t + "SETUP";
            if (!four) return t + "WRONG";
            return t + (one && two && three ? "BROKEN" : !one && !two && !three ? "FIXED" : "WRONG");
        }

        // ---- ownsnack ------------------------------------------------------------------------------------------------------

        static string ObwSnackMake()
        {
            Lot home = ObwHome();
            bool pack = GameUtils.IsInstalled(ProductVersion.EP9);
            if (home == null || !pack) return "a played family with a home " + (home != null) + ", University Life " + pack + "; ready False";
            bool placed = ObwBuy(0x98DB05UL, 0x88000000, home, null);  // refrigeratorMiniCollege
            if (!placed || !(ObwThing(0) is MiniFridge)) return "a mini fridge in the garden " + placed + ", of the class " + (ObwThing(0) is MiniFridge) + "; ready False";
            Sim plain = ObwPerson("Plain", home.GetCenterPosition()), fang = ObwPerson("Fang", home.GetCenterPosition());
            if (plain == null || fang == null) return "no test Sims; ready False";
            bool put = ObwGarden(plain, home) && ObwGarden(fang, home);
            fang.SimDescription.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false);
            bool vampire = fang.SimDescription.IsVampire && !plain.SimDescription.IsVampire;
            return "a mini fridge and two test Sims in the garden " + put + ", one a vampire " + vampire + "; ready " + (put && vampire);
        }

        static bool ObwPlasma(Recipe r) { return r != null && (r.Key == "VampireJuice" || r.Key == "VampireJuiceEP7"); }
        static Recipe ObwSnackOf(InteractionInstance i) { return sObwSnack.GetValue(i.InteractionDefinition) as Recipe; }

        static InteractionInstance ObwSnackOrder(MiniFridge f, Sim s, bool autonomous)
        {
            return MiniFridge.HaveSnack.Singleton.CreateInstance(f, s, new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), autonomous, true);
        }

        static string ObwSnackForce()
        {
            MiniFridge f = ObwThing(0) as MiniFridge;
            Sim plain = ObwSim(0), fang = ObwSim(1);
            if (f == null || plain == null || fang == null || sObwSnack == null) return "fridge " + (f != null) + ", test Sims " + (plain != null && fang != null) + ", snack field " + (sObwSnack != null) + "; verdict: SETUP";
            bool offered = false, plainToo = false;
            foreach (Recipe x in f.GetSnackList(fang, f)) offered |= ObwPlasma(x);
            foreach (Recipe x in f.GetSnackList(plain, f)) plainToo |= ObwPlasma(x);
            if (!offered || plainToo) return "plasma for the vampire " + offered + ", for the other " + plainToo + "; verdict: SETUP";
            InteractionInstance mine = ObwSnackOrder(f, plain, true), his = null;
            Recipe drawn = ObwSnackOf(mine);
            bool first = drawn != null && !ObwPlasma(drawn);
            int n = 0;
            while (n < 2000) { n++; his = ObwSnackOrder(f, fang, true); if (ObwPlasma(ObwSnackOf(his))) break; }
            bool plasma = ObwPlasma(ObwSnackOf(his));
            Recipe now = ObwSnackOf(mine);
            string t = "a snack drawn for the Sim " + first + ", then plasma for the vampire " + plasma + "; the Sim's order still has his own snack " + (now == drawn) + ", is now plasma " + ObwPlasma(now) + "; verdict: ";
            if (!first || !plasma) return t + "SETUP";
            return t + (now == drawn ? "FIXED" : ObwPlasma(now) ? "BROKEN" : "WRONG");
        }

        // ---- ownbowl -------------------------------------------------------------------------------------------------------

        static string ObwBowlMake()
        {
            Lot home = ObwHome();
            bool pack = GameUtils.IsInstalled(ProductVersion.EP5);
            if (home == null || !pack || sObwOwner == null) return "a played family with a home " + (home != null) + ", Pets " + pack + ", owner field " + (sObwOwner != null) + "; ready False";
            bool one = ObwBuy(0x98A4ADUL, 0x48000000, home, null), two = one && ObwBuy(0x98A4ADUL, 0x48000000, home, ObwThing(0));  // petBowlCheap
            if (!two || ObwBowlAt(0) == null || ObwBowlAt(1) == null) return "bowls in the garden: the first " + one + ", the second " + two + ", of the class " + (ObwBowlAt(0) != null) + "; ready False";
            Vector3 mid = home.GetCenterPosition();
            Sim cook = ObwPerson("Cook", mid);
            foreach (string name in new string[] { "Rex", "Luna" })
            {
                SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
                ObwName(d, name);
                ObwBorn(d, mid);
            }
            if (cook == null || ObwSim(1) == null || ObwSim(2) == null) return "no test Sims; ready False";
            bool round = ObwAround(home), apart = (ObwBowlAt(0).Position - ObwBowlAt(1).Position).Length() > 0.3f;
            return "two bowls in the garden True, apart " + apart + ", a Sim and two dogs beside them " + round + "; ready " + (round && apart);
        }

        // The dogs near the bowls, the Sim at least 3 m from the first one, so that the walk can be seen.
        static bool ObwAround(Lot home)
        {
            Vector3 b = ObwBowlAt(0).Position;
            if (!ObwPut(ObwSim(1), home, b) || !ObwPut(ObwSim(2), home, ObwBowlAt(1).Position)) return false;
            for (int k = 0; k < 16; k++)
            {
                float far = k < 8 ? 5f : 8f;
                double turn = k * Math.PI / 4.0;
                Vector3 p = new Vector3(b.x + far * (float)Math.Cos(turn), b.y, b.z + far * (float)Math.Sin(turn));
                if (LotManager.GetLotAtPoint(p) == home && ObwPut(ObwSim(0), home, p) && (ObwSim(0).Position - b).Length() > 3f) return true;
            }
            return false;
        }

        static bool ObwCalled(Sim pet, PetBowl bowl)
        {
            if (pet == null || pet.InteractionQueue == null) return false;
            foreach (InteractionInstance i in pet.InteractionQueue.InteractionList) if (i is PetBowl.EatFood && i.Target == bowl) return true;
            return false;
        }

        static bool ObwWaits(Sim s, InteractionInstance order)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i == order) return true;
            return false;
        }

        // The player opens the menu of the other bowl: the game asks the test of its order.
        static bool ObwAskOther(Sim cook, PetBowl other)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(PetBowl.FeedPet.FeedOwner, other), cook, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback tip = null;
            return PetBowl.FeedPet.FeedOwner.Test(ref p, ref tip) == InteractionTestResult.Pass;
        }

        static string ObwBowlForce()
        {
            PetBowl one = ObwBowlAt(0), two = ObwBowlAt(1);
            Sim cook = ObwSim(0), rex = ObwSim(1), luna = ObwSim(2);
            if (one == null || two == null || cook == null || rex == null || luna == null || sObwPet == null) return "bowls " + (one != null && two != null) + ", test Sims " + (cook != null && rex != null && luna != null) + ", pet field " + (sObwPet != null) + "; verdict: SETUP";
            sObwOwner.SetValue(one, rex);  // by hand: another fix gives a bowl only to pets who live on the lot
            sObwOwner.SetValue(two, luna);
            InteractionInstance order = PetBowl.FeedPet.FeedOwner.CreateInstance(one, cook, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (one.IsFull || two.IsFull || !cook.InteractionQueue.Add(order)) return "both bowls empty " + (!one.IsFull && !two.IsFull) + ", order taken False; verdict: SETUP";
            bool walking = false, asked = false, early = false, rexCalled = false, lunaCalled = false;
            DateAndTime start = SimClock.CurrentTime();
            while (SimClock.ElapsedTime(TimeUnit.Minutes, start) < 120f)
            {
                if (!walking && cook.CurrentInteraction == order && cook.IsRouting)
                {
                    walking = true;
                    early = one.IsFull;
                    asked = ObwAskOther(cook, two);
                }
                rexCalled |= ObwCalled(rex, one);
                lunaCalled |= ObwCalled(luna, one);
                if (rexCalled || lunaCalled || !ObwWaits(cook, order)) break;
                Simulator.Sleep(5u);
            }
            bool still = one.Owner == rex && two.Owner == luna;
            string t = "on the way to Rex's bowl " + walking + ", then the other bowl's order is asked " + asked + ", that bowl was empty " + !early + "; filled " + one.FoodUnits + ", owners as before " + still
                + "; called to the bowl: Rex " + rexCalled + ", Luna " + lunaCalled + "; verdict: ";
            if (!walking || !asked || early || !rexCalled && !lunaCalled) return t + "SETUP";
            return t + (rexCalled && !lunaCalled ? "FIXED" : lunaCalled && !rexCalled ? "BROKEN" : "WRONG");
        }

        public static object RoommateStaysCheck(string what) { return ObwCheck("roommatestays", what, kObwMate, ObwMateMake, ObwMateForce); }
        public static object OwnSnackCheck(string what) { return ObwCheck("ownsnack", what, kObwSnack, ObwSnackMake, ObwSnackForce); }
        public static object OwnBowlCheck(string what) { return ObwCheck("ownbowl", what, kObwBowl, ObwBowlMake, ObwBowlForce); }
    }
}
