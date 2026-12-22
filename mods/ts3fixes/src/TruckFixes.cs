using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Food and ice cream trucks (docs/7700). Three switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   foodtruckdrive  [66000-66002] every traffic check sends a food truck that is still driving to another lot, or ends its service: the
    //     running drive is destroyed. EA's later ice cream truck tests for this. Now a drive that goes well is left alone. A truck that says it
    //     drives but has no drive task, or has not moved for EA's longest check interval, is reset (EA's DoReset drives it on).
    //   foodtruckbusy   [66003-66005] a surplus food truck, or an ice cream truck at closing time, drives off while a Sim is ordering or on the
    //     way to it. Service ends when nobody uses the truck, the test EA has for a move to the next lot.
    //   foodtruckplate  [66006-66008] the plate stays on the counter while the Sim takes it: EA's hand-over reads a field nobody sets.
    // 66009-66019 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kTrkDrive = 66000, kTrkBusy = 66003, kTrkPlate = 66006;
        const BindingFlags kTrkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sTrkTask = typeof(FoodTruckBase).GetField("mRouteToLot", kTrkAll), sTrkDest = typeof(FoodTruckBase).GetField("mDestinationLot", kTrkAll);
        static readonly Type sTrkOrder = typeof(FoodTruckBase).GetNestedType("OrderFood", kTrkAll);
        static readonly FieldInfo sTrkPlate = sTrkOrder == null ? null : sTrkOrder.GetField("mContainer", kTrkAll);

        struct TrkSpot { public Vector3 At; public DateAndTime Since; }
        static readonly Dictionary<ObjectGuid, TrkSpot> sTrkSpots = new Dictionary<ObjectGuid, TrkSpot>();

        static bool TrkAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: is this drive dead? task = its script still runs; standing = hours at the same spot; longest = EA's longest check interval.
        internal static bool TrkStuck(bool task, float standing, float longest) { return !task || standing >= longest; }

        // Pure: must the truck wait before its service ends? ending = no lot to go to; users = Sims with an order in their queue.
        internal static bool TrkWait(bool ending, bool driving, int users) { return ending && !driving && users > 0; }

        static void ApplyTruckFixes()
        {
            bool drive = ShortcutOn("foodtruckdrive"), busy = ShortcutOn("foodtruckbusy");
            if ((drive || busy) && (sTrkTask == null || sTrkDest == null)) AppliedLog().Add("foodtruckdrive / foodtruckbusy: FoodTruckBase fields not found");
            else
            {
                if (drive) Patch(typeof(FoodTruckBase), "MoveToNewLot", Type.EmptyTypes, typeof(TrkMoveHook), "MoveHook", "MoveOrig");
                if (drive || busy) Patch(typeof(FoodTruckBase), "RouteTruckToLot", Type.EmptyTypes, typeof(TrkRouteHook), "RouteHook", "RouteOrig");
            }
            if (ShortcutOn("foodtruckplate"))
            {
                if (sTrkPlate == null) AppliedLog().Add("foodtruckplate: OrderFood.mContainer not found");
                else Patch(sTrkOrder, "EventHandlerSwipe", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(TrkPlateHook), "SwipeHook", "SwipeOrig");
            }
        }

        static bool TrkDriving(FoodTruckBase t) { return t.RoutingComponent != null && t.RoutingComponent.IsRouting; }

        // A driving food truck: a good drive goes on, a dead one is reset. EA's DoReset clears the route and drives on to the same lot.
        static void TrkCheckDrive(FoodTruckBase t)
        {
            try
            {
                TrkSpot s;
                DateAndTime now = SimClock.CurrentTime();
                if (!sTrkSpots.TryGetValue(t.ObjectId, out s) || (s.At - t.Position).LengthSqr() > 1f || s.Since > now)
                {
                    if (sTrkSpots.Count > 16) sTrkSpots.Clear();
                    s.At = t.Position;
                    s.Since = now;
                    sTrkSpots[t.ObjectId] = s;
                }
                OneShotFunction task = (OneShotFunction)sTrkTask.GetValue(t);
                if (!TrkStuck(task != null && !task.HasBeenDestroyed, SimClock.ElapsedTime(TimeUnit.Hours, s.Since), TrafficManager.kTrafficCheckTime[1])) return;
                sTrkSpots.Remove(t.ObjectId);
                t.SetObjectToReset();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTrkDrive + 2]++; }
        }

        public class TrkMoveHook
        {
            public bool MoveHook()
            {
                FoodTruckBase t = (FoodTruckBase)(object)this;
                if (!TrkDriving(t) || !TrkAct("foodtruckdrive", kTrkDrive)) return MoveOrig();
                TrkCheckDrive(t);
                return false;
            }
            public bool MoveOrig() { return false; }
        }

        public class TrkRouteHook
        {
            public void RouteHook()
            {
                FoodTruckBase t = (FoodTruckBase)(object)this;
                bool driving = TrkDriving(t);
                // only EndService comes here with a driving food truck: MoveToNewLot has said no
                if (driving && t is FoodTruck && ShortcutOn("foodtruckdrive")) { PatchCounters()[kTrkDrive + 1]++; TrkCheckDrive(t); return; }
                if (TrkWait(sTrkDest.GetValue(t) == null, driving, t.ReferenceList.Count) && TrkAct("foodtruckbusy", kTrkBusy)) return;
                RouteOrig();
            }
            public void RouteOrig() { }
        }

        public class TrkPlateHook
        {
            public void SwipeHook(StateMachineClient sender, IEvent evt)
            {
                object me = this;
                if (sTrkPlate.GetValue(me) == null)
                {
                    FoodTruckBase t = ((Sims3.Gameplay.Interactions.InteractionInstance)me).Target as FoodTruckBase;
                    ISingleServingContainer plate = t == null ? null : t.GetContainedObject(Slot.ContainmentSlot_4) as ISingleServingContainer;
                    if (plate != null && TrkAct("foodtruckplate", kTrkPlate)) sTrkPlate.SetValue(me, plate);
                }
                SwipeOrig(sender, evt);
            }
            public void SwipeOrig(StateMachineClient sender, IEvent evt) { }
        }
    }
}
