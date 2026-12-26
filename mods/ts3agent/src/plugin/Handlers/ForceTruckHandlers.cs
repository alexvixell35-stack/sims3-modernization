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
            Dispatcher.Register("foodtruckdrive_force", delegate (Args a) { return WtrqRun(a, 0); });
            Dispatcher.Register("foodtruckbusy_force", delegate (Args a) { return WtrqRun(a, 1); });
            Dispatcher.Register("foodtruckplate_force", delegate (Args a) { return WtrqRun(a, 2); });
        }

        static readonly string[] kWtrqSwitch = { "foodtruckdrive", "foodtruckbusy", "foodtruckplate" };
        static readonly int[] kWtrqWould = { 66000, 66003, 66006 };
        const BindingFlags kWtrqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWtrqBase;
        static bool sWtrqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WtrqPick(params Sim[] not)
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
        static T WtrqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWtrqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWtrqMade = new List<GameObject>();
        delegate void WtrqVoidFn();
        static object WtrqGet(object o, Type t, string f) { return t.GetField(f, kWtrqAll).GetValue(o); }
        static void WtrqSet(object o, Type t, string f, object v) { t.GetField(f, kWtrqAll).SetValue(o, v); }
        static Delegate WtrqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWtrqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WtrqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWtrqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWtrqSim;
        static FoodTruck sWtrqTruck;
        static GameObject sWtrqPlate;
        static InteractionInstance sWtrqOrder;
        static Lot sWtrqTo;
        static bool sWtrqBug;
        static string sWtrqWhat;
        delegate void WtrqEventFn(StateMachineClient sender, IEvent evt);

        // The lot farthest from a point (or nearest), never the world lot.
        static Lot WtrqLot(Vector3 from, bool far, Lot not)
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

        static object WtrqRun(Args a, int part)
        {
            RequireLive();
            string sw = kWtrqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WtrqUndo(); sWtrqSet = true; WtrqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWtrqSet; WtrqUndo(); return r; }
            if (!sWtrqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 66008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWtrqBase = (int[])c.Clone(); WtrqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWtrqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWtrqWould[part];
            int would = c[ws] - sWtrqBase[ws], fixd = c[ws + 1] - sWtrqBase[ws + 1], err = c[ws + 2] - sWtrqBase[ws + 2];
            bool bug;
            string detail = WtrqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WtrqSetup(int part, Dictionary<string, object> r)
        {
            sWtrqTruck = GlobalFunctions.CreateObjectOutOfWorld("carTruckFood", ProductVersion.EP3) as FoodTruck;
            if (sWtrqTruck == null) throw new McpException("no food truck (Late Night is not installed)");
            Lot near = WtrqLot(Vector3.Zero, false, null);
            Vector3[] pos;
            Quaternion[] turn;
            Matrix44 spot = default(Matrix44);
            near.StreetParking.GetParkingSpotForCar(sWtrqTruck, ref spot);
            near.StreetParking.FreeParkingSpotForCar(sWtrqTruck);
            if (part == 0)
            {
                if (!World.FindPlaceOnRoadOffScreen(sWtrqTruck.Proxy, spot.pos.V3, FindPlaceOnRoadOption.Road, 150f, out pos, out turn)) throw new McpException("foodtruckdrive_force: no place on the road");
                sWtrqTruck.PlaceAt(pos[0], spot.at.V3, null);
                sWtrqTo = WtrqLot(pos[0], true, null);
                sWtrqTruck.BeginRoute(sWtrqTo);
                r["to"] = sWtrqTo.Name;
                return;
            }
            sWtrqSim = WtrqPick();
            r["sim"] = sWtrqSim.FullName;
            sWtrqTruck.PlaceAt(spot.pos.V3, spot.at.V3, null);
            if (part == 1) { sWtrqTruck.AddToReferenceList(sWtrqSim); return; }
            Recipe rec = sWtrqTruck.RecipesAvailable()[0];
            ISingleServingContainer plate = rec.CreateFinishedFood(Recipe.MealQuantity.Single, Sims3.Gameplay.Objects.Quality.Nice) as ISingleServingContainer;
            if (plate == null) throw new McpException("foodtruckplate_force: no plate");
            sWtrqPlate = (GameObject)plate;
            sWtrqPlate.ParentToSlot(sWtrqTruck, Slot.ContainmentSlot_4);
            sWtrqOrder = WtrqMake(typeof(FoodTruckBase).GetNestedType("OrderFood", kWtrqAll), sWtrqTruck, sWtrqSim);
        }

        static void WtrqTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                if (sWtrqTruck.RoutingComponent == null || !sWtrqTruck.RoutingComponent.IsRouting) throw new McpException("foodtruckdrive_force: the truck does not drive");
                sWtrqBug = sWtrqTruck.MoveToNewLot();
                if (sWtrqBug) sWtrqTruck.RouteToNewLot(WtrqLot(sWtrqTruck.Position, false, sWtrqTo));
            }
            else if (part == 1)
            {
                sWtrqTruck.EndService();
                sWtrqBug = sWtrqTruck.IsRoutingToLot;
                sWtrqWhat = "a Sim has ordered, truck starts to leave " + sWtrqBug;
            }
            else
            {
                ((WtrqEventFn)WtrqFn(typeof(WtrqEventFn), sWtrqOrder, sWtrqOrder.GetType(), "EventHandlerSwipe"))(null, null);
                sWtrqBug = sWtrqPlate.Parent != sWtrqSim;
                sWtrqWhat = "plate still on the counter " + sWtrqBug;
            }
        }

        static string WtrqRead(int part, out bool bug)
        {
            if (part == 0)
            {
                // EA's own traffic check may have taken the truck away by now: it has no routing component then
                bool gone = sWtrqTruck.HasBeenDestroyed || sWtrqTruck.RoutingComponent == null;
                sWtrqWhat = "driving truck sent to another lot " + sWtrqBug + (gone ? ", the truck is gone" : ", still driving " + sWtrqTruck.RoutingComponent.IsRouting + ", on the lot it left for " + (sWtrqTruck.LotCurrent == sWtrqTo));
            }
            bug = sWtrqBug;
            return sWtrqWhat;
        }

        static void WtrqUndo()
        {
            if (sWtrqTruck != null && !sWtrqTruck.HasBeenDestroyed)
            {
                if (sWtrqSim != null) sWtrqTruck.RemoveFromReferenceList(sWtrqSim);
                sWtrqTruck.Destroy();
            }
            if (sWtrqPlate != null && !sWtrqPlate.HasBeenDestroyed) sWtrqPlate.Destroy();
            sWtrqTruck = null; sWtrqPlate = null; sWtrqOrder = null; sWtrqSim = null; sWtrqTo = null; sWtrqBug = false; sWtrqWhat = null;
            sWtrqSet = false; sWtrqBase = null;
        }
    }
}
