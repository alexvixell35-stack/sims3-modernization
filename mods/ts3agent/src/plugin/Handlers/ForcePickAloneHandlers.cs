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
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Fireplaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.ShelvesStorage;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repro for docs/12549 (pickalone, pickaloneno).
    // op setup: two townspeople, a cat and a horse of a household made for the test, and the objects, on the played household's lot.
    // op no: EA's own Test of each order, on his own and as the player's order. op sims / items: the order made as autonomy makes it
    // (InteractionCandidate.CreateInstance) and what is picked in it; nothing is queued. op undo: everything the test made goes.
    // What a case needs is set, read and put back in one command. A case where EA's test says no is "not proven", never a pass.
    public static partial class Handlers
    {
        const BindingFlags kPkafAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const int kPkafWould = 120535, kPkafNoWould = 120538;
        delegate bool PkafTestFn<T>(Sim a, T target, bool isAutonomous, ref GreyedOutTooltipCallback tip) where T : class;
        delegate void PkafStep();

        static readonly List<GameObject> sPkafMade = new List<GameObject>();
        static readonly List<string> sPkafNote = new List<string>();
        static readonly List<PkafStep> sPkafBack = new List<PkafStep>();  // of the running case
        static Household sPkafHome;
        static Sim sPkafActor, sPkafPartner, sPkafCat, sPkafHorse;

        static void RegisterForcePickAlone()
        {
            Dispatcher.Register("pickalone_force", PickAloneForce);
        }

        // Counts and lines of one command
        class PkafSum { public bool On; public int Good, Wrong, Open; public readonly List<string> Rows = new List<string>(); }

        static object PickAloneForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "no");
            if (op == "undo") return PkafUndo();
            if (op == "setup") return PkafSetup();
            if (op != "no" && op != "sims" && op != "items") throw new McpException("op setup|no|sims|items|undo");
            if (sPkafActor == null || sPkafActor.HasBeenDestroyed || sPkafPartner == null || sPkafPartner.HasBeenDestroyed) throw new McpException("setup: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPkafNoWould + 2) throw new McpException("setup: ts3fixes counters missing or too short (older package)");
            string sw = op == "no" ? "pickaloneno" : "pickalone";
            int slot = op == "no" ? kPkafNoWould : kPkafWould;
            int would = c[slot], done = c[slot + 1], errors = c[slot + 2];
            PkafSum s = new PkafSum();
            s.On = PkafSwitch(sw);
            if (op == "no") PkafNo(s); else if (op == "sims") PkafSims(s); else PkafItems(s);
            would = c[slot] - would; done = c[slot + 1] - done; errors = c[slot + 2] - errors;
            bool counted = s.On ? done > 0 && would == 0 : would > 0 && done == 0;
            string verdict = s.Good == 0 || s.Wrong > 0 || errors != 0 || !counted ? "NOBUG" : s.On ? "FIXED" : "BROKEN";
            return sw + " force " + op + " (switch " + (s.On ? "on" : "off") + "): " + string.Join("; ", s.Rows.ToArray()) + "; proven " + s.Good + ", unexpected " + s.Wrong + ", not proven " + s.Open
                + "; would/fixed/errors +" + would + "/+" + done + "/+" + errors + "; verdict: " + verdict;
        }

        static bool PkafSwitch(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("PickaloneCheck");
                if (m == null) continue;
                string line = Convert.ToString(m.Invoke(null, new object[] { "result" }));  // our own static method, not hooked
                return line.IndexOf(name + " result (switch on)", StringComparison.Ordinal) >= 0;
            }
            throw new McpException("setup: Fixes.PickaloneCheck not found (older ts3fixes package)");
        }

        // ---- set-up ----

        // A product of the catalogue whose instance name has the hint and whose object is of this class, put at a free spot near the actor.
        static T PkafObj<T>(string hint) where T : GameObject
        {
            int tries = 0;
            foreach (BuildBuyProduct p in SortedCatalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint, StringComparison.Ordinal) < 0) continue;
                if (++tries > 40) break;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; }
                catch (NullReferenceException) { }  // a product without its script
                T t = g as T;
                if (t == null) { if (g != null) g.Destroy(); continue; }
                return PkafPlace(t);
            }
            // Not sold in the catalogue: one like an object of this class in town, else by the class's name.
            foreach (T like in Sims3.Gameplay.Queries.GetObjects<T>())
            {
                if (like == null || like.HasBeenDestroyed || sPkafMade.Contains(like)) continue;
                T t = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as T;
                if (t != null) return PkafPlace(t);
            }
            foreach (ProductVersion v in new ProductVersion[] { ProductVersion.BaseGame, ProductVersion.EP2, ProductVersion.EP5, ProductVersion.EP11 })
            {
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(typeof(T).Name, v) as GameObject; }
                catch (NullReferenceException) { }
                if (g is T) return PkafPlace((T)g);
                if (g != null) g.Destroy();
            }
            sPkafNote.Add(typeof(T).Name + ": none found");
            return null;
        }

        // On the actor's lot; a wall object has no free spot of its own and hangs next to him: EA's tests read the lot, not the wall.
        static T PkafPlace<T>(T t) where T : GameObject
        {
            sPkafMade.Add(t);
            Vector3 pos = sPkafActor.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(t, ref pos, ref fwd)) { pos = sPkafActor.Position; fwd = Vector3.UnitZ; }
            t.SetPosition(pos);
            t.SetForward(fwd);
            t.AddToWorld();
            return t;
        }

        static T PkafFind<T>() where T : GameObject
        {
            foreach (GameObject g in sPkafMade) if (g is T && !g.HasBeenDestroyed) return (T)g;
            return null;
        }

        static Sim PkafSim(SimDescription d, Vector3 near)
        {
            if (d == null) return null;
            sPkafHome.Add(d);
            Sim s = d.Instantiate(near);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();  // stays where he is; goes with the Sim
            return s;
        }

        static SimDescription PkafAdult(CASAgeGenderFlags gender)
        {
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.YoungAdult;
            spec.Gender = gender;
            spec.Normalize();
            return spec.Instantiate();
        }

        static object PkafSetup()
        {
            PkafUndo();
            Household played = Household.ActiveHousehold;
            if (played == null || played.LotHome == null || Sim.ActiveActor == null) throw new McpException("setup: no played household with a home");
            Vector3 at = played.LotHome.Corners[0] + (played.LotHome.GetCenterPosition() - played.LotHome.Corners[0]) * 0.2f;
            at.y = World.GetTerrainHeight(at.x, at.z);
            sPkafHome = Household.Create();
            sPkafActor = PkafSim(PkafAdult(CASAgeGenderFlags.Male), at);
            sPkafPartner = PkafSim(PkafAdult(CASAgeGenderFlags.Female), at);
            if (sPkafActor == null || sPkafPartner == null) { PkafUndo(); throw new McpException("setup: a test Sim was not made"); }
            foreach (Sim s in new Sim[] { sPkafActor, sPkafPartner }) s.GreetSimOnLot(played.LotHome);  // EA lets only a greeted Sim pose
            foreach (CASAgeGenderFlags kind in new CASAgeGenderFlags[] { CASAgeGenderFlags.Cat, CASAgeGenderFlags.Horse })
            {
                Sim pet = null;
                try { pet = PkafSim(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, kind), at); }
                catch (NullReferenceException) { }  // Pets not installed
                if (pet == null) sPkafNote.Add("no " + kind);
                if (kind == CASAgeGenderFlags.Cat) sPkafCat = pet; else sPkafHorse = pet;
            }
            CocktailTableArcadeMachine arcade = PkafObj<CocktailTableArcadeMachine>("arcade");
            if (arcade != null)
                foreach (Slot slot in arcade.GetContainmentSlots())
                {
                    if (arcade.GetContainedObject(slot) != null) continue;
                    GameObject chair = PkafObj<GameObject>("chairdining");
                    if (chair != null) chair.ParentToSlot(arcade, slot);
                }
            PkafObj<CatToyWallDancer>("cattoy");
            PkafObj<Dartboard>("dart");
            PkafObj<SculptingStation>("sculpt");
            PkafObj<Fireplace>("fireplace");
            PkafObj<BrainEnhancingMachine>("brain");
            PkafObj<FairyHouse>("fairyhouse");
            PkafObj<HoverTrainStation>("hovertrain");
            PkafObj<Wardrobe>("wardrobe");
            return "pickalone setup: objects " + sPkafMade.Count + ", cat " + (sPkafCat != null) + ", horse " + (sPkafHorse != null)
                + (sPkafNote.Count == 0 ? "" : "; missing: " + string.Join(", ", sPkafNote.ToArray())) + "; ready";
        }

        static object PkafUndo()
        {
            int objects = 0, sims = 0;
            for (int i = sPkafMade.Count - 1; i >= 0; i--)
                if (!sPkafMade[i].HasBeenDestroyed) { sPkafMade[i].UnParent(); sPkafMade[i].Destroy(); objects++; }
            sPkafMade.Clear();
            sPkafNote.Clear();
            if (sPkafHome != null)
            {
                foreach (SimDescription d in new List<SimDescription>(sPkafHome.AllSimDescriptions))
                {
                    Relationship.RemoveSimDescriptionRelationships(d);
                    if (d.CreatedSim != null) d.CreatedSim.Destroy();
                    sPkafHome.RemoveSimKeepHousehold(d);
                    d.Dispose();
                    sims++;
                }
                sPkafHome.Dispose();
            }
            sPkafHome = null; sPkafActor = null; sPkafPartner = null; sPkafCat = null; sPkafHorse = null;
            return "pickalone undo: objects " + objects + ", Sims " + sims;
        }

        // ---- one case ----

        static void PkafPut(object of, Type t, string name, object value)
        {
            FieldInfo f = t.GetField(name, kPkafAll);
            if (f == null) throw new McpException("not found: " + t.Name + "." + name);
            object old = f.GetValue(of);
            sPkafBack.Add(delegate { f.SetValue(of, old); });
            f.SetValue(of, value);
        }

        static void PkafBack()
        {
            for (int i = sPkafBack.Count - 1; i >= 0; i--)
            {
                try { sPkafBack[i](); } catch (Exception e) { sPkafNote.Add("put back: " + e.GetType().Name); }
            }
            sPkafBack.Clear();
        }

        // EA's own definition object of an order: a new one, with "try for baby" as asked.
        static InteractionDefinition PkafDef(Type owner, string order, bool baby)
        {
            Type t = owner.GetNestedType(order, kPkafAll);
            t = t == null ? null : t.GetNestedType("Definition", kPkafAll);
            if (t == null) throw new McpException("not found: " + order + ".Definition");
            ConstructorInfo best = null;
            foreach (ConstructorInfo k in t.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (best == null || k.GetParameters().Length < best.GetParameters().Length) best = k;
            ParameterInfo[] ps = best.GetParameters();
            object[] args = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++) args[i] = ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
            object def = best.Invoke(args);
            foreach (string n in new string[] { "mTryForBaby", "mIsTryForBaby" })
            {
                FieldInfo f = t.GetField(n, kPkafAll);
                if (f != null) f.SetValue(def, baby);
            }
            return (InteractionDefinition)def;
        }

        // EA's own Test of the order, through a delegate (the hooked method, no MethodInfo.Invoke).
        static bool PkafTest<T>(InteractionDefinition def, Sim a, T target, bool autonomous) where T : class
        {
            MethodInfo m = def.GetType().GetMethod("Test", kPkafAll, null, new Type[] { typeof(Sim), typeof(T), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            if (m == null) throw new McpException("no Test");
            PkafTestFn<T> test = (PkafTestFn<T>)Delegate.CreateDelegate(typeof(PkafTestFn<T>), def, m);  // bind-ok: EA's own concrete override
            GreyedOutTooltipCallback tip = null;
            return test(a, target, autonomous, ref tip);
        }

        // refuse: his own idea must be refused by the fix; otherwise it must stay as EA says.
        static void PkafNoCase<T>(PkafSum s, string what, Type owner, string order, bool baby, Sim a, T target, bool refuse, PkafStep set) where T : GameObject
        {
            string row;
            try
            {
                if (a == null || target == null) row = "not proven, no Sim or object";
                else
                {
                    if (set != null) set();
                    InteractionDefinition def = PkafDef(owner, order, baby);
                    bool player = PkafTest<T>(def, a, target, false), own = PkafTest<T>(def, a, target, true);
                    row = "EA " + player + ", own " + own;
                    if (!player) row += " not proven";
                    else if (own == !(refuse && s.On)) { if (refuse) s.Good++; row += refuse ? (s.On ? " FIXED" : " BROKEN") : " as EA"; }
                    else { s.Wrong++; row += " UNEXPECTED"; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { row = "not proven, " + e.GetType().Name + " " + e.Message; }
            finally { PkafBack(); }
            if (row.IndexOf("not proven", StringComparison.Ordinal) >= 0) s.Open++;
            s.Rows.Add(what + ": " + row);
        }

        static InteractionInstance PkafMake(InteractionDefinition def, Sim a, IGameObject target, bool autonomous)
        {
            InteractionObjectPair iop = new InteractionObjectPair(def, target);
            InteractionInstanceParameters p = new InteractionInstanceParameters(iop, a,
                new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), autonomous, true);
            if (p.Autonomous != autonomous) throw new McpException("the order is not marked as his own");
            InteractionCandidate candidate = new InteractionCandidate();
            candidate.InteractionObjectPair = iop;
            return candidate.CreateInstance(ref p);
        }

        static int PkafCount(InteractionInstance made) { return made == null ? -1 : made.SelectedObjects == null ? 0 : made.SelectedObjects.Count; }

        // may: a choice exists that the fix may make for him; without it the order must stay empty in both arms.
        static void PkafPickCase<T>(PkafSum s, string what, Type owner, string order, Sim a, T target, bool may, PkafStep set) where T : GameObject
        {
            string row;
            try
            {
                if (a == null || target == null) row = "not proven, no Sim or object";
                else
                {
                    if (set != null) set();
                    InteractionDefinition def = PkafDef(owner, order, false);
                    bool ea = PkafTest<T>(def, a, target, false);
                    InteractionInstance own = PkafMake(def, a, target, true);
                    int n = PkafCount(own), player = PkafCount(PkafMake(def, a, target, false));
                    object pick = n > 0 ? own.SelectedObjects[0] : null;
                    Sim sim = pick as Sim;
                    IGameObject item = pick as IGameObject;
                    bool valid = sim != null ? sim != a && sim.LotCurrent == target.LotCurrent && (a.Household == Household.ActiveHousehold || sim.Household != Household.ActiveHousehold)
                        : item != null && a.Inventory.Contains(item);
                    row = "EA " + ea + ", own pick " + n + (n > 0 ? (valid ? " valid" : " NOT VALID") : "") + ", player's pick " + player;
                    if (player != 0) { s.Wrong++; row += " UNEXPECTED"; }
                    else if (!ea) row += " not proven";
                    else if (may ? (s.On ? n == 1 && valid : n == 0) : n == 0) { if (may) s.Good++; row += may ? (s.On ? " FIXED" : " BROKEN") : " as EA"; }
                    else { s.Wrong++; row += " UNEXPECTED"; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { row = "not proven, " + e.GetType().Name + " " + e.Message; }
            finally { PkafBack(); }
            if (row.IndexOf("not proven", StringComparison.Ordinal) >= 0) s.Open++;
            s.Rows.Add(what + ": " + row);
        }

        // ---- what a case needs ----

        static void PkafGive(Sim to, GameObject item)
        {
            if (item == null) throw new McpException("item not made");
            sPkafBack.Add(delegate { to.Inventory.TryToRemove(item); item.Destroy(); });
            bool any = to.Inventory.IgnoreInventoryValidation, added;
            to.Inventory.IgnoreInventoryValidation = true;
            try { added = to.Inventory.TryToAddTemporary(item); } finally { to.Inventory.IgnoreInventoryValidation = any; }
            if (!added) throw new McpException("item refused by the inventory");
        }

        static void PkafIngredient(Sim to, bool herb)
        {
            foreach (IngredientData d in IngredientData.NameToDataMap.Values)
            {
                if (d == null || (!herb && !d.CanBeEatenOffGroundBySim(CASAGSAvailabilityFlags.AllHorsesMask))) continue;
                GameObject g = null;
                try { g = Ingredient.Create(d); } catch (NullReferenceException) { }  // an ingredient of a pack that is not there
                if (g == null) continue;
                if (herb == (g is Herb)) { PkafGive(to, g); return; }
                g.Destroy();
            }
            throw new McpException(herb ? "no herb" : "no harvestable for horses");
        }

        static ServingContainer PkafDish()
        {
            foreach (GameObject g in sPkafMade) if (g is ServingContainer && !g.HasBeenDestroyed) return (ServingContainer)g;
            foreach (Recipe r in Recipe.NameToRecipeHash.Values)
            {
                GameObject g = null;
                try { g = r.CreateFinishedFood(Recipe.MealQuantity.Group, Sims3.Gameplay.Objects.Quality.Neutral) as GameObject; } catch (NullReferenceException) { }
                ServingContainer dish = g as ServingContainer;
                if (dish != null && dish.HasFood) { sPkafMade.Add(dish); return dish; }
                if (g != null) g.Destroy();
            }
            return null;
        }

        static GameObject PkafScript(Type t)
        {
            foreach (BuildBuyProduct p in SortedCatalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(t.Name.ToLowerInvariant(), StringComparison.Ordinal) < 0) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (g != null && t.IsInstanceOfType(g)) return g;
                if (g != null) g.Destroy();
            }
            return GlobalFunctions.CreateObjectOutOfWorld(t.Name, ProductVersion.EP11) as GameObject;
        }

        static void PkafLove()
        {
            sPkafActor.SimDescription.IncreaseGenderPreferenceFemale();
            sPkafPartner.SimDescription.IncreaseGenderPreferenceMale();
            Relationship r = Relationship.Get(sPkafActor, sPkafPartner, true);
            r.LTR.ForceChangeState(LongTermRelationshipTypes.Partner);
            r.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Kissed);  // EA asks for it before WooHoo
            r.LTR.SetLiking(100f);  // both Sims go at the end of the test
        }

        static void PkafFairies()
        {
            PkafLove();
            foreach (Sim s in new Sim[] { sPkafActor, sPkafPartner })
                PkafPut(s.OccultManager, typeof(OccultManager), "mCurrentOccultTypes", s.OccultManager.CurrentOccultTypes | OccultTypes.Fairy);
        }

        // The partner has an order of the player: nobody is left to be chosen. Not provable with another townsperson on the lot.
        static void PkafPartnerBusy()
        {
            foreach (Sim o in sPkafActor.LotCurrent.GetSims())
                if (o != sPkafActor && o != sPkafPartner && o.Household != Household.ActiveHousehold) throw new McpException("another townsperson on the lot");
            SculptingStation station = PkafFind<SculptingStation>();
            if (station == null) throw new McpException("no order to queue");
            InteractionInstance order = PkafDef(typeof(SculptingStation), "PoseForSculpture", false).CreateInstance(station, sPkafPartner, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sPkafBack.Add(delegate { sPkafPartner.InteractionQueue.CancelAllInteractions(); });
            sPkafPartner.InteractionQueue.Add(order);
            InteractionInstance head = sPkafPartner.InteractionQueue.GetHeadInteraction();
            if (head == null || head.GetPriority().Level != InteractionPriorityLevel.UserDirected) throw new McpException("the order was not queued");
        }

        static void PkafLit(Fireplace f) { PkafPut(f, typeof(Fireplace), "mLit", true); }

        static void PkafGroup()
        {
            GroupingSituation g = new GroupingSituation(sPkafActor, sPkafPartner, false);
            sPkafBack.Add(delegate { g.Exit(); });
        }

        static void PkafRich() { sPkafHome.SetFamilyFunds(20000); }

        // ---- the commands ----

        static void PkafNo(PkafSum s)
        {
            Sim a = sPkafActor, me = Sim.ActiveActor;
            ServingContainer dish = PkafDish();
            Fireplace fire = PkafFind<Fireplace>();
            SculptingStation station = PkafFind<SculptingStation>();
            BrainEnhancingMachine brain = PkafFind<BrainEnhancingMachine>();
            // never his own idea
            foreach (bool baby in new bool[] { false, true })
            {
                string end = baby ? " baby" : "";
                PkafNoCase<Wardrobe>(s, "wardrobe" + end, typeof(Wardrobe), "PushWoohooInWardrobe", baby, a, PkafFind<Wardrobe>(), true, PkafLove);
                PkafNoCase<HoverTrainStation>(s, "train" + end, typeof(HoverTrainStation), "PushWoohooOnTrain", baby, a, PkafFind<HoverTrainStation>(), true, PkafLove);
                PkafNoCase<FairyHouse>(s, "fairy house" + end, typeof(FairyHouse), "WooHooInitiator", baby, a, PkafFind<FairyHouse>(), true, PkafFairies);
            }
            PkafNoCase<BrainEnhancingMachine>(s, "observe", typeof(BrainEnhancingMachine), "ObservePersonalityProgramming", false, a, brain, true, delegate
            {
                FieldInfo level = typeof(BrainEnhancingMachine).GetField("mMachineLevel", kPkafAll);
                PkafPut(brain, typeof(BrainEnhancingMachine), "mMachineLevel", Enum.Parse(level.FieldType, "LEVEL_THREE"));
                PkafPut(brain, typeof(BrainEnhancingMachine), "mTimeLastUsed", SimClock.CurrentTime() - new DateAndTime(SimClock.ConvertToTicks(7f, TimeUnit.Days)));
            });
            // the played household keeps its things; a townsperson does as before
            foreach (Sim who in new Sim[] { me, a })
            {
                bool played = who == me;
                Sim w = who;
                string end = played ? " played" : " town";
                PkafNoCase<Sim>(s, "harvestable" + end, typeof(Sim), "FeedHarvestable", false, w, sPkafHorse, played, delegate { PkafIngredient(w, false); });
                PkafNoCase<ServingContainer>(s, "herb on dish" + end, typeof(ServingContainer), "AddAnHerb", false, w, dish, played, delegate { PkafIngredient(w, true); });
                PkafNoCase<Fireplace>(s, "herb in fire" + end, typeof(Fireplace), "BurnHerbInteraction", false, w, fire, played, delegate { PkafLit(fire); PkafIngredient(w, true); });
                PkafNoCase<SculptingStation>(s, "sculpt" + end, typeof(SculptingStation), "SculptSim", false, w, station, played, PkafRich);
                PkafNanite(s, null, w, played, end);
            }
            PkafNoCase<Sim>(s, "bug town", typeof(Sim), "OfferBug", false, a, sPkafPartner, false, delegate
            {
                a.BuffManager.AddElement(BuffNames.FutureStinky, Origin.None);
                sPkafBack.Add(delegate { a.BuffManager.RemoveElement(BuffNames.FutureStinky); });
            });
            // nobody left to choose
            PkafNoCase<CocktailTableArcadeMachine>(s, "arcade nobody", typeof(CocktailTableArcadeMachine), "PlayGameWith", false, a, PkafFind<CocktailTableArcadeMachine>(), true, PkafPartnerBusy);
            PkafNoCase<Dartboard>(s, "darts nobody", typeof(Dartboard), "PlayWithGroup", false, a, PkafFind<Dartboard>(), true, delegate { PkafGroup(); PkafPartnerBusy(); });
            PkafNoCase<Dartboard>(s, "darts no group", typeof(Dartboard), "PlayWithGroup", false, a, PkafFind<Dartboard>(), true, null);
        }

        // The disc must be in his things and a second collection glass too. s only: the refusal; with pick: what is chosen.
        static void PkafNanite(PkafSum s, string pick, Sim w, bool played, string end)
        {
            HoloDisc disc = null;
            string why = null;
            try { disc = PkafScript(typeof(HoloDisc)) as HoloDisc; } catch (Exception e) { why = e.GetType().Name; }
            if (why != null) sPkafNote.Add("HoloDisc " + why);
            PkafStep set = delegate { PkafGive(w, disc); PkafGive(w, PkafScript(typeof(NaniteTerrarium))); };
            if (pick == null) PkafNoCase<HoloDisc>(s, "nanite" + end, typeof(HoloDisc), "Feed", false, w, disc, played, set);
            else PkafPickCase<HoloDisc>(s, "nanite" + end, typeof(HoloDisc), "Feed", w, disc, !played, set);
        }

        static void PkafSims(PkafSum s)
        {
            Sim a = sPkafActor;
            CocktailTableArcadeMachine arcade = PkafFind<CocktailTableArcadeMachine>();
            CatToyWallDancer toy = PkafFind<CatToyWallDancer>();
            Dartboard darts = PkafFind<Dartboard>();
            SculptingStation station = PkafFind<SculptingStation>();
            PkafPickCase<CocktailTableArcadeMachine>(s, "arcade", typeof(CocktailTableArcadeMachine), "PlayGameWith", a, arcade, true, null);
            PkafPickCase<CocktailTableArcadeMachine>(s, "arcade nobody", typeof(CocktailTableArcadeMachine), "PlayGameWith", a, arcade, false, PkafPartnerBusy);
            PkafPickCase<CatToyWallDancer>(s, "cat toy", typeof(CatToyWallDancer), "PlayWith", a, toy, true, delegate { Relationship.Get(a, sPkafCat, true).LTR.SetLiking(80f); });
            PkafPickCase<Dartboard>(s, "darts with a group", typeof(Dartboard), "PlayWithGroup", a, darts, true, PkafGroup);
            PkafPickCase<Dartboard>(s, "darts without a group", typeof(Dartboard), "PlayWithGroup", a, darts, false, null);
            PkafPickCase<SculptingStation>(s, "sculpt town", typeof(SculptingStation), "SculptSim", a, station, true, PkafRich);
            PkafPickCase<SculptingStation>(s, "sculpt played", typeof(SculptingStation), "SculptSim", Sim.ActiveActor, station, false, null);
        }

        static void PkafItems(PkafSum s)
        {
            ServingContainer dish = PkafDish();
            Fireplace fire = PkafFind<Fireplace>();
            foreach (Sim who in new Sim[] { sPkafActor, Sim.ActiveActor })
            {
                Sim w = who;
                bool may = w == sPkafActor;
                string end = may ? " town" : " played";
                PkafPickCase<Sim>(s, "harvestable" + end, typeof(Sim), "FeedHarvestable", w, sPkafHorse, may, delegate { PkafIngredient(w, false); });
                PkafPickCase<ServingContainer>(s, "herb on dish" + end, typeof(ServingContainer), "AddAnHerb", w, dish, may, delegate { PkafIngredient(w, true); });
                PkafPickCase<Fireplace>(s, "herb in fire" + end, typeof(Fireplace), "BurnHerbInteraction", w, fire, may, delegate { PkafLit(fire); PkafIngredient(w, true); });
                PkafNanite(s, "pick", w, !may, end);
            }
        }
    }
}
