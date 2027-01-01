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
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.Hud;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // Harness checks of JobGaps.cs (docs/12727), in an ordinary town, no time of day. "make" makes our own Sims and things, "force" does the rest in one step, "clean" takes all away.
    // A step asked again before the next "make" gives the same answer. Test game only, never saved.
    //   bathroomcounts EA's own question of a job for one thing. Then a job that nobody took, for two empty lots of the town: EA's look at the finished lot and
    //                  its count of things bought and sold. Forced: the job, and the owners of the two lots while EA looks.
    //   noboybeard     EA's question whether a job suits a Sim.
    //   fishbowldrag   EA's hand tool really holds the fish, then EA's handler of the bowl. Forced: no mouse; the fish is taken out of its old place as the window does.
    //   dipreason      EA's test and Run of the two orders. Forced: the swimmer's posture and outfit, the joiner's pregnancy, tiredness and traits. Nobody walks to the pool.
    public static partial class Fixes
    {
        delegate string JgpForceFn();
        delegate void JgpTakenFn(InteriorDesigner.Renovation.Action action);
        delegate bool JgpValidFn(Sim s, JobId id);
        delegate bool JgpTestFn(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback why);
        delegate bool JgpRunFn();
        delegate void JgpRoundFn(bool value);

        static readonly List<SimDescription> sJgpPeople = new List<SimDescription>();
        static readonly List<GameObject> sJgpThings = new List<GameObject>();
        static readonly Dictionary<string, string> sJgpSaid = new Dictionary<string, string>();
        static int sJgpHeard;
        static Lot sJgpGuestOf;

        static object JgpCheck(string sw, string what, int slot, JgpForceFn make, JgpForceFn force)
        {
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", said;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += "taken away, failed " + JgpClean();
                else if (what == "make") { JgpClean(); line += Sim.ActiveActor == null ? "no selected Sim; verdict: SETUP" : make(); }
                else if (sJgpSaid.TryGetValue(sw + on, out said)) line = said;
                else if (Sim.ActiveActor == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    try { line += force(); }
                    catch (ResetException) { throw; }
                    catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
                    sJgpSaid[sw + on] = line;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static bool JgpPerson(CASAgeGenderFlags age, CASAgeGenderFlags sex)
        {
            SimDescription d = Genetics.MakeSim(age, sex, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return false;
            d.FirstName = "Test";
            d.LastName = "Gapfill";
            Household.NpcHousehold.Add(d);
            sJgpPeople.Add(d);
            Vector3 near = Sim.ActiveActor.Position, pos, fwd;
            Sim s = d.Instantiate(near);
            if (s == null) return false;
            s.Autonomy.IncrementAutonomyDisabled();
            if (GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out pos, out fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
            return true;
        }

        static int JgpClean()
        {
            int bad = 0;
            sJgpSaid.Clear();
            foreach (GameObject g in sJgpThings)
                try
                {
                    if (g == null || g.HasBeenDestroyed) continue;
                    Inventory from = Inventory.ParentInventory(g);
                    if (from != null) from.TryToRemove(g);
                    g.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sJgpThings.Clear();
            sJgpLots.Clear();
            foreach (SimDescription d in sJgpPeople)
                try
                {
                    if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) d.CreatedSim.Destroy();
                    ulong id = d.SimDescriptionId;
                    d.Dispose();
                    MiniSimDescription.RemoveMSD(id);
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sJgpPeople.Clear();
            return bad;
        }

        // ---- bathroomcounts ----------------------------------------------------------------------------------------------

        // A catalogue thing of that kind whose name has this part.
        static GameObject JgpBuy(string part, Type want)
        {
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                string n = p == null ? null : p.ObjectInstanceName;
                if (n == null || n.ToLowerInvariant().IndexOf(part, StringComparison.Ordinal) < 0) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (g == null) continue;
                sJgpThings.Add(g);
                if (want.IsInstanceOfType(g)) return g;
                g.Destroy();
            }
            return null;
        }

        static T JgpFind<T>() where T : class
        {
            foreach (GameObject g in sJgpThings) if (!g.HasBeenDestroyed && g is T) return g as T;
            return null;
        }

        static readonly List<Lot> sJgpLots = new List<Lot>();

        // What stands on the lot: fridges, toilets, showers, tubs, beds, all-in-one bathrooms, Sonic Showers.
        static string JgpBathOn(Lot lot)
        {
            return Queries.CountObjects<IFridge>(lot) + " " + Queries.CountObjects<IToilet>(lot) + " " + Queries.CountObjects<IShower>(lot) + " " + Queries.CountObjects<IBathtub>(lot) + " " + Queries.CountObjects<IBed>(lot)
                + " " + Queries.CountObjects<AllInOneBathroom>(lot) + " " + Queries.CountObjects<SonicShower>(lot);
        }

        static void JgpPut(Lot lot, GameObject g, int place)
        {
            Vector3 p = (lot.Corners[0] + lot.Corners[2]) * 0.5f;
            p.x += 2f * place - 2f;
            p.y = World.GetTerrainHeight(p.x, p.z);
            g.SetPosition(p);
            g.AddToWorld();
        }

        // EA's look at the finished lot, as if these people lived there.
        static bool JgpLotAsk(Lot lot, Household people)
        {
            Type specType = typeof(InteriorDesigner).GetNestedType("RenovationCreationSpec", kInstAll);
            object spec = Activator.CreateInstance(specType, true);
            sJgpLot.SetValue(spec, lot);
            InteriorDesigner.Renovation job = (InteriorDesigner.Renovation)Activator.CreateInstance(typeof(InteriorDesigner.Renovation), true);
            sJgpSpec.SetValue(job, spec);
            FieldInfo owner = typeof(Lot).GetField("mHousehold", kInstAll);
            object was = owner.GetValue(lot);
            try { owner.SetValue(lot, people); return job.IsLotInValidState(); }
            finally { owner.SetValue(lot, was); }
        }

        // EA's count of toilets. First an all-in-one bathroom put down before the fix (count 0): sold, one bought and put down, that one sold. Then an old one sold next to
        // a real toilet that was counted (count 1). No task count, so no event goes out; nothing in the family inventory is too dear for the job.
        static string JgpBathSold(GameObject all, GameObject toilet)
        {
            FieldInfo now = typeof(InteriorDesigner).GetField("sActiveRenovation", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            InteriorDesigner.Renovation job = (InteriorDesigner.Renovation)Activator.CreateInstance(typeof(InteriorDesigner.Renovation), true);
            typeof(InteriorDesigner.Renovation).GetField("mSim", kInstAll).SetValue(job, Sim.ActiveActor);
            typeof(InteriorDesigner.Renovation).GetField("mBalance", kInstAll).SetValue(job, 1000000000);
            List<InteriorDesigner.Renovation.Action> things = (List<InteriorDesigner.Renovation.Action>)typeof(InteriorDesigner.Renovation).GetField("mActions", kInstAll).GetValue(job);
            object need = Activator.CreateInstance(sJgpNeed, new object[] { TaskId.Toilet });
            JgpTakenFn taken = (JgpTakenFn)Bind(typeof(JgpTakenFn), need, sJgpNeed.GetMethod("ActionTaken", kInstAll));
            string line = "";
            try
            {
                now.SetValue(null, job);
                InteriorDesigner.Renovation.Action old = new InteriorDesigner.Renovation.Action(all, InteriorDesigner.Renovation.Origin.Bought, InteriorDesigner.Renovation.ActionType.Sold);
                things.Add(old);
                taken(old);
                line += sJgpDone.GetValue(need);
                InteriorDesigner.Renovation.Action fresh = new InteriorDesigner.Renovation.Action(all, InteriorDesigner.Renovation.Origin.Bought, InteriorDesigner.Renovation.ActionType.Created);
                things.Add(fresh);
                taken(fresh);
                fresh.Change = InteriorDesigner.Renovation.ActionType.Moved;
                taken(fresh);
                line += " " + sJgpDone.GetValue(need);
                fresh.Change = InteriorDesigner.Renovation.ActionType.Sold;
                taken(fresh);
                line += " " + sJgpDone.GetValue(need);
                things.Clear();
                things.Add(new InteriorDesigner.Renovation.Action(toilet, InteriorDesigner.Renovation.Origin.Bought, InteriorDesigner.Renovation.ActionType.Moved));
                things.Add(old);
                sJgpDone.SetValue(need, 1);
                taken(old);
                return line + " " + sJgpDone.GetValue(need);
            }
            finally { now.SetValue(null, null); }
        }

        // The two new things: the game's own class on the looks of a fish bowl, so that no pack is needed. The question asks the class only.
        static string JgpBathMake()
        {
            GameObject all = GlobalFunctions.CreateObjectOutOfWorld("FishBowl", "Sims3.Gameplay.Objects.Plumbing.AllInOneBathroom", null) as GameObject;
            if (all != null) sJgpThings.Add(all);
            GameObject sonic = GlobalFunctions.CreateObjectOutOfWorld("FishBowl", "Sims3.Gameplay.Objects.Plumbing.SonicShower", null) as GameObject;
            if (sonic != null) sJgpThings.Add(sonic);
            bool toilet = JgpBuy("toilet", typeof(Toilet)) != null, shower = JgpBuy("shower", typeof(Shower)) != null;
            bool fridge = JgpBuy("fridge", typeof(IFridge)) != null, fridge2 = JgpBuy("fridge", typeof(IFridge)) != null;
            bool ready = all is AllInOneBathroom && sonic is SonicShower && toilet && shower && fridge && fridge2;
            if (ready)
            {
                foreach (Lot lot in LotManager.AllLots)
                    if (sJgpLots.Count < 2 && lot != null && !lot.IsWorldLot && lot.Household == null && lot.IsResidentialLot && JgpBathOn(lot) == "0 0 0 0 0 0 0") sJgpLots.Add(lot);
                List<GameObject> cold = new List<GameObject>();
                foreach (GameObject g in sJgpThings) if (!g.HasBeenDestroyed && g is IFridge) cold.Add(g);
                if (sJgpLots.Count == 2 && cold.Count == 2)
                {
                    JgpPut(sJgpLots[0], cold[0], 0); JgpPut(sJgpLots[0], all, 1);
                    JgpPut(sJgpLots[1], cold[1], 0); JgpPut(sJgpLots[1], sonic, 1); JgpPut(sJgpLots[1], JgpFind<Toilet>(), 2);
                }
            }
            return "test things ready " + (ready && sJgpLots.Count == 2) + " (all-in-one bathroom " + (all is AllInOneBathroom) + ", Sonic Shower " + (sonic is SonicShower) + ", toilet " + toilet + ", shower " + shower
                + ", fridges " + fridge + " " + fridge2 + ", empty lots " + sJgpLots.Count + ")";
        }

        static string JgpBathAsk(GameObject o, out int yes)
        {
            TaskId[] tasks = { TaskId.Toilet, TaskId.Sink, TaskId.Shower, TaskId.ShowerOrTub, TaskId.Bed };
            string line = "";
            yes = 0;
            for (int i = 0; i < tasks.Length; i++)
            {
                object need = Activator.CreateInstance(sJgpNeed, new object[] { tasks[i] });
                JgpCouldFn could = (JgpCouldFn)Bind(typeof(JgpCouldFn), need, sJgpNeed.GetMethod("CouldBeSatisfiedBy", kInstAll));
                bool r = could(new InteriorDesigner.Renovation.Action(o, InteriorDesigner.Renovation.Origin.Bought, InteriorDesigner.Renovation.ActionType.Moved));
                if (r) { yes |= 1 << i; line += (line.Length == 0 ? "" : "+") + tasks[i]; }
            }
            return line.Length == 0 ? "nothing" : line;
        }

        static string JgpBathForce()
        {
            GameObject all = JgpFind<AllInOneBathroom>(), sonic = JgpFind<SonicShower>(), toilet = JgpFind<Toilet>(), shower = JgpFind<Shower>();
            if (all == null || sonic == null || toilet == null || shower == null || sJgpTask == null) return "no test things; verdict: SETUP";
            int a, s, t, w;
            string line = "a toilet counts as " + JgpBathAsk(toilet, out t) + ", a shower as " + JgpBathAsk(shower, out w) + "; the all-in-one bathroom as " + JgpBathAsk(all, out a) + ", the Sonic Shower as " + JgpBathAsk(sonic, out s);
            Household mine = Household.ActiveHousehold;
            if (sJgpLots.Count != 2 || mine == null || InteriorDesigner.ActiveRenovation != null) return line + "; empty lots " + sJgpLots.Count + ", family " + (mine != null) + ", a real job runs " + (InteriorDesigner.ActiveRenovation != null) + "; verdict: SETUP";
            string one = JgpBathOn(sJgpLots[0]), two = JgpBathOn(sJgpLots[1]);
            if (one != "1 0 0 0 0 1 0" || two != "1 1 0 0 0 0 1") return line + "; on the lots " + one + " and " + two + " (fridge toilet shower tub bed all-in-one Sonic); verdict: SETUP";
            Household nobody = new Household(false);
            bool x = JgpLotAsk(sJgpLots[0], nobody), y = JgpLotAsk(sJgpLots[1], nobody), z = JgpLotAsk(sJgpLots[0], mine);
            string sold = JgpBathSold(all, toilet);
            line += "; finished lot with the all-in-one bathroom only " + x + ", with a toilet and the Sonic Shower " + y + ", without beds for the family " + z + "; toilets after old one sold, new one placed, sold, old one sold beside a toilet: " + sold;
            return line + "; verdict: " + (t != 1 || w != 12 || z ? "WRONG" : a == 15 && s == 12 && x && y && sold == "0 1 0 1" ? "FIXED" : a == 0 && s == 0 && !x && !y && sold == "0 0 0 1" ? "BROKEN" : "WRONG");
        }

        public static object BathroomCountsCheck(string what) { return JgpCheck("bathroomcounts", what, kJgpBath, JgpBathMake, JgpBathForce); }

        // ---- noboybeard --------------------------------------------------------------------------------------------------

        static string JgpBeardMake()
        {
            return "test Sims ready " + (JgpPerson(CASAgeGenderFlags.Child, CASAgeGenderFlags.Male) && JgpPerson(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Male)
                && JgpPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male) && JgpPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female));
        }

        static string JgpBeardForce()
        {
            if (sJgpPeople.Count != 4) return "no test Sims; verdict: SETUP";
            foreach (SimDescription d in sJgpPeople)  // pupils are refused on school days
                if (d.CareerManager != null && d.CareerManager.School != null) d.CareerManager.School.LeaveJob(false, Career.LeaveJobReason.kDebug);
            Sim boy = sJgpPeople[0].CreatedSim, teen = sJgpPeople[1].CreatedSim, man = sJgpPeople[2].CreatedSim, woman = sJgpPeople[3].CreatedSim;
            if (boy.School != null || teen.School != null) return "boy without a school " + (boy.School == null) + ", teen " + (teen.School == null) + "; verdict: SETUP";
            JgpValidFn valid = (JgpValidFn)Bind(typeof(JgpValidFn), null, typeof(Stylist).GetMethod("IsJobValidForSim", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public));
            bool hair = valid(boy, JobId.StylistHairstyle), t = valid(teen, JobId.StylistFacialHair), m = valid(man, JobId.StylistFacialHair), w = valid(woman, JobId.StylistFacialHair), b = valid(boy, JobId.StylistFacialHair);
            return "new hairstyle for a boy " + hair + "; new beard for a teen " + t + ", a man " + m + ", a woman " + w + ", a boy " + b + "; verdict: " + (!hair || !t || !m || w ? "WRONG" : b ? "BROKEN" : "FIXED");
        }

        public static object NoBoyBeardCheck(string what) { return JgpCheck("noboybeard", what, kJgpBeard, JgpBeardMake, JgpBeardForce); }

        // ---- fishbowldrag ------------------------------------------------------------------------------------------------

        static ListenerAction JgpHear(Event e)
        {
            if (e != null && e.TargetObject is FishBowlBase && sJgpThings.Contains(e.TargetObject as GameObject)) sJgpHeard++;
            return ListenerAction.Keep;
        }

        static string JgpFishMake()
        {
            Sim me = Sim.ActiveActor;
            if (me.LotHome == null) return "the selected Sim has no home; verdict: SETUP";
            Vector3 near = me.LotCurrent == me.LotHome ? me.Position : me.LotHome.EntryPoint(), pos, fwd;
            FishBowl bowl = GlobalFunctions.CreateObjectOutOfWorld("FishBowl") as FishBowl;
            if (bowl == null) return "test things ready False (no bowl)";
            sJgpThings.Add(bowl);
            bool spot = GlobalFunctions.FindGoodLocation(bowl, new World.FindGoodLocationParams(near), out pos, out fwd);
            if (spot) { bowl.SetPosition(pos); bowl.SetForward(fwd); bowl.AddToWorld(); }
            int fish = 0;
            for (int i = 0; i < 4; i++)
            {
                Fish f = Fish.MakeFish(FishType.Goldfish, true);  // with a name: no dialog
                if (f == null) continue;
                sJgpThings.Add(f);
                if (i == 3 && spot) { f.SetPosition(pos); f.AddToWorld(); }
                fish++;
            }
            return "test things ready " + (spot && fish == 4) + " (bowl placed " + spot + ", fish " + fish + ")";
        }

        // One drag. from: the inventory the fish lies in, null = the floor. Returns the events heard, -1 when the hand tool would not take it.
        static int JgpDrag(SceneMgrWindow scene, FishBowl bowl, Fish fish, Inventory from)
        {
            sJgpHeard = 0;
            try
            {
                if (!scene.TryAttachToHandTool(fish.ObjectId, from != null)) return -1;
                bowl.OnHandToolDragDrop();
                return bowl.FishInBowl == fish ? sJgpHeard : -2;
            }
            finally
            {
                if (scene.DraggedObjectsCount > 0) scene.ConsumeDraggedObjectsTopObject(false);
                if (from != null) from.TryToRemove(fish, false);
            }
        }

        static string JgpFishForce()
        {
            Sim me = Sim.ActiveActor;
            FishBowl bowl = JgpFind<FishBowl>();
            List<Fish> fish = new List<Fish>();
            foreach (GameObject g in sJgpThings) if (g is Fish) fish.Add((Fish)g);
            SceneMgrWindow scene = UIManager.GetSceneWindow();
            Inventory fridge = me.Household == null || me.Household.SharedFridgeInventory == null ? null : me.Household.SharedFridgeInventory.Inventory;
            if (bowl == null || fish.Count != 4 || scene == null || fridge == null || me.LotHome == null || bowl.LotCurrent != me.LotHome)
                return "bowl " + (bowl != null) + ", at home " + (bowl != null && bowl.LotCurrent == me.LotHome) + ", fish " + fish.Count + ", window " + (scene != null) + ", fridge " + (fridge != null) + "; verdict: SETUP";
            if (scene.DraggedObjectsCount > 0) return "the hand tool holds something; verdict: SETUP";
            bool cold = fridge.TryToAddTemporary(fish[0]), pocket = me.Inventory.TryToAddTemporary(fish[1]);
            if (!cold || !pocket || Inventory.ParentInventory(fish[0]) != fridge || Inventory.ParentInventory(fish[1]) != me.Inventory) return "fish in the fridge " + cold + ", in the pocket " + pocket + "; verdict: SETUP";
            FieldInfo wired = typeof(SceneMgrWindow).GetField("mbLiveDragEventsRegistered", kInstAll);
            bool was = wired != null && (bool)wired.GetValue(scene);
            EventListener ear = EventTracker.AddListener(EventTypeId.kPutFishInFishbowl, JgpHear);
            int a, b, d;
            try
            {
                b = JgpDrag(scene, bowl, fish[1], me.Inventory);
                a = JgpDrag(scene, bowl, fish[0], fridge);
                d = JgpDrag(scene, bowl, fish[3], null);
            }
            finally
            {
                EventTracker.RemoveListener(ear);
                MethodInfo off = typeof(SceneMgrWindow).GetMethod("UnregisterLiveDragEvents", kInstAll);
                if (wired != null && !was && off != null) off.Invoke(scene, null);
                scene.StartForwardingEventsToGame();
            }
            string line = "times it counted: from a pocket " + b + ", from the fridge " + a + ", from the floor " + d;
            if (a < 0 || b < 0 || d < 0) return line + " (-1 the hand tool did not take it, -2 it is not in the bowl; map view " + CameraController.IsMapViewModeEnabled() + "); verdict: SETUP";
            return line + "; verdict: " + (b != 1 ? "WRONG" : a == 1 && d == 1 ? "FIXED" : a == 0 && d == 0 ? "BROKEN" : "WRONG");
        }

        public static object FishbowlDragCheck(string what) { return JgpCheck("fishbowldrag", what, kJgpFish, JgpFishMake, JgpFishForce); }

        // ---- dipreason ---------------------------------------------------------------------------------------------------

        static string JgpDipMake() { return "test Sims ready " + (JgpPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female) && JgpPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female)); }

        // The order's own Run; true when the one who is to join then has Skinny Dip in this pool in her queue: as her own idea or as the player's order on the water.
        // An order on the water that is not aimed at this pool counts in lost. The queue is emptied in the same step.
        static bool JgpGoes(Type order, Sim actor, Sim target, Sim joiner, bool autonomous, Pool pool, ref int lost)
        {
            InteractionDefinition def = (InteractionDefinition)order.GetField("Singleton", BindingFlags.Static | BindingFlags.Public).GetValue(null);
            InteractionPriority p = new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected);
            InteractionInstance i = def.CreateInstance(target, actor, p, autonomous, true);
            joiner.InteractionQueue.CancelAllInteractions();
            ((JgpRunFn)Bind(typeof(JgpRunFn), i, order.GetMethod("Run", kInstAll)))();
            bool goes = false;
            foreach (InteractionInstance q in joiner.InteractionQueue.InteractionList)
            {
                if (q.InteractionDefinition == GetInPool.SkinnyDipSingleton && q.Target == pool) goes = true;
                else if (q.InteractionDefinition == sJgpSwim.GetValue(null))
                {
                    if (Pool.GetPoolNearestPoint(q.GetTargetPosition()) == pool) goes = true;
                    else lost++;
                }
            }
            joiner.InteractionQueue.CancelAllInteractions();
            return goes;
        }

        // The game's own answer whether the player may order Skinny Dip here, without Join.
        static bool JgpPlain(Sim a, Pool pool) { return JgpSwim(a, pool, new InteractionPriority(InteractionPriorityLevel.UserDirected), true) != null; }

        // A pool where this Sim may go skinny dipping now, also by herself: no child or teen near it, and she may be there.
        static Pool JgpQuietPool(Sim a, out int seen)
        {
            seen = 0;
            foreach (Pool p in Sims3.Gameplay.Queries.GetObjects<Pool>())
                try
                {
                    if (p == null || p is IBuildableFountain) continue;
                    seen++;
                    GreyedOutTooltipCallback why = null;
                    if (!Pool.CanSkinnyDipAtLocation(a, p.Position, ref why)) continue;
                    sJgpGuestOf = p.LotCurrent != null && p.LotCurrent.IsResidentialLot && !a.IsGreetedOnLot(p.LotCurrent) ? p.LotCurrent : null;  // let in there for this step
                    if (sJgpGuestOf != null) a.GreetSimOnLot(sJgpGuestOf);
                    if (GetInPool.SkinnyDipSingleton.CreateInstance(p, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true).Test()) return p;
                    JgpNoGuest(a);
                }
                catch (ResetException) { throw; }
                catch (Exception) { }
            return null;
        }

        static void JgpNoGuest(Sim a)
        {
            if (sJgpGuestOf != null) a.RemoveSimGreetedOnLot(sJgpGuestOf);
            sJgpGuestOf = null;
        }

        static string JgpDipForce()
        {
            if (sJgpPeople.Count != 2) return "no test Sims; verdict: SETUP";
            Sim a = sJgpPeople[0].CreatedSim, b = sJgpPeople[1].CreatedSim;
            a.TraitManager.RemoveAllElements();
            a.TraitManager.AddElement(TraitNames.Daredevil);  // may at any hour, also with nobody else in the lot's list
            b.TraitManager.RemoveAllElements();
            if (!a.HasTrait(TraitNames.Daredevil)) return "Daredevil False; verdict: SETUP";
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Hunger, CommodityKind.Social }) a.Motives.SetValue(k, 50f);
            a.Motives.SetValue(CommodityKind.Fun, 0f);  // full Fun could end things a Sim does by herself
            int seen;
            Pool pool = JgpQuietPool(a, out seen);
            if (pool == null) return "pools " + seen + ", none where she may go (a child or teen near every one?); verdict: SETUP";
            FieldInfo pose = typeof(Sim).GetField("mPosture", kInstAll), look = typeof(Sim).GetField("mVisibleOutfitInfo", kInstAll);
            MethodInfo round = typeof(SimDescription).GetMethod("set_IsVisuallyPregnant", kInstAll);
            object poseWas = pose.GetValue(b), lookWas = look.GetValue(b);
            SwimmingInPool swims = new SwimmingInPool(pool, b);
            bool able, expecting, tired, self, shy, guest, tiredMay, shyMay;
            int lost = 0;
            string reason = "", eas = Localization.LocalizeString(a.IsFemale, "Gameplay/Actors/Sim:PregnantFailure");
            try
            {
                pose.SetValue(b, swims);
                object bare = look.GetValue(b);
                bare.GetType().GetField("Category").SetValue(bare, OutfitCategories.Naked);
                look.SetValue(b, bare);
                if (!b.IsSkinnyDipping()) return "the other one skinny dipping False; verdict: SETUP";
                object def = sJgpJoin.GetField("Singleton", BindingFlags.Static | BindingFlags.Public).GetValue(null);
                JgpTestFn test = (JgpTestFn)Bind(typeof(JgpTestFn), def, sJgpJoinDef.GetMethod("Test", kInstAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));
                GreyedOutTooltipCallback why = null;
                bool may = test(a, b, false, ref why);
                able = may && JgpGoes(sJgpJoin, a, b, a, false, pool, ref lost);
                if (!able) return "a Sim who can: offered " + may + ", goes False; verdict: SETUP";
                JgpRoundFn belly = (JgpRoundFn)Bind(typeof(JgpRoundFn), sJgpPeople[0], round);  // bind-ok: EA's concrete setter, hooked by doorgen: Invoke would throw
                belly(true);
                try
                {
                    why = null;
                    expecting = test(a, b, false, ref why);
                    if (why != null) reason = why();
                }
                finally { belly(false); }
                a.TraitManager.AddElement(TraitNames.Hydrophobic);
                if (!a.HasTrait(TraitNames.Hydrophobic)) return "Hydrophobic False; verdict: SETUP";
                shyMay = JgpPlain(a, pool);
                shy = JgpGoes(sJgpAsk, b, a, a, false, pool, ref lost);
                a.TraitManager.RemoveElement(TraitNames.Hydrophobic);
                a.BuffManager.AddElement(BuffNames.Fatigued, Origin.None);
                if (!a.BuffManager.HasElement(BuffNames.Fatigued)) return "Fatigued False; verdict: SETUP";
                tiredMay = JgpPlain(a, pool);
                tired = JgpGoes(sJgpJoin, a, b, a, false, pool, ref lost);
                self = JgpGoes(sJgpJoin, a, b, a, true, pool, ref lost);
                guest = JgpGoes(sJgpAsk, b, a, a, false, pool, ref lost);
            }
            finally
            {
                pose.SetValue(b, poseWas);
                look.SetValue(b, lookWas);
                swims.OnSimDisposed();
                JgpNoGuest(a);
            }
            bool told = !expecting && reason.Length > 0 && reason == eas;
            // Without the plain order there is nothing that Join could have lost.
            return "a Sim who can: offered and goes True; the player's plain Skinny Dip here: tired " + tiredMay + ", afraid of water " + shyMay + "; orders to another place " + lost + "; pregnant: offered " + expecting + ", grey with the game's reason " + told + "; tired: goes on the player's order " + tired + ", by herself " + self + ", asked as a guest " + guest
                + "; afraid of water and asked: goes " + shy + "; verdict: " + (!tiredMay || !shyMay ? "SETUP" : self || guest || lost > 0 ? "WRONG" : told && tired && shy ? "FIXED" : expecting && !tired && !shy ? "BROKEN" : "WRONG");
        }

        public static object DipReasonCheck(string what) { return JgpCheck("dipreason", what, kJgpDip, JgpDipMake, JgpDipForce); }
    }
}
