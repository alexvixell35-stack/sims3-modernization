using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness checks of PuddleBuffet.cs (docs/12750). "make" makes test Sims and things, "force" (and "look") runs the game's own code on them, "clean" takes them away.
    // Stand-ins: a puddle made without the Plumbot's scare, a buffet table on an ordinary lot, and for the gnomes the clock, put forward and back within one step.
    public static partial class Fixes
    {
        delegate string PbfStep(string what);
        delegate bool VgbRunCall();

        static readonly List<SimDescription> sPbfMade = new List<SimDescription>();
        static readonly List<ObjectGuid> sPbfThings = new List<ObjectGuid>();
        static Household sPbfFamily;
        static string sPbfSaid = "", sPbfAsked = "", sPbfSeen = "";
        static bool sPbfBusy, sPbfSeenOld, sPbfSeenNew;

        public static object OilPuddleCheck(string what) { return PbfCheck("oilpuddle", what, kPbf, PbfOil); }
        public static object VegBuffetCheck(string what) { return PbfCheck("vegbuffet", what, kVgb, VgbBuffet); }
        public static object GnomeNightCheck(string what) { return PbfCheck("gnomenight", what, kGnn, GnnGnomes); }

        // make, force and clean run in a task of their own; ask the same step again until the answer is there.
        static object PbfCheck(string sw, string what, int slot, PbfStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sPbfBusy) return head + "running";
            if (what != "result" && sPbfSaid.Length > 0 && sPbfAsked == key) return head + sPbfSaid;  // asked again: the same answer
            if (what == "make" || what == "force" || what == "clean")
            {
                sPbfBusy = true;
                Simulator.AddObject(new LoopTask(delegate
                {
                    try { PbfRun(head, key, what, slot, step); }
                    finally { sPbfBusy = false; }
                }));
                return head + "running";
            }
            return PbfRun(head, key, what, slot, step);
        }

        static string PbfRun(string head, string key, string what, int slot, PbfStep step)
        {
            string r;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") r = "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") r = PbfClean();
                else
                {
                    if (what == "make") PbfClean();
                    if (what == "force") for (int i = 0; i < 10; i++) c[slot + i] = 0;
                    r = step(what);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "stopped: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            if (what != "result") { sPbfSaid = r; sPbfAsked = key; }
            DiagLine(head + r);
            return head + r;
        }

        static string PbfClean()
        {
            string bad = "";
            int n = 0;
            foreach (ObjectGuid id in sPbfThings)
                try
                {
                    GameObject o = GameObject.GetObject(id) as GameObject;
                    if (o == null || o.HasBeenDestroyed) continue;
                    o.ClearUseList();
                    ResortBuffetTable t = o as ResortBuffetTable;
                    if (t != null) t.CleanupFood();
                    o.Destroy();
                    n++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            foreach (SimDescription d in sPbfMade)
                try
                {
                    Sim s = d.CreatedSim;
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    n++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sPbfThings.Clear();
            sPbfMade.Clear();
            sPbfFamily = null;
            sPbfSaid = ""; sPbfAsked = ""; sPbfSeen = "";
            sPbfSeenOld = false; sPbfSeenNew = false;
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // A grown test Sim without traits of his own; he does nothing by himself.
        static Sim PbfSim(string first, Vector3 at)
        {
            if (sPbfFamily == null) { sPbfFamily = Household.Create(); sPbfFamily.Name = "Pbfoil"; }
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Pbfoil";
            sPbfFamily.Add(d);
            sPbfMade.Add(d);
            Sim s = d.Instantiate(at);
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();
            return s;
        }

        static T PbfThing<T>(int i) where T : GameObject
        {
            return i < sPbfThings.Count ? GameObject.GetObject(sPbfThings[i]) as T : null;
        }

        static T PbfKeep<T>(object o) where T : GameObject
        {
            T t = o as T;
            GameObject g = o as GameObject;
            if (t != null) sPbfThings.Add(t.ObjectId);
            else if (g != null) g.Destroy();
            return t;
        }

        // Ordinary community lots with their ground outdoors, the ones with few people first.
        static List<Lot> PbfPlaces()
        {
            List<Lot> lots = new List<Lot>();
            List<int> ranks = new List<int>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l.LotType == LotType.Tutorial || l.ResortManager != null || l == LotManager.ActiveLot || l.IsHouseboatLot() || l.IsPortLot() || l.IsDivingLot
                    || l.IsJunkyardLot || l.CommercialLotSubType == CommercialLotSubType.kEP1_HiddenTomb || UnchartedIslandMarker.IsUnchartedIsland(l) || Occupation.DoesLotHaveAnyActiveJobs(l)) continue;
                int n = 0, at = 0;
                foreach (Sim s in l.GetSims()) n++;
                while (at < ranks.Count && ranks[at] <= n) at++;
                lots.Insert(at, l);
                ranks.Insert(at, n);
            }
            return lots;
        }

        static bool PbfPut(GameObject o, Lot lot)
        {
            Vector3 mid = lot.GetCenterPosition();
            for (int k = -1; k < 4; k++)
            {
                float x = k < 0 ? mid.x : (mid.x + lot.Corners[k].x) * 0.5f, z = k < 0 ? mid.z : (mid.z + lot.Corners[k].z) * 0.5f;
                if (PbfPutAt(o, lot, new Vector3(x, World.GetTerrainHeight(x, z), z))) return true;
            }
            return false;
        }

        static bool PbfPutAt(GameObject o, Lot lot, Vector3 pos)
        {
            Vector3 fwd = Vector3.UnitZ;
            if (LotManager.GetLotAtPoint(pos) != lot || !GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != lot || !World.IsPositionOutside(pos)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            o.AddToWorld();
            return true;
        }

        // ---- oilpuddle: 0 and 1 on two community lots, 2 beside 0 but in use, 3 in the yard of the played home ----

        static readonly Vector3[] sPbfSpots = new Vector3[4];

        // With the switch on a puddle is dirt, so a tidy Sim can mop it between two steps. A mopped one is laid again where it was,
        // and the one at home always: somebody can be on the way to it, and EA removes the puddle when such an order ends.
        static int PbfLayAgain()
        {
            int n = 0;
            for (int i = 0; i < 4 && i < sPbfThings.Count; i++)
            {
                if (i != 3 && !PbfGone(i)) continue;
                ServoBotOilPuddle p = GlobalFunctions.CreateObjectOutOfWorld("oilPuddle", ProductVersion.EP11, null, null) as ServoBotOilPuddle;
                if (p == null) continue;
                p.SetPosition(sPbfSpots[i]);
                p.AddToWorld();
                GameObject old = PbfThing<GameObject>(i);
                if (old != null) old.Destroy();
                sPbfThings[i] = p.ObjectId;
                n++;
            }
            return n;
        }

        static ServoBotOilPuddle PbfPuddle() { return PbfKeep<ServoBotOilPuddle>(GlobalFunctions.CreateObjectOutOfWorld("oilPuddle", ProductVersion.EP11, null, null)); }

        static bool PbfGone(int i)
        {
            ServoBotOilPuddle p = PbfThing<ServoBotOilPuddle>(i);
            return p == null || p.HasBeenDestroyed || !p.InWorld;
        }

        static string PbfOil(string what)
        {
            Lot home = Sim.ActiveActor == null ? null : Sim.ActiveActor.LotHome;
            if (home == null) return "no selected Sim with a home; verdict: SETUP";
            if (what == "make")
            {
                List<Lot> lots = PbfPlaces();
                if (lots.Count < 2) return "no two community lots; verdict: SETUP";
                bool made = true;
                for (int i = 0; i < 4; i++) made &= PbfPuddle() != null;
                if (!made) return "no oil puddle, is Into the Future installed? verdict: SETUP";
                int first = -1, second = -1;
                for (int i = 0; i < lots.Count && second < 0; i++)
                {
                    if (first < 0) { if (PbfPut(PbfThing<GameObject>(0), lots[i]) && PbfPut(PbfThing<GameObject>(2), lots[i])) first = i; }
                    else if (PbfPut(PbfThing<GameObject>(1), lots[i])) second = i;
                }
                bool yard = PbfPut(PbfThing<GameObject>(3), home);
                for (int i = 0; i < 4; i++) sPbfSpots[i] = PbfThing<GameObject>(i).Position;
                Sim s = PbfSim("Oila", PbfThing<GameObject>(3).Position);
                bool near = s != null && PbfPutAt(s, home, PbfThing<GameObject>(3).Position);
                return "puddles on two community lots " + (second >= 0) + ", in the yard at home " + yard + ", Sim beside it " + near + "; ready " + (second >= 0 && yard && near);
            }
            if (what == "force") DiagLine("oilpuddle: laid again " + PbfLayAgain() + " of 4");
            ServoBotOilPuddle a = PbfThing<ServoBotOilPuddle>(0), b = PbfThing<ServoBotOilPuddle>(1), used = PbfThing<ServoBotOilPuddle>(2), h = PbfThing<ServoBotOilPuddle>(3);
            if (what == "force")
            {
                Sim s = sPbfMade.Count > 0 ? sPbfMade[0].CreatedSim : null;
                if (a == null || b == null || used == null || h == null || s == null) return "a puddle or the Sim is gone; verdict: SETUP";
                used.AddToUseList(s);
                h.AddToUseList(s);  // held while the lot takes the new puddle into its lists; free again only for the questions below
                Simulator.Sleep(60u);
                h.RemoveFromUseList(s);
                bool dirt = Lot.DoesObjectNeedCleaning(h, false), list = home.FindAllObjectsToClean().Contains(h), auto = Lot.DoesObjectNeedCleaning(h, true), busy = Lot.DoesObjectNeedCleaning(used, false);
                InteractionInstance order = home.FindNearestObjectToClean(s, true, true, new Dictionary<GameObject, int>());
                bool mop = order != null && order.Target == h;
                h.AddToUseList(s);  // nobody mops it while we wait for the two others to fade
                a.LotCurrent.MagicallyCleanUp(false, true);
                List<SpreadUnit> units = new List<SpreadUnit>();
                AddCleanUpUnits(units, b.LotCurrent, false);
                foreach (SpreadUnit u in units) u();
                sPbfSeen = "at home it is dirt for a maid " + dirt + ", in her list " + list + ", an order to mop it " + mop + "; for the game's automatic cleaning at home " + auto + ", while in use " + busy;
                sPbfSeenOld = !dirt && !list && !mop && !auto && !busy;
                sPbfSeenNew = dirt && list && mop && !auto && !busy;
                return sPbfSeen + "; cleaned";
            }
            if (sPbfSeen.Length == 0) return "the step force has not run; verdict: SETUP";
            bool ga = PbfGone(0), gb = PbfGone(1), gu = PbfGone(2), gh = PbfGone(3);
            bool old = sPbfSeenOld && !ga && !gb && !gu && !gh, good = sPbfSeenNew && ga && gb && !gu && !gh;
            return "after the night the puddle of a community lot is gone " + ga + ", with easpreadlots " + gb + ", the one in use " + gu + ", the one at home " + gh + "; before: " + sPbfSeen
                + "; verdict: " + PbfSays("oilpuddle", old, good);
        }

        static string PbfSays(string sw, bool old, bool good) { return old ? "BROKEN" : !good ? "WRONG" : ShortcutOn(sw) ? "FIXED" : "NOBUG"; }

        // ---- vegbuffet ----

        static readonly FieldInfo sVgbFood = typeof(ResortBuffetTable).GetField("mFoodType", kInstAll), sVgbQuality = typeof(ResortBuffetTable).GetField("mQuality", kInstAll);

        // The dish the Sim has just been sent to: 0 none, 1 without meat, 2 with meat. The order is taken out again in the same step.
        static int VgbTook(Sim s, ResortBuffetTable t)
        {
            int r = 0;
            foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList))
            {
                ServingContainerGroup g = i.Target as ServingContainerGroup;
                if (g == null || g.Parent != t || !(i.InteractionDefinition is ServingContainerGroup.ServingContainerGroup_GrabAServing.Definition)) continue;
                r = g.IsVegetarian ? 1 : 2;
                s.InteractionQueue.RemoveInteractionByRef(i);
            }
            return r;
        }

        // n[0..2]: nothing, without meat, with meat. guest: the one who is counted, when the actor only takes him along.
        static int[] VgbDraw(ResortBuffetTable t, Sim actor, Sim guest, int times)
        {
            int[] n = new int[3];
            InteractionDefinition dine = sVgbDine.GetField("Singleton", kStaticAll).GetValue(null) as InteractionDefinition;
            for (int k = 0; k < times; k++)
            {
                InteractionInstance i = dine.CreateInstance(t, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (guest != null)
                {
                    List<object> with = new List<object>();
                    with.Add(guest);
                    i.SelectedObjects = with;
                }
                ((VgbRunCall)Bind(typeof(VgbRunCall), i, sVgbDine.GetMethod("Run", kInstAll)))();
                int own = VgbTook(actor, t);
                n[guest == null ? own : VgbTook(guest, t)]++;
            }
            return n;
        }

        static string VgbBuffet(string what)
        {
            if (sVgbDine == null || sVgbFood == null || sVgbQuality == null) return "a member of ResortBuffetTable is missing; verdict: SETUP";
            if (what == "make")
            {
                ResortBuffetTable b = PbfKeep<ResortBuffetTable>(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98B2B0ul, 0x319E4F1Du, 0x90000000u)));
                if (b == null) return "no resort buffet, is Island Paradise installed? verdict: SETUP";
                List<Lot> lots = PbfPlaces();
                if (lots.Count == 0) return "no community lot; verdict: SETUP";
                Sim eats = PbfSim("Vega", lots[0].GetCenterPosition()), other = PbfSim("Omna", lots[0].GetCenterPosition());
                if (eats == null || other == null) return "no test Sim; verdict: SETUP";
                bool trait = eats.TraitManager.AddElement(TraitNames.Vegetarian) && eats.HasTrait(TraitNames.Vegetarian) && !other.HasTrait(TraitNames.Vegetarian), put = false;
                foreach (Lot l in lots)
                    if (l.GetObjects<ResortBuffetTable>().Length == 0 && PbfPut(b, l) && PbfPutAt(eats, l, b.Position) && PbfPutAt(other, l, b.Position)) { put = true; break; }
                // an empty one beside it: buffetemptypick then makes the draw for a further plate itself
                ResortBuffetTable bare = PbfKeep<ResortBuffetTable>(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98B2B0ul, 0x319E4F1Du, 0x90000000u)));
                if (bare == null) return "no second buffet; verdict: SETUP";
                bare.AddToWorld();
                bare.SetPosition(b.Position + new Vector3(3f, 0f, 0f));
                sVgbFood.SetValue(b, ResortBuffetTable.FoodType.Lunch);
                sVgbQuality.SetValue(b, (ushort)1);
                b.ServeFood();
                int dishes, green = VgbGreen(b, out dishes).Count;
                put &= bare.LotCurrent == b.LotCurrent && bare.RoomId == b.RoomId;
                return "one Sim a vegetarian, one not " + trait + ", both tables and both Sims on one lot " + put + "; lunch of " + dishes + " dishes, without meat " + green + "; ready " + (trait && put && dishes == 4 && green > 0 && green < 4);
            }
            ResortBuffetTable t = PbfThing<ResortBuffetTable>(0);
            Sim veg = sPbfMade.Count > 1 ? sPbfMade[0].CreatedSim : null, any = sPbfMade.Count > 1 ? sPbfMade[1].CreatedSim : null;
            if (t == null || veg == null || any == null) return "the table or a Sim is gone; verdict: SETUP";
            if (veg.LotCurrent != t.LotCurrent || veg.RoomId != t.RoomId) return "the vegetarian is not where the table is; verdict: SETUP";
            int[] first = VgbDraw(t, veg, null, 40), plain = VgbDraw(t, any, null, 40), guest = VgbDraw(t, any, veg, 40), more = new int[3];
            for (int k = 0; k < 40; k++) { ResortBuffetTable.ConsumeMoreFood(veg); more[VgbTook(veg, t)]++; }
            sVgbFood.SetValue(t, ResortBuffetTable.FoodType.Sushi);
            t.ServeFood();
            int all, left = VgbGreen(t, out all).Count;
            int[] only = VgbDraw(t, veg, null, 5);
            DiagLine("vegbuffet draws (none/without meat/with meat): first " + VgbShow(first) + ", other Sim " + VgbShow(plain) + ", guest " + VgbShow(guest) + ", further " + VgbShow(more) + ", sushi " + VgbShow(only)
                + " of " + all + " dishes, without meat " + left);
            bool served = first[0] + plain[0] + guest[0] + more[0] == 0, rest = served && plain[1] > 0 && plain[2] > 0 && left == 0 && only[2] == 5;
            return "everybody gets a dish " + served + "; meat for the vegetarian: first plate " + (first[2] > 0) + ", as a guest " + (guest[2] > 0) + ", further plate " + (more[2] > 0)
                + "; the other Sim gets both kinds " + (plain[1] > 0 && plain[2] > 0) + "; only meat on the table: served as before " + (left == 0 && only[2] == 5)
                + "; verdict: " + PbfSays("vegbuffet", rest && first[2] > 0 && guest[2] > 0 && more[2] > 0, rest && first[2] + guest[2] + more[2] == 0);
        }

        static string VgbShow(int[] n) { return n[0] + "/" + n[1] + "/" + n[2]; }

        // ---- gnomenight: 0 in the pocket of a test Sim, 1 on a community lot ----

        static float GnnLeft(MagicGnomeBase g) { return g.GetTimeLeft((AlarmHandle)sGnnAlarm.GetValue(g), TimeUnit.Hours); }
        static bool GnnComesAtNight(MagicGnomeBase g) { return GnnAtNight((SimClock.HoursPassedOfDay + GnnLeft(g)) % 24f); }
        static void GnnSet(MagicGnomeBase g, float hours, float noted)
        {
            g.SetNewAlarmTime((AlarmHandle)sGnnAlarm.GetValue(g), hours, TimeUnit.Hours);
            sGnnHour.SetValue(g, noted);
        }

        static void GnnClock(float hour)
        {
            float d = hour - SimClock.HoursPassedOfDay;
            if (d < 0f) d += 24f;
            SimClock.TicksAdvanced += SimClock.ConvertToTicks(d, TimeUnit.Hours);
        }

        static string GnnGnomes(string what)
        {
            if (sGnnAlarm == null || sGnnHour == null || sGnnStart == null || sGnnEnd == null || sGnnRetry == null || sGnnEngaged == null) return "a member of MagicGnomeBase is missing; verdict: SETUP";
            if (what == "make")
            {
                List<Lot> lots = PbfPlaces();
                MagicGnome p = PbfKeep<MagicGnome>(GlobalFunctions.CreateObjectOutOfWorld("magicGnome")), o = PbfKeep<MagicGnome>(GlobalFunctions.CreateObjectOutOfWorld("magicGnome"));
                Sim s = lots.Count == 0 || p == null || o == null ? null : PbfSim("Gnoma", lots[0].GetCenterPosition());
                if (s == null) return "no community lot, gnome or test Sim; verdict: SETUP";
                bool put = false;
                foreach (Lot l in lots) if (PbfPut(o, l) && PbfPutAt(s, l, o.Position)) { put = true; break; }
                bool has = s.Inventory.TryToAddTemporary(p) && p.InInventory;
                return "one gnome in a pocket " + has + ", one on a community lot " + put + "; ready " + (has && put);
            }
            MagicGnome pocket = PbfThing<MagicGnome>(0), lot = PbfThing<MagicGnome>(1);
            Sim carrier = sPbfMade.Count > 0 ? sPbfMade[0].CreatedSim : null;
            if (pocket == null || lot == null || carrier == null || !pocket.InInventory || lot.InInventory) return "a gnome or the Sim is gone; verdict: SETUP";
            if (GnnLeft(pocket) <= 0f || GnnLeft(lot) <= 0f) return "no alarm for the gnome in the pocket " + (GnnLeft(pocket) <= 0f) + ", on the lot " + (GnnLeft(lot) <= 0f) + "; verdict: SETUP";
            long clock = SimClock.TicksAdvanced;
            try
            {
                GnnClock(23f);
                GnnSet(pocket, 23.5f, 22.5f);
                float before = GnnLeft(pocket);
                for (int i = 0; i < 20; i++) pocket.EnactTrickeryFade();
                float shift = GnnLeft(pocket) - before;
                GnnSet(pocket, 10f, 22.5f);  // an older save: the alarm stands at 9 in the morning
                pocket.EnactTrickeryFade();
                bool oldPocket = GnnComesAtNight(pocket);
                GnnSet(lot, 10f, 0.5f);
                lot.ScheduleTrickery();
                bool oldLot = GnnComesAtNight(lot);
                lot.AddToUseList(carrier);
                GnnSet(lot, 24f, 23f);  // as the daily alarm stands when it rings
                lot.EnactTrickeryFade();
                float again = GnnLeft(lot);
                GnnClock((float)sGnnEnd.GetValue(null) - 0.1f);
                GnnSet(lot, 24f, (float)sGnnEnd.GetValue(null) - 0.1f);
                lot.EnactTrickeryFade();
                bool next = GnnLeft(lot) > 1f && GnnComesAtNight(lot);
                lot.IsAngry = true;
                lot.EnactTrickeryFade();
                float mad = GnnLeft(lot) * 60f;
                bool angry = mad > 29f && mad < 61f;
                bool bad = shift > 4.9f && shift < 5.1f && !oldPocket && !oldLot && again > 24.1f && !next, good = shift > -0.02f && shift < 0.02f && oldPocket && oldLot && again > 0.2f && again < 0.3f && next;
                return "20 nights in a pocket move it by " + Math.Round(shift, 1).ToString("0.0") + " h; an alarm in the morning goes back to the night: in the pocket " + oldPocket + ", on the lot " + oldLot
                    + "; in use at 23:00, asked again after " + again.ToString("0.00") + " h; at the end of the night, next time at night " + next + "; angry as before " + angry
                    + "; verdict: " + PbfSays("gnomenight", angry && bad, angry && good);
            }
            finally
            {
                lot.RemoveFromUseList(carrier);
                lot.IsAngry = false;
                SimClock.TicksAdvanced = clock;
            }
        }
    }
}
