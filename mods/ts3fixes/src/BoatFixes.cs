using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Boats and houseboats (docs/8300). Seven switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   rowboatseat      [70000-70002] a Sim who climbs back into a rowboat gets a free seat; the swimmers list forgets him
    //   boatgetinflag    [70003-70005] a boat whose "somebody is getting in" mark was left behind can be boarded again
    //   boatstowfree     [70006-70008] a boat nobody took out in the end is free again at once
    //   waterskiqueued   [70009-70011] cancelling a waiting Waterski order changes no clothes and drops no other skier
    //   waterskistandin  [70012-70014] the passenger who takes the helm for the driver's Waterski gets free of autonomous actions
    //   hbentryplace     [70015-70017] a crowded houseboat entrance: the Sim goes aboard at the entrance slot itself
    //   hbautopilotload  [70018-70020] a houseboat on autopilot that lost its worker at a load goes on
    public static partial class Fixes
    {
        const int kBtfSeat = 70000, kBtfFlag = 70003, kBtfStow = 70006, kBtfSki = 70009, kBtfHelm = 70012, kBtfEntry = 70015, kBtfAuto = 70018;
        const BindingFlags kBtfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). BtfDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool BtfTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void BtfDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool BtfHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sBtfRope = typeof(Boat.WaterskiSki).GetField("mRope", kBtfAll), sBtfSkis = typeof(Boat.WaterskiSki).GetField("mRemovedSkis", kBtfAll);
        static readonly Type sBtfGetIn = typeof(RouteAction).Assembly.GetType("Sims3.Gameplay.Routing.GetInBoatRouteAction");
        static readonly FieldInfo sBtfGiSim = sBtfGetIn != null ? sBtfGetIn.GetField("mRoutingSim", kBtfAll) : null, sBtfGiBoat = sBtfGetIn != null ? sBtfGetIn.GetField("mLastFoundBoatId", kBtfAll) : null;
        static readonly FieldInfo sBtfRoutes = typeof(Houseboat).GetField("mAutopilotRoutes", kBtfAll), sBtfStop = typeof(Houseboat).GetField("mAutopilotStopRequested", kBtfAll),
            sBtfDriver = typeof(Houseboat).GetField("mDriver", kBtfAll), sBtfRoute = typeof(Houseboat).GetField("mCurrentRoute", kBtfAll), sBtfSafe = typeof(Houseboat).GetField("mSafeToMoveTime", kBtfAll);
        static readonly MethodInfo sBtfStatus = typeof(Houseboat).GetMethod("SetStatus", kBtfAll), sBtfForget = typeof(Houseboat).GetMethod("OnAutopilotReset", kBtfAll),
            sBtfAdd = typeof(Houseboat).GetMethod("EnqueueAutopilotRoute", kBtfAll), sBtfFoot = typeof(Houseboat).GetMethod("EnableDynamicFootprint", kBtfAll),
            sBtfKill = typeof(GameObject).GetMethod("RemoveOneShotFunctionOnReset", kBtfAll);

        static void ApplyBoatFixes()
        {
            if (ShortcutOn("rowboatseat"))
                Patch(typeof(BoatRowBoat), "AddToVehiclePassenger", new Type[] { typeof(Sim) }, typeof(BtfSeatHook), "AddHook", "AddOrig");
            if (ShortcutOn("boatgetinflag"))
                Patch(typeof(Boat), "HaveSimWaitBeforeGettingIn", new Type[] { typeof(Sim) }, typeof(BtfFlagHook), "WaitHook", "WaitOrig");
            if (ShortcutOn("boatstowfree") && BtfHave("boatstowfree", sBtfGiSim, "GetInBoatRouteAction.mRoutingSim") && BtfHave("boatstowfree", sBtfGiBoat, "GetInBoatRouteAction.mLastFoundBoatId"))
                Patch(sBtfGetIn, "PerformAction", Type.EmptyTypes, typeof(BtfStowHook), "PerformHook", "PerformOrig");
            if (ShortcutOn("waterskiqueued") && BtfHave("waterskiqueued", sBtfRope, "WaterskiSki.mRope") && BtfHave("waterskiqueued", sBtfSkis, "WaterskiSki.mRemovedSkis"))
                Patch(typeof(Boat.WaterskiSki), "Cleanup", Type.EmptyTypes, typeof(BtfSkiHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("waterskistandin"))
                Patch(typeof(Boat), "CancelAndWaitForInteractionToFinish", new Type[] { typeof(Sim) }, typeof(BtfHelmHook), "CancelHook", "CancelOrig");
            if (ShortcutOn("hbentryplace"))
                Patch(typeof(Houseboat), "PlaceSimAtEntrance", new Type[] { typeof(Sim) }, typeof(BtfEntryHook), "PlaceHook", "PlaceOrig");
            if (ShortcutOn("hbautopilotload") && BtfHave("hbautopilotload", sBtfRoutes, "Houseboat.mAutopilotRoutes") && BtfHave("hbautopilotload", sBtfStop, "Houseboat.mAutopilotStopRequested")
                && BtfHave("hbautopilotload", sBtfDriver, "Houseboat.mDriver") && BtfHave("hbautopilotload", sBtfRoute, "Houseboat.mCurrentRoute") && BtfHave("hbautopilotload", sBtfSafe, "Houseboat.mSafeToMoveTime")
                && BtfHave("hbautopilotload", sBtfStatus, "Houseboat.SetStatus") && BtfHave("hbautopilotload", sBtfForget, "Houseboat.OnAutopilotReset") && BtfHave("hbautopilotload", sBtfAdd, "Houseboat.EnqueueAutopilotRoute")
                && BtfHave("hbautopilotload", sBtfFoot, "Houseboat.EnableDynamicFootprint") && BtfHave("hbautopilotload", sBtfKill, "GameObject.RemoveOneShotFunctionOnReset"))
            {
                World.OnWorldLoadFinishedEventHandler -= BtfWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += BtfWorldLoaded;
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The seat for a rowboat passenger when EA found none: the back seats first, the second rower's seat only with three passengers. 0 = none.
        internal static int BtfSeat(int passengers, bool left, bool right, bool rower) { return left ? 3 : right ? 4 : rower && passengers >= 3 ? 2 : 0; }

        // Is the "getting in" mark left behind? Nobody is on his way into a seat and it stood through a whole second wait.
        internal static bool BtfStale(bool marked, bool someoneGettingIn, bool waitedTwice) { return marked && !someoneGettingIn && waitedTwice; }

        // Free the boat again? Marked as taken, still stowed, nobody in it, and this boarding did not end in the seat.
        internal static bool BtfFree(bool boarded, bool pending, bool stowed, bool empty) { return !boarded && pending && stowed && empty; }

        // Is this houseboat's autopilot dead? Same boat, same spot in every look since the load, no wait of EA's own, nobody at the helm.
        internal static bool BtfDead(bool autopilot, bool moved, bool waiting, bool helmed) { return autopilot && !moved && !waiting && !helmed; }

        // ---- rowboatseat -------------------------------------------------------------------------------------------------

        public class BtfSeatHook
        {
            public Slot AddHook(Sim a)
            {
                Slot r = AddOrig(a);
                try
                {
                    Boat b = (Boat)(object)this;
                    ulong id = a.SimDescription.SimDescriptionId;
                    bool listed = b.PassengersInTheWater != null && b.PassengersInTheWater.ContainsKey(id);
                    int seat = r == Slot.None ? BtfSeat(b.Passengers.Length, b.GetContainedObject(Slot.ContainmentSlot_3) == null, b.GetContainedObject(Slot.ContainmentSlot_4) == null, b.GetContainedObject(Slot.ContainmentSlot_2) == null) : 0;
                    if (!listed && seat == 0 || !BtfTry("rowboatseat", kBtfSeat)) return r;
                    if (listed)
                    {
                        b.PassengersInTheWater.Remove(id);  // as the base class does for every other boat
                        if (b.PassengersInTheWater.Count == 0) b.PassengersInTheWater = null;
                    }
                    if (seat != 0) r = seat == 3 ? Slot.ContainmentSlot_3 : seat == 4 ? Slot.ContainmentSlot_4 : Slot.ContainmentSlot_2;
                    BtfDone((b.PassengersInTheWater == null || !b.PassengersInTheWater.ContainsKey(id)), kBtfSeat);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBtfSeat + 2]++; }
                return r;
            }
            public Slot AddOrig(Sim a) { return Slot.None; }
        }

        // ---- boatgetinflag ------------------------------------------------------------------------------------------------

        // Is a Sim other than this one between "routes with the boat" and his seat?
        static bool BtfComing(Boat b, Sim not)
        {
            foreach (Sim s in new List<Sim>(LotManager.Actors))
                if (s != null && s != not && !s.HasBeenDestroyed && s.RoutingComponent != null && s.RoutingComponent.RoutingParent == b && (s.Posture == null || s.Posture.Container != b)) return true;
            return false;
        }

        public class BtfFlagHook
        {
            public bool WaitHook(Sim s)
            {
                if (WaitOrig(s)) return true;
                Boat b = (Boat)(object)this;
                bool one = false;
                try { one = !BtfComing(b, s) && BtfTry("boatgetinflag", kBtfFlag); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBtfFlag + 2]++; }
                if (!one) return false;
                if (WaitOrig(s)) return true;  // it was a slow seat change after all
                try
                {
                    if (!BtfStale(b.SimIsGettingIn, BtfComing(b, s), true)) return false;
                    b.SimIsGettingIn = false;
                    BtfDone(!b.SimIsGettingIn, kBtfFlag);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBtfFlag + 2]++; }
                return false;
            }
            public bool WaitOrig(Sim s) { return true; }
        }

        // ---- boatstowfree --------------------------------------------------------------------------------------------------

        static void BtfStowed(object action, bool boarded)
        {
            try
            {
                Sim s = sBtfGiSim.GetValue(action) as Sim;
                BoatOwnable b = GameObject.GetObject((ObjectGuid)sBtfGiBoat.GetValue(action)) as BoatOwnable;
                if (s == null || b == null || b.HasBeenDestroyed || !BtfFree(boarded, b.PendingUse, b.Parent is MooringPost || b.Parent is BoatTrailer || b.InInventory, b.Driver == null && b.Occupants.Length == 0) || !BtfTry("boatstowfree", kBtfStow)) return;
                b.PendingUse = false;
                BtfDone(!b.PendingUse, kBtfStow);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBtfStow + 2]++; }
        }

        public class BtfStowHook
        {
            public RouteAction.ActionResult PerformHook()
            {
                RouteAction.ActionResult r = PerformOrig();
                if (r != RouteAction.ActionResult.ContinueAndPopPathAndReplan) BtfStowed(this, false);
                return r;
            }
            public RouteAction.ActionResult PerformOrig() { return RouteAction.ActionResult.Terminate; }
        }

        // ---- waterskiqueued ------------------------------------------------------------------------------------------------

        // The skier's own second order, cancelled before it began while his first one goes on: the boat keeps its skier, and only the part
        // of the cleanup that all orders share runs.
        static bool BtfOwnSecond(InteractionInstance i)
        {
            try
            {
                InteractionInstance c = i.InstanceActor != null && !i.InstanceActor.HasBeenDestroyed ? i.InstanceActor.CurrentInteraction : null;
                if (!(c is Boat.WaterskiSki) || c == i || i.InteractionStartedAt.Ticks != 0 || c.InteractionStartedAt.Ticks == 0 || c.Target != i.Target || !BtfTry("waterskiqueued", kBtfSki)) return false;
                ((BtfVoidFn)Bind(typeof(BtfVoidFn), i, typeof(Boat.WaterskiSki).BaseType.GetMethod("Cleanup", kBtfAll, null, Type.EmptyTypes, null)))();
                BtfDone(true, kBtfSki);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBtfSki + 2]++; return false; }
        }

        public class BtfSkiHook
        {
            public void CleanupHook()
            {
                if (BtfOwnSecond((InteractionInstance)(object)this)) return;
                Sim other = null;
                BoatSpeedBoat b = null;
                bool on = false;
                try
                {
                    Boat.WaterskiSki i = (Boat.WaterskiSki)(object)this;
                    b = i.Target;
                    Sim a = i.Actor;
                    other = b != null && b.WaterSkier != null && b.WaterSkier != a && !b.WaterSkier.HasBeenDestroyed ? b.WaterSkier : null;
                    bool skied = sBtfRope.GetValue(this) != null || (bool)sBtfSkis.GetValue(this);  // the rope comes right after the skis
                    bool dressed = !skied && a != null && !a.HasBeenDestroyed && a.CurrentOutfitCategory != OutfitCategories.Swimwear;
                    if (other != null || dressed) on = BtfTry("waterskiqueued", kBtfSki);
                    if (on && dressed) sBtfSkis.SetValue(this, true);  // no skis to take off
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBtfSki + 2]++; }
                CleanupOrig();
                if (!on) return;
                if (other != null) b.WaterSkier = other;
                BtfDone(other == null || b.WaterSkier == other, kBtfSki);
            }
            public void CleanupOrig() { }
        }

        // ---- waterskistandin -----------------------------------------------------------------------------------------------

        // Actions the Sim chose himself that wait behind the running one.
        static List<InteractionInstance> BtfOwnWish(Sim s)
        {
            List<InteractionInstance> l = new List<InteractionInstance>();
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && i != s.CurrentInteraction && i.Autonomous && !i.GetInteractionParameters().UserDirected && i.GetPriority().Level <= InteractionPriorityLevel.Autonomous) l.Add(i);
            return l;
        }

        public class BtfHelmHook
        {
            public bool CancelHook(Sim s)
            {
                bool held = false;
                try
                {
                    List<InteractionInstance> own = s != null && s.CurrentInteraction != null ? BtfOwnWish(s) : null;
                    if (own != null && own.Count > 0 && BtfTry("waterskistandin", kBtfHelm))
                    {
                        foreach (InteractionInstance i in own) s.InteractionQueue.CancelInteraction(i, false);
                        s.Autonomy.IncrementAutonomyDisabled();
                        held = true;
                        BtfDone(BtfOwnWish(s).Count == 0, kBtfHelm);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBtfHelm + 2]++; }
                try { return CancelOrig(s); }
                finally { if (held && !s.HasBeenDestroyed) s.Autonomy.DecrementAutonomyDisabled(); }
            }
            public bool CancelOrig(Sim s) { return true; }
        }

        // ---- hbentryplace --------------------------------------------------------------------------------------------------

        static bool sBtfNoSpot;
        static void BtfNextEntryFails() { sBtfNoSpot = true; }  // forced repro only: the next search counts as failed

        public class BtfEntryHook
        {
            public bool PlaceHook(Sim sim)
            {
                bool r = !sBtfNoSpot && PlaceOrig(sim);
                sBtfNoSpot = false;
                if (r) return true;
                try
                {
                    HouseboatJig j = ((Houseboat)(object)this).GetHouseboatJig();
                    if (j == null || !BtfTry("hbentryplace", kBtfEntry)) return r;
                    Vector3 at = j.GetPositionOfSlot(Slot.RoutingSlot_2);
                    sim.SetPosition(at);
                    sim.SetForward(-j.GetForwardOfSlot(Slot.RoutingSlot_2));
                    BtfDone((sim.Position - at).LengthSqr() < 1f, kBtfEntry);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBtfEntry + 2]++; }
                return r;
            }
            public bool PlaceOrig(Sim sim) { return false; }
        }

        // ---- hbautopilotload -----------------------------------------------------------------------------------------------

        delegate void BtfVoidFn();
        delegate void BtfStatusFn(Houseboat.Status s);
        delegate void BtfKillFn(ObjectGuid id);
        const int kBtfLooks = 5;  // one look each five sim-minutes: longer than EA's own longest hold (FreezeHouseboatMovement, 15 minutes)
        static readonly Dictionary<ulong, Vector3> sBtfAt = new Dictionary<ulong, Vector3>();
        static int sBtfLook, sBtfRound;

        static void BtfWorldLoaded(object sender, EventArgs e) { BtfWatchAutopilots(); }

        // Starts the looks (world load; also from the forced repro).
        public static void BtfWatchAutopilots()
        {
            sBtfAt.Clear();
            sBtfLook = 0;
            sBtfRound = 0;
            BtfNextLook();
        }

        static void BtfNextLook()
        {
            if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(5f, TimeUnit.Minutes, BtfAlarm, "Ts3Fixes.hbautopilotload", Sims3.Gameplay.Utilities.AlarmType.NeverPersisted, null);
        }

        static void BtfAlarm() { Simulator.AddObject(new LoopTask(BtfLook)); }

        static void BtfLook()
        {
            sBtfLook++;
            bool again = false;
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                try
                {
                    if (h == null || h.HasBeenDestroyed || !h.IsAutopiloting) continue;
                    ulong id = h.ObjectId.Value;
                    if (sBtfLook == 1) { sBtfAt[id] = h.Position; again = true; continue; }
                    Vector3 was;
                    if (!sBtfAt.TryGetValue(id, out was)) continue;  // sent off after the first look: it has its worker
                    Sim d = h.GetDriver();
                    DateAndTime safe = (DateAndTime)sBtfSafe.GetValue(h);
                    bool dead = BtfDead(true, (h.Position - was).LengthSqr() > 0.01f, safe != DateAndTime.Invalid && safe > SimClock.CurrentTime(), d != null && !d.HasBeenDestroyed && d.Posture is Helm.HelmPosture);
                    if (!dead) { sBtfAt.Remove(id); continue; }
                    if (sBtfLook < kBtfLooks) { again = true; continue; }
                    if (!BtfTry("hbautopilotload", kBtfAuto)) continue;
                    BtfRestart(h, sBtfRound == 0);
                    again = true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBtfAuto + 2]++; }
            }
            if (sBtfLook >= kBtfLooks) { sBtfLook = 0; sBtfAt.Clear(); if (++sBtfRound > 1) again = false; }  // a second round: what still does not move is stopped
            if (again) BtfNextLook();
        }

        // EA's own Houseboat.DoReset, without the part that resets the Sims who use the boat; then the same goals again, in EA's worker.
        static void BtfRestart(Houseboat h, bool go)
        {
            IList old = (IList)sBtfRoutes.GetValue(h);
            bool stop = (bool)sBtfStop.GetValue(h);
            ((BtfKillFn)Bind(typeof(BtfKillFn), null, sBtfKill))(h.ObjectId);  // a worker that is still there would steer against the new one
            if (h.RoutingComponent != null) h.RoutingComponent.OnReset();
            sBtfDriver.SetValue(h, null);
            sBtfRoute.SetValue(h, null);
            if (h.CurrentStatus == Houseboat.Status.Routing) ((BtfStatusFn)Bind(typeof(BtfStatusFn), h, sBtfStatus))(Houseboat.Status.StationaryAtSea);
            ((BtfVoidFn)Bind(typeof(BtfVoidFn), h, sBtfFoot))();
            Gangway g = h.GetPortGangway();
            if (g != null) g.DisableDockingFootprint();  // the lost worker's finally
            ((BtfVoidFn)Bind(typeof(BtfVoidFn), h, sBtfForget))();
            bool ok = !h.IsAutopiloting && h.CurrentRoute == null;
            if (go)
                foreach (object r in old)
                {
                    bool cancellable = (bool)r.GetType().GetProperty("Cancellable", kBtfAll).GetValue(r, null);
                    if (!stop || !cancellable) sBtfAdd.Invoke(h, new object[] { r });  // not hooked; starts the worker, does not sleep
                }
            BtfDone(ok, kBtfAuto);
            DiagLine("hbautopilotload: a houseboat that lost its autopilot at the load " + (go ? "goes on to its goals (" + old.Count + ")" : "stopped where it is"));
        }
    }
}
