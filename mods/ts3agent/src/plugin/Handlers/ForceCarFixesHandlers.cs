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
                {
                    foreach (Sim s in Sim.ActiveActor.Household.Sims)
                        foreach (Sim o in Sim.ActiveActor.Household.Sims)
                            if (sFcxSims[0] == null && s != o && s.InWorld && o.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == o.LotCurrent && !s.IsInGroupingSituation()) { sFcxSims[0] = s; sFcxSims[1] = o; }
                    if (sFcxSims[0] == null) throw new McpException("carvisitwith_force: no two Sims of the played family are together on a lot");
                    Sim host = null;  // somebody to visit: a resident who is at home, a friend for the test
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (host == null && s != null && s.IsHuman && !s.IsSelectable && s.LotHome != null && s.LotHome.IsResidentialLot && s.LotCurrent == s.LotHome && s.LotHome != sFcxSims[0].LotCurrent && s.Household == s.LotHome.Household && s.SimDescription.TeenOrAbove) host = s;
                    if (host == null) throw new McpException("carvisitwith_force: no resident is at home");
                    Relationship.Get(sFcxSims[0], host, true).LTR.ForceChangeState(Sims3.UI.Controller.LongTermRelationshipTypes.Friend);
                    sFcxCar = FcxCar("CarSedan", sFcxSims[0].LotHome);
                    if (!sFcxSims[0].Inventory.TryToAdd(sFcxCar)) throw new McpException("carvisitwith_force: the car does not go into the inventory");
                    break;
                }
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
                    Camera.FocusOnGivenPosition(at, 0f);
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
                    InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(CarOwnable.VisitLotWith.Singleton, sFcxCar), sFcxSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    GreyedOutTooltipCallback tip = null;
                    sFcxBug = CarOwnable.VisitLotWith.Singleton.Test(ref q, ref tip) != InteractionTestResult.Pass;
                    sFcxWhat = "Visit Lot With is not offered for a car in the inventory " + sFcxBug;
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
                case "svcarrivesmooth":
                {
                    Vector3 dir, curb = FcxRoad(Sim.ActiveActor.LotHome, out dir);
                    CarNpc car = CarNpcManager.Singleton.CreateNpcCar(CarNpcManager.NpcCars.Taxi);
                    sFcxMade.Add(car);
                    FcxTimeFn drive = (FcxTimeFn)FcxFn(typeof(FcxTimeFn), CarNpcManager.Singleton, typeof(CarNpcManager), "DriveFromPointToMatrixWithinTime");
                    const float limit = 10f;  // sim-minutes, what most of EA's callers give
                    float t = SimClock.ElapsedTime(TimeUnit.Minutes), far = limit * car.CarSpeed, way = 0f;  // EA's distance for the start
                    sFcxWhat = "setup: the search for a start has not ended"; sFcxBug = false;
                    sFcxBusy = true;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try
                        {
                            // EA's own search for the start gives one answer per curb. The home first, then other lots, until the road is 0.9 to 1.5 x
                            // the straight line: on a longer one the car is not there in twice the time either, which is all the fix gives it.
                            List<Lot> lots = new List<Lot>();
                            lots.Add(Sim.ActiveActor.LotHome);
                            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && !l.IsHouseboatLot() && l != lots[0] && lots.Count < 40) lots.Add(l);
                            int asked = 0, noCurb = 0, noStart = 0, noRoute = 0, noFit = 0;
                            string first = "";
                            Vector3 from = Vector3.Empty;
                            Matrix44 to = new Matrix44();
                            foreach (Lot l in lots)
                            {
                                asked++;
                                Vector3 c, d;
                                try { c = FcxRoad(l, out d); } catch (McpException) { noCurb++; continue; }
                                Vector3[] at;
                                Quaternion[] turn;
                                if (!World.FindPlaceOnRoadOffScreen(car.Proxy, c, FindPlaceOnRoadOption.Road, far, out at, out turn)) { noStart++; continue; }
                                to = Quaternion.MakeFromForwardVector(d).ToMatrix();
                                to.pos = c.P4;
                                Route plan = car.CarRoutingComponent.CreateRoute();
                                plan.PlanToMatrixFromPoint(ref at[0], ref to);
                                if (!plan.PlanResult.Succeeded()) { noRoute++; continue; }
                                float m = plan.GetRouteLength();  // not GetDistanceRemaining: that one takes off how far the car is along the way, and this car is not in the world yet
                                if (first == "") first = m.ToString("0") + " m by road, distance remaining " + plan.GetDistanceRemaining().ToString("0") + " m";
                                if (m < 0.9f * far || m > 1.5f * far) { noFit++; Simulator.Sleep(0u); continue; }
                                way = m; from = at[0]; curb = c;
                                break;
                            }
                            sFcxFound = "lots asked " + asked + ": no curb " + noCurb + ", no start " + noStart + ", no route " + noRoute + ", road too short or too long " + noFit + "; first start: " + (first == "" ? "none" : first);
                            if (way == 0f) { sFcxWhat = "setup: no start for the car was found (" + sFcxFound + ")"; return; }
                            sFcxWhat = "setup: the car has not arrived";
                            t = SimClock.ElapsedTime(TimeUnit.Minutes);
                            drive(car, from, to, limit);
                        }
                        catch (ResetException) { throw; }
                        catch (Exception e) { sFcxWhat = "setup: the drive failed: " + e.GetType().Name + " " + e.Message; }
                        finally { sFcxBusy = false; }
                    }));
                    // watches the way: the camera stays on the car, and a step it can't have driven at the speed it had is a jump
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        while (sFcxBusy && !car.HasBeenDestroyed && !(car.InWorld && car.RoutingComponent.IsRouting)) Simulator.Sleep(0u);
                        if (car.HasBeenDestroyed || way == 0f) return;
                        Vector3 last = car.Position;
                        float was = SimClock.ElapsedTime(TimeUnit.Minutes), now = was, jump = 0f, left = 0f, top = 0f, dtWas = 0f;
                        float[] v = new float[3];  // speed in the last three ticks: a tick without a new position doesn't count as standing
                        int ticks = 0, seen = 0;
                        try { CameraController.DisableObjectFollow(); CameraController.Untether(); } catch (Exception) { }  // else the view goes back to the selected Sim
                        bool seenLast = false, go = true;
                        while (go && !car.HasBeenDestroyed)
                        {
                            go = sFcxBusy;  // one look more after the drive: EA sets the car down and ends the drive in the same moment
                            if (go)
                            {
                                Vector3 c = car.Position;
                                CameraController.SetPositionAndTarget(new Vector3(c.x + 12f, c.y + 10f, c.z + 12f), c);
                                Simulator.Sleep(0u);
                                if (car.HasBeenDestroyed) return;
                            }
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
                                v[ticks % 3] = step / dt;
                                if (step / dt > top) top = step / dt;
                            }
                            last = p; was = now;
                            if (dt > 0f) dtWas = dt;
                            seenLast = car.InWorld && World.IsObjectOnScreen(car.ObjectId);
                            if (!car.InWorld || !car.RoutingComponent.IsRouting) continue;
                            ticks++;
                            if (seenLast) seen++;
                        }
                        sFcxBug = jump > 0f;
                        sFcxWhat = "a late car in view jumps to the curb " + sFcxBug + " (" + jump.ToString("0.0") + " m in one go from " + left.ToString("0.0") + " m away, driven at most " + top.ToString("0.0") + " m per sim-minute, in view " + seen + " of " + ticks + " ticks, ended after " + (now - t).ToString("0.00") + " of " + limit + " sim-minutes, " + (car.Position - curb).Length().ToString("0.0") + " m from the curb; the start is " + far.ToString("0") + " m away, " + way.ToString("0") + " m by road; " + sFcxFound + ")";
                    }));
                    break;
                }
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
