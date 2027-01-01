using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Quality = Sims3.Gameplay.Objects.Quality;

namespace Ts3Fixes
{
    // Harness checks of TasksEnd.cs (docs/12726). Words: make (set-up, counters to 0), force, clean, result. force runs EA's own
    // code once after each make and gives the same answer again when it is asked again.
    public static partial class Fixes
    {
        delegate string TksStep();
        delegate List<Sim> TksListFn(Sim actor);
        delegate void TksVoid();
        delegate void TksBloomFn(StateMachineClient sender, IEvent evt);
        delegate bool TksAskFn(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback why);

        static readonly Dictionary<string, string> sTksSaid = new Dictionary<string, string>();

        public static object EatWithOthersCheck(string what) { return TksCheck("eatwithothers", what, kTksMeal, null, TksMealForce, null); }
        public static object SimFinderSaysCheck(string what) { return TksCheck("simfindersays", what, kTksFind, TksFindMake, TksFindForce, TksFindClean); }
        public static object CityHallAwardCheck(string what) { return TksCheck("cityhallaward", what, kTksAward, TksAwardMake, TksAwardForce, TksAwardClean); }
        public static object BareBlessedCheck(string what) { return TksCheck("bareblessed", what, kTksPlant, TksPlantMake, TksPlantForce, TksPlantClean); }

        static object TksCheck(string sw, string what, int slot, TksStep make, TksStep force, TksStep clean)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ", said;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "make")
                {
                    if (clean != null) clean();
                    sTksSaid.Remove(sw);
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += make == null ? "ready True" : make();
                }
                else if (what == "clean") line += clean == null ? "nothing to do" : clean();
                else if (what != "force") line += "make|force|clean|result";
                else if (sTksSaid.TryGetValue(sw, out said)) line = said;
                else
                {
                    line += Sim.ActiveActor == null || Sim.ActiveActor.Household == null ? "no selected Sim; verdict: SETUP" : force();
                    sTksSaid[sw] = line;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex)
            {
                line += "failed: " + ex.GetType().Name + " " + ex.Message + TksWhere(ex);
                if (what == "force") sTksSaid[sw] = line;
            }
            DiagLine(line);
            return line;
        }

        // The methods of the throwing line and its first two callers.
        static string TksWhere(Exception ex)
        {
            string where = "", trace = ex.StackTrace;
            if (trace == null) return where;
            string[] l = trace.Split('\n');
            for (int i = 0; i < l.Length && i < 3; i++) where += " < " + l[i].Trim();
            return where;
        }

        static string TksVerdict(int slot, bool broken, bool good, int times)
        {
            int[] c = PatchCounters();
            return "; verdict: " + (c[slot + 2] != 0 ? "WRONG" : broken && c[slot] == times && c[slot + 1] == 0 ? "BROKEN" : good && c[slot] == 0 && c[slot + 1] == times ? "FIXED" : "WRONG");
        }

        // ---- eatwithothers: the three tasks of the game's data, EA's own listener of each, the event the queue sends after a meal. Nobody gets a task, nobody eats.

        static OpportunityInteractionCompleteListener TksListener(Opportunity o, Sim me, Restaurant place)
        {
            OpportunityInteractionCompleteListener l = new OpportunityInteractionCompleteListener(EventTypeId.kInteractionSuccess, o.InteractionCompleteDelegate, me, new List<IGameObject>(new IGameObject[] { place }), typeof(EatHere.Definition), null);
            l.NumRequired = 1;
            return l;
        }

