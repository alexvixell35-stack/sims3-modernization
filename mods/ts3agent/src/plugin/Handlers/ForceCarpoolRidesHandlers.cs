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
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/9301 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Cars, bus and driver are made for the test and removed in undo; the job is given up again.
    public static partial class Handlers
    {
        static void RegisterForceCarpoolRides()
        {
            Dispatcher.Register("ridehomeveh_force", delegate (Args a) { return FcpRun(a, 0); });
            Dispatcher.Register("teenjobcarpool_force", delegate (Args a) { return FcpRun(a, 1); });
            Dispatcher.Register("schoolbusskip_force", delegate (Args a) { return FcpRun(a, 2); });
        }

        static readonly string[] kFcpSwitch = { "ridehomeveh", "teenjobcarpool", "schoolbusskip" };
        static readonly int[] kFcpWould = { 80030, 80033, 80036 };
        const BindingFlags kFcpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcpBase;
        static bool sFcpSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcpPick(params Sim[] not)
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
        static T FcpObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcpMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcpMade = new List<GameObject>();
        delegate void FcpVoidFn();
        static object FcpGet(object o, Type t, string f) { return t.GetField(f, kFcpAll).GetValue(o); }
        static void FcpSet(object o, Type t, string f, object v) { t.GetField(f, kFcpAll).SetValue(o, v); }
        static Delegate FcpFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcpAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcpMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcpAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // Runs a piece of code as an order of this Sim, in his own task.
        sealed class FcpJob : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, FcpJob>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "test"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public static FcpVoidFn Todo;
            protected override bool Run() { FcpVoidFn f = Todo; Todo = null; if (f != null) f(); return true; }
        }
        static void FcpAs(Sim s, FcpVoidFn f)
        {
            FcpJob.Todo = f;
            InteractionInstance i = FcpJob.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false);
            i.MustRun = true;
            if (!s.InteractionQueue.AddNext(i)) throw new McpException("the Sim takes no order");
        }

        // A car of this model that belongs to the lot; undo removes it.
        static CarOwnable FcpCar(string model, Lot owner)
        {
            CarOwnable c = GlobalFunctions.CreateObjectOutOfWorld(model) as CarOwnable;
            if (c == null) throw new McpException("no car " + model);
            sFcpMade.Add(c);
            c.SetOwnerLot(owner);
            c.LotHome = owner;
            return c;
        }

        // A place on the road in front of the lot, and the way it runs.
        static Vector3 FcpRoad(Lot lot, out Vector3 dir)
        {
            Vector3 at = Vector3.Empty;
            Quaternion q = Quaternion.Identity;
            if (!World.FindPlaceOnRoad(null, lot.EntryPoint(), 0u, ref at, ref q)) throw new McpException("no road at the lot");
            dir = q.ToMatrix().at.V3;
            return at;
        }

        static T FcpBlank<T>() where T : class { return System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T)) as T; }  // stands for one that was never set up

        static void FcpClear()
        {
            foreach (GameObject g in sFcpMade)
                if (g != null && !g.HasBeenDestroyed)
                {
                    Vehicle v = g as Vehicle;
                    if (v != null) foreach (Sim o in v.Occupants) if (o != null) v.GetOut(o, true);
                    if (g.HasBeenDestroyed) continue;
                    if (g.Parent != null) g.UnParent();
                    if (g.InInventory && g.ItemComp != null && g.ItemComp.InventoryParent != null) g.ItemComp.InventoryParent.RemoveByForce(g);
                    g.Destroy();
                }
            sFcpMade.Clear();
        }
        delegate List<Sim> FcpListFn(Lot start, Lot dest, bool here, CASAgeGenderFlags age);
        delegate bool FcpSkipFn(Sim sim, Lot start, Lot dest);
        static Sim sFcpSim;
        static CarOwnable sFcpCar;
        static Vector3 sFcpHome;
        static bool sFcpHired, sFcpBug;
        static string sFcpWhat;

        static object FcpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcpUndo(); sFcpSet = true; FcpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcpSet; FcpUndo(); return r; }
            if (!sFcpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 80038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcpBase = (int[])c.Clone(); FcpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcpWould[part];
            int would = c[ws] - sFcpBase[ws], fixd = c[ws + 1] - sFcpBase[ws + 1], err = c[ws + 2] - sFcpBase[ws + 2];
            bool bug;
            string detail = FcpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcpSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcpSwitch[part];
            switch (sw)
            {
                case "ridehomeveh":
                {
                    if (Sim.ActiveActor == null || Sim.ActiveActor.Household == null) throw new McpException("ridehomeveh_force: no played family");
                    foreach (Sim s in Sim.ActiveActor.Household.Sims)
                        if (sFcpSim == null && s.InWorld && s.IsHuman && s.School == null && s.LotCurrent != null && s.Posture == s.Standing && s.GetReservedVehicle() == null && s.Inventory.FindAll<IOwnableVehicle>(false).Count == 0) sFcpSim = s;
                    if (sFcpSim == null) throw new McpException("ridehomeveh_force: nobody without a vehicle stands around in the played family");
                    Lot other = null;
                    foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l != sFcpSim.LotHome) { other = l; break; }
                    sFcpCar = FcpCar("CarSedan", other);
                    if (!sFcpSim.Inventory.TryToAdd((CarOwnable)sFcpCar)) throw new McpException("ridehomeveh_force: the car does not go into the inventory");
                    sFcpCar.SetOwnerLot(other);  // it is not his: he may not drive it
                    break;
                }
                case "teenjobcarpool":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (sFcpSim == null && s != null && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.Teen && s.School != null && s.Occupation == null && s.Parent == null && !s.IsSleeping && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Posture == s.Standing) sFcpSim = s;
                    if (sFcpSim == null) throw new McpException("teenjobcarpool_force: no resident teen with a school and no job stands around");
                    sFcpSim.InteractionQueue.CancelAllInteractions();
                    if (!sFcpSim.AcquireOccupation(new AcquireOccupationParameters(OccupationNames.PTGroceryStoreClerk, false, true)) || sFcpSim.Occupation == null) throw new McpException("teenjobcarpool_force: the teen gets no part-time job");
                    sFcpHired = true;
                    break;
                }
                case "schoolbusskip":
                {
                    sFcpSim = FcpPick();
                    if (sFcpSim.Occupation != null) foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.InWorld && s.IsHuman && !s.IsSelectable && s.Occupation == null && s.SimDescription.TeenOrAbove && s.LotCurrent != null && !s.LotCurrent.IsWorldLot) { sFcpSim = s; break; }
                    if (sFcpSim.Occupation != null) throw new McpException("schoolbusskip_force: everybody has a job");
                    break;
                }
            }
        }

        static void FcpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcpSwitch[part];
            switch (sw)
            {
                case "ridehomeveh":
                {
                    Lot at = sFcpSim.LotCurrent;
                    List<Sim> list = ((FcpListFn)FcpFn(typeof(FcpListFn), FcpBlank<SchoolHigh>(), typeof(School), "PickUpYoungsters"))(at, sFcpSim.LotHome, true, sFcpSim.SimDescription.Age);
                    sFcpBug = !list.Contains(sFcpSim);
                    sFcpWhat = "a Sim with a car he cannot drive is left off the ride home " + sFcpBug;
                    break;
                }
                case "teenjobcarpool":
                {
                    sFcpHome = sFcpSim.Position;
                    Car car = GlobalFunctions.CreateObjectOutOfWorld("CarSedan", "Sims3.Gameplay.Objects.Vehicles.CarpoolSedan", null) as Car;
                    if (car == null) throw new McpException("teenjobcarpool_force: no carpool car");
                    sFcpMade.Add(car);
                    Vector3 dir, at = FcpRoad(sFcpSim.LotCurrent, out dir);
                    car.PlaceAt(at, dir, null);
                    sFcpSim.SetPosition(at + new Vector3(2f, 0f, 2f));
                    InteractionInstance i = ((InteractionDefinition)new CarpoolManager.GetInCarpool.Definition(new List<Sim>(new Sim[] { sFcpSim }), "Gameplay/Objects/Vehicles/CarpoolManager:GoToWork", true)).CreateInstance(car, sFcpSim, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                    i.MustRun = true;
                    if (!sFcpSim.InteractionQueue.AddNext(i)) throw new McpException("teenjobcarpool_force: the teen does not take the ride");
                    break;
                }
                case "schoolbusskip":
                {
                    CarBusSchool bus = GlobalFunctions.CreateObjectOutOfWorld("CarBusSchool") as CarBusSchool;
                    if (bus == null) throw new McpException("schoolbusskip_force: no school bus");
                    sFcpMade.Add(bus);
                    Lot lot = sFcpSim.LotCurrent;
                    Vector3 dir, at = FcpRoad(lot, out dir);
                    Sim driver = bus.CreateDriver();
                    bus.PlaceAt(at, dir, null);
                    bus.PutInDriver(driver);
                    Type ride = typeof(CarpoolManager.CarpoolData).GetNestedType("DoCarpoolPickupAndDropoff", kFcpAll);
                    FcpSkipFn ask = (FcpSkipFn)FcpFn(typeof(FcpSkipFn), System.Runtime.Serialization.FormatterServices.GetUninitializedObject(ride), ride, "CheckIfSimShouldSkipCarpool");
                    Sim pupil = sFcpSim;
                    sFcpWhat = "the driver has not asked yet";
                    FcpAs(driver, delegate
                    {
                        // no yield in here: the made-up school and the missing street parking are gone before anybody else looks
                        CareerManager cm = pupil.SimDescription.CareerManager;
                        School had = cm.School;
                        StreetParking curb = lot.StreetParking;
                        try
                        {
                            if (had == null) cm.School = FcpBlank<SchoolHigh>();
                            lot.StreetParking = null;
                            bool skip = ask(pupil, lot, lot);
                            sFcpBug = skip && pupil.Occupation == null;  // EA's next line reads Occupation
                            sFcpWhat = "a student without a job is to skip the school bus and find his own way to work " + skip;
                        }
                        finally { cm.School = had; lot.StreetParking = curb; }
                    });
                    break;
                }
            }
        }

        static string FcpRead(int part, out bool bug)
        {
            if (kFcpSwitch[part] == "teenjobcarpool")
            {
                OutfitCategories c = sFcpSim.CurrentOutfitCategory;
                sFcpBug = c != OutfitCategories.Career;
                sFcpWhat = "the teen rides to the job in the outfit " + c;
            }
            bug = sFcpBug;
            return sFcpWhat;
        }

        static void FcpUndo()
        {
            FcpClear();
            if (sFcpSim != null && !sFcpSim.HasBeenDestroyed)
            {
                if (sFcpHired && sFcpSim.Occupation != null) { sFcpSim.InteractionQueue.CancelAllInteractions(); sFcpSim.Occupation.LeaveJob(Career.LeaveJobReason.kDebug); }
                if (sFcpHome != Vector3.Zero) sFcpSim.SetPosition(sFcpHome);
            }
            sFcpSim = null; sFcpCar = null; sFcpHome = Vector3.Zero; sFcpHired = false; sFcpWhat = null; sFcpBug = false;
            sFcpSet = false; sFcpBase = null;
        }
    }
}
