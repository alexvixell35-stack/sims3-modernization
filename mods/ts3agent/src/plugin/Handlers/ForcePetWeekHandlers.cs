using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // Forced repros for docs/11000 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims and animals are NPCs, made for the test where possible.
    // grazefull, op setup with case "moodlet": a horse of the played family on its home lot, sent to graze as by a click on its Hungry moodlet.
    public static partial class Handlers
    {
        static void RegisterForcePetWeek()
        {
            Dispatcher.Register("petwayout_force", delegate (Args a) { return FpwRun(a, 0); });
            Dispatcher.Register("petwayout_balcony_force", FpwBalcony);
            Dispatcher.Register("petpeeoutside_force", delegate (Args a) { return FpwRun(a, 1); });
            Dispatcher.Register("sniffclock_force", delegate (Args a) { return FpwRun(a, 2); });
            Dispatcher.Register("tricktraits_force", delegate (Args a) { return FpwRun(a, 3); });
            Dispatcher.Register("ledhorsestays_force", delegate (Args a) { return FpwRun(a, 4); });
            Dispatcher.Register("puppybowlsound_force", delegate (Args a) { return FpwRun(a, 5); });
            Dispatcher.Register("grazefull_force", delegate (Args a) { return FpwRun(a, 6); });
            Dispatcher.Register("dogfindpickup_force", delegate (Args a) { return FpwRun(a, 7); });
            Dispatcher.Register("feedpetaway_force", delegate (Args a) { return FpwRun(a, 8); });
        }

        // EA's own answer to the order
        static string FpwWhy(InteractionInstance i, Sim s)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            string why = i.InteractionDefinition.Test(ref p, ref tip).ToString();
            return " (EA's test: " + why + (tip == null ? "" : ", " + tip()) + "; room " + s.RoomId + ", hidden room " + Sims3.Gameplay.Controllers.TombRoomManager.IsPointInAFoggedRoom(s.Position) + ", asleep " + s.IsSleeping + ")";
        }

        static readonly string[] kFpwSwitch = { "petwayout", "petpeeoutside", "sniffclock", "tricktraits", "ledhorsestays", "puppybowlsound", "grazefull", "dogfindpickup", "feedpetaway" };
        static readonly int[] kFpwWould = { 97000, 97003, 97006, 97009, 97012, 97015, 97018, 97021, 97024 };
        const BindingFlags kFpwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpwBase;
        static bool sFpwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpwPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FpwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFpwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFpwMade = new List<GameObject>();
        delegate void FpwVoidFn();
        static object FpwGet(object o, Type t, string f) { return t.GetField(f, kFpwAll).GetValue(o); }
        static void FpwSet(object o, Type t, string f, object v) { t.GetField(f, kFpwAll).SetValue(o, v); }
        // By the parameters of the delegate: a Definition has a second, inherited Test with other ones, and calling that one ends the game.
        static Delegate FpwFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] want = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) want[i] = p[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kFpwAll | BindingFlags.DeclaredOnly, null, want, null);
            if (f == null) f = t.GetMethod(m, kFpwAll, null, want, null);
            if (f == null) throw new McpException("setup: method not found: " + t.FullName + "." + m);
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        static InteractionInstance FpwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static readonly Sim[] sFpwSims = new Sim[2];
        static Sim sFpwPet;
        static Door sFpwDoor, sFpwFront;
        static GameObject sFpwFind;
        static bool sFpwBug, sFpwDone;
        static Sims3.Gameplay.Function sFpwTrait;  // takes the lent trait back
        static string sFpwWhat;
        delegate bool FpwAskFn();
        delegate void FpwSniffFn(StateMachineClient smc, InteractionInstance.LoopData data);
        delegate void FpwEndFn(string stateName, bool hasRider);
        delegate void FpwSimFn(Sim s);
        delegate bool FpwFeedFn(Sim a, PetBowl target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate void FpwEventFn(StateMachineClient sender, IEvent evt);

        class FpwEvent : IEvent
        {
            public uint EventType { get { return 0u; } }
            public uint EventSubType { get { return 0u; } }
            public uint EventId { get { return 1011u; } }
            public string EventMessage { get { return ""; } }
        }

        static void FpwPlayer(Sim s)
        {
            Type t = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (t == null) t = a.GetType("Ts3Fixes.Fixes");
            FieldInfo f = t == null ? null : t.GetField("sPwkTest");
            if (f == null) throw new McpException("Ts3Fixes.Fixes.sPwkTest not found (ts3fixes not loaded, or an older package)");
            f.SetValue(null, s);
        }

        // A new animal of nobody's household, or of this family.
        static Sim FpwAnimal(CASAgeGenderFlags species, CASAgeGenderFlags age, Vector3 at) { return FpwAnimal(species, age, at, null); }
        static Sim FpwAnimal(CASAgeGenderFlags species, CASAgeGenderFlags age, Vector3 at, Household family)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(age, CASAgeGenderFlags.Male, species);
            if (d == null) throw new McpException("no animal (Pets is not installed)");
            d.TraitManager.RemoveAllElements();  // no Piggy or Genius Pet by chance
            (family ?? Household.PetHousehold).Add(d);
            sFpwPet = d.Instantiate(at);
            if (sFpwPet == null) { d.Household.Remove(d); d.Dispose(); throw new McpException("setup: the animal did not come into the world"); }
            return sFpwPet;
        }

        // The pet made by op setup, a second or more ago.
        static Sim FpwStillThere()
        {
            if (sFpwPet == null || sFpwPet.HasBeenDestroyed || sFpwPet.Motives == null || sFpwPet.InteractionQueue == null) throw new McpException("setup: the animal made for the test is gone again");
            return sFpwPet;
        }

        static Vector3 FpwOutdoors(Lot lot)
        {
            for (int i = 0; i < 50; i++)
            {
                Vector3 p = lot.GetRandomPosition(false, true);
                if (p != Vector3.Invalid && World.IsPositionOutside(p)) return p;
            }
            throw new McpException("no free spot outside on the lot");
        }

        // Runs what may wait (the game's animation calls) and then notes that it is over.
        delegate void FpwWork();
        static void FpwTask(FpwWork work)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { work(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFpwWhat = "stopped: " + e.GetType().Name + " " + e.Message; }
                sFpwDone = true;
            }));
        }

        static void FpwWaitEnd(Sim s, InteractionInstance i, int max)
        {
            for (int n = 0; n < max && s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
        }

        static bool sFpwMoodlet, sFpwReady;  // the moodlet case; grazefull: the meal really ended, with every premise proven

        // Hunger stays at this value until the next call. EA drops every change while the decay is frozen (Motive.SetValue), so it is given back first.
        static float FpwHunger(Sim h, float value)
        {
            h.Motives.RestoreDecay(CommodityKind.Hunger);
            h.Motives.SetValue(CommodityKind.Hunger, value);
            h.Motives.FreezeDecay(CommodityKind.Hunger, false);
            return h.Motives.GetValue(CommodityKind.Hunger);
        }

        // Fills the horse up 5 minutes after the meal should have ended; sFpwFilled is the hunger read back then, or -999 when it was over before.
        static float sFpwFilled;
        delegate bool FpwOverFn();
        static void FpwFillLater(Sim h, DateAndTime from, FpwOverFn over)
        {
            sFpwFilled = -999f;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                for (int n = 0; n < 6000 && !over() && sFpwPet == h && !h.HasBeenDestroyed; n++)
                {
                    if (SimClock.ElapsedTime(TimeUnit.Minutes, from) >= 5f) { sFpwFilled = FpwHunger(h, 100f); return; }
                    Simulator.Sleep(10u);
                }
            }));
        }

        // What is wrong with the state after a meal, or null.
        static string FpwFillWrong(Sim h)
        {
            if (h.HasBeenDestroyed || h.Motives == null) return "SETUP: the horse is gone";
            if (sFpwFilled != -999f && !h.Motives.IsMax(CommodityKind.Hunger)) return "SETUP: the horse could not be filled up, hunger " + sFpwFilled.ToString("0");
            return null;
        }

        static void FpwMoodletSetup()
        {
            sFpwMoodlet = true;
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) throw new McpException("grazefull_force: the played family has no home lot");
            FpwAnimal(CASAgeGenderFlags.Horse, CASAgeGenderFlags.Adult, FpwOutdoors(h.LotHome), h);
        }

        static void FpwQuiet(Sim h)
        {
            h.InteractionQueue.CancelAllInteractions();
            for (int n = 0; n < 1200 && !h.HasBeenDestroyed && h.InteractionQueue.Count > 0; n++) Simulator.Sleep(10u);
            h.ClearExitReasons();
        }

        static Sim.HorseGraze FpwGrazing(Sim h)
        {
            foreach (InteractionInstance i in h.InteractionQueue.InteractionList) if (i is Sim.HorseGraze) return (Sim.HorseGraze)i;
            return null;
        }

        // EA's end of a meal (AnimateWithRider "Exit") on a graze order with these marks; 5 minutes later the horse is filled up. Minutes it went on, or -1 (sFpwWhat says why).
        static float FpwGrazeEnd(Sim h, InteractionPriority rank, bool autonomous)
        {
            float start = FpwHunger(h, 65f);
            if (Math.Abs(start - 65f) > 1f) { sFpwWhat = "SETUP: hunger could not be set to 65, it is " + start.ToString("0"); return -1f; }
            h.ClearExitReasons();
            Sim.HorseGraze i = Sim.HorseGraze.Singleton.CreateInstance(Terrain.Singleton, h, rank, autonomous, true) as Sim.HorseGraze;
            FpwEndFn end = (FpwEndFn)FpwFn(typeof(FpwEndFn), i, typeof(MountedInteraction), "AnimateWithRider");
            DateAndTime from = SimClock.CurrentTime();
            bool over = false;
            FpwFillLater(h, from, delegate { return over; });
            try { end("Exit", false); }
            catch (NullReferenceException) { }  // EA's own line behind the hook: there is no animation to end
            over = true;
            return SimClock.ElapsedTime(TimeUnit.Minutes, from);
        }

        static void FpwMoodletRun(Sim h)
        {
            FpwQuiet(h);
            float hungry = FpwHunger(h, -50f);  // only the test changes it
            if (Math.Abs(hungry + 50f) > 1f) { sFpwWhat = "SETUP: hunger could not be set to -50, it is " + hungry.ToString("0"); return; }
            // Buff.SolveMe, the click on the moodlet, calls exactly this for a pet
            bool found = h.Autonomy.AutoSolveCommodity(CommodityKind.Hunger, true);
            bool graze = FpwGrazing(h) != null || h.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.HorseGrazeAutonomy.Singleton);
            InteractionInstance head = h.InteractionQueue.GetHeadInteraction();
            string click = "the click found " + (!found ? "nothing" : graze ? "grazing" : head == null ? "something else" : head.GetType().Name);
            if (!graze)
            {
                FpwQuiet(h);  // food that fits is near, or the search was refused: the same entry with the marks of that click
                h.InteractionQueue.Add(Sim.HorseGrazeAutonomy.Singleton.CreateInstance(h, h, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true));
            }
            Sim.HorseGraze g = null;
            for (int n = 0; n < 3000 && g == null && !h.HasBeenDestroyed && h.InteractionQueue.Count > 0; n++) { g = FpwGrazing(h); if (g == null) Simulator.Sleep(1u); }
            if (g == null) { sFpwWhat = "SETUP: " + click + ", but EA's graze order was never seen in the queue"; return; }
            bool auto = g.Autonomous, mine = h.IsSelectable;
            InteractionPriority rank = g.GetPriority();
            h.Autonomy.IncrementAutonomyDisabled();  // the horse lives only for this test
            FpwQuiet(h);
            if (h.HasBeenDestroyed || h.InteractionQueue.Count > 0 || !auto || !mine || rank.Level != InteractionPriorityLevel.UserDirected)
            {
                sFpwWhat = "SETUP: " + click + ", EA's graze order: free will mark " + auto + ", rank " + rank.Level + ", horse of the player " + mine + ", left in the queue " + h.InteractionQueue.Count;
                return;
            }
            float alone = FpwGrazeEnd(h, new InteractionPriority(InteractionPriorityLevel.Autonomous), true);
            if (alone < 0f) return;
            string wrong = FpwFillWrong(h);
            if (wrong != null) { sFpwWhat = wrong; return; }
            float full = h.Motives.GetValue(CommodityKind.Hunger);
            if (alone > 2f || full > 70f) { sFpwWhat = "SETUP: a horse that grazes by itself went on for " + alone.ToString("0") + " minutes, hunger " + full.ToString("0"); return; }
            float went = FpwGrazeEnd(h, rank, auto);
            if (went < 0f) return;
            wrong = FpwFillWrong(h);
            if (wrong != null) { sFpwWhat = wrong; return; }
            full = h.Motives.GetValue(CommodityKind.Hunger);
            sFpwBug = full < 95f;
            sFpwReady = true;
            sFpwWhat = "moodlet: " + click + ", EA's graze order: free will mark True, rank UserDirected; it ended before the horse was full " + sFpwBug + ", hunger " + full.ToString("0") + " after " + went.ToString("0") + " more minutes; by itself " + alone.ToString("0") + " more minutes";
        }

        static object FpwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FpwUndo(); sFpwSet = true;
                string which = a.Str("case", "");
                if (which.Length == 0) FpwSetup(part, r);
                else if (which == "moodlet" && sw == "grazefull") FpwMoodletSetup();
                else throw new McpException(sw + "_force: no case " + which);
                return r;
            }
            if (op == "undo") { r["undone"] = sFpwSet; FpwUndo(); return r; }
            if (!sFpwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 97026) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpwBase = (int[])c.Clone(); FpwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpwWould[part];
            int would = c[ws] - sFpwBase[ws], fixd = c[ws + 1] - sFpwBase[ws + 1], err = c[ws + 2] - sFpwBase[ws + 2];
            bool bug;
            string detail = FpwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 || sw == "grazefull" && !(sFpwReady && sFpwDone) ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static bool sFpwFrontFloor;  // EA's own way, by the front door, ends on a built floor (a porch) too

        // petwayout, switch on: a dog upstairs beside a balcony door has to go down to the ground, not onto the balcony. A built floor
        // on level 0 gets a puddle as well (DogPee.PeePuddle): no worse than EA's only when the front door has such a porch (else PORCH).
        static object FpwBalcony(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFpwSet; FpwUndo(); return r; }
            if (op == "setup")
            {
                FpwUndo();
                foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
                {
                    Door front = l.IsResidentialLot && l.Household != null ? l.FindFrontDoor() : null;  // somebody lives there: the dog is theirs
                    if (front == null || front.Level != 0) continue;
                    foreach (Door d in l.GetObjects<Door>())
                    {
                        if (d.Level <= 0 || d.GetAdjoiningRoom(0, eRoomDefinition.LightBlocking) == 36863) continue;
                        bool outFront = d.GetOutdoorSide() == CommonDoor.tSide.Front;
                        Vector3 inside = d.GetPositionOfSlot(outFront ? Door.RoutingSlots.Door0_Rear : Door.RoutingSlots.Door0_Front);
                        if (World.IsPositionOutside(inside) || Sims3.Gameplay.Controllers.TombRoomManager.IsPointInAFoggedRoom(inside)) continue;  // EA takes no order for a pet in a hidden room
                        sFpwSet = true;
                        sFpwDoor = d; sFpwFront = front;
                        Sim pet = FpwAnimal(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Adult, inside, l.Household);
                        // both ways have to exist: onto the balcony (the old choice) and out by the front door
                        Door used = null;
                        Route up = null, down = null;
                        if (l.RouteToDoor(d, pet, Sim.MinDistanceFromDoorWhenGoingIntoYard, Sim.MaxDistanceFromDoorWhenGoingIntoYard, ref used, true, ref up, false, true, null, float.MaxValue)
                            && World.GetTerrainType(up.GetDestPoint()) == TerrainType.LotFloor
                            && l.RouteToDoor(front, pet, Sim.MinDistanceFromDoorWhenGoingIntoYard, Sim.MaxDistanceFromDoorWhenGoingIntoYard, ref used, true, ref down, false, true, null, float.MaxValue))
                        {
                            sFpwFrontFloor = World.GetTerrainType(down.GetDestPoint()) == TerrainType.LotFloor;
                            r["lot"] = l.Name;
                            return r;
                        }
                        FpwUndo();
                    }
                }
                throw new McpException("petwayout_balcony_force: setup: no lot with a balcony door a dog can use and a front door on the ground");
            }
            if (!sFpwSet) throw new McpException("petwayout_balcony_force: run op setup first");
            if (op == "trigger")
            {
                Sim dog = FpwStillThere();
                sFpwDone = false; sFpwWhat = "the action has not ended; verdict: NOBUG";
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                int byFix = c != null && c.Length > 97001 ? c[97001] : 0;
                dog.Motives.SetValue(CommodityKind.Bladder, -50f);
                InteractionInstance i = Sim.DogPee.PeeOutdoorSingleton.CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);  // autonomous, as EA's DogPeeStart gives it
                if (!dog.InteractionQueue.Add(i)) throw new McpException("petwayout_balcony_force: the order was refused" + FpwWhy(i, dog));
                FpwTask(delegate
                {
                    FpwWaitEnd(dog, i, 3000);
                    bool floor = World.GetTerrainType(dog.Position) == TerrainType.LotFloor;
                    sFpwWhat = "the dog ended " + (dog.IsOutside ? "outside" : "indoors") + " on level " + dog.Level + (floor ? ", on a built floor" : ", on the ground")
                        + ", by the fix's door " + (c != null && c.Length > 97001 && c[97001] > byFix) + ", front door " + (sFpwFront.Position - dog.Position).Length().ToString("0.0")
                        + " m away, EA's way by it ends on a built floor " + sFpwFrontFloor
                        + "; verdict: " + (!dog.IsOutside ? "NOBUG" : dog.Level > 0 && floor ? "BALCONY" : floor && !sFpwFrontFloor ? "PORCH" : "YARD");
                });
                return r;
            }
            if (op != "read") throw new McpException("petwayout_balcony_force: op setup|trigger|read|undo");
            r["line"] = "petwayout balcony (switch " + (ModOn("petwayout") == true ? "on" : "off") + "): " + sFpwWhat;
            return r;
        }

        // A visible trait goes in the open way only (EA's AddHiddenElement refuses it), and one that bars it, or one of a full set, steps aside
        // until the returned undo runs. Null: refused (pack missing), and everything is as before.
        static Sims3.Gameplay.Function FpwTrait(TraitManager m, TraitNames t)
        {
            List<TraitNames> own = new List<TraitNames>();
            Sims3.Gameplay.Function back = delegate
            {
                if (m.HasElement(t)) m.RemoveElement(t);
                foreach (TraitNames o in own) if (!m.HasElement(o) && !m.AddElement(o)) m.AddHiddenElement(o);
            };
            while (!m.AddElement(t))
            {
                Trait other;
                if (!m.IsConflictingTrait(t, out other)) foreach (Trait x in m.List) if (x.IsVisible) other = x;
                if (other == null || own.Count == 3) { back(); return null; }
                own.Add(other.Guid);
                m.RemoveElement(other.Guid);
            }
            return back;
        }

        static void FpwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpwSwitch[part];
            switch (sw)
            {
                case "petwayout":
                {
                    // a lot with an outside door that is not the front door, at least 6 m away from it
                    List<Lot> lots = new List<Lot>();
                    if (Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome != null) lots.Add(Household.ActiveHousehold.LotHome);
                    foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions) if (l.IsResidentialLot && !lots.Contains(l)) lots.Add(l);
                    foreach (Lot l in lots)
                    {
                        Door front = l.Household != null ? l.FindFrontDoor() : null;  // somebody lives there: the dog is theirs
                        if (front == null) continue;
                        foreach (Door d in l.GetObjects<Door>())
                            if (d != front && d.Level == 0 && d.GetAdjoiningRoom(0, eRoomDefinition.LightBlocking) != 36863 && (d.Position - front.Position).Length() > 6f)
                            {
                                Vector3 inside = d.GetPositionOfSlot(d.GetOutdoorSide() == CommonDoor.tSide.Front ? Door.RoutingSlots.Door0_Rear : Door.RoutingSlots.Door0_Front);
                                if (World.IsPositionOutside(inside) || Sims3.Gameplay.Controllers.TombRoomManager.IsPointInAFoggedRoom(inside)) continue;  // EA takes no order for a pet in a hidden room
                                sFpwDoor = d; sFpwFront = front;
                                FpwAnimal(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Adult, inside, l.Household);
                                r["lot"] = l.Name;
                                return;
                            }
                    }
                    throw new McpException("petwayout_force: no lot with a second outside door 6 m from the front door, in a room that is not hidden");
                    break;
                }
                case "petpeeoutside":
                {
                    Sim s = FpwPick();
                    FpwAnimal(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Child, FpwOutdoors(s.LotCurrent));
                    if (!sFpwPet.IsOutside) throw new McpException("petpeeoutside_force: the puppy is not outside");
                    break;
                }
                case "sniffclock":
                {
                    Sim s = FpwPick();
                    FpwAnimal(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Adult, FpwOutdoors(s.LotCurrent));
                    break;
                }
                case "tricktraits":
                {
                    sFpwSims[0] = FpwPick();
                    FpwAnimal(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Adult, sFpwSims[0].Position);
                    if (sFpwSims[0].HasTrait(TraitNames.DogPerson)) break;
                    sFpwTrait = FpwTrait(sFpwSims[0].TraitManager, TraitNames.DogPerson);
                    if (sFpwTrait == null) throw new McpException("setup: the trait was refused");
                    break;
                }
                case "ledhorsestays":
                {
                    sFpwSims[0] = FpwPick();
                    FpwAnimal(CASAgeGenderFlags.Horse, CASAgeGenderFlags.Adult, sFpwSims[0].Position);
                    break;
                }
                case "puppybowlsound":
                {
                    Sim s = FpwPick();
                    FpwAnimal(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Child, FpwOutdoors(s.LotCurrent));
                    break;
                }
                case "grazefull":
                {
                    Sim s = FpwPick();
                    FpwAnimal(CASAgeGenderFlags.Horse, CASAgeGenderFlags.Adult, FpwOutdoors(s.LotCurrent));  // EA's test for grass is not asked
                    FpwPlayer(sFpwPet);  // from here on the horse counts as the player's
                    break;
                }
                case "dogfindpickup":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (sFpwSims[0] == null && s.IsHuman && !s.IsSelectable && s.InWorld && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && s.LotHome != null && s.LotCurrent == s.LotHome && !s.IsSleeping && s.Parent == null && s.Service == null) sFpwSims[0] = s;
                    if (sFpwSims[0] == null) throw new McpException("dogfindpickup_force: no adult NPC at home");
                    sFpwSims[0].InteractionQueue.CancelAllInteractions();
                    sFpwFind = RockGemMetalBase.Make(RockGemMetal.Iron, true) as GameObject;
                    if (sFpwFind == null) throw new McpException("dogfindpickup_force: no find");
                    sFpwMade.Add(sFpwFind);
                    Vector3 at = sFpwSims[0].Position, to = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFpwFind, ref at, ref to)) throw new McpException("dogfindpickup_force: no room for the find");
                    sFpwFind.SetPosition(at); sFpwFind.AddToWorld();
                    FpwPlayer(sFpwSims[0]);  // from here on the NPC counts as the player's
                    break;
                }
                case "feedpetaway":
                {
                    Sim s = sFpwSims[0] = FpwPick();
                    Lot other = null;
                    foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions) if (l != s.LotCurrent && l.IsCommunityLot) other = l;
                    if (other == null) throw new McpException("feedpetaway_force: no community lot");
                    FpwAnimal(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Adult, FpwOutdoors(other));
                    PetBowl bowl = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(PetBowl).FullName, null) as PetBowl;  // the class is enough: only its owner and food are asked for
                    if (bowl == null) throw new McpException("feedpetaway_force: no bowl");
                    sFpwMade.Add(bowl);
                    bowl.SetPosition(s.Position); bowl.AddToWorld();
                    ((FpwSimFn)FpwFn(typeof(FpwSimFn), bowl, typeof(PetBowl), "SetOwner"))(sFpwPet);
                    sFpwFind = bowl;
                    if (bowl.LotCurrent == sFpwPet.LotCurrent) throw new McpException("feedpetaway_force: the dog is not away");
                    break;
                }
            }
        }

        static void FpwTrigger(int part, Dictionary<string, object> r)
        {
            sFpwDone = false; sFpwBug = false; sFpwWhat = "the action has not ended";
            string sw = kFpwSwitch[part];
            switch (sw)
            {
                case "petwayout":
                {
                    Sim dog = FpwStillThere();
                    dog.Motives.SetValue(CommodityKind.Bladder, -50f);
                    // autonomous, as EA's DogPeeStart gives it after the player's click too: the tuning refuses it as an order of the player
                    InteractionInstance i = Sim.DogPee.PeeOutdoorSingleton.CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);
                    if (!dog.InteractionQueue.Add(i)) throw new McpException("petwayout_force: the order was refused" + FpwWhy(i, dog));
                    FpwTask(delegate
                    {
                        FpwWaitEnd(dog, i, 3000);
                        float near = (dog.Position - sFpwDoor.Position).Length(), front = (dog.Position - sFpwFront.Position).Length();
                        sFpwBug = !dog.IsOutside || front < near;
                        sFpwWhat = "next to the back door the dog went out by another way " + sFpwBug + ", it stands outside " + dog.IsOutside + ", back door " + near.ToString("0.0") + " m, front door " + front.ToString("0.0") + " m";
                    });
                    break;
                }
                case "petpeeoutside":
                {
                    InteractionInstance i = FpwMake(typeof(Sim.DogPeeStart), sFpwPet, sFpwPet);
                    FpwAskFn outside = (FpwAskFn)FpwFn(typeof(FpwAskFn), i, typeof(Sim.DogPeeStart), "ShouldPeeOutside");
                    int lost = 0;
                    for (int n = 0; n < 100; n++) if (!outside()) lost++;
                    bool refused = !Sim.DogPee.PeeIndoorSingleton.CreateInstance(sFpwPet, sFpwPet, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true).Test();
                    sFpwBug = lost > 0 && refused;
                    sFpwWhat = "a puppy outside chose to pee inside " + lost + " times of 100, and that is refused outside " + refused;
                    sFpwDone = true;
                    break;
                }
                case "sniffclock":
                {
                    // EA's Run is called directly on a hunt whose time is over. The dog has no hunting skill, so EA's Run ends at its first
                    // question, right behind the place of our hook. Then EA's own loop step is asked once, if the time is still over.
                    Sim dog = FpwStillThere();
                    InteractionInstance i = Terrain.SniffOut.SniffOutSingleton.CreateInstance(Terrain.Singleton, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (FpwGet(i, typeof(Terrain.SniffOut), "mSkill") != null) throw new McpException("sniffclock_force: setup: the dog has the hunting skill already");
                    FpwSet(i, typeof(Terrain.SniffOut), "TimeToWanderTill", SimClock.Add(SimClock.CurrentTime(), TimeUnit.Minutes, -10f));  // it waited behind a long action
                    ((FpwAskFn)FpwFn(typeof(FpwAskFn), i, typeof(Terrain.SniffOut), "Run"))();
                    float left = SimClock.ElapsedTime(TimeUnit.Minutes, SimClock.CurrentTime(), (DateAndTime)FpwGet(i, typeof(Terrain.SniffOut), "TimeToWanderTill"));
                    bool ends = false;
                    if (left < 0f)
                    {
                        dog.ClearExitReasons();
                        ((FpwSniffFn)FpwFn(typeof(FpwSniffFn), i, typeof(Terrain.SniffOut), "SniffLoop"))(null, new InteractionInstance.LoopData());
                        ends = dog.HasExitReason(ExitReason.Finished);
                        dog.ClearExitReasons();
                    }
                    sFpwBug = ends;
                    sFpwWhat = "when the queued hunt begins its time is over already " + (left < 0f) + ", EA's first step ends the sniffing " + ends + ", minutes left " + left.ToString("0");
                    sFpwDone = true;
                    break;
                }
                case "tricktraits":
                {
                    Sim s = sFpwSims[0], dog = sFpwPet;
                    InteractionInstance teach = FpwMake(typeof(Sim).GetNestedType("TeachSitTrick", kFpwAll), dog, s), learn = FpwMake(typeof(Sim).GetNestedType("LearnTrick", kFpwAll), s, dog);
                    teach.LinkedInteractionInstance = learn;
                    learn.BeginCommodityUpdates();
                    ((FpwVoidFn)FpwFn(typeof(FpwVoidFn), teach, teach.GetType().BaseType, "UpdateCommodityGainIfNeeded"))();
                    Dictionary<SkillNames, float> by = typeof(InteractionInstance).GetField("mSkillMultipliers", kFpwAll).GetValue(learn) as Dictionary<SkillNames, float>;
                    float f = 1f;
                    if (by != null && by.ContainsKey(SkillNames.Trick)) f = by[SkillNames.Trick];
                    learn.EndCommodityUpdates(false);
                    sFpwBug = f <= 1f;
                    sFpwWhat = "a Dog Person teaches a trick and the dog learns at the usual speed " + sFpwBug + ", factor " + f.ToString("0.00");
                    sFpwDone = true;
                    break;
                }
                case "ledhorsestays":
                {
                    Sim s = sFpwSims[0], horse = sFpwPet;
                    FpwTask(delegate
                    {
                        LeadingHorsePosture.StartLeadingPosture(s, horse, false);
                        Vector3 to = s.Position + s.ForwardVector * 20f;
                        Terrain.GoHere go = Terrain.GoHere.GetSingleton(s, to).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Terrain.GoHere;
                        if (go == null) { sFpwWhat = "no walk"; return; }
                        go.SetDestination(to, false);
                        SetClickHit(go, to);
                        s.InteractionQueue.CancelAllInteractions();
                        if (!s.InteractionQueue.Add(go)) { sFpwWhat = "the walk was refused"; return; }
                        for (int n = 0; n < 200 && s.InteractionQueue.GetHeadInteraction() != go; n++) Simulator.Sleep(5u);
                        if (s.InteractionQueue.GetHeadInteraction() != go || !(horse.Posture is HorseBeingLedPosture)) { sFpwWhat = "the Sim does not lead the horse"; return; }
                        ((FpwSimFn)FpwFn(typeof(FpwSimFn), horse.Motives.GetMotive(CommodityKind.Hunger), typeof(Motive), "PushBreakLeading"))(horse);
                        sFpwBug = horse.InteractionQueue.HasInteractionOfType(typeof(Sim.BreakLeading));
                        sFpwWhat = "led by order of the player, the hungry horse tears loose " + sFpwBug;
                    });
                    break;
                }
                case "puppybowlsound":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[97016];
                    PetBowl bowl = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(PetBowl).FullName, null) as PetBowl;  // the class is enough: only its food is asked for
                    if (bowl == null) throw new McpException("puppybowlsound_force: no bowl");
                    sFpwMade.Add(bowl);
                    InteractionInstance i = FpwMake(typeof(PetBowl.EatFood), bowl, sFpwPet);
                    ((FpwEventFn)FpwFn(typeof(FpwEventFn), i, typeof(PetBowl.EatFood), "AnimationToScriptEventDelegate"))(null, new FpwEvent());
                    sFpwBug = c[97016] == was;  // a sound cannot be read back
                    sFpwWhat = "the second bite of a puppy plays the sound of the other food " + sFpwBug;
                    sFpwDone = true;
                    break;
                }
                case "grazefull":
                {
                    sFpwReady = false;
                    if (sFpwMoodlet)
                    {
                        Sim mine = FpwStillThere();
                        FpwTask(delegate { FpwMoodletRun(mine); });
                        break;
                    }
                    // The end of EA's action (AnimateWithRider "Exit") is called directly on an order to graze that is not in the queue.
                    // The meal is simulated: after 5 minutes the test fills the horse up.
                    Sim h = FpwStillThere();
                    h.Autonomy.IncrementAutonomyDisabled();  // the horse lives only for this test
                    h.InteractionQueue.CancelAllInteractions();
                    float start = FpwHunger(h, 65f);  // only the test changes it
                    if (Math.Abs(start - 65f) > 1f) throw new McpException("grazefull_force: setup: hunger could not be set to 65, it is " + start.ToString("0"));
                    Sim.HorseGraze i = Sim.HorseGraze.Singleton.CreateInstance(Terrain.Singleton, h, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Sim.HorseGraze;
                    FpwEndFn end = (FpwEndFn)FpwFn(typeof(FpwEndFn), i, typeof(MountedInteraction), "AnimateWithRider");
                    FpwTask(delegate
                    {
                        for (int n = 0; n < 100 && h.InteractionQueue.Count > 0; n++) Simulator.Sleep(10u);
                        if (h.InteractionQueue.Count > 0) { sFpwWhat = "setup: the horse is busy with something else"; return; }
                        h.ClearExitReasons();
                        DateAndTime from = SimClock.CurrentTime();
                        FpwFillLater(h, from, delegate { return sFpwDone; });
                        try { end("Exit", false); }
                        catch (NullReferenceException) { }  // EA's own line behind the hook: there is no animation to end
                        string wrong = FpwFillWrong(h);
                        if (wrong != null) { sFpwWhat = wrong; return; }
                        float full = h.Motives.GetValue(CommodityKind.Hunger);
                        sFpwBug = full < 95f;
                        sFpwReady = true;
                        sFpwWhat = "an order to graze ended before the horse was full " + sFpwBug + ", hunger " + full.ToString("0") + " after " + SimClock.ElapsedTime(TimeUnit.Minutes, from).ToString("0") + " more minutes";
                    });
                    break;
                }
                case "dogfindpickup":
                {
                    Sim s = sFpwSims[0];
                    InteractionInstance i = Sim.ReactToDogPresentedObject.Singleton.CreateInstance(sFpwFind, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    s.InteractionQueue.CancelAllInteractions();
                    if (!s.InteractionQueue.Add(i)) throw new McpException("dogfindpickup_force: the reaction was refused");
                    FpwTask(delegate
                    {
                        GameObject find = sFpwFind;
                        FpwWaitEnd(s, i, 2000);
                        bool ordered = false;
                        for (int n = 0; n < 1500 && !s.HasBeenDestroyed && s.InteractionQueue.HasInteractionOfType(typeof(PutInInventory)); n++) { ordered = true; Simulator.Sleep(10u); }
                        // EA empties the pockets of a Sim nobody plays: what he puts in is destroyed. So the ground is asked, not his inventory.
                        bool lies = find != null && !find.HasBeenDestroyed && find.InWorld && !find.InInventory;
                        sFpwBug = lies;
                        sFpwWhat = "after his joy the Sim leaves the find of the dog on the ground " + sFpwBug + ", EA's 'Put in Inventory' followed " + ordered;
                    });
                    break;
                }
                case "feedpetaway":
                {
                    Type d = typeof(PetBowl.FeedPet).GetNestedType("FeedOwnerDefinition", kFpwAll);
                    FpwFeedFn test = (FpwFeedFn)FpwFn(typeof(FpwFeedFn), Activator.CreateInstance(d, true), d, "Test");
                    GreyedOutTooltipCallback tip = null;
                    bool away = test(sFpwSims[0], sFpwFind as PetBowl, false, ref tip);
                    sFpwBug = away;
                    sFpwWhat = "a dog in another part of town can be called to its bowl " + away;
                    sFpwDone = true;
                    break;
                }
            }
        }

        static string FpwRead(int part, out bool bug)
        {
            bug = sFpwBug;
            return sFpwWhat;
        }

        static void FpwUndo()
        {
            FpwPlayer(null);
            if (sFpwSims[0] != null && !sFpwSims[0].HasBeenDestroyed)
            {
                Sim s = sFpwSims[0];
                s.InteractionQueue.CancelAllInteractions();
                if (sFpwTrait != null) sFpwTrait();
                if (s.Posture is LeadingHorsePosture && sFpwPet != null) LeadingHorsePosture.ReleaseHorseFromLeadingPosture(s, sFpwPet, false);
            }
            if (sFpwPet != null && !sFpwPet.HasBeenDestroyed)
            {
                SimDescription d = sFpwPet.SimDescription;
                sFpwPet.InteractionQueue.CancelAllInteractions();
                sFpwPet.Destroy();
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose();
            }
            if (sFpwFind != null && !sFpwFind.HasBeenDestroyed && sFpwFind.InInventory && sFpwSims[0] != null) sFpwSims[0].Inventory.RemoveByForce(sFpwFind);
            foreach (GameObject o in sFpwMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFpwMade.Clear();
            sFpwSims[0] = null; sFpwSims[1] = null; sFpwPet = null; sFpwDoor = null; sFpwFront = null; sFpwFind = null; sFpwWhat = null; sFpwBug = false; sFpwTrait = null; sFpwDone = false;
            sFpwMoodlet = sFpwReady = false;
            sFpwSet = false; sFpwBase = null;
        }
    }
}