        static string TksMealForce()
        {
            Sim me = Sim.ActiveActor;
            Restaurant place = null;
            foreach (Restaurant r in Sims3.Gameplay.Queries.GetObjects<Restaurant>()) if (place == null || r is Bistro && !(place is Bistro)) place = r;
            if (place == null) return "restaurant in town False; verdict: SETUP";
            Assembly rooms = typeof(Bistro).Assembly;
            InteractionDefinition[] meals = {
                EatHere.Singleton,
                (InteractionDefinition)Activator.CreateInstance(rooms.GetType("Sims3.Gameplay.Objects.RabbitHoles.EatHereWithOthers"), true),
                (InteractionDefinition)Activator.CreateInstance(sTksOutside.GetNestedType("EatOutsideAloneDefinition", kTksAll), true),
                (InteractionDefinition)Activator.CreateInstance(sTksOutside.GetNestedType("EatOutsideWithOthersDefinition", kTksAll), true),
                GoToCommunityLot.Singleton };
            int[] ends = new int[meals.Length];
            int tasks = 0, marked = 0;
            foreach (OpportunityNames n in new OpportunityNames[] { OpportunityNames.EP2_Case_CulinaryBackstab3, OpportunityNames.EP2_Case_SuperFruits2, OpportunityNames.EP3_Celebrity_RestaurantPromotion1 })
            {
                Opportunity o = OpportunityManager.GetStaticOpportunity(n);
                if (o == null) continue;
                tasks++;
                for (int i = 0; i < meals.Length; i++)
                    if (TksListener(o, me, place).ProcessEvent(new InteractionSuccessEvent(EventTypeId.kInteractionSuccess, me, place, new InteractionObjectPair(meals[i], place))) == ListenerAction.Remove) ends[i]++;
                if (TksListener(o, me, place).InteractionOfType(meals[1])) marked++;
            }
            string line = "tasks " + tasks + ", done by a meal alone " + ends[0] + ", with others " + ends[1] + ", outside alone " + ends[2] + ", outside with others " + ends[3] + ", a visit " + ends[4] + ", marked with others " + marked;
            if (tasks == 0 || ends[0] != tasks || ends[4] != 0) return line + "; verdict: SETUP";
            return line + TksVerdict(kTksMeal, ends[1] + ends[2] + ends[3] + marked == 0, ends[1] == tasks && ends[2] == tasks && ends[3] == tasks && marked == tasks, tasks * 3);
        }

        // ---- simfindersays: two Sims of our own on the home lot. The town's are not touched: the search asks for the traits of one of ours.

        static readonly List<SimDescription> sTksSims = new List<SimDescription>();
        static Sim sTksUser, sTksShe;

