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
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/9302 (one agent step per switch; ops setup|trigger|over|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Cars are made for the test and removed in undo.
    public static partial class Handlers
    {
        static void RegisterForceCarFixes()
        {
            Dispatcher.Register("caridlesound_force", delegate (Args a) { return FcxRun(a, 0); });
            Dispatcher.Register("carprefinventory_force", delegate (Args a) { return FcxRun(a, 1); });
            Dispatcher.Register("carvisitwith_force", delegate (Args a) { return FcxRun(a, 2); });
            Dispatcher.Register("carschoolnull_force", delegate (Args a) { return FcxRun(a, 3); });
            Dispatcher.Register("oppworkplacenull_force", delegate (Args a) { return FcxRun(a, 4); });
            Dispatcher.Register("ecocarpool_force", delegate (Args a) { return FcxRun(a, 5); });
            Dispatcher.Register("svcleavenow_force", delegate (Args a) { return FcxRun(a, 6); });
            Dispatcher.Register("svcarrivesmooth_force", delegate (Args a) { return FcxRun(a, 7); });
            Dispatcher.Register("npcteencab_force", delegate (Args a) { return FcxRun(a, 8); });
            Dispatcher.Register("labortrip_force", delegate (Args a) { return FcxRun(a, 9); });
        }

        static readonly string[] kFcxSwitch = { "caridlesound", "carprefinventory", "carvisitwith", "carschoolnull", "oppworkplacenull", "ecocarpool", "svcleavenow", "svcarrivesmooth", "npcteencab", "labortrip" };
        static readonly int[] kFcxWould = { 80060, 80063, 80066, 80069, 80072, 80075, 80081, 80084, 80087, 80090 };
        const BindingFlags kFcxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcxBase;
        static bool sFcxSet;
        static string sFcxFound = "";
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcxPick(params Sim[] not)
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
        static T FcxObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcxMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcxMade = new List<GameObject>();
        delegate void FcxVoidFn();
        static object FcxGet(object o, Type t, string f) { return t.GetField(f, kFcxAll).GetValue(o); }
        static void FcxSet(object o, Type t, string f, object v) { t.GetField(f, kFcxAll).SetValue(o, v); }
        static Delegate FcxFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcxAll | BindingFlags.DeclaredOnly)); }  // the class's own one, its base may have others of the name; bind-ok: EA's concrete methods
        static InteractionInstance FcxMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcxAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // Runs a piece of code as an order of this Sim, in his own task.
        sealed class FcxJob : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, FcxJob>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "test"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public static FcxVoidFn Todo;
            protected override bool Run() { FcxVoidFn f = Todo; Todo = null; if (f != null) f(); return true; }
        }
        static void FcxAs(Sim s, FcxVoidFn f)
        {
            FcxJob.Todo = f;
            InteractionInstance i = FcxJob.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false);
            i.MustRun = true;
            if (!s.InteractionQueue.AddNext(i)) throw new McpException("the Sim takes no order");
        }

        // A car of this model that belongs to the lot; undo removes it.
        static CarOwnable FcxCar(string model, Lot owner)
        {
            CarOwnable c = GlobalFunctions.CreateObjectOutOfWorld(model) as CarOwnable;
            if (c == null) throw new McpException("no car " + model);
            sFcxMade.Add(c);
            c.SetOwnerLot(owner);
            c.LotHome = owner;
            return c;
        }

        // A place on the road in front of the lot, and the way it runs.
        static Vector3 FcxRoad(Lot lot, out Vector3 dir)
        {
            Vector3 at = Vector3.Empty;
            Quaternion q = Quaternion.Identity;
            if (!World.FindPlaceOnRoad(null, lot.EntryPoint(), 0u, ref at, ref q)) throw new McpException("no road at the lot");
            dir = q.ToMatrix().at.V3;
            return at;
        }

        static T FcxBlank<T>() where T : class { return System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T)) as T; }  // stands for one that was never set up

        static void FcxClear()
        {
            foreach (GameObject g in sFcxMade)
                if (g != null && !g.HasBeenDestroyed)
                {
                    Vehicle v = g as Vehicle;
                    if (v != null) foreach (Sim o in v.Occupants) if (o != null) v.GetOut(o, true);
                    if (g.HasBeenDestroyed) continue;
                    if (g.Parent != null) g.UnParent();
                    if (g.InInventory && g.ItemComp != null && g.ItemComp.InventoryParent != null) g.ItemComp.InventoryParent.RemoveByForce(g);
                    g.Destroy();
                }
            sFcxMade.Clear();
        }
        delegate void FcxMenuFn(InteractionObjectPair iop, Sim actor, IOwnableVehicle target, List<InteractionObjectPair> results);
        delegate GameObject FcxOppFn(Opportunity toAdd, Sim actor, OpportunityTargetTypes type, string data, ref object custom);
        delegate bool FcxTimeFn(CarNpc car, Vector3 from, Matrix44 to, float minutes);
        delegate Vehicle FcxCabFn();
        static readonly Sim[] sFcxSims = new Sim[2];
        static readonly Vector3[] sFcxHome = new Vector3[2];
        static CarOwnable sFcxCar;
        static bool sFcxTrait, sFcxBug, sFcxBusy;
        static TraitNames sFcxTook;  // taken for the test, given back by undo
        static string sFcxWhat;

        static object FcxRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcxSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcxUndo(); sFcxSet = true; FcxSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcxSet; FcxUndo(); return r; }
            if (!sFcxSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 80092) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcxBase = (int[])c.Clone(); FcxTrigger(part, r); return r; }
            if (op != "read" && op != "over") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            if (sFcxBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (op == "over") { r["over"] = !sFcxBusy; return r; }
            int ws = kFcxWould[part];
            int would = c[ws] - sFcxBase[ws], fixd = c[ws + 1] - sFcxBase[ws + 1], err = c[ws + 2] - sFcxBase[ws + 2];
            bool bug;
            string detail = FcxRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // The case of carvisitwith, made in the same step as EA's question: a driver and a second Sim of the family on one lot, a friend at home
        // elsewhere (GetValidResidentialLots wants both) and a car in the driver's pocket. Every other condition of EA's Test must hold, else no verdict.
        static string FcxVisitPair()
        {
            Household h = Sim.ActiveActor.Household;
            Sim a = null, b = null;
            foreach (Sim s in h.Sims)
                if (a == null && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent != null && !s.IsInGroupingSituation()) a = s;
            if (a == null) throw new McpException("carvisitwith_force: no adult of the played family is in the world");
            foreach (Sim s in h.Sims) if (s != a && s.InWorld && (b == null || s.LotCurrent == a.LotCurrent)) b = s;
            if (b == null) throw new McpException("carvisitwith_force: the played family has no second Sim in the world");
            sFcxSims[0] = a;
            if (b.LotCurrent != a.LotCurrent)
            {
                sFcxSims[1] = b; sFcxHome[1] = b.Position;
                b.SetPosition(a.Position);
            }
            int friends = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (friends < 3 && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.LotHome != null && s.LotHome.IsResidentialLot && s.LotCurrent == s.LotHome && s.LotHome != a.LotCurrent && s.LotHome != a.LotHome && s.Household != null && s.Household == s.LotHome.Household && s.SimDescription.TeenOrAbove)
                {
                    Relationship.Get(a, s, true).LTR.ForceChangeState(Sims3.UI.Controller.LongTermRelationshipTypes.Friend);
                    if (Relationship.Get(a, s, true).AreFriends()) friends++;
                }
            if (friends == 0) throw new McpException("carvisitwith_force: no resident at home became a friend");
            sFcxCar = FcxCar("CarSedan", a.LotHome);
            if (!a.Inventory.TryToAdd(sFcxCar)) throw new McpException("carvisitwith_force: the car does not go into the inventory");
            GreyedOutTooltipCallback tip = null;
            bool drives = a.CanUseVehicleRightNow(sFcxCar, ref tip), together = b.LotCurrent == a.LotCurrent, apart = sFcxCar.LotCurrent != a.LotCurrent;
            string made = "friends at home " + friends + ", may use the car " + drives + ", both on one lot " + together + ", the car on no lot of theirs " + apart;
            if (!drives || !together || !apart) throw new McpException("carvisitwith_force setup: " + made);
            return made;
        }

        static void FcxSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcxSwitch[part];
            switch (sw)
            {
                case "caridlesound":
                {
                    sFcxCar = FcxCar("CarSedan", Sim.ActiveActor.LotHome);
                    break;
                }
                case "carvisitwith":
                    break;  // the trigger makes the case itself: Sims walk off and hosts go to work between two steps
                case "carschoolnull":
                {
                    sFcxSims[0] = FcxPick();
                    sFcxCar = FcxCar("CarSedan", sFcxSims[0].LotHome);
                    if (!sFcxSims[0].Inventory.TryToAdd(sFcxCar)) throw new McpException("carschoolnull_force: the car does not go into the inventory");
                    break;
                }
                case "oppworkplacenull":
                {
                    // an NPC has no opportunity manager, and for a teen EA asks for the school in place of the job
                    if (Household.ActiveHousehold != null) foreach (Sim s in Household.ActiveHousehold.Sims) if (sFcxSims[0] == null && s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.OpportunityManager != null) sFcxSims[0] = s;
                    if (sFcxSims[0] == null || sFcxSims[0].OpportunityManager == null) throw new McpException("oppworkplacenull_force: no opportunity manager");
                    break;
                }
                case "ecocarpool":
                {
                    sFcxSims[0] = FcxPick(); sFcxSims[1] = FcxPick(sFcxSims);
                    sFcxCar = FcxCar("CarSedan", sFcxSims[0].LotHome);
                    sFcxTrait = !sFcxSims[0].HasTrait(TraitNames.EnvironmentallyConscious);
                    TraitManager tm = sFcxSims[0].TraitManager;
                    if (sFcxTrait && !tm.AddElement(TraitNames.EnvironmentallyConscious))
                    {
                        // no room for it, or a trait that excludes it: that one, else any of his own traits, makes way until undo
                        Trait way;
                        if (!tm.IsConflictingTrait(TraitNames.EnvironmentallyConscious, out way)) foreach (Trait t in tm.List) if (way == null && !t.IsReward && t.CasGroup != Sims3.UI.CAS.TraitGroup.None) way = t;
                        if (way != null) { sFcxTook = way.Guid; tm.RemoveElement(way.Guid); tm.AddElement(TraitNames.EnvironmentallyConscious); }
                    }
                    if (!sFcxSims[0].HasTrait(TraitNames.EnvironmentallyConscious)) throw new McpException("ecocarpool_force: the trait was not given");
                    break;
                }
                case "svcleavenow":
                {
                    sFcxSims[0] = FcxPick();
                    break;
                }
                case "svcarrivesmooth":
                {
                    Vector3 dir, at = FcxRoad(Sim.ActiveActor.LotHome, out dir);
                    FcxEye(at, dir);
                    break;
                }
                case "npcteencab":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (sFcxSims[0] == null && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.Teen && !s.SimDescription.CanDrive && !World.IsObjectOnScreen(s.ObjectId)) sFcxSims[0] = s;
                    if (sFcxSims[0] == null) throw new McpException("npcteencab_force: no resident teen without a licence out of view (Generations is needed)");
                    break;
                }
                case "labortrip":
                {
                    sFcxSims[0] = FcxPick();
                    sFcxCar = FcxCar("CarSedan", sFcxSims[0].LotHome);
                    break;
                }
            }
        }

        static void FcxTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcxSwitch[part];
            switch (sw)
            {
                case "caridlesound":
                {
                    Vector3 dir, at = FcxRoad(Sim.ActiveActor.LotHome, out dir);
                    sFcxCar.SetPosition(at); sFcxCar.AddToWorld();
                    FieldInfo h = typeof(Vehicle).GetField("mIdleAudioHandle", kFcxAll);
                    sFcxCar.IdleAudio(true);
                    uint first = (uint)h.GetValue(sFcxCar);
                    sFcxCar.IdleAudio(false);
                    uint stopped = (uint)h.GetValue(sFcxCar);
                    sFcxCar.IdleAudio(true);
                    uint again = (uint)h.GetValue(sFcxCar);
                    sFcxCar.IdleAudio(false);
                    if (first == 0u) throw new McpException("caridlesound_force: the first start gives no sound handle");
                    sFcxBug = stopped != 0u;
                    sFcxWhat = "the second trip has no engine sound " + sFcxBug + " (handles " + first + ", " + stopped + ", " + again + ")";
                    break;
                }
                case "carprefinventory":
                {
                    sFcxCar = FcxCar("CarSedan", Sim.ActiveActor.LotHome);
                    bool there = false;
                    foreach (InteractionObjectPair i in sFcxCar.ItemComp.InteractionsInventory) if (i.InteractionDefinition == CarOwnable.SetOwner.Singleton) there = true;
                    sFcxBug = !there;
                    sFcxWhat = "Set as preferred is missing for a car in the inventory " + sFcxBug;
                    break;
                }
                case "carvisitwith":
                {
                    string made = FcxVisitPair();
                    InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(CarOwnable.VisitLotWith.Singleton, sFcxCar), sFcxSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    GreyedOutTooltipCallback tip = null;
                    sFcxBug = CarOwnable.VisitLotWith.Singleton.Test(ref q, ref tip) != InteractionTestResult.Pass;
                    sFcxWhat = "Visit Lot With is not offered for a car in the inventory " + sFcxBug + " (" + made + ")";
                    break;
                }
                case "carschoolnull":
                {
                    CareerManager cm = sFcxSims[0].SimDescription.CareerManager;
                    School had = cm.School;
                    Type t = typeof(CarOwnable).GetNestedType("GoToWorkOrSchoolProxy", kFcxAll);
                    InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcxAll | BindingFlags.DeclaredOnly).GetValue(null);
                    FcxMenuFn menu = (FcxMenuFn)FcxFn(typeof(FcxMenuFn), d, d.GetType(), "AddInteractions");
                    List<InteractionObjectPair> rows = new List<InteractionObjectPair>();
                    cm.School = FcxBlank<SchoolHigh>();  // a school without a place, no yield until it is gone again
                    try { menu(new InteractionObjectPair(d, sFcxCar), sFcxSims[0], sFcxCar, rows); }
                    catch (NullReferenceException) { sFcxBug = true; }
                    finally { cm.School = had; }
                    sFcxWhat = "the car menu of a student without a school building ends in an error " + sFcxBug;
                    break;
                }
                case "oppworkplacenull":
                {
                    CareerManager cm = sFcxSims[0].SimDescription.CareerManager;
                    FieldInfo mine = typeof(CareerManager).GetField("mJob", kFcxAll);
                    object had = mine.GetValue(cm), custom = null;
                    Opportunity any = null;
                    foreach (Opportunity o in ((System.Collections.IDictionary)FcxGet(null, typeof(GenericManager<OpportunityNames, Opportunity, Opportunity>), "sDictionary")).Values) if (o != null && o.SharedData != null) { any = o; break; }
                    if (any == null) throw new McpException("oppworkplacenull_force: no opportunity data");
                    FcxOppFn ask = (FcxOppFn)FcxFn(typeof(FcxOppFn), sFcxSims[0].OpportunityManager, typeof(OpportunityManager), "GetSetupObject");
                    mine.SetValue(cm, FcxBlank<SchoolHigh>());  // a job without a place, as every active career; no yield until it is gone again
                    try { ask(any, sFcxSims[0], OpportunityTargetTypes.RabbitHole, "Workplace", ref custom); }
                    catch (NullReferenceException) { sFcxBug = true; }
                    finally { mine.SetValue(cm, had); }
                    sFcxWhat = "an opportunity at the workplace of a Sim without one ends in an error " + sFcxBug;
                    break;
                }
                case "ecocarpool":
                {
                    Vector3 dir, at = FcxRoad(sFcxSims[0].LotCurrent, out dir);
                    for (int i = 0; i < 2; i++) sFcxHome[i] = sFcxSims[i].Position;
                    sFcxCar.PlaceAt(at, dir, sFcxSims[0]);
                    sFcxCar.PutInDriver(sFcxSims[0]);
                    sFcxCar.PutInPassenger(sFcxSims[1]);
                    sFcxBug = sFcxSims[0].BuffManager.HasElement(BuffNames.WastingNaturalResources);
                    sFcxWhat = "an eco-friendly driver with a passenger is told off for driving alone " + sFcxBug;
                    break;
                }
                case "svcleavenow":
                {
                    CarNpc car = CarNpcManager.Singleton.CreateNpcCar(CarNpcManager.NpcCars.Taxi);
                    sFcxMade.Add(car);
                    Sim s = sFcxSims[0];
                    Vector3 dir, at = FcxRoad(s.LotCurrent, out dir);
                    sFcxHome[0] = s.Position;
                    car.PlaceAt(at, dir, null);
                    s.SetPosition(at + new Vector3(2f, 0f, 2f));
                    sFcxWhat = "the driver was not looked at";
                    sFcxBug = true;
                    FcxAs(s, delegate { CarNpcManager.Singleton.DriveAwayInNpcCar(car, s, null); });
                    AlarmManager.Global.AddAlarm(2f, TimeUnit.Minutes, delegate
                    {
                        if (s.HasBeenDestroyed) return;
                        sFcxBug = !(s.Posture is SittingInVehicle);
                        sFcxWhat = "two sim-minutes after she is done the driver still stands beside the car " + sFcxBug;
                    }, "svcleavenow test", AlarmType.NeverPersisted, null);
                    break;
                }
                case "svcarrivesmooth": FcxLateCar(); break;
                case "npcteencab":
                {
                    Vehicle v = ((FcxCabFn)FcxFn(typeof(FcxCabFn), sFcxSims[0], typeof(Sim), "GetNpcVehicle"))();
                    if (v == null) throw new McpException("npcteencab_force: no vehicle");
                    sFcxMade.Add(v);
                    sFcxBug = v.Driver != null;
                    sFcxWhat = "a driver is made for the cab of an unseen teen " + sFcxBug;
                    break;
                }
                case "labortrip":
                {
                    Sim s = sFcxSims[0];
                    Vector3 dir, at = FcxRoad(s.LotCurrent, out dir);
                    sFcxHome[0] = s.Position;
                    sFcxCar.PlaceAt(at, dir, s);
                    sFcxCar.PutInDriver(s);
                    InteractionInstance i = FcxMake(typeof(Pregnancy).GetNestedType("HaveContraction", kFcxAll), s, s);
                    sFcxBug = s.InteractionQueue.Add(i);  // the line of Pregnancy.HourlyCallback
                    sFcxWhat = "the first contraction ends a car ride " + sFcxBug;
                    break;
                }
            }
        }

        // ---- svcarrivesmooth: a timed drive that is late in view ----------------------------------------------------------

        const int kFcxTries = 3;          // cars per arm, each a new one
        const float kFcxLimit = 10f;      // sim-minutes for the trip, what most of EA's callers give
        const float kFcxLateLook = 1.5f;  // the alarm came up to 0.93 sim-minutes after its time in the runs so far: this long the car must stay in view
        // The trip of the off arm; the on arm drives the same one with the same camera. EA's search for the start asks what is in view, so a second search can give another start.
        static Vector3 sFcxFrom, sFcxCurb, sFcxDir, sFcxAim;
        static Matrix44 sFcxTo;
        static float sFcxWay;
        static ulong sFcxWayHome;

        // The camera beside and above this place (75 m away, our number: the last 35 m of the way and the curb are in one picture). It stands still, so a
        // long frame can't leave it behind the car. Follow, tether, lock and map view each keep SetPositionAndTarget from having an effect.
        static void FcxEye(Vector3 at, Vector3 dir)
        {
            CameraController.DisableObjectFollow();
            CameraController.Untether();
            CameraController.Unlock();
            if (CameraController.IsMapViewModeEnabled()) CameraController.DisableMapViewMode();
            CameraController.SetPositionAndTarget(new Vector3(at.x - 50f * dir.z, at.y + 55f, at.z + 50f * dir.x), at);
        }

        static float FcxEyeOff(Vector3 at) { Vector3 d = CameraController.GetTarget() - at; d.y = 0f; return d.Length(); }

        static CarNpc FcxCab()
        {
            CarNpc car = CarNpcManager.Singleton.CreateNpcCar(CarNpcManager.NpcCars.Taxi);
            if (car == null) throw new McpException("svcarrivesmooth_force: no cab");
            sFcxMade.Add(car);
            return car;
        }

        static float FcxWayLength(CarNpc car, Vector3 from, Matrix44 to, out string left)
        {
            Route plan = car.CarRoutingComponent.CreateRoute();
            plan.PlanToMatrixFromPoint(ref from, ref to);
            left = "";
            if (!plan.PlanResult.Succeeded()) return 0f;
            left = plan.GetDistanceRemaining().ToString("0");
            return plan.GetRouteLength();  // not GetDistanceRemaining: that one takes off how far the car is along the way, and this car is not in the world yet
        }

        // EA's own search for the start gives one answer per curb. The home first, then other lots, until the road is 0.9 to 1.5 x
        // the straight line: on a longer one the car is not there in twice the time either, which is all the fix gives it.
        static bool FcxFindTrip(CarNpc car, float far)
        {
            sFcxWay = 0f;
            List<Lot> lots = new List<Lot>();
            lots.Add(Sim.ActiveActor.LotHome);
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && !l.IsHouseboatLot() && l != lots[0] && lots.Count < 40) lots.Add(l);
            int asked = 0, noCurb = 0, noStart = 0, noRoute = 0, noFit = 0;
            string first = "";
            foreach (Lot l in lots)
            {
                asked++;
                Vector3 c, d;
                try { c = FcxRoad(l, out d); } catch (McpException) { noCurb++; continue; }
                Vector3[] at;
                Quaternion[] turn;
                if (!World.FindPlaceOnRoadOffScreen(car.Proxy, c, FindPlaceOnRoadOption.Road, far, out at, out turn)) { noStart++; continue; }
                Matrix44 to = Quaternion.MakeFromForwardVector(d).ToMatrix();
                to.pos = c.P4;
                string left;
                float m = FcxWayLength(car, at[0], to, out left);
                if (m == 0f) { noRoute++; continue; }
                if (first == "") first = m.ToString("0") + " m by road, distance remaining " + left + " m";
                if (m < 0.9f * far || m > 1.5f * far) { noFit++; Simulator.Sleep(0u); continue; }
                sFcxFrom = at[0]; sFcxTo = to; sFcxCurb = c; sFcxDir = d; sFcxWay = m;
                sFcxAim = c - d * 15f;  // the car comes from there
                break;
            }
            sFcxFound = "lots asked " + asked + ": no curb " + noCurb + ", no start " + noStart + ", no route " + noRoute + ", road too short or too long " + noFit + "; first start: " + (first == "" ? "none" : first);
            return sFcxWay > 0f;
        }

        // One drive per try. A try counts only when the car was late and in view while its time was over: that is the fix's case.
        static void FcxLateCar()
        {
            CarNpc car = FcxCab();
            bool same = ModOn("svcarrivesmooth") == true && sFcxWay > 0f && sFcxWayHome == Sim.ActiveActor.LotHome.LotId;
            sFcxWhat = "setup: the search for a start has not ended"; sFcxBug = false;
            sFcxBusy = true;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try
                {
                    float far = kFcxLimit * car.CarSpeed;  // EA's distance for the start
                    if (!same)
                    {
                        if (!FcxFindTrip(car, far)) { sFcxWhat = "setup: no start for the car was found (" + sFcxFound + ")"; return; }
                        sFcxWayHome = Sim.ActiveActor.LotHome.LotId;
                    }
                    string tries = "";
                    for (int n = 1; n <= kFcxTries && sFcxSet; n++)
                    {
                        if (n > 1) { if (!car.HasBeenDestroyed) car.Destroy(); car = FcxCab(); }
                        string left, why;
                        float way = FcxWayLength(car, sFcxFrom, sFcxTo, out left);
                        if (Math.Abs(way - sFcxWay) > 5f) why = "the way is " + way.ToString("0") + " m now, not " + sFcxWay.ToString("0");
                        else
                        {
                            sFcxWhat = "setup: the car of try " + n + " has not arrived";
                            why = FcxWatch(car, n, same, far);
                            if (why == null) return;
                        }
                        tries += " [" + n + "] " + why + ";";
                    }
                    sFcxWhat = "setup: no late car in view in " + kFcxTries + " tries:" + tries + " same start as the off arm " + same;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sFcxWhat = "setup: the step failed: " + e.GetType().Name + " " + e.Message; }
                finally { sFcxBusy = false; }
            }));
        }

        // Watches the drive: a step the car can't have driven at the speed it had is a jump. Returns what was wrong with the set-up, null for a verdict.
        static string FcxWatch(CarNpc car, int n, bool same, float far)
        {
            Vector3 curb = sFcxCurb, aim = sFcxAim, start = sFcxFrom;
            Matrix44 to = sFcxTo;
            int ms = System.Environment.TickCount;
            do { FcxEye(aim, sFcxDir); Simulator.Sleep(0u); } while (FcxEyeOff(aim) > 5f && System.Environment.TickCount - ms < 3000);
            float off = FcxEyeOff(aim);
            sFcxBase = (int[])((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters")).Clone();  // a try that didn't count must not count here either
            FcxTimeFn drive = (FcxTimeFn)FcxFn(typeof(FcxTimeFn), CarNpcManager.Singleton, typeof(CarNpcManager), "DriveFromPointToMatrixWithinTime");
            float t = SimClock.ElapsedTime(TimeUnit.Minutes);
            bool done = false;
            string err = null;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { t = SimClock.ElapsedTime(TimeUnit.Minutes); drive(car, start, to, kFcxLimit); }
                catch (ResetException) { throw; }
                catch (Exception e) { err = "the drive failed: " + e.GetType().Name + " " + e.Message; }
                finally { done = true; }
            }));
            while (!done && !car.HasBeenDestroyed && !(car.InWorld && car.RoutingComponent.IsRouting)) Simulator.Sleep(0u);
            if (car.HasBeenDestroyed) return "the car is gone";
            Vector3 last = car.Position, dueAt = last;
            float was = SimClock.ElapsedTime(TimeUnit.Minutes), now = was, jump = 0f, left = 0f, top = 0f, dtWas = 0f;
            float[] v = new float[3];  // speed in the last three looks: one without a new position doesn't count as standing
            int looks = 0, seen = 0, due = 0, dueSeen = 0, moved = 0, slow = 0, i = 0;
            bool seenLast = false, seenDriving = false, go = true;
            ms = System.Environment.TickCount;
            while (go)
            {
                go = !done;  // one look more after the drive: EA sets the car down and ends the drive in the same moment
                if (go)
                {
                    if (FcxEyeOff(aim) > 5f) moved++;
                    FcxEye(aim, sFcxDir);
                    Simulator.Sleep(0u);
                }
                if (car.HasBeenDestroyed) return "the car is gone";
                slow = Math.Max(slow, System.Environment.TickCount - ms); ms = System.Environment.TickCount;
                now = SimClock.ElapsedTime(TimeUnit.Minutes);
                Vector3 p = car.Position;
                float step = (p - last).Length(), dt = now - was, d2 = Math.Max(dt, dtWas);
                // seenLast: the player saw it at the place it jumps from
                if (seenLast && step > 2f * Math.Max(v[0], Math.Max(v[1], v[2])) * d2 + car.CarAcceleration * d2 * d2 + 2f)
                {
                    if (step > jump) { jump = step; left = (last - curb).Length(); }
                }
                else if (dt > 0f)
                {
                    v[i++ % 3] = step / dt;
                    if (step / dt > top) top = step / dt;
                }
                last = p; was = now;
                if (dt > 0f) dtWas = dt;
                seenLast = car.InWorld && World.IsObjectOnScreen(car.ObjectId);
                if (done || !car.InWorld || !car.RoutingComponent.IsRouting) continue;
                looks++;
                if (seenLast) seen++;
                if (now - t < kFcxLimit) { seenDriving = seenLast; dueAt = p; }
                else if (now - t <= kFcxLimit + kFcxLateLook)
                {
                    if (due++ == 0) dueAt = p;
                    if (seenLast) dueSeen++;
                }
            }
            if (err != null) return err;
            string view = "in view " + dueSeen + " of " + due + " looks when its time was over (" + (dueAt - curb).Length().ToString("0.0") + " m from the curb), " + seen + " of " + looks + " in all, camera " + off.ToString("0.0") + " m off at the start, taken away " + moved + " times, longest look " + slow + " ms";
            string took = "ended after " + (now - t).ToString("0.00") + " of " + kFcxLimit + " sim-minutes";
            if (now - t < kFcxLimit) return "not late, " + took;
            if (due > 0 ? dueSeen < due : !seenDriving)
            {
                sFcxAim = dueAt;  // the next one looks at the place where this one was: half way to the curb left a car 129 m out just beside the picture
                return "not in view, " + view + ", " + took;
            }
            sFcxBug = jump > 0f;
            sFcxWhat = "a late car in view jumps to the curb " + sFcxBug + " (" + jump.ToString("0.0") + " m in one go from " + left.ToString("0.0") + " m away; try " + n + " of " + kFcxTries + ", " + view + ", " + took + ", driven at most " + top.ToString("0.0") + " m per sim-minute, " + (car.Position - curb).Length().ToString("0.0") + " m from the curb; the start at " + start.x.ToString("0") + ", " + start.z.ToString("0") + " is " + far.ToString("0") + " m away, " + sFcxWay.ToString("0") + " m by road, same start as the off arm " + same + "; " + sFcxFound + ")";
            return null;
        }

        static string FcxRead(int part, out bool bug)
        {
            if (sFcxWhat != null && sFcxWhat.StartsWith("setup: ")) throw new McpException(kFcxSwitch[part] + "_force " + sFcxWhat);  // no verdict without a case
            bug = sFcxBug;
            return sFcxWhat;
        }

        static void FcxUndo()
        {
            FcxClear();
            if (sFcxTrait && sFcxSims[0] != null) { sFcxSims[0].TraitManager.RemoveElement(TraitNames.EnvironmentallyConscious); if (sFcxTook != TraitNames.Unknown) sFcxSims[0].TraitManager.AddElement(sFcxTook); sFcxSims[0].BuffManager.RemoveElement(BuffNames.Carpooling); sFcxSims[0].BuffManager.RemoveElement(BuffNames.WastingNaturalResources); }
            for (int i = 0; i < 2; i++)
            {
                if (sFcxSims[i] != null && !sFcxSims[i].HasBeenDestroyed && sFcxHome[i] != Vector3.Zero) sFcxSims[i].SetPosition(sFcxHome[i]);
                sFcxSims[i] = null; sFcxHome[i] = Vector3.Zero;
            }
            sFcxCar = null; sFcxTrait = false; sFcxTook = TraitNames.Unknown; sFcxWhat = null; sFcxBug = false;
            sFcxSet = false; sFcxBase = null;
        }
    }
}
