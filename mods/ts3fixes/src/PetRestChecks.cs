using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of PetRest.cs (docs/12774): makes its own animals on the home lot, asks the game's own scoring, sends the dog to lie down on the floor, then the dog into a pet house and the
    // cat into a pet bed, takes everything away. "make", "force", "bed" and "clean" run in their own task, the harness asks again until the answer is there.
    public static partial class Fixes
    {
        delegate string PrqStep(string what, Sim me);

        static readonly List<SimDescription> sPrqMade = new List<SimDescription>();
        static bool sPrqBusy;
        static string sPrqAnswer = "", sPrqAsked = "";
        static InteractionInstance sPrqOrder;
        static readonly List<GameObject> sPrqThings = new List<GameObject>();  // petlierest: pet house, pet bed (from "bed" on), then the floor places of the pets; wildgraze: plant, picked food, soil
        static readonly InteractionInstance[] sPrqRests = new InteractionInstance[2];  // the dog's in the house, the cat's in the bed
        static readonly AlarmHandle[] sPrqAlarms = new AlarmHandle[2];
        static readonly bool[] sPrqSeen = new bool[2];
        static readonly float[] sPrqLeft = new float[2];
        static readonly string[] kPrqPlaces = { "pet house", "pet bed" };

        static object PrqCheck(string sw, string what, int slot, PrqStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sPrqBusy) return head + "running";
            if (what != "result" && sPrqAnswer.Length > 0 && sPrqAsked == key) return head + sPrqAnswer;
            if (what != "make" && what != "force" && what != "bed" && what != "clean") return PrqRun(head, key, what, slot, step);
            sPrqBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try
                {
                    if (what == "make" || what == "clean") { PrqLetGo(); Simulator.Sleep(5u); }
                    PrqRun(head, key, what, slot, step);
                }
                finally { sPrqBusy = false; }
            }));
            return head + "running";
        }

        static string PrqRun(string head, string key, string what, int slot, PrqStep step)
        {
            string line = head, said = null;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") said = PrqAway();
                else if (!GameUtils.IsInstalled(ProductVersion.EP5)) said = "Pets is not installed; verdict: SETUP";
                else if (Sim.ActiveActor == null || Sim.ActiveActor.Household == null || Sim.ActiveActor.Household.LotHome == null) said = "no played family with a home; verdict: SETUP";
                else
                {
                    if (what == "make") PrqAway();
                    if (what == "force") for (int i = 0; i < 10; i++) c[slot + i] = 0;
                    said = step(what, Sim.ActiveActor);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { said = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            if (said != null)
            {
                if (said.IndexOf("verdict: WAIT", StringComparison.Ordinal) < 0) { sPrqAnswer = said; sPrqAsked = key; }
                line += said;
            }
            DiagLine(line);
            return line;
        }

        // The animals leave bed, house and floor by the game's own reset; PrqAway takes them out of the world afterwards.
        static void PrqLetGo()
        {
            foreach (SimDescription d in sPrqMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s == null || s.HasBeenDestroyed) continue;
                    PetSurfacePosture lies = s.Posture as PetSurfacePosture;
                    GameObject under = lies == null ? null : lies.Container as PetSurfacePosture.PetSurfaceFloorJig;
                    if (under != null && !sPrqThings.Contains(under)) sPrqThings.Add(under);
                    s.InteractionQueue.CancelAllInteractions();
                    s.SetObjectToReset();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DiagLine("petrest: letting go of " + d.FirstName + " failed: " + e.GetType().Name + " " + e.Message); }
        }

        static string PrqAway()
        {
            string bad = "";
            foreach (SimDescription d in sPrqMade)
                try
                {
                    Sim s = d.CreatedSim;
                    PetPoolManager.RemovePet(PetPoolType.WildHorse, d);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.UnParent(); s.Destroy(); }
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            int n = sPrqMade.Count;
            sPrqMade.Clear();
            foreach (GameObject o in sPrqThings)
                try { if (!o.HasBeenDestroyed) o.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + o.GetType().Name + " " + e.GetType().Name; }
            sPrqThings.Clear();
            for (int i = 0; i < 2; i++) { sPrqRests[i] = null; sPrqAlarms[i] = AlarmHandle.kInvalidHandle; sPrqSeen[i] = false; sPrqLeft[i] = 0f; }
            sPrqOrder = null; sPrqAnswer = ""; sPrqAsked = "";
            return "cleaned " + n + " test animals" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static Sim PrqSim(int i) { Sim s = i < sPrqMade.Count ? sPrqMade[i].CreatedSim : null; return s == null || s.HasBeenDestroyed ? null : s; }

        static SimDescription PrqDesc(CASAgeGenderFlags species)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (d == null) return null;
            d.FirstName = "Rest" + sPrqMade.Count; d.LastName = "Prqpet";
            sPrqMade.Add(d);
            return d;
        }

        static Sim PrqBorn(SimDescription d, Lot home)
        {
            Sim s = d.Instantiate(home.EntryPoint());
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();  // a trait has its own likings
            return s;
        }

        // A place indoors, away from doors and stairs, the ground floor first; the yard when there is none. A room number does not say indoors: a fenced yard or a terrace has one
        // too, and the game calls a room with a number outdoors when less than half of it is covered. So the place itself is asked. Up to 3 tries in each room.
        static bool PrqInside(GameObject s, Lot home)
        {
            Vector3 pos, fwd;
            List<GameObject> all = new List<GameObject>(home.GetObjects<GameObject>());
            for (int ground = 1; ground >= 0; ground--)
            {
                Dictionary<int, int> tries = new Dictionary<int, int>();
                foreach (GameObject o in all)
                {
                    int room = o.RoomId, n;
                    if (o is Sim || o.InInventory || room <= 0 || (o.Level == 0) != (ground == 1) || o.IsOutside) continue;
                    tries.TryGetValue(room, out n);
                    if (n >= 3) continue;
                    tries[room] = n + 1;
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(o.Position);
                    f.RequiredRoomID = room;
                    f.MaximumSearchRadius = 4f;
                    if (!World.FindGoodLocation(s.ObjectId, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != home || World.IsPositionOutside(pos) || ShlNearPortal(home, pos)) continue;
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    return true;
                }
            }
            return PrqYard(s, home);
        }

        static string PrqSpot(Sim s)
        {
            return (s.IsOutside ? "outdoors" : "indoors") + " (room " + s.RoomId + ", level " + s.Level + ", roof or floor above " + World.HasAnyRoofOrFloorAbovePos(s.Position) + ")";
        }

        static string PrqSky() { return "weather " + (Sims3.Gameplay.Seasons.SeasonsManager.Enabled ? Sims3.Gameplay.Seasons.SeasonsManager.CurrentWeather.ToString() : "none, no Seasons"); }

        static bool PrqYard(GameObject s, Lot home)
        {
            Vector3 pos = home.EntryPoint(), fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) return false;
            s.SetPosition(pos);
            s.SetForward(fwd);
            return true;
        }

        // The large bed takes cats and dogs of every size. Both are made by their key in the game's own list of objects.
        static string PrqFurnish(Lot home)
        {
            ulong[] keys = { 0x000000000098AA00ul, 0x000000000098AA06ul };
            for (int i = 0; i < 2; i++)
            {
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(keys[i], 0x319E4F1Du, 0x48000000u)) as GameObject;
                if (o != null) sPrqThings.Add(o);
                if (i == 0 ? !(o is PetHouse) : !(o is PetBedLarge)) return "no " + kPrqPlaces[i] + " could be made";
                if (i == 0 ? !PrqYard(o, home) : !PrqInside(o, home)) return "no place for the " + kPrqPlaces[i];
                o.AddToWorld();
            }
            return null;
        }

        static InteractionObjectPair PrqLieOf(GameObject o)
        {
            foreach (InteractionObjectPair p in o.Interactions) if (p.Tuning != null && sPrqOffers.Contains(p.Tuning)) return p;
            return null;
        }

        static float PrqScore(Sim s, InteractionDefinition d) { return s.Autonomy.CalculateScoreForObjectInteraction(new InteractionObjectPair(d, s)); }

        static void PrqContent(Sim s, float lie)
        {
            s.Motives.MaxEverything();
            s.Motives.SetValue(CommodityKind.LieDown, lie);
        }

        static string PrqN(float f) { return ((int)Math.Round(f)).ToString(); }

        // ---- petlierest: make, force, look, clean ---------------------------------------------------------------------------

        static string PrqRestStep(string what, Sim me)
        {
            Lot home = me.Household.LotHome;
            if (what == "make")
            {
                CASAgeGenderFlags[] kinds = { CASAgeGenderFlags.Dog, CASAgeGenderFlags.Cat };
                foreach (CASAgeGenderFlags k in kinds)
                {
                    SimDescription d = PrqDesc(k);
                    if (d == null) return "no " + k + " could be made; verdict: SETUP";
                    me.Household.Add(d);
                    Sim s = PrqBorn(d, home);
                    if (s == null || !PrqInside(s, home)) return "no place for the " + k + "; verdict: SETUP";
                }
                return "ready True, dog " + PrqSpot(PrqSim(0)) + ", cat " + PrqSpot(PrqSim(1)) + ", " + PrqSky() + ", lying down is " + sPrqSaid;
            }
            Sim dog = PrqSim(0), cat = PrqSim(1);
            if (dog == null || cat == null) return "no dog or no cat; verdict: SETUP";
            if (what == "force") return PrqRestForce(dog, cat);
            if (what == "look") return PrqRestLook(dog);
            if (what == "bed") return PrqBedOrder(dog, cat, home);
            if (what == "bedlook") return PrqBedLook(dog, cat);
            return "make|force|look|bed|bedlook|result|clean";
        }

        static string PrqRestForce(Sim dog, Sim cat)
        {
            InteractionDefinition lie = PetSurfacePosture.LayDownHere.Singleton;
            bool on = ShortcutOn("petlierest");
            if (sPrqOffers.Count == 0) return "lying down is " + sPrqSaid + "; verdict: NOBUG";
            bool need = dog.Motives.HasMotive(CommodityKind.LieDown) && cat.Motives.HasMotive(CommodityKind.LieDown);
            List<InteractionObjectPair> listed = dog.SimCommodityInteractionMap.InteractionsForCommodity(CommodityKind.LieDown);
            bool inList = false;
            if (listed != null) foreach (InteractionObjectPair p in listed) if (object.ReferenceEquals(p.InteractionDefinition, lie)) inList = true;
            PrqContent(dog, -80f); PrqContent(cat, -80f);
            foreach (Sim s in new Sim[] { dog, cat })
                if (s.LotCurrent != s.LotHome || s.IsOutside)  // walked out since "make"
                {
                    s.InteractionQueue.CancelAllInteractions(); Simulator.Sleep(5u);
                    PrqInside(s, s.LotHome);
                }
            string spots = "dog " + PrqSpot(dog) + ", cat " + PrqSpot(cat) + ", " + PrqSky();
            DiagLine("petlierest spots: " + spots);
            if (!need || dog.LotCurrent != dog.LotHome || cat.LotCurrent != cat.LotHome) return "the need is there " + need + ", at home " + (dog.LotCurrent == dog.LotHome && cat.LotCurrent == cat.LotHome) + "; verdict: SETUP";
            // Both pets are kept out of the rain, so this step gives no verdict on PrqWet; the answer names places and weather.
            if (PrqWet(dog) || PrqWet(cat)) return "no free place indoors on the home lot: " + spots + "; verdict: SETUP";
            float d1 = PrqScore(dog, lie), c1 = PrqScore(cat, lie);
            PrqContent(dog, 100f);
            float d2 = PrqScore(dog, lie);
            PrqContent(dog, -80f);
            dog.Motives.SetValue(CommodityKind.Hunger, -70f);
            float d3 = PrqScore(dog, lie);
            PrqContent(dog, -100f);
            bool start = on && PrqStart(dog) && dog.Motives.GetValue(CommodityKind.LieDown) > -99f;
            PrqContent(dog, -80f);
            DiagLine("petlierest scores: dog " + PrqN(d1) + ", cat " + PrqN(c1) + ", rested dog " + PrqN(d2) + ", hungry dog " + PrqN(d3));
            bool wants = d1 > 50f && c1 > 50f, never = d1 <= 0.01f && c1 <= 0.01f;
            if (wants)
            {
                sPrqOrder = lie.CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                if (!dog.InteractionQueue.Add(sPrqOrder)) return "the dog did not take the order to lie down; verdict: SETUP";
            }
            int[] c = PatchCounters();
            bool calm = d2 < 5f && d3 <= 0.01f;
            return "tired of standing, needs fine: dog wants to lie down " + (d1 > 50f) + ", cat " + (c1 > 50f) + "; a rested dog " + (d2 >= 5f) + ", a hungry one " + (d3 > 0.01f)
                + "; listed for the need " + inList + "; old save given a start " + start + "; " + spots + "; rain rule not tested; verdict: "
                + (c[kPrqRest + 2] != 0 || !inList ? "WRONG" : !on && never && calm && c[kPrqRest] > 0 ? "BROKEN" : on && wants && calm && start && c[kPrqRest + 1] > 0 ? "FIXED" : "WRONG");
        }

        static string PrqRestLook(Sim dog)
        {
            if (!ShortcutOn("petlierest")) return "never lies down just to rest, need still low " + (dog.Motives.GetValue(CommodityKind.LieDown) < -60f) + "; verdict: BROKEN";
            if (sPrqOrder == null) return "no order was given; verdict: SETUP";
            PetSurfacePosture p = dog.Posture as PetSurfacePosture;
            bool lies = p != null && p.IsOnFloor;
            if (!lies) return "on its way " + dog.InteractionQueue.HasInteraction(sPrqOrder) + "; verdict: WAIT";
            float v = dog.Motives.GetValue(CommodityKind.LieDown);
            bool clear = !ShlNearPortal(dog.LotCurrent, dog.Position);
            return "lies on the floor True, need filled " + (v > 60f) + ", away from doors and stairs " + clear + "; verdict: " + (v > 60f && clear ? "FIXED" : "WRONG");
        }

        // ---- petlierest: bed, bedlook: the offers of the pet house and the pet bed, and the end of a rest there ------------

        static void PrqTimed(InteractionInstance i, AlarmHandle h)
        {
            for (int k = 0; k < 2; k++) if (sPrqRests[k] != null && object.ReferenceEquals(sPrqRests[k], i)) sPrqAlarms[k] = h;
        }

        static string PrqBedOrder(Sim dog, Sim cat, Lot home)
        {
            if (sPrqOffers.Count == 0) return "lying down is " + sPrqSaid + "; verdict: NOBUG";
            if (cat.Posture is PetSurfacePosture) return "the cat does not stand; verdict: SETUP";
            if (sPrqThings.Count == 0)
            {
                string no = PrqFurnish(home);  // only now: standing free for longer, the offer would draw the family's pets and strays there first
                if (no != null) return no + "; verdict: SETUP";
                Simulator.Sleep(5u);
            }
            if (sPrqThings.Count < 2) return "no pet house or no pet bed; verdict: SETUP";
            bool on = ShortcutOn("petlierest"), wants = true, never = true, listed = true;
            string hooks = EpJoin(EpLive(typeof(PrqHouseHook), 1), EpLive(typeof(PrqBedHook), 1)), line = "", log = "petlierest places:";
            Sim[] pets = { dog, cat };
            InteractionObjectPair[] lies = new InteractionObjectPair[2];
            PrqContent(cat, -80f);
            for (int i = 0; i < 2; i++)
            {
                GameObject o = sPrqThings[i];
                if (o.HasBeenDestroyed || o.LotCurrent != home || pets[i].LotCurrent != home) return "the " + kPrqPlaces[i] + " stands at home " + (!o.HasBeenDestroyed && o.LotCurrent == home) + ", its pet is at home " + (pets[i].LotCurrent == home) + "; verdict: SETUP";
                if (o.InUse) return "the " + kPrqPlaces[i] + " is in use by " + o.ActorsUsingMe[0].FirstName + "; verdict: SETUP";
                lies[i] = PrqLieOf(o);
                if (lies[i] == null) return "the " + kPrqPlaces[i] + " does not offer to lie down; verdict: WRONG";
                List<InteractionObjectPair> l = home.Map == null ? null : home.Map.InteractionsForCommodity(CommodityKind.LieDown);
                if (l == null || !l.Contains(lies[i])) listed = false;
                PrqContent(pets[i], -80f);
                float v = cat.Autonomy.CalculateScoreForObjectInteraction(lies[i]);  // the cat stands; to the dog on the floor everything else is worth nothing for an hour
                if (v <= 20f) wants = false;
                if (v >= 5f) never = false;
                line += (i == 0 ? "" : ", ") + kPrqPlaces[i] + " wanted " + (v > 20f);
                log += " " + kPrqPlaces[i] + " " + PrqN(v);
            }
            DiagLine(log);
            line += "; listed for the need " + listed + "; hooks " + (hooks.Length == 0 ? "in place" : hooks) + "; verdict: ";
            if (hooks.Length != 0 || !listed) return line + "WRONG";
            if (!on) return line + (never ? "BROKEN" : "WRONG");
            if (!wants) return line + "WRONG";
            for (int i = 0; i < 2; i++)
            {
                InteractionInstance order = lies[i].InteractionDefinition.CreateInstance(sPrqThings[i], pets[i], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                sPrqRests[i] = order;
                pets[i].InteractionQueue.CancelAllInteractions();
                if (!pets[i].InteractionQueue.Add(order)) return "the order for the " + kPrqPlaces[i] + " was not taken; verdict: SETUP";
            }
            return line + "FIXED";
        }

        // First each pet must lie there with the hour running; then its alarm is set to ring in a minute, and the order must be over.
        static string PrqBedLook(Sim dog, Sim cat)
        {
            if (!ShortcutOn("petlierest")) return "no rest in a pet house or a pet bed without the offer; verdict: BROKEN";
            Sim[] pets = { dog, cat };
            string line = "";
            bool all = true, hour = true;
            for (int i = 0; i < 2; i++)
            {
                if (sPrqRests[i] == null) return "no order was given; verdict: SETUP";
                bool now = object.ReferenceEquals(pets[i].CurrentInteraction, sPrqRests[i]);
                if (!sPrqSeen[i] && now && sPrqAlarms[i] != AlarmHandle.kInvalidHandle && pets[i].Posture != null && pets[i].Posture.Container == sPrqThings[i])
                {
                    sPrqLeft[i] = AlarmManager.Global.GetTimeLeft(sPrqAlarms[i], TimeUnit.Minutes);
                    sPrqSeen[i] = true;
                    AlarmManager.Global.SetNewAlarmTime(sPrqAlarms[i], 1f, TimeUnit.Minutes);
                }
                bool gone = !now && !pets[i].InteractionQueue.HasInteraction(sPrqRests[i]), ended = sPrqSeen[i] && gone;
                if (gone && !sPrqSeen[i]) return "the order for the " + kPrqPlaces[i] + " ended before the pet lay there, in use by " + (sPrqThings[i].InUse ? sPrqThings[i].ActorsUsingMe[0].FirstName : "nobody") + "; verdict: SETUP";
                if (!ended) all = false;
                if (sPrqSeen[i] && (sPrqLeft[i] <= 0f || sPrqLeft[i] > kPrqRestMinutes)) hour = false;
                line += (i == 0 ? "" : ", ") + kPrqPlaces[i] + ": lay there " + sPrqSeen[i] + ", over when the alarm rang " + ended;
            }
            line += "; the alarm was set within the hour " + hour + "; verdict: ";
            if (!hour) return line + "WRONG";
            return line + (all ? "FIXED" : "WAIT");
        }

        public static object PetLieRestCheck(string what) { return PrqCheck("petlierest", what, kPrqRest, PrqRestStep); }

        // ---- wildgraze: make, force, clean -----------------------------------------------------------------------------------

        static bool PrqPool(SimDescription d)
        {
            if (PetPoolManager.AddPet(PetPoolType.WildHorse, d)) return true;
            PetPool pool;
            if (Household.PetHousehold == null || !PetPoolManager.TryGetPetPool(PetPoolType.WildHorse, out pool) || pool.SimDescriptionIds == null) return false;
            List<ulong> ids = pool.SimDescriptionIds, town = new List<ulong>(ids);
            ids.RemoveRange(1, ids.Count - 1);  // the pool is full: room for the length of this one call, the town's horses stay where they are
            try { return PetPoolManager.AddPet(PetPoolType.WildHorse, d); }
            finally { foreach (ulong id in town) if (!ids.Contains(id)) ids.Add(id); }
        }

        // First the game's search, for an object in the world already as the game's own spawner of plants has it; when it finds nothing, set down at the lot's entry without a
        // search. Nobody walks to these things: they are only scored, and the score of these two orders does not ask for a way there.
        static string PrqSetDown(GameObject o, Lot home)
        {
            o.AddToWorld();
            if (PrqYard(o, home)) return "by the game's search";
            o.SetPosition(World.SnapToFloor(home.EntryPoint()));
            return "without a search";
        }

        // A tomato plant and a picked tomato in the yard. Null when something is missing, then "no" says what.
        static string PrqSow(Lot home, out string no)
        {
            IngredientData tomato;
            no = "no tomato in the game";
            if (!IngredientData.NameToDataMap.TryGetValue("Tomato", out tomato)) return null;
            no = "no soil could be made";
            Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
            if (soil == null) return null;
            sPrqThings.Add(soil);
            string where = "plant set down " + PrqSetDown(soil, home);
            soil.SetPlanted();
            Ingredient seed = Ingredient.Create(tomato, Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed), food = Ingredient.Create(tomato);
            if (food != null) sPrqThings.Insert(0, food);
            Plant plant = seed == null ? null : Plant.CreatePlantFromSeed(seed, soil, null);
            if (seed != null) seed.Destroy();
            if (plant != null) sPrqThings.Insert(0, plant);  // goes before its soil
            no = "plant made " + (plant != null) + ", tomato made " + (food != null);
            if (plant == null || food == null) return null;
            return where + ", tomato " + PrqSetDown(food, home);
        }

        // What the game's own scoring says for the plant and the picked tomato, first at ease, then hungry. Null when one of them is gone.
        static float[] PrqFoodScores(Sim horse)
        {
            float[] v = new float[4];
            for (int i = 0; i < 2; i++)
            {
                GameObject o = i < sPrqThings.Count ? sPrqThings[i] : null;
                if (o == null || o.HasBeenDestroyed || o.LotCurrent == null) return null;
                InteractionTuning t = PrqTuning(kPrqFood[i]);
                InteractionObjectPair eat = null;
                foreach (InteractionObjectPair p in o.Interactions) if (t != null && object.ReferenceEquals(p.Tuning, t)) eat = p;
                if (eat == null) return null;
                horse.Motives.MaxEverything();
                horse.Motives.SetValue(CommodityKind.RoleWildHorse, 0f);  // where the game keeps it; does nothing without the need
                v[i] = horse.Autonomy.CalculateScoreForObjectInteraction(eat);
                horse.Motives.SetValue(CommodityKind.Hunger, -50f);
                v[i + 2] = horse.Autonomy.CalculateScoreForObjectInteraction(eat);
            }
            horse.Motives.MaxEverything();
            return v;
        }

        static string PrqWildStep(string what, Sim me)
        {
            Lot home = me.Household.LotHome;
            if (what == "make")
            {
                string no, where = PrqSow(home, out no);
                if (where == null) return no + "; verdict: SETUP";
                return "ready " + (Household.PetHousehold != null) + ", " + where;
            }
            if (what != "force") return "make|force|result|clean";
            SimDescription wd = PrqDesc(CASAgeGenderFlags.Horse), fd = PrqDesc(CASAgeGenderFlags.Horse);
            if (wd == null || fd == null || !PrqPool(wd)) return "no horse or no wild pool; verdict: SETUP";
            me.Household.Add(fd);
            Sim wild = PrqBorn(wd, home), own = PrqBorn(fd, home);
            if (wild == null || own == null) return "wild horse in the world " + (wild != null) + ", the family's " + (own != null) + "; verdict: SETUP";
            PrqYard(wild, home); PrqYard(own, home);  // where there is no room they stay at the entry where they came in, they are only scored
            bool isWild = WildHorses.IsWildHorse(wd), ownWild = WildHorses.IsWildHorse(fd);
            if (!isWild || ownWild) return "the first is a wild horse " + isWild + ", the second " + ownWild + "; verdict: SETUP";
            bool born = wild.Motives.HasMotive(CommodityKind.RoleWildHorse), ownHas = own.Motives.HasMotive(CommodityKind.RoleWildHorse);
            InteractionDefinition graze = (InteractionDefinition)Sim.HorseGrazeAutonomy.Singleton;
            wild.Motives.MaxEverything(); own.Motives.MaxEverything();
            wild.Motives.SetValue(CommodityKind.RoleWildHorse, 0f);  // where the game keeps it: it neither sinks nor fills
            wild.Motives.SetValue(CommodityKind.BeHorse, 100f); own.Motives.SetValue(CommodityKind.BeHorse, 100f);
            float w = PrqScore(wild, graze), o = PrqScore(own, graze);
            float[] food = PrqFoodScores(wild);
            if (born) wild.Motives.RemoveMotive(CommodityKind.RoleWildHorse);  // as in a save from before
            float[] bare = PrqFoodScores(wild);  // as without the fix
            if (food == null || bare == null) return "the plant or the tomato is gone or cannot be eaten; verdict: SETUP";
            bool eats = bare[2] > 1f && bare[3] > 1f, spared = true;
            for (int i = 0; i < 4; i++) if (Math.Abs(food[i] - bare[i]) > 0.01f) spared = false;
            PrqWild(wild);
            bool again = wild.Motives.HasMotive(CommodityKind.RoleWildHorse);
            bool left = PetPoolManager.RemovePet(PetPoolType.WildHorse, wd);  // as the adoption does
            bool after = wild.Motives.HasMotive(CommodityKind.RoleWildHorse);
            me.Household.Add(wd);
            bool family = wild.Motives.HasMotive(CommodityKind.RoleWildHorse);
            me.Household.Remove(wd);
            bool rejoined = PrqPool(wd), joined = wild.Motives.HasMotive(CommodityKind.RoleWildHorse);  // in the world already, as a ghost brought back to life
            DiagLine("wildgraze scores: at ease the wild horse wants to graze " + PrqN(w) + ", the family's " + PrqN(o)
                + "; plant and tomato at ease " + PrqN(food[0]) + " " + PrqN(food[1]) + ", without the need " + PrqN(bare[0]) + " " + PrqN(bare[1]) + "; hungry " + PrqN(food[2]) + " " + PrqN(food[3]) + ", without " + PrqN(bare[2]) + " " + PrqN(bare[3]));
            if (!eats) return "a hungry wild horse wants neither plant nor tomato, nothing to compare; verdict: SETUP";
            if (!rejoined) return "the horse could not join the pool a second time; verdict: SETUP";
            bool more = w > 10f && w > o * 5f, on = ShortcutOn("wildgraze");
            int[] c = PatchCounters();
            return "a wild horse has its own need " + born + ", given to one that is there already " + again + ", at ease it wants to graze much more than the family's horse " + more + "; the family's horse has the need "
                + ownHas + "; adopted (" + left + "): still has it " + (after || family) + "; joins the pool again (" + rejoined + "): has it " + joined + "; garden plant and picked tomato wanted as without the need " + spared + "; verdict: "
                + (c[kPrqWild + 2] != 0 || ownHas || !left || after || family || !spared ? "WRONG" : !on && !born && !again && !joined && !more && c[kPrqWild] > 0 ? "BROKEN" : on && born && again && joined && more && c[kPrqWild + 1] > 0 ? "FIXED" : "WRONG");
        }

        public static object WildGrazeCheck(string what) { return PrqCheck("wildgraze", what, kPrqWild, PrqWildStep); }
    }
}
