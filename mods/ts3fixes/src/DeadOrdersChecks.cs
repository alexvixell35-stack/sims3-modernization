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
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of DeadOrders.cs (docs/12669). Real: EA's menus, tests, queue and orders. Forced: a woman, a dog or a Plumbot of our own beside the selected
    // Sim ("make", one step before, as EA's searches don't know a Sim made in the same step), and the thing the order is about. "clean" takes it all away.
    // Test game only, never saved.
    public static partial class Fixes
    {
        static readonly List<Sim> sDodSims = new List<Sim>();
        static readonly List<GameObject> sDodThings = new List<GameObject>();
        static Sim sDodWoman, sDodGuest, sDodDog, sDodBot;
        static InteractionInstance sDodOrder;
        static MailboxWall sDodBox;
        static GameObject sDodItem;
        static FutureBar.FutureBarGlass sDodJuice;
        static float sDodMotive;

        static Sim DodPlace(SimDescription d, Sim near, bool bot)
        {
            if (d == null) return null;
            Household.NpcHousehold.Add(d);
            Sim s = bot ? Genetics.InstantiateRobotAndGrantPhone(d, near.Position) : d.Instantiate(near.Position);
            if (s == null) return null;
            sDodSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            DodSpot(s, near.Position);
            return s;
        }

        static bool DodSpot(GameObject o, Vector3 near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out pos, out fwd)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        static Sim DodMakeWoman(Sim me) { return sDodWoman = DodNewWoman(me); }

        static Sim DodNewWoman(Sim me) { return DodPlace(Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), me, false); }

        static string DodMakeOne(Sim me) { return "woman " + (DodMakeWoman(me) != null); }

        static string DodMakeTwo(Sim me)
        {
            DodMakeWoman(me);
            sDodDog = GameUtils.IsInstalled(ProductVersion.EP5) ? DodPlace(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog), me, false) : null;
            foreach (Sim s in new Sim[] { sDodWoman, sDodDog }) if (s != null) Relationship.Get(me, s, true).WhenLastGreeted = SimClock.CurrentTime();  // EA's list leaves out who still has to be greeted
            return "woman " + (sDodWoman != null) + ", dog " + (sDodDog != null) + ", still to be greeted: woman " + (sDodWoman != null && me.NeedsToBeGreeted(sDodWoman)) + ", dog " + (sDodDog != null && me.NeedsToBeGreeted(sDodDog));
        }

        // The spray's rule minds the place on a home lot, so the places are fixed: a woman and the dog in a room, a second woman in the garden.
        static string SphMake(Sim me)
        {
            if (!me.LotCurrent.IsResidentialLot) return "the selected Sim is not on a home lot; verdict: SETUP";
            DodMakeTwo(me);
            sDodGuest = DodNewWoman(me);
            if (sDodWoman == null || sDodDog == null || sDodGuest == null) return "woman, dog or guest not made (the dog needs Pets); verdict: SETUP";
            return "woman in a room " + SphSpot(sDodWoman, me.LotCurrent, false) + ", dog in a room " + SphSpot(sDodDog, me.LotCurrent, false) + ", guest in the garden " + SphSpot(sDodGuest, me.LotCurrent, true);
        }

        // Puts the Sim near a thing of this lot that stands outside on the ground, or in a room of any floor (a house on a foundation has none at level 0). False when no such place was found.
        static bool SphSpot(Sim s, Lot lot, bool outside)
        {
            int tries = 0;
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o is Sim || o.InInventory || (outside && o.Level != 0) || o.IsOutside != outside) continue;
                if (++tries > 40) return false;
                World.FindGoodLocationParams p = new World.FindGoodLocationParams(o.Position);
                p.RequiredRoomID = o.RoomId;
                p.MaximumSearchRadius = 6f;
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(s, p, out pos, out fwd) || World.IsPositionOutside(pos) != outside || LotManager.GetLotAtPoint(pos) != lot) continue;
                s.SetPosition(pos);
                s.SetForward(fwd);
                return true;
            }
            return false;
        }

        static string DodReady(Sim me, bool dog)
        {
            if (sDodWoman == null || sDodWoman.HasBeenDestroyed || (dog && (sDodDog == null || sDodDog.HasBeenDestroyed))) return "the test Sims are not there (run make first; the dog needs Pets)";
            if (sDodWoman.LotCurrent != me.LotCurrent || (dog && sDodDog.LotCurrent != me.LotCurrent)) return "the test Sims stand on another lot";
            return null;
        }

        static GameObject DodThing(string name, ProductVersion v)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(name, v) as GameObject;
            if (o != null) sDodThings.Add(o);
            return o;
        }

        // The list the player gets for this order.
        static List<ObjectPicker.RowInfo> DodRows(InteractionDefinition d, Sim me, GameObject o)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, o), me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            List<ObjectPicker.TabInfo> tabs;
            List<ObjectPicker.HeaderInfo> heads;
            int pick;
            d.PopulatePieMenuPicker(ref p, out tabs, out heads, out pick);
            return tabs[0].RowInfo;
        }

        static int DodCount(List<ObjectPicker.RowInfo> rows, Sim s)
        {
            int n = 0;
            foreach (ObjectPicker.RowInfo row in rows) if (ReferenceEquals(row.Item, s)) n++;
            return n;
        }

        static string GwhForce(Sim me)
        {
            string wrong = DodReady(me, true);
            if (wrong != null) return wrong + "; verdict: SETUP";
            GameObject gift = null;
            foreach (GameObject o in me.Inventory.FindAll<GameObject>(true)) if (Sim.GiveGift.CanObjectBeGivenAsGift(me, null, o, true)) { gift = o; break; }
            if (gift == null)
            {
                gift = DodThing("mosquitoRepellent", ProductVersion.EP10);
                if (gift == null || !me.Inventory.TryToAdd(gift) || !Sim.GiveGift.CanObjectBeGivenAsGift(me, null, gift, true)) return "nothing to give; verdict: SETUP";
            }
            InteractionDefinition d = Sim.GiveGiftObjectVersion.Singleton;
            bool offered = DodPasses(d, me, gift), womanOk = GwhAllowed(sDodWoman), dogOk = GwhAllowed(sDodDog);  // the game's rule on who may get one
            List<ObjectPicker.RowInfo> rows = DodRows(d, me, gift);
            int woman = DodCount(rows, sDodWoman), dog = DodCount(rows, sDodDog);
            string line = "entry offered " + offered + ", may get a gift: woman " + womanOk + ", dog " + dogOk + "; listed: woman " + woman + ", dog " + dog;
            return line + "; verdict: " + (!offered || !womanOk || dogOk || woman != 1 ? "SETUP" : dog == 1 ? "BROKEN" : dog == 0 ? "FIXED" : "WRONG");
        }

        static string SphForce(Sim me)
        {
            string wrong = DodReady(me, true);
            if (wrong != null) return wrong + "; verdict: SETUP";
            GameObject can = DodThing("mosquitoRepellent", ProductVersion.EP10);
            if (!(can is MosquitoRepellent)) return "no repellent (Island Paradise not installed?); verdict: SETUP";
            if (sSphHalf == null || sSphDef == null) return "EA's order was not found; verdict: SETUP";
            if (sDodGuest == null || sDodGuest.HasBeenDestroyed || sDodGuest.LotCurrent != me.LotCurrent || !me.LotCurrent.IsResidentialLot) return "the guest is not on this home lot; verdict: SETUP";
            if (sDodWoman.IsOutside || sDodDog.IsOutside || !sDodGuest.IsOutside) return "a test Sim left the place (woman and dog in a room, guest outside); verdict: SETUP";
            bool womanOk = SphCan(me, sDodWoman), guestOk = SphCan(me, sDodGuest), dogOk = SphCan(me, sDodDog);  // EA's test of the half the sprayed Sim must do
            InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(sSphDef, true);
            bool offered = DodPasses(d, me, can);
            List<ObjectPicker.RowInfo> rows = DodRows(d, me, can);
            int woman = DodCount(rows, sDodWoman), guest = DodCount(rows, sDodGuest), dog = DodCount(rows, sDodDog);
            string line = "can be sprayed: woman in a room " + womanOk + ", guest in the garden " + guestOk + ", dog " + dogOk
                + "; entry offered " + offered + ", listed: woman " + woman + ", guest " + guest + ", dog " + dog;
            return line + "; verdict: " + (!womanOk || guestOk || dogOk || !offered || woman != 1 ? "SETUP" : guest == 1 && dog == 1 ? "BROKEN" : guest == 0 && dog == 0 ? "FIXED" : "WRONG");
        }

        static string TbqForce(Sim me)
        {
            string wrong = DodReady(me, false);
            if (wrong != null) return wrong + "; verdict: SETUP";
            if (sTbqDef == null) return "EA's order was not found; verdict: SETUP";
            TubeElevator tube = null;
            foreach (TubeElevator t in Sims3.Gameplay.Queries.GetObjects<TubeElevator>()) { tube = t; break; }
            if (tube == null)
            {
                tube = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", typeof(TubeElevator)) as TubeElevator;  // any model: only the test and the queue are asked
                if (tube != null) sDodThings.Add(tube);
            }
            if (tube == null) return "no tube elevator; verdict: SETUP";
            Sim s = sDodWoman;
            if (s.InteractionQueue.Count != 0) return "her queue is not empty; verdict: SETUP";
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            InteractionInstance ride = ((InteractionDefinition)Activator.CreateInstance(sTbqDef)).CreateInstance(tube, s, p, false, true);
            InteractionInstance other = ((InteractionDefinition)Activator.CreateInstance(sTbqDef)).CreateInstance(tube, s, p, false, true);
            InteractionInstance next = Sim.GiveGiftTantrum.Singleton.CreateInstance(s, s, p, false, true);
            try
            {
                bool added = s.InteractionQueue.Add(ride), alone = ride.Test();
                bool second = s.InteractionQueue.Add(other), still = ride.Test();
                bool behind = s.InteractionQueue.Add(next), starts = ride.Test();  // the test EA's queue asks right before the start
                string line = "ride ordered " + added + ", may start " + alone + "; second floor taken " + second + "; with another order behind it (" + behind + ") may start " + starts;
                return line + "; verdict: " + (!added || !alone || !still || !behind ? "SETUP" : second ? "WRONG" : starts ? "FIXED" : "BROKEN");
            }
            finally
            {
                foreach (InteractionInstance i in new InteractionInstance[] { next, other, ride }) if (s.InteractionQueue.HasInteraction(i)) s.InteractionQueue.RemoveInteractionByRef(i);
            }
        }

        static string WmrMake(Sim me)
        {
            if (DodMakeWoman(me) == null) return "no test Sim; verdict: SETUP";
            sDodBox = GlobalFunctions.CreateObjectOutOfWorld("Mailbox", typeof(MailboxWall)) as MailboxWall;  // EA's wall mailbox on the street mailbox's model
            if (sDodBox == null) return "no wall mailbox; verdict: SETUP";
            sDodThings.Add(sDodBox);
            typeof(MailboxWall).GetField("mDoors", kInstAll).SetValue(sDodBox, new MailboxDoor[] { new MailboxDoor(Slots.Hash("Front")) });  // that model has one place to stand
            bool placed = DodSpot(sDodBox, me.Position);
            sDodBox.AddToWorld();
            sDodItem = DodThing("BookWritten", ProductVersion.BaseGame) ?? DodThing("mosquitoRepellent", ProductVersion.EP10);
            if (sDodItem == null) return "nothing to steal; verdict: SETUP";
            sDodItem.SetStealActors(sDodWoman, me);
            return "mailbox placed " + placed + ", stolen item taken " + sDodWoman.Inventory.TryToAddTemporary(sDodItem);
        }

        static string WmrForce(Sim me)
        {
            string wrong = DodReady(me, false);
            if (wrong == null && (sDodBox == null || sDodItem == null || sDodBox.LotCurrent != me.LotCurrent || sDodItem.Thief != sDodWoman || !sDodWoman.Inventory.Contains(sDodItem))) wrong = "mailbox or stolen item not ready";
            if (wrong != null) return wrong + "; verdict: SETUP";
            if (sDodWoman.LotHome == sDodBox.LotCurrent || sDodBox.GetDoorOfSim(sDodWoman) != null) return "she has a door here; verdict: SETUP";
            sDodOrder = ((InteractionDefinition)sWmrRun.GetField("Singleton", BindingFlags.Static | kDodAll).GetValue(null)).CreateInstance(sDodBox, sDodWoman, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sDodOrder.SelectedObjects = new List<object>(new object[] { sDodItem });
            bool taken = sDodWoman.InteractionQueue.Add(sDodOrder);
            return "a Sim without a door here, order taken " + taken + (taken ? "" : "; verdict: SETUP");
        }

        static string WmrLook(Sim me)
        {
            if (sDodOrder == null || sDodWoman == null || sDodWoman.HasBeenDestroyed) return "no order was given; verdict: SETUP";
            if (sDodWoman.InteractionQueue.HasInteraction(sDodOrder)) return "still busy; verdict: SETUP";
            bool gone = sDodItem.HasBeenDestroyed, kept = !gone && sDodWoman.Inventory.Contains(sDodItem), mood = sDodWoman.BuffManager.HasElement(BuffNames.ReturnedStolenObject);
            return "order over, item given back " + gone + ", moodlet " + mood + "; verdict: " + (gone && mood ? "FIXED" : kept && !mood ? "BROKEN" : "WRONG");
        }

        static string FsvMake(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP11)) return "Into the Future is not installed; verdict: SETUP";
            sDodBot = DodPlace(OccultRobot.MakeRobot(OccultRobot.GetRobotRandomOutfitName(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid)), me, true);
            sDodJuice = DodThing("accessoryGlassEP11", ProductVersion.EP11) as FutureBar.FutureBarGlass;
            if (sDodBot == null || sDodJuice == null) return "Plumbot " + (sDodBot != null) + ", juice " + (sDodJuice != null) + "; verdict: SETUP";
            FutureBar.DrinkData drink = new FutureBar.DrinkData();
            drink.mDrinkName = "ServoJuice";
            sDodJuice.Contents = drink;
            sDodJuice.FoodUnits = 1;
            bool placed = DodSpot(sDodJuice, me.Position);
            sDodJuice.AddToWorld();
            return "Plumbot True, juice on the floor " + (placed && sDodJuice.Parent == null);
        }

        static string FsvForce(Sim me)
        {
            if (sDodBot == null || sDodBot.HasBeenDestroyed || sDodJuice == null || sDodJuice.HasBeenDestroyed || sDodJuice.Parent != null || sDodJuice.InInventory) return "Plumbot or juice not ready; verdict: SETUP";
            sDodBot.Motives.SetValue(CommodityKind.Maintenence, 0f);
            sDodMotive = sDodBot.Motives.GetValue(CommodityKind.Maintenence);
            sDodOrder = FutureBar.FutureBarGlass.DrinkServoJuice.Singleton.CreateInstance(sDodJuice, sDodBot, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool taken = sDodBot.InteractionQueue.Add(sDodOrder);
            return "juice on the floor, order taken " + taken + (taken ? "" : "; verdict: SETUP");
        }

        static string FsvLook(Sim me)
        {
            if (sDodOrder == null || sDodBot == null || sDodBot.HasBeenDestroyed) return "no order was given; verdict: SETUP";
            if (sDodBot.InteractionQueue.HasInteraction(sDodOrder)) return "still busy; verdict: SETUP";
            bool used = sDodJuice.HasBeenDestroyed, floor = !used && sDodJuice.Parent == null && !sDodJuice.InInventory;
            bool up = sDodBot.Motives.GetValue(CommodityKind.Maintenence) > sDodMotive + 5f;
            return "order over, juice used " + used + ", still on the floor " + floor + ", maintenance up " + up + "; verdict: " + (used && up ? "FIXED" : floor && !up ? "BROKEN" : "WRONG");
        }

        static string DodClean()
        {
            int bad = 0;
            foreach (Sim s in sDodSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); if (d != null) d.Dispose(); } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (GameObject o in sDodThings)
                try
                {
                    if (o.HasBeenDestroyed) continue;
                    Sim me = Sim.ActiveActor;
                    if (me != null && me.Inventory.Contains(o)) me.Inventory.RemoveByForce(o);
                    o.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sDodSims.Clear(); sDodThings.Clear();
            sDodWoman = null; sDodGuest = null; sDodDog = null; sDodBot = null; sDodOrder = null; sDodBox = null; sDodItem = null; sDodJuice = null;
            return "test Sims and things taken away, failed " + bad;
        }

        delegate string DodStep(Sim me);

        static object DodCheck(string sw, string what, int slot, DodStep make, DodStep force, DodStep look)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += DodClean();
                else if (me == null || me.LotCurrent == null || me.LotCurrent.IsWorldLot || Household.NpcHousehold == null) line += "no selected Sim on a lot; verdict: SETUP";
                else if (what == "make") { DodClean(); line += make(me); }
                else if (what == "look" && look != null) line += look(me);
                else if (what == "force")
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me);
                }
                else line += "unknown word; verdict: SETUP";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        public static object GiftWhoCheck(string what) { return DodCheck("giftwho", what, kGwh, DodMakeTwo, GwhForce, null); }
        public static object TubeQueueCheck(string what) { return DodCheck("tubequeue", what, kTbq, DodMakeOne, TbqForce, null); }
        public static object SprayHumanCheck(string what) { return DodCheck("sprayhuman", what, kSph, SphMake, SphForce, null); }
        public static object WallMailReturnCheck(string what) { return DodCheck("wallmailreturn", what, kWmr, WmrMake, WmrForce, WmrLook); }
        public static object FloorServoCheck(string what) { return DodCheck("floorservo", what, kFsv, FsvMake, FsvForce, FsvLook); }
    }
}
