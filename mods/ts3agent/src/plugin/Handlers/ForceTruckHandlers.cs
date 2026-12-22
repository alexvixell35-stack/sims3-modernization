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
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Objects.FoodObjects;

namespace Ts3Agent
{
    // Forced repros for docs/7700 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   foodtruckdrive_force: a food truck on its way to a far lot is asked, as every traffic check does, whether it moves to a new lot;
    //                         BROKEN = yes, and it is sent to another one. The line says whether the drive survived.
    //   foodtruckbusy_force:  a parked food truck with a Sim's order in its reference list and EA's EndService; BROKEN = it starts to leave.
    //   foodtruckplate_force: EA's hand-over event of an order with a plate on the counter; BROKEN = the plate stays on the counter.
    // undo removes the truck and the plate.
    public static partial class Handlers
    {
        static void RegisterForceTruck()
        {
            Dispatcher.Register("foodtruckdrive_force", delegate (Args a) { return WtrRun(a, 0); });
            Dispatcher.Register("foodtruckbusy_force", delegate (Args a) { return WtrRun(a, 1); });
            Dispatcher.Register("foodtruckplate_force", delegate (Args a) { return WtrRun(a, 2); });
        }

        static readonly string[] kWtrSwitch = { "foodtruckdrive", "foodtruckbusy", "foodtruckplate" };
        static readonly int[] kWtrWould = { 66000, 66003, 66006 };
        const BindingFlags kWtrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWtrBase;
        static bool sWtrSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WtrPick(params Sim[] not)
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
        static T WtrObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWtrMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWtrMade = new List<GameObject>();
        delegate void WtrVoidFn();
        static object WtrGet(object o, Type t, string f) { return t.GetField(f, kWtrAll).GetValue(o); }
        static void WtrSet(object o, Type t, string f, object v) { t.GetField(f, kWtrAll).SetValue(o, v); }
        static Delegate WtrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWtrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WtrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWtrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWtrSim;
        static FoodTruck sWtrTruck;
        static GameObject sWtrPlate;
        static InteractionInstance sWtrOrder;
        static Lot sWtrTo;
        static bool sWtrBug;
        static string sWtrWhat;
        delegate void WtrEventFn(StateMachineClient sender, IEvent evt);

        // The lot farthest from a point (or nearest), never the world lot.
        static Lot WtrLot(Vector3 from, bool far, Lot not)
        {
            Lot best = null;
            float d = 0f;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l == not || l.StreetParking == null) continue;
                float x = (l.Position - from).Length();
                if (best == null || (far ? x > d : x < d)) { best = l; d = x; }
            }
            return best;
        }

        static object WtrRun(Args a, int part)
        {
            RequireLive();
            string sw = kWtrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WtrUndo(); sWtrSet = true; WtrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWtrSet; WtrUndo(); return r; }
            if (!sWtrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 66008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWtrBase = (int[])c.Clone(); WtrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWtrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWtrWould[part];
            int would = c[ws] - sWtrBase[ws], fixd = c[ws + 1] - sWtrBase[ws + 1], err = c[ws + 2] - sWtrBase[ws + 2];
            bool bug;
            string detail = WtrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WtrSetup(int part, Dictionary<string, object> r)
        {
            sWtrTruck = GlobalFunctions.CreateObjectOutOfWorld("carTruckFood", ProductVersion.EP3) as FoodTruck;
            if (sWtrTruck == null) throw new McpException("no food truck (Late Night is not installed)");
            Lot near = WtrLot(Vector3.Zero, false, null);
            Vector3[] pos;
            Quaternion[] turn;
            Matrix44 spot = default(Matrix44);
            near.StreetParking.GetParkingSpotForCar(sWtrTruck, ref spot);
            near.StreetParking.FreeParkingSpotForCar(sWtrTruck);
            if (part == 0)
            {
                if (!World.FindPlaceOnRoadOffScreen(sWtrTruck.Proxy, spot.pos.V3, FindPlaceOnRoadOption.Road, 150f, out pos, out turn)) throw new McpException("foodtruckdrive_force: no place on the road");
                sWtrTruck.PlaceAt(pos[0], spot.at.V3, null);
                sWtrTo = WtrLot(pos[0], true, null);
                sWtrTruck.BeginRoute(sWtrTo);
                r["to"] = sWtrTo.Name;
                return;
            }
            sWtrSim = WtrPick();
            r["sim"] = sWtrSim.FullName;
            sWtrTruck.PlaceAt(spot.pos.V3, spot.at.V3, null);
            if (part == 1) { sWtrTruck.AddToReferenceList(sWtrSim); return; }
            Recipe rec = sWtrTruck.RecipesAvailable()[0];
            ISingleServingContainer plate = rec.CreateFinishedFood(Recipe.MealQuantity.Single, Sims3.Gameplay.Objects.Quality.Nice) as ISingleServingContainer;
            if (plate == null) throw new McpException("foodtruckplate_force: no plate");
            sWtrPlate = (GameObject)plate;
            sWtrPlate.ParentToSlot(sWtrTruck, Slot.ContainmentSlot_4);
            sWtrOrder = WtrMake(typeof(FoodTruckBase).GetNestedType("OrderFood", kWtrAll), sWtrTruck, sWtrSim);
        }

        static void WtrTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                if (sWtrTruck.RoutingComponent == null || !sWtrTruck.RoutingComponent.IsRouting) throw new McpException("foodtruckdrive_force: the truck does not drive");
                sWtrBug = sWtrTruck.MoveToNewLot();
                if (sWtrBug) sWtrTruck.RouteToNewLot(WtrLot(sWtrTruck.Position, false, sWtrTo));
            }
            else if (part == 1)
            {
                sWtrTruck.EndService();
                sWtrBug = sWtrTruck.IsRoutingToLot;
                sWtrWhat = "a Sim has ordered, truck starts to leave " + sWtrBug;
            }
            else
            {
                ((WtrEventFn)WtrFn(typeof(WtrEventFn), sWtrOrder, sWtrOrder.GetType(), "EventHandlerSwipe"))(null, null);
                sWtrBug = sWtrPlate.Parent != sWtrSim;
                sWtrWhat = "plate still on the counter " + sWtrBug;
            }
        }

        static string WtrRead(int part, out bool bug)
        {
            if (part == 0)
            {
                // EA's own traffic check may have taken the truck away by now: it has no routing component then
                bool gone = sWtrTruck.HasBeenDestroyed || sWtrTruck.RoutingComponent == null;
                sWtrWhat = "driving truck sent to another lot " + sWtrBug + (gone ? ", the truck is gone" : ", still driving " + sWtrTruck.RoutingComponent.IsRouting + ", on the lot it left for " + (sWtrTruck.LotCurrent == sWtrTo));
            }
            bug = sWtrBug;
            return sWtrWhat;
        }

        static void WtrUndo()
        {
            if (sWtrTruck != null && !sWtrTruck.HasBeenDestroyed)
            {
                if (sWtrSim != null) sWtrTruck.RemoveFromReferenceList(sWtrSim);
                sWtrTruck.Destroy();
            }
            if (sWtrPlate != null && !sWtrPlate.HasBeenDestroyed) sWtrPlate.Destroy();
            sWtrTruck = null; sWtrPlate = null; sWtrOrder = null; sWtrSim = null; sWtrTo = null; sWtrBug = false; sWtrWhat = null;
            sWtrSet = false; sWtrBase = null;
        }
    }
}
