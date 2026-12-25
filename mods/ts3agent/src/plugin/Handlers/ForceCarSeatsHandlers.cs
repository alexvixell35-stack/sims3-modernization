using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Agent
{
    // Forced repros for docs/9300 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The cars are made for the test and removed in undo.
    public static partial class Handlers
    {
        static void RegisterForceCarSeats()
        {
            Dispatcher.Register("groupcarseats_force", delegate (Args a) { return FcsRun(a, 0); });
            Dispatcher.Register("vehrespecttrip_force", delegate (Args a) { return FcsRun(a, 1); });
        }

        static readonly string[] kFcsSwitch = { "groupcarseats", "vehrespecttrip" };
        static readonly int[] kFcsWould = { 80000, 80006 };
        const BindingFlags kFcsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcsBase;
        static bool sFcsSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcsPick(params Sim[] not)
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
        static T FcsObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcsMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcsMade = new List<GameObject>();
        delegate void FcsVoidFn();
        static object FcsGet(object o, Type t, string f) { return t.GetField(f, kFcsAll).GetValue(o); }
        static void FcsSet(object o, Type t, string f, object v) { t.GetField(f, kFcsAll).SetValue(o, v); }
        static Delegate FcsFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcsAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcsMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcsAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // Runs a piece of code as an order of this Sim, in his own task.
        sealed class FcsJob : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, FcsJob>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "test"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public static FcsVoidFn Todo;
            protected override bool Run() { FcsVoidFn f = Todo; Todo = null; if (f != null) f(); return true; }
        }
        static void FcsAs(Sim s, FcsVoidFn f)
        {
            FcsJob.Todo = f;
            InteractionInstance i = FcsJob.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false);
            i.MustRun = true;
            if (!s.InteractionQueue.AddNext(i)) throw new McpException("the Sim takes no order");
        }

        // A car of this model that belongs to the lot; undo removes it.
        static CarOwnable FcsCar(string model, Lot owner)
        {
            CarOwnable c = GlobalFunctions.CreateObjectOutOfWorld(model) as CarOwnable;
            if (c == null) throw new McpException("no car " + model);
            sFcsMade.Add(c);
            c.SetOwnerLot(owner);
            c.LotHome = owner;
            return c;
        }

        // A place on the road in front of the lot, and the way it runs.
        static Vector3 FcsRoad(Lot lot, out Vector3 dir)
        {
            Vector3 at = Vector3.Empty;
            Quaternion q = Quaternion.Identity;
            if (!World.FindPlaceOnRoad(null, lot.EntryPoint(), 0u, ref at, ref q)) throw new McpException("no road at the lot");
            dir = q.ToMatrix().at.V3;
            return at;
        }

        static T FcsBlank<T>() where T : class { return System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T)) as T; }  // stands for one that was never set up

        static void FcsClear()
        {
            foreach (GameObject g in sFcsMade)
                if (g != null && !g.HasBeenDestroyed)
                {
                    Vehicle v = g as Vehicle;
                    if (v != null) foreach (Sim o in v.Occupants) if (o != null) v.GetOut(o, true);
                    if (g.HasBeenDestroyed) continue;
                    if (g.Parent != null) g.UnParent();
                    if (g.InInventory && g.ItemComp != null && g.ItemComp.InventoryParent != null) g.ItemComp.InventoryParent.RemoveByForce(g);
                    g.Destroy();
                }
            sFcsMade.Clear();
        }
        static readonly Sim[] sFcsSims = new Sim[3];
        static readonly CarOwnable[] sFcsCars = new CarOwnable[2];
        static readonly Vector3[] sFcsHome = new Vector3[3];
        static Vector3 sFcsWas;
        static Lot sFcsLot;
        static GoHereWithSituation sFcsSit;
        static bool sFcsBug;
        static string sFcsWhat;

        static bool FcsFit(Sim s) { return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.ChildOrAbove && s.Parent == null && s.LotCurrent != null; }

        // Does he stand outside at home? Else he is brought there with EA's own teleport order; the caller asks again.
        static bool FcsReady(Sim s)
        {
            if (s.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere))) return false;
            if (FcsFit(s) && s.IsAtHome && s.RoomId == 0 && Math.Abs(s.Position.y - World.GetTerrainHeight(s.Position.x, s.Position.z)) < 0.5f && !s.IsSleeping && !s.IsRouting && s.Posture == s.Standing) return true;
            Vector3 spot;
            if (!RrSpot(s.LotHome, null, false, out spot)) throw new McpException("the home lot has no free ground outside");
            SetupSimsAt(new List<Sim>(new Sim[] { s }), s.LotHome, spot, true, true, true, true);
            return false;
        }

        static bool FcsNoCar(Sim s) { return s.GetReservedVehicle() == null && s.GetPreferredVehicle() == null && s.Inventory.FindAll<Vehicle>(true).Count == 0 && s.GetObjectInRightHand() == null && s.OccupationAsPerformanceCareer == null && !(s.Occupation is ActiveFireFighter) && !(s.Occupation is FortuneTellerCareer) && !(s.CurrentInteraction is Sim.ISelectVehicleInteraction); }

        // A family with a home and this many people in the world.
        static Household FcsFamily(int people)
        {
            foreach (Household h in Household.sHouseholdList)
            {
                int n = 0;
                bool grown = false;
                if (h.LotHome == null || h.IsSpecialHousehold) continue;
                foreach (Sim s in h.Sims) if (FcsFit(s)) { n++; grown |= s.SimDescription.YoungAdultOrAbove && FcsNoCar(s); }
                if (n >= people && grown) return h;
            }
            throw new McpException("no family with " + people + " people in the world and an adult without a vehicle");
        }

        // The group a leader takes along, as LeaderGoHereWith.CreateSituation makes it, without starting it.
        static void FcsGroup(Sim lead, params Sim[] riders)
        {
            sFcsSit = new GoHereWithSituation(lead, lead, new List<Sim>(riders), lead.CreateRoute(), null, GoHereWithSituation.OnFailBehavior.None, Vector3.Invalid);
            LeaderGoHereWith l = LeaderGoHereWith.Singleton.CreateInstance(Terrain.Singleton, lead, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as LeaderGoHereWith;
            sFcsSit.LeaderInteraction = l;  // the orders of the riders read their goal from it
            if (sFcsSit.Followers.Count != riders.Length) throw new McpException("a rider is in another group");
        }

        static Vehicle FcsAsk(Sim lead)
        {
            LeaderGoHereWith l = LeaderGoHereWith.Singleton.CreateInstance(Terrain.Singleton, lead, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as LeaderGoHereWith;
            FcsSet(l, typeof(LeaderGoHereWith), "mSituation", sFcsSit);
            lead.InteractionQueue.PushRunningInteraction(l);
            try { return lead.GetVehicle(lead.LotCurrent, false); }
            finally { lead.InteractionQueue.PopRunningInteraction(l); FcsSet(l, typeof(LeaderGoHereWith), "mSituation", null); }
        }

        static object FcsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcsUndo(); sFcsSet = true; FcsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcsSet; FcsUndo(); return r; }
            if (!sFcsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 80008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcsBase = (int[])c.Clone(); FcsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcsWould[part];
            int would = c[ws] - sFcsBase[ws], fixd = c[ws + 1] - sFcsBase[ws + 1], err = c[ws + 2] - sFcsBase[ws + 2];
            bool bug;
            string detail = FcsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcsSwitch[part];
            switch (sw)
            {
                case "groupcarseats": break;  // all in the trigger: nobody acts between the making of the cars and the question
                case "vehrespecttrip":
                {
                    Household h = FcsFamily(2);
                    foreach (Sim s in h.Sims) if (sFcsSims[0] == null && FcsFit(s) && s.SimDescription.YoungAdultOrAbove && FcsNoCar(s)) sFcsSims[0] = s;
                    foreach (Sim s in h.Sims) if (sFcsSims[1] == null && s != sFcsSims[0] && FcsFit(s) && s.GetReservedVehicle() == null) sFcsSims[1] = s;
                    if (sFcsSims[0] == null || sFcsSims[1] == null) throw new McpException("vehrespecttrip_force: no two Sims without a vehicle in that family");
                    sFcsCars[0] = FcsCar("CarSports", h.LotHome); sFcsCars[1] = FcsCar("CarSedan", h.LotHome);
                    sFcsLot = null;
                    foreach (Lot l in LotManager.AllLots)
                    {
                        List<ParkingSpace> free = new List<ParkingSpace>();
                        if (l == h.LotHome || l.IsWorldLot) continue;
                        foreach (ParkingSpace p in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(l)) if (p.GetType() == typeof(ParkingSpace) && p.ReservedVehicle == null && p.GetParkedVehicle() == null) free.Add(p);
                        if (free.Count < 2) continue;
                        sFcsLot = l;
                        for (int i = 0; i < 2; i++) if (!free[i].TryParkVehicle(sFcsCars[i])) throw new McpException("vehrespecttrip_force: the car does not fit the space");
                        break;
                    }
                    if (sFcsLot == null) throw new McpException("vehrespecttrip_force: no lot with two free parking spaces");
                    break;
                }
            }
        }

        static void FcsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcsSwitch[part];
            switch (sw)
            {
                case "groupcarseats": FcsSeats(); break;
                case "vehrespecttrip":
                {
                    sFcsHome[1] = sFcsSims[1].Position;
                    sFcsSims[1].SetPosition(sFcsCars[0].Position + new Vector3(0f, 0f, 4f));  // he drove here and is still here
                    sFcsSims[1].SetReservedVehicle(sFcsCars[0]);
                    if (sFcsSims[1].LotCurrent != sFcsLot || sFcsSims[1].GetReservedVehicle() != sFcsCars[0]) throw new McpException("vehrespecttrip_force: the driver is not on the lot of his car");
                    Vehicle v = sFcsSims[0].GetVehicle(sFcsLot, false);
                    sFcsBug = v != sFcsCars[1];
                    sFcsWhat = "the car another member came in is taken " + (v == sFcsCars[0]) + " (car " + (v != null ? v.GetType().Name : "none") + ")";
                    if (v != null && v != sFcsCars[0] && v != sFcsCars[1] && v.DestroyOnRelease) v.Destroy();
                    break;
                }
            }
        }

        // One command: the leader's only cars are a dear one with too few seats and a cheaper one with enough. EA's other sources are ruled
        // out (reserved, preferred, career, picked car: such a Sim is no leader here) or taken out for the call (parked cars, by EA's PendingUse).
        static void FcsSeats()
        {
            Household h = FcsFamily(3);
            Sim lead = null;
            foreach (Sim s in h.Sims) if (lead == null && FcsFit(s) && s.SimDescription.YoungAdultOrAbove && FcsNoCar(s)) lead = s;
            sFcsSims[0] = lead;
            int n = 1;
            foreach (Sim s in h.Sims) if (n < 3 && s != lead && FcsFit(s)) sFcsSims[n++] = s;
            sFcsCars[0] = FcsCar("CarSports", h.LotHome); sFcsCars[1] = FcsCar("CarSedan", h.LotHome);
            foreach (CarOwnable c in sFcsCars) if (!lead.Inventory.TryToAdd(c)) throw new McpException("groupcarseats_force: the car does not go into the inventory");
            int few = sFcsCars[0].GetPassengerSlots().Length, enough = sFcsCars[1].GetPassengerSlots().Length;
            if (sFcsCars[0].Value <= sFcsCars[1].Value || few >= 2 || enough < 2) throw new McpException("groupcarseats_force: the sports car is not the dearer one with too few seats");
            FcsGroup(lead, sFcsSims[1], sFcsSims[2]);
            List<IOwnableVehicle> held = new List<IOwnableVehicle>();
            Vehicle v = null;
            try
            {
                foreach (Lot l in new Lot[] { lead.LotCurrent, lead.LotHome })
                    foreach (ParkingSpace p in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(l))
                    {
                        IOwnableVehicle o = p.GetContainedOwnableCar();
                        if (o != null && !o.PendingUse) { o.PendingUse = true; held.Add(o); }
                    }
                bool a = lead.CanUseVehicleRightNow(sFcsCars[0], true, false), b = lead.CanUseVehicleRightNow(sFcsCars[1], true, false);
                if (!a || !b) throw new McpException("groupcarseats_force: control: the leader may use the sports car " + a + ", the sedan " + b);
                // EA's own choice, which the fix does not touch; nothing is marked by it
                Vehicle ea = lead.GetOwnedAndUsableVehicle(lead.LotCurrent, false, false, false, false);
                if (ea != sFcsCars[0]) throw new McpException("groupcarseats_force: control: EA's own choice is not the sports car but " + (ea != null ? ea.GetType().Name : "none"));
                v = FcsAsk(lead);
            }
            finally
            {
                foreach (IOwnableVehicle o in held) o.PendingUse = false;
                foreach (CarOwnable c in sFcsCars) c.PendingUse = false;
            }
            if (v != sFcsCars[0] && v != sFcsCars[1])
            {
                string other = v != null ? v.GetType().Name : "none";
                if (v != null && v.DestroyOnRelease) v.Destroy();
                throw new McpException("groupcarseats_force: the leader got neither test car but " + other);
            }
            sFcsBug = v == sFcsCars[0];
            sFcsWhat = "a leader with two riders: EA picks CarSports (passenger seats " + few + "), he gets " + v.GetType().Name + " (passenger seats " + (sFcsBug ? few : enough) + ")";
        }

        static string FcsRead(int part, out bool bug)
        {
            bug = sFcsBug;
            return sFcsWhat;
        }

        static void FcsUndo()
        {
            if (sFcsSit != null)
            {
                FcsSet(sFcsSit, typeof(Situation), "mChild", null);
                sFcsSit.Exit();
                sFcsSit = null;
            }
            foreach (Sim s in sFcsSims) if (s != null && !s.HasBeenDestroyed && s.GetReservedVehicle() != null && sFcsMade.Contains(s.GetReservedVehicle())) s.SetReservedVehicle(null);
            FcsClear();
            for (int i = 1; i < 3; i++) if (sFcsSims[i] != null && !sFcsSims[i].HasBeenDestroyed && sFcsHome[i] != Vector3.Zero) sFcsSims[i].SetPosition(sFcsHome[i]);
            if (sFcsWas != Vector3.Zero && sFcsSims[0] != null && !sFcsSims[0].HasBeenDestroyed) sFcsSims[0].SetPosition(sFcsWas);
            sFcsWas = Vector3.Zero;
            for (int i = 0; i < 3; i++) { sFcsSims[i] = null; sFcsHome[i] = Vector3.Zero; }
            sFcsCars[0] = null; sFcsCars[1] = null; sFcsLot = null; sFcsWhat = null; sFcsBug = false;
            sFcsSet = false; sFcsBase = null;
        }
    }
}