        static Sim TksNew(Sim me, CASAgeGenderFlags gender, List<SimDescription> mine)
        {
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Gender = gender;
            spec.Age = CASAgeGenderFlags.YoungAdult;
            spec.GivenName = "Test";
            spec.Normalize();
            SimDescription d = spec.Instantiate(GameUtils.GetCurrentWorld(), 2u);
            mine.Add(d);
            d.HomeWorld = GameUtils.GetCurrentWorld();
            Household.NpcHousehold.Add(d);
            Mailbox box = me.LotHome.FindMailbox();
            Vector3 at = box == null ? me.Position : box.Position, pos, fwd;
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(at);
            if (!GlobalFunctions.FindGoodLocation(me, p, out pos, out fwd)) pos = at;
            Sim s = d.Instantiate(pos);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static string TksFindMake()
        {
            Sim me = TksAtHome();
            if (me == null) return "one of the family at home False; ready False";
            sTksUser = TksNew(me, CASAgeGenderFlags.Male, sTksSims);
            sTksShe = TksNew(me, CASAgeGenderFlags.Female, sTksSims);
            return "ready " + (sTksUser != null && sTksShe != null);
        }

        static Sim TksAtHome()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null) return null;
            foreach (Sim s in a.Household.Sims) if (s.LotHome != null && s.LotCurrent == s.LotHome && !s.IsSleeping) return s;
            return null;
        }

        static object TksGet(object o, string name) { return o.GetType().GetField(name, kTksAll).GetValue(o); }
        static void TksPut(object o, string name, object value) { o.GetType().GetField(name, kTksAll).SetValue(o, value); }

        // One press of the button. orders: who was sent; made: townspeople EA made for it, taken away again at once.
        static void TksPress(Sim user, out int orders, out int made)
        {
            List<SimDescription> before = new List<SimDescription>(Household.NpcHousehold.AllSimDescriptions);
            orders = made = 0;
            SimFinderAppModel.Instance.FindASim(user.ObjectId);
            ulong id = user.SimDescription.SimDescriptionId;
            foreach (Sim s in LotManager.Actors) if (before.Contains(s.SimDescription) || s.Household != Household.NpcHousehold) orders += TksOrders(s, id);
            foreach (SimDescription d in new List<SimDescription>(Household.NpcHousehold.AllSimDescriptions))
            {
                if (before.Contains(d)) continue;
                made++;
                orders += TksOrders(d.CreatedSim, id);
                d.Dispose(true, false, false);
            }
        }

        static string TksFindForce()
        {
            Sim me = TksAtHome(), user = sTksUser, she = sTksShe;
            if (me == null) return "one of the family at home False; verdict: SETUP";
            if (user == null || she == null || user.HasBeenDestroyed || she.HasBeenDestroyed) return "test Sims there False; verdict: SETUP";
            Lot home = me.LotHome;
            bool here = user.LotCurrent == home && she.LotCurrent == home, outside = she.IsOutside, party = NpcParty.TryGetNpcPartyOnLot(home) != null;
            SimFinderAppModel m = (SimFinderAppModel)SimFinderAppModel.Instance;
            TksListFn list = (TksListFn)Bind(typeof(TksListFn), m, typeof(SimFinderAppModel).GetMethod("FindableSims", kTksAll));
            string[] names = { "mSearchForFemale", "mSearchForAge", "mSearchForAstrology", "mSearchForTraits" };
            object[] was = new object[4];
            for (int i = 0; i < 4; i++) was[i] = TksGet(m, names[i]);
            bool gate = home.IsCelebrityLot;
            List<TraitNames> hers = new List<TraitNames>();
            foreach (Trait t in she.TraitManager.List) hers.Add(t.Guid);
            bool fits, listed, greetedListed;
            int greetedOrders, greetedMade, others, awayOrders, awayMade, gateOrders, gateMade, noneOrders, noneMade, none;
            try
            {
                TksPut(m, names[0], she.IsFemale);
                TksPut(m, names[1], she.SimDescription.Age);
                TksPut(m, names[2], she.SimDescription.Zodiac);
                TksPut(m, names[3], new List<TraitNames>(hers));
                home.IsCelebrityLot = false;
                List<Sim> l = list(me);
                fits = l.Contains(she);
                others = fits ? l.Count - 1 : l.Count;
                listed = list(user).Contains(she);
                if (!here || !outside || party || !fits || others != 0)
                    return "both on the lot " + here + ", she outside " + outside + ", party " + party + ", fits at home " + fits + ", others who fit " + others + "; verdict: SETUP";
                TksPress(user, out awayOrders, out awayMade);   // he is a guest here: EA's branch for any lot that is not his own
                TksPut(m, names[3], new List<TraitNames>(hers));
                bool had = new List<Lot>(she.Household.GreetedLots).Contains(home);
                she.GreetSimOnLot(home);                        // she was let in before and stands outside
                try
                {
                    if (!she.IsGreetedOnLot(home)) return "greeted at home False; verdict: SETUP";
                    greetedListed = list(me).Contains(she);
                    TksPress(me, out greetedOrders, out greetedMade);
                }
                finally
                {
                    she.Household.RemoveGreetedLotForHousehold(home, she.ObjectId);
                    if (had) she.Household.AddGreetedLotToHousehold(home, ObjectGuid.InvalidObjectGuid);
                }
                TksPut(m, names[3], new List<TraitNames>(hers));
                home.IsCelebrityLot = true;                     // what an electronic gate does
                TksPress(me, out gateOrders, out gateMade);
                TksPut(m, names[1], CASAgeGenderFlags.Elder);
                TksPut(m, names[3], new List<TraitNames>(hers));
                home.IsCelebrityLot = false;
                none = list(me).Count;
                home.IsCelebrityLot = true;
                TksPress(me, out noneOrders, out noneMade);
            }
            finally
            {
                home.IsCelebrityLot = gate;
                for (int i = 0; i < 4; i++) TksPut(m, names[i], was[i]);
            }
            string line = "fits at home True; away, she is there: in the draw " + listed + ", sent " + awayOrders + ", made " + awayMade + "; at home, she is greeted: in the draw " + greetedListed + ", sent " + greetedOrders + ", made " + greetedMade + "; gate: sent " + gateOrders + ", made " + gateMade + "; gate, nobody fits (" + none + "): sent " + noneOrders + ", made " + noneMade;
            return line + TksVerdict(kTksFind, listed && greetedListed && awayOrders + greetedOrders + gateOrders + noneOrders == 0 && noneMade == 1, !listed && !greetedListed && awayOrders == 1 && greetedOrders == 1 && gateOrders + noneOrders + gateMade + noneMade == 0, 4);
        }

        static int TksGone(List<SimDescription> mine)
        {
            int n = 0;
            foreach (SimDescription d in mine) if (d != null && d.IsValidDescription) { d.Dispose(true, false, false); n++; }
            mine.Clear();
            return n;
        }

        static string TksFindClean()
        {
            sTksUser = sTksShe = null;
            return "Sims taken away " + TksGone(sTksSims);
        }

        // ---- cityhallaward: the event of the desk, for a Sim of the family without that job. What he gets is taken away again.
        // Then the day of a ceremony, for a Sim of our own without a job. City Hall is put back by clean.

        static readonly List<SimDescription> sTksGuests = new List<SimDescription>();
        static readonly FieldInfo sTksMayor = typeof(CityHall).GetField("mNPCMayor", kTksAll);
        static Sim sTksHonor;
        static CityHall sTksHall;  // the one with our ceremony

        static string TksAwardMake()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) return "home False; ready False";
            sTksHonor = TksNew(me, CASAgeGenderFlags.Male, sTksGuests);
            return "ready " + (sTksHonor != null);
        }

        static string TksAwardClean()
        {
            bool ours = sTksHall != null && !sTksHall.HasBeenDestroyed && sTksHall.CeremonyAwardInfo != null && sTksHonor != null && sTksHall.CeremonyAwardInfo.SimDescID == sTksHonor.SimDescription.SimDescriptionId;
            if (sTksHall != null && !sTksHall.HasBeenDestroyed && sTksMayor.GetValue(sTksHall) == (object)sTksHonor) sTksMayor.SetValue(sTksHall, null);
            if (ours) sTksHall.GreatSuccessCelebrationCleanup();
            sTksHall = null;
            sTksHonor = null;
            return "ceremony called off " + ours + ", Sims taken away " + TksGone(sTksGuests);
        }

        // EA's alarm of the day of the ceremony. Says how it ended.
        static string TksDayCall(object helper)
        {
            try { ((TksVoid)Bind(typeof(TksVoid), helper, sTksHelper.GetMethod("StartCelebration")))(); return "ran"; }
            catch (ResetException) { throw; }
            catch (Exception ex) { return ex.GetType().Name; }
        }

        // The handles of all alarms of the town. Not new ArrayList(Keys): the game's mscorlib copies the keys of a dictionary only
        // into an array of their own type and throws InvalidCastException for the object array of an ArrayList.
        static List<AlarmHandle> TksAlarms()
        {
            List<AlarmHandle> all = new List<AlarmHandle>();
            foreach (object h in ((IDictionary)typeof(AlarmManager).GetField("mTimers", kTksAll).GetValue(AlarmManager.Global)).Keys) all.Add((AlarmHandle)h);
            return all;
        }

        // held: City Hall has the ceremony for him; again: alarms for another day when City Hall is busy (asked only when held).
        static string TksCeremony(out bool held, out int again)
        {
            held = false;
            again = 0;
            Sim a = sTksHonor;
            if (a == null || a.HasBeenDestroyed || a.Occupation != null) return "test Sim without a job False";
            List<RabbitHole> halls = RabbitHole.GetRabbitHolesOfType(RabbitHoleType.CityHall);
            CityHall hall = halls.Count == 1 ? halls[0] as CityHall : null;
            if (hall == null) return "one City Hall False (" + halls.Count + ")";
            if (hall.IsGatheringActive || sTksMayor.GetValue(hall) != null) return "City Hall free False";
            Occupation eye = CareerManager.GetStaticOccupation(OccupationNames.PrivateEye);
            if (eye == null) return "private eye known False";
            RewardsManager.OccupationRewardInfo info = new RewardsManager.OccupationRewardInfo();  // the row "five cases at level 10"; never registered
            info.mGuid = 0x099e820bu;
            info.mOccupation = OccupationNames.PrivateEye;
            info.mCount = 5;
            info.mAwardNameKey = "AwardNamePrivateEyeSpecial";
            info.mNotifyMessageKey = "AwardNotificationPrivateEyeSpecial";
            object helper = Activator.CreateInstance(sTksHelper, true);
            TksPut(helper, "Reward", info);
            TksPut(helper, "Sim", a);
            TksPut(helper, "Occupation", eye);
            TksPut(helper, "Guid", info.mGuid);
            sTksMayor.SetValue(hall, a);  // so EA's task makes no mayor; clean takes it back
            sTksHall = hall;
            string how = TksDayCall(helper);
            held = hall.IsCelebrationActive && hall.CeremonyAwardInfo != null && hall.CeremonyAwardInfo.SimDescID == a.SimDescription.SimDescriptionId && hall.CeremonyAwardInfo.AwardGuid == info.mGuid;
            if (!held) { sTksMayor.SetValue(hall, null); sTksHall = null; }
            else
            {
                List<AlarmHandle> before = TksAlarms();
                how += ", when busy " + TksDayCall(helper);
                foreach (AlarmHandle h in TksAlarms()) if (!before.Contains(h)) { again++; AlarmManager.Global.RemoveAlarm(h); }
            }
            return "ceremony " + how + ", held " + held + ", again when busy " + again;
        }

        static string TksAwardForce()
        {
            Sim me = null;
            foreach (Sim s in Sim.ActiveActor.Household.Sims) if (s.SimDescription.YoungAdultOrAbove && (me == null || s.Occupation == null && me.Occupation != null)) me = s;
            if (me == null) return "grown Sim in the family False; verdict: SETUP";
            bool eye = me.Occupation == null || me.Occupation.Guid != OccupationNames.PrivateEye;
            uint award = eye ? 0x099e8205u : 0x099e8243u;  // three cases solved / ten Sims made over
            bool known = ((List<uint>)typeof(RewardsManager.OccupationRewardInfo).GetField("sUsedIds", kTksAll).GetValue(null)).Contains(award);
            string line = "job " + (me.Occupation != null) + ", award of " + (eye ? "the private eye" : "the stylist") + " known " + known;
            if (!known) return line + "; verdict: SETUP";
            int wrong = TksHand(me, 1u), got = TksHand(me, award);
            bool held;
            int again;
            string day = TksCeremony(out held, out again);
            line += ", got for a number nobody has " + wrong + ", for the award " + got + "; " + day;
            if (!day.StartsWith("ceremony ")) return line + "; verdict: SETUP";
            return line + TksVerdict(kTksAward, wrong == 0 && got == 0 && day.StartsWith("ceremony NullReferenceException") && !held, wrong == 0 && got == 1 && held && again == 1, 2);
        }

        static int TksHand(Sim me, uint guid)
        {
            List<GameObject> before = me.Inventory.FindAll<GameObject>(false);
            EventTracker.SendEvent(new GuidEvent<uint>(EventTypeId.kSimAcceptedReward, me, guid));
            int n = 0;
            foreach (GameObject o in me.Inventory.FindAll<GameObject>(false))
            {
                if (before.Contains(o)) continue;
                n++;
                me.Inventory.RemoveByForce(o);
                o.Destroy();
            }
            return n;
        }

        // ---- bareblessed: an Omni Plant and two tomato plants of our own by the mailbox.

        static readonly List<GameObject> sTksGarden = new List<GameObject>();  // soil, plant, soil, plant, ...

        static void TksSow(IGameObject seed, Vector3 at)
        {
            Soil soil = (Soil)GlobalFunctions.CreateObjectOutOfWorld("GardenSoil");
            sTksGarden.Add(soil);
            soil.SetPosition(at);
            soil.AddToWorld();
            sTksGarden.Add(Plant.CreatePlantFromSeed(seed, soil, null));
            sTksGarden.Add((GameObject)seed);
        }

        static string TksPlantMake()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) return "home False; ready False";
            Mailbox box = me.LotHome.FindMailbox();
            Vector3 at = box == null ? me.LotHome.Position : box.Position, pos, fwd;
            PlantableNonIngredientData omni = PlantableNonIngredientData.GetSeedDataForName("Omni Plant");
            IngredientData tomato;
            if (omni == null) return "Omni Plant seed False; ready False";
            if (!IngredientData.NameToDataMap.TryGetValue("Tomato", out tomato)) return "tomato False; ready False";
            for (int i = 0; i < 3; i++)
            {
                World.FindGoodLocationParams p = new World.FindGoodLocationParams(at);
                if (!GlobalFunctions.FindGoodLocation(me, p, out pos, out fwd)) pos = at;
                IGameObject seed = i == 0 ? PlantableNonIngredient.Create(omni, Quality.Neutral, true, PlayerDisclosure.Exposed)
                    : Ingredient.Create(tomato, Quality.Neutral, true, PlayerDisclosure.Exposed);
                TksSow(seed, pos);
            }
            return "ready " + (sTksGarden[1] is OmniPlant && sTksGarden[4] is HarvestPlant && sTksGarden[7] is HarvestPlant);
        }

        static void TksGrown(HarvestPlant p, bool dormant)
        {
            TksPut2(p, "mDormant", dormant);
            TksPut2(p, "mLeaflessState", false);
            p.SetGrowthState(PlantGrowthState.Mature);
            p.WaterLevel = 100f;
            p.HasWeeds = false;
            p.GrowthProgress = 50f;
        }
        static void TksPut2(Plant p, string name, object value) { typeof(Plant).GetField(name, kTksAll).SetValue(p, value); }

        static int TksFruit(HarvestPlant p)
        {
            int n = 0;
            foreach (Slot s in p.GetContainmentSlots()) if (p.GetContainedObject(s) != null) n++;
            return n;
        }

        // The order and its target are kept twice, as EA's Init does: EA's body reads the field Target, our hooks the pair. No Sim, so
        // nobody is credited with a blessing.
        static void TksAim(InteractionInstance i, Type type, IGameObject p)
        {
            i.InteractionObjectPair = new InteractionObjectPair((InteractionDefinition)type.GetField("Singleton", kTksAll).GetValue(null), p);
        }

        static void TksBlessIt(HarvestPlant p)
        {
            Interaction<Sim, GameObject> b = (Interaction<Sim, GameObject>)Activator.CreateInstance(sTksBless, true);
            b.Target = p;
            TksAim(b, sTksBless, p);
            ((TksVoid)Bind(typeof(TksVoid), b, sTksBless.GetMethod("RunBehavior", kTksAll)))();
        }

        static void TksBloomIt(HarvestPlant p)
        {
            Interaction<Sim, Plant> b = (Interaction<Sim, Plant>)Activator.CreateInstance(sTksBloom, true);
            b.Target = p;
            TksAim(b, sTksBloom, p);
            TksPut(b, "mSuccessfulBloom", true);
            TksPut(b, "mCriticalBloomFailure", false);
            ((TksBloomFn)Bind(typeof(TksBloomFn), b, sTksBloom.GetMethod("DoBloomAndVFX", kTksAll)))(null, null);
            VisualEffect v = TksGet(b, "mBloomVfx") as VisualEffect;
            if (v != null) { v.Stop(); v.Dispose(); }
        }

        static bool TksOffered(HarvestPlant p)
        {
            object def = sTksBless.GetField("Singleton", kTksAll).GetValue(null);
            GreyedOutTooltipCallback why = null;
            return ((TksAskFn)Bind(typeof(TksAskFn), def, sTksBlessDef.GetMethod("InteractionSpecificTest", kTksAll)))(null, p, false, ref why);
        }

        static string TksSay(HarvestPlant p) { return p.GrowthState + " " + p.GrowthProgress.ToString("0") + "% fruit " + TksFruit(p); }

        static string TksPlantForce()
        {
            OmniPlant omni = sTksGarden.Count == 9 ? sTksGarden[1] as OmniPlant : null;
            if (omni == null) return "test plants there False; verdict: SETUP";
            HarvestPlant well = (HarvestPlant)sTksGarden[4], cold = (HarvestPlant)sTksGarden[7];
            TksGrown(well, false);
            bool wellOffered = TksOffered(well);
            TksBlessIt(well);
            string line = "a healthy one: offered " + wellOffered + ", " + TksSay(well);
            if (!wellOffered || well.GrowthState != PlantGrowthState.Harvest || TksFruit(well) == 0) return line + "; verdict: SETUP";
            TksGrown(omni, false);
            if (omni.FedObject != null || !omni.Alive || omni.GrowthState != PlantGrowthState.Mature) return line + "; unfed full-grown Omni Plant False; verdict: SETUP";
            bool offered = TksOffered(omni);
            TksBlessIt(omni);
            TksGrown(cold, true);
            TksBlessIt(cold);
            PlantGrowthState blessed = cold.GrowthState;
            line += "; Omni Plant: offered " + offered + ", " + TksSay(omni) + "; in frost: " + TksSay(cold);
            TksGrown(cold, true);
            TksBloomIt(cold);
            line += ", after Bloom " + TksSay(cold);
            bool bare = omni.GrowthState == PlantGrowthState.Harvest && blessed == PlantGrowthState.Harvest && cold.GrowthState == PlantGrowthState.Harvest && TksFruit(omni) + TksFruit(cold) == 0;
            bool back = omni.GrowthState == PlantGrowthState.Mature && blessed == PlantGrowthState.Mature && cold.GrowthState == PlantGrowthState.Mature && omni.GrowthProgress == 50f && cold.GrowthProgress == 50f;
            return line + TksVerdict(kTksPlant, bare && offered, back && !offered, 3);
        }

        static string TksPlantClean()
        {
            int n = 0;
            foreach (GameObject o in sTksGarden)
            {
                HarvestPlant p = o as HarvestPlant;
                if (p != null && !p.HasBeenDestroyed)
                    foreach (Slot s in p.GetContainmentSlots())
                    {
                        IGameObject f = p.GetContainedObject(s);
                        if (f != null) { f.UnParent(); f.Destroy(); }
                    }
            }
            for (int i = sTksGarden.Count - 1; i >= 0; i--) if (sTksGarden[i] != null && !sTksGarden[i].HasBeenDestroyed) { sTksGarden[i].Destroy(); n++; }
            sTksGarden.Clear();
            return "plants, soil and seeds taken away " + n;
        }
    }
}
