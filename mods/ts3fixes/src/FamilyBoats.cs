using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // A family and its boat (docs/11100). Eight switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   gohomeboat       [98000-98002] "Go Home" after a boat trip takes the passengers along although a car stands at home
    //   boathomereturn   [98003-98005] the boat of a Sim who came home another way comes home too
    //   boathomepark     [98006-98008] a boat in the pocket is moored at home when a post is free; [98024] no mooring post after EA's Park (back in the pocket, no error)
    //   boatreboard      [98009-98011] a driver who swims beside his occupied boat climbs back in before a trip by boat
    //   diveboatwait     [98012-98014] the boat, its passengers and the claim wait while the driver dives or windsurfs
    //   boatkidshome     [98015-98017] who waits in a boat whose driver does not come back gets home
    //   shorehouseboat   [98018-98020] "Return to Shore" goes to the houseboat the boat came from
    //   npcboatowner     [98021-98023] the new boat of an NPC belongs to his home from the first trip on
    public static partial class Fixes
    {
        const int kFmbHome = 98000, kFmbReturn = 98003, kFmbPark = 98006, kFmbBoard = 98009, kFmbDive = 98012, kFmbKids = 98015, kFmbShore = 98018, kFmbOwner = 98021, kFmbNoPost = 98024;
        const BindingFlags kFmbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FmbDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FmbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FmbDone(string sw, bool there, int would)
        {
            if (there) PatchCounters()[would + 1]++;
            else FmbError(sw, would, "the changed state is not there");
        }

        static readonly Dictionary<string, bool> sFmbSaid = new Dictionary<string, bool>();

        // Each kind of text once per game start, in ts3native.log.
        static void FmbSay(string kind, string line)
        {
            if (sFmbSaid.ContainsKey(kind)) return;
            sFmbSaid[kind] = true;
            DiagLine(line);
        }

        static void FmbError(string sw, int would, string what)
        {
            PatchCounters()[would + 2]++;
            FmbSay(sw + what, sw + ": error: " + what);
        }

        static void FmbThrew(string sw, int would, Exception e)
        {
            PatchCounters()[would + 2]++;
            FmbSay(sw + e.GetType().Name, sw + ": threw " + e);
        }

        static bool FmbHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate bool FmbNearFn(Sim a, Houseboat houseboat);
        static readonly Type sFmbHere = typeof(Boat).Assembly.GetType("Sims3.Gameplay.Objects.Vehicles.BoatHere");
        static readonly FieldInfo sFmbSwimBack = sFmbHere != null ? sFmbHere.GetField("kDistanceAttemptToSwimBackToReservedBoat", kFmbAll) : null,
            sFmbDiveTime = typeof(ScubaDiving).GetField("kDiveTimePerLevel", kFmbAll), sFmbSwimmer = typeof(SwimmingInPool).GetField("mSim", kFmbAll);
        static readonly MethodInfo sFmbNear = typeof(Boat).GetMethod("RouteBoatNearHouseboat", kFmbAll, null, new Type[] { typeof(Sim), typeof(Houseboat) }, null);

        static void ApplyFamilyBoats()
        {
            if (ShortcutOn("gohomeboat") || ShortcutOn("boatreboard"))  // boatreboard: who sits in the boat is no follower
                Patch(typeof(Sim), "MakeSimGoHome", new Type[] { typeof(Sim), typeof(bool), typeof(InteractionPriority), typeof(Sim.WalkStyle), typeof(Sims3.Gameplay.Autonomy.Callback), typeof(Sims3.Gameplay.Autonomy.Callback), typeof(Sims3.Gameplay.Autonomy.Callback) },
                    typeof(FmbHomeHook), "HomeHook", "HomeOrig");
            if (ShortcutOn("boathomereturn") || ShortcutOn("boathomepark"))
            {
                World.OnWorldLoadFinishedEventHandler -= FmbWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += FmbWorldLoaded;
            }
            if (ShortcutOn("boatreboard") && FmbHave("boatreboard", sFmbSwimBack, "BoatHere.kDistanceAttemptToSwimBackToReservedBoat"))
                Patch(typeof(Sim), "GetOwnedAndUsableBoat", new Type[] { typeof(Lot), typeof(bool), typeof(List<Sim>), typeof(bool).MakeByRefType() }, typeof(FmbAskHook), "AskHook", "AskOrig");
            if (ShortcutOn("boatreboard") && sFmbSwimBack != null)
                Patch(typeof(SimRoutingComponent), "DoRoute", new Type[] { typeof(Route) }, typeof(FmbRouteHook), "RouteHook", "RouteOrig");
            if (ShortcutOn("boatkidshome") && FmbHave("boatkidshome", sFmbDiveTime, "ScubaDiving.kDiveTimePerLevel") && FmbHave("boatkidshome", sFmbSwimBack, "BoatHere.kDistanceAttemptToSwimBackToReservedBoat"))
            {
                World.OnWorldLoadFinishedEventHandler -= FmbWaitersLoaded;
                World.OnWorldLoadFinishedEventHandler += FmbWaitersLoaded;
                sFmbWatching = true;
            }
            if ((ShortcutOn("diveboatwait") || ShortcutOn("boatkidshome")) && FmbHave("diveboatwait", sFmbSwimmer, "SwimmingInPool.mSim"))
                Patch(typeof(SwimmingInPool), "OnExitPosture", Type.EmptyTypes, typeof(FmbExitHook), "ExitHook", "ExitOrig");
            if (ShortcutOn("shorehouseboat") && FmbHave("shorehouseboat", sFmbNear, "Boat.RouteBoatNearHouseboat"))
                Patch(typeof(Boat.ReturnToShore), "Run", Type.EmptyTypes, typeof(FmbShoreHook), "RunHook", "RunOrig");
            if (ShortcutOn("npcboatowner"))
                Patch(typeof(Sim), "GetNpcBoat", Type.EmptyTypes, typeof(FmbOwnerHook), "BoatHook", "BoatOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // boathomereturn: take the idle boat home? Not one that is home, used, waited for by a swimmer, or needed by a driver of the family who is still there.
        internal static bool FmbBring(bool ownedByHome, bool pocket, bool atHome, bool used, bool swimmers, bool driverThere) { return ownedByHome && !pocket && !atHome && !used && !swimmers && !driverThere; }

        // boathomepark: moor the boat in the pocket? Not one the Sim already carried when he left home, nor an NPC's made-up boat.
        internal static bool FmbMoor(bool boat, bool ownedByHome, bool generated, bool flagged, bool carriedFromHome, bool postFree) { return boat && ownedByHome && !generated && !flagged && !carriedFromHome && postFree; }

        // boatkidshome: 0 wait, 1 park the empty boat, 2 an able passenger takes the helm, 3 the children go home.
        internal static int FmbNext(bool passengers, bool able, bool driverInWater, float minutesAway, float longestDive)
        {
            if (!passengers) return driverInWater ? 0 : 1;
            if (driverInWater && minutesAway < longestDive) return 0;
            if (able) return driverInWater ? 0 : 2;
            return 3;
        }

        // boatreboard: does the boat have seats for these followers? seated = how many of them sit in it already.
        internal static bool FmbFits(int seats, int taken, int followers, int seated) { return followers - seated <= seats - taken; }

        // ---- shared ------------------------------------------------------------------------------------------------------

        static bool FmbSeated(Sim s, Boat b) { return s != null && s.Posture is SittingInBoat && s.Posture.Container == b; }

        // In the sea, on a dive or on a windsurfing board: he comes back to his boat.
        static bool FmbInWater(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return false;
            SwimmingInPool sw = s.Posture as SwimmingInPool;
            return sw != null && sw.ContainerIsOcean || s.Posture is ScubaDiving || s.Posture is SittingInBoat && s.Posture.Container is WindSurfboard;
        }

        static bool FmbNearBoat(Sim s, Boat b)
        {
            float d = (float)sFmbSwimBack.GetValue(null);  // EA: "the distance below which a sim will attempt to swim to their boat" (shipped 50)
            return (s.Position - b.Position).LengthSqr() < d * d;
        }

        static bool FmbSwimmers(BoatOwnable b, ulong except)
        {
            ulong d = b.DriverInTheWaterSimId;
            if (d != 0 && d != except && FmbInWater(SimDescription.GetCreatedSim(d))) return true;
            if (b.PassengersInTheWater != null)
                foreach (ulong id in b.PassengersInTheWater.Keys)
                    if (id != except && FmbInWater(SimDescription.GetCreatedSim(id))) return true;
            return false;
        }

        // An order of the player, or anything else that is not a choice of the Sim's own.
        static bool FmbOrdered(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && !i.Autonomous) return true;
            return false;
        }

        // ---- gohomeboat --------------------------------------------------------------------------------------------------

        static void FmbGoHome(Sim sim)
        {
            try
            {
                if (sim == null || sim.LotHome == null || sim.LotCurrent == sim.LotHome) return;
                GoHome g = null;
                foreach (InteractionInstance i in sim.InteractionQueue.InteractionList)
                {
                    GoHome h = i as GoHome;
                    if (h != null && h != sim.CurrentInteraction && h.Target == sim.LotHome) g = h;
                }
                BoatOwnable b = sim.GetReservedBoat() as BoatOwnable;
                if (g == null || b == null || b.HasBeenDestroyed || b.Driver == sim) return;
                // who sits in the boat goes where the boat goes; as a follower he would be sent into the water to meet the driver
                if (g.SimFollowers != null) g.SimFollowers.RemoveAll(delegate(Sim f) { return FmbSeated(f, b); });
                // EA has its list; and at sea the boat itself calls the swimmers around it when it starts
                if (g.SimFollowers != null && g.SimFollowers.Count > 0 || sim.LotCurrent == null || sim.LotCurrent.IsWorldLot) return;
                List<Sim> l = b.GetSimsThatGoHomeWithActor(sim);
                l.RemoveAll(delegate(Sim f) { return f == null || f == sim || f.HasBeenDestroyed || FmbSeated(f, b) || f.LotHome != sim.LotHome; });
                if (l.Count == 0 || !FmbTry("gohomeboat", kFmbHome)) return;
                g.SimFollowers = l;
                FmbDone("gohomeboat", g.SimFollowers.Count > 0, kFmbHome);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { FmbThrew("gohomeboat", kFmbHome, e); }
        }

        public class FmbHomeHook
        {
            public static bool HomeHook(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, Sims3.Gameplay.Autonomy.Callback startedCallback, Sims3.Gameplay.Autonomy.Callback completedCallback, Sims3.Gameplay.Autonomy.Callback failedCallback)
            {
                bool r = HomeOrig(sim, drivenSimsGoHomeWith, priority, walkStyle, startedCallback, completedCallback, failedCallback);
                if (r && drivenSimsGoHomeWith) FmbGoHome(sim);
                return r;
            }
            public static bool HomeOrig(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, Sims3.Gameplay.Autonomy.Callback startedCallback, Sims3.Gameplay.Autonomy.Callback completedCallback, Sims3.Gameplay.Autonomy.Callback failedCallback) { return false; }
        }

        // ---- boathomereturn, boathomepark ----------------------------------------------------------------------------------

        static Sim.OnLotChanged sFmbListener;
        static readonly Dictionary<ulong, List<ulong>> sFmbCarried = new Dictionary<ulong, List<ulong>>();  // Sim -> boats in his inventory when he last left home
        static readonly Dictionary<ulong, bool> sFmbNoPost = new Dictionary<ulong, bool>();  // boats that got no post at the last homecoming: one try, then none until the Sim's next trip

        static void FmbWorldLoaded(object sender, EventArgs e)
        {
            sFmbCarried.Clear();
            sFmbNoPost.Clear();
            if (sFmbListener != null) Sim.OnLotChangedEvent -= sFmbListener;
            sFmbListener = FmbLotChanged;
            Sim.OnLotChangedEvent += sFmbListener;
        }

        // The boats in the pocket. Not EA's FindAll<IOwnableVehicle, BoatOwnable>: in the game its list held a vehicle that is no boat
        // (free play of 12-23: 588 InvalidCastExceptions), although EA's code asks "obj is U".
        static List<BoatOwnable> FmbPocket(Sim sim)
        {
            List<BoatOwnable> boats = new List<BoatOwnable>();
            foreach (IOwnableVehicle v in sim.Inventory.FindAll<IOwnableVehicle>(false))
            {
                BoatOwnable b = v as BoatOwnable;
                if (b != null) boats.Add(b);
            }
            return boats;
        }

        static void FmbLotChanged(Sim sim, Lot oldLot, Lot newLot)
        {
            Lot home = sim != null && !sim.HasBeenDestroyed && !sim.IsPet && sim.Inventory != null ? sim.LotHome : null;
            if (home == null || oldLot == null || oldLot == newLot || oldLot != home && newLot != home) return;
            ulong id = sim.ObjectId.Value;
            if (oldLot == home)
            {
                sFmbCarried.Remove(id);
                try
                {
                    List<ulong> with = new List<ulong>();
                    foreach (BoatOwnable b in FmbPocket(sim))
                        if (!sFmbNoPost.Remove(b.ObjectId.Value)) with.Add(b.ObjectId.Value);  // a new trip: a boat that got no post has its next try when he is back
                    sFmbCarried[id] = with;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { FmbThrew("boathomepark", kFmbPark, e); }
                return;
            }
            List<ulong> carried;
            sFmbCarried.TryGetValue(id, out carried);
            sFmbCarried.Remove(id);
            try { FmbReturn(sim, home); }
            catch (ResetException) { throw; }
            catch (Exception e) { FmbThrew("boathomereturn", kFmbReturn, e); }
            try { FmbMoorLater(sim, home, carried); }
            catch (ResetException) { throw; }
            catch (Exception e) { FmbThrew("boathomepark", kFmbPark, e); }
        }

        // A Sim of the family, other than this one, who can take the helm and is still on the lot where the boat lies.
        static bool FmbDriverThere(Sim not, Lot at)
        {
            if (at == null || at.IsWorldLot || not.Household == null) return false;
            foreach (Sim s in not.Household.Sims)
                if (s != null && s != not && !s.HasBeenDestroyed && s.LotCurrent == at && s.SimDescription.TeenOrAbove) return true;
            return false;
        }

        // EA's lines for the reserved car in Sim.InternalOnSetLotCurrent, for the reserved boat.
        static void FmbReturn(Sim sim, Lot home)
        {
            BoatOwnable b = sim.GetReservedBoat() as BoatOwnable;
            if (b == null || b.HasBeenDestroyed || b is WindSurfboard) return;
            if (!FmbBring(b.GetOwnerLot() == home, b.InInventory, b.LotCurrent == home, b.InUse || b.HasAnyOccupants(), FmbSwimmers(b, sim.SimDescription.SimDescriptionId), FmbDriverThere(sim, b.LotCurrent)) || !FmbTry("boathomereturn", kFmbReturn)) return;
            b.Park(home, sim);
            sim.SetReservedBoat(null);
            FmbDone("boathomereturn", b.InInventory || b.Parent is MooringPost && b.LotCurrent == home, kFmbReturn);
        }

        static bool FmbMoorNow(Sim sim, Lot home, List<ulong> carried, BoatOwnable b)
        {
            if (b.HasBeenDestroyed || !sim.Inventory.Contains(b) || sFmbNoPost.ContainsKey(b.ObjectId.Value)) return false;
            MooringPost[] posts = Sims3.Gameplay.Queries.GetObjects<MooringPost>(home);
            MooringPost own = BoatOwnable.GetReservedMooringPost(posts, b);
            bool free = own != null ? own.GetParkedBoat() == null : BoatOwnable.GetClosestUnreservedMooringPost(posts, b) != null;
            return FmbMoor(!(b is WindSurfboard), b.GetOwnerLot() == home, b.GeneratedOwnableForNpc, b.PendingUse, carried != null && carried.Contains(b.ObjectId.Value), free);
        }

        // The mooring runs in a task of its own: EA's MooringPost.ParkVehicle pushes Sims off the footprint and waits for them,
        // and the event comes from the middle of Sim.InternalOnSetLotCurrent.
        static void FmbMoorLater(Sim sim, Lot home, List<ulong> carried)
        {
            List<BoatOwnable> boats = null;
            foreach (BoatOwnable b in FmbPocket(sim))
            {
                if (!FmbMoorNow(sim, home, carried, b)) continue;
                if (boats == null) boats = new List<BoatOwnable>();
                boats.Add(b);
            }
            if (boats == null) return;
            Simulator.AddObject(new LoopTask(delegate
            {
                foreach (BoatOwnable b in boats)
                {
                    try { FmbMoorOne(sim, home, carried, b); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { FmbThrew("boathomepark", kFmbPark, e); }
                }
            }));
        }

        // One try. A boat that is not at a post afterwards goes back into the pocket and stays there until the Sim's next trip.
        static void FmbMoorOne(Sim sim, Lot home, List<ulong> carried, BoatOwnable b)
        {
            // the task starts later: everything is asked again
            if (sim.HasBeenDestroyed || sim.Inventory == null || sim.LotHome != home || sim.LotCurrent != home || !FmbMoorNow(sim, home, carried, b) || !FmbTry("boathomepark", kFmbPark)) return;
            bool hadPost = BoatOwnable.GetReservedMooringPost(Sims3.Gameplay.Queries.GetObjects<MooringPost>(home), b) != null;
            if (!sim.Inventory.TryToRemove(b)) return;
            bool threw = true;
            try
            {
                b.Park(home, sim);  // EA: the post, else back into the inventory
                threw = false;
            }
            finally
            {
                if (!b.HasBeenDestroyed && !(b.Parent is MooringPost)) FmbBackInPocket(sim, home, b, hadPost, threw);
                else if (!threw) FmbDone("boathomepark", !b.HasBeenDestroyed, kFmbPark);
            }
        }

        static void FmbBackInPocket(Sim sim, Lot home, BoatOwnable b, bool hadPost, bool threw)
        {
            sFmbNoPost[b.ObjectId.Value] = true;
            string at = b.Parent != null ? b.Parent.GetType().Name : b.InInventory ? "pocket" : "none";
            MooringPost post = hadPost ? null : BoatOwnable.GetReservedMooringPost(Sims3.Gameplay.Queries.GetObjects<MooringPost>(home), b);
            if (post != null && post.GetParkedBoat() == null) post.UnReserveSpot(b);
            if (!b.InInventory && (sim.HasBeenDestroyed || sim.Inventory == null || !sim.Inventory.TryToAdd(b))) FmbError("boathomepark", kFmbPark, "the boat does not go back into the pocket");
            if (threw) return;  // the caller counts it
            PatchCounters()[kFmbNoPost]++;
            FmbSay("boathomepark no post", "boathomepark: no mooring post after Park: " + b.GetType().Name + ", parent " + at + "; back in the pocket " + b.InInventory);
        }

        // ---- boatreboard ---------------------------------------------------------------------------------------------------

        // The boat this Sim jumped off as its driver, when others sit in it, nobody took the helm and he swims in the sea. Else null.
        static BoatMultipleOccupancy FmbWaiting(Sim s)
        {
            SwimmingInPool sw = s != null ? s.Posture as SwimmingInPool : null;
            if (sw == null || !sw.ContainerIsOcean) return null;
            BoatMultipleOccupancy b = s.GetReservedBoat() as BoatMultipleOccupancy;
            return b != null && !b.HasBeenDestroyed && b.Driver == null && b.Parent == null && !b.InInventory && b.DriverInTheWaterSimId == s.SimDescription.SimDescriptionId && b.Passengers.Length > 0 ? b : null;
        }

        static bool FmbRoom(BoatMultipleOccupancy b, List<Sim> followers)
        {
            if (followers == null) return true;
            int seated = 0;
            foreach (Sim f in followers)
            {
                if (FmbSeated(f, b)) seated++;
                else if (!b.CanSimUseBoatAsPassenger(f)) return false;
            }
            return FmbFits(b.GetMaxNumPassengers(), b.Passengers.Length, followers.Count, seated);
        }

        public class FmbAskHook
        {
            public Boat AskHook(Lot lot, bool bAddPending, List<Sim> followers, ref bool disallowedOnlyTemporary)
            {
                BoatMultipleOccupancy mine = null;
                Sim s = (Sim)(object)this;
                try
                {
                    // bAddPending: the trip itself, EA's answer stands (the way back into the boat was tried before the route began)
                    if (!bAddPending) mine = FmbWaiting(s);
                    if (mine != null && !FmbTry("boatreboard", kFmbBoard)) mine = null;
                    if (mine != null)
                    {
                        Sim.ISelectVehicleInteraction picked = s.CurrentInteraction as Sim.ISelectVehicleInteraction;
                        if ((picked == null || !(picked.SelectedVehicle is Boat)) && FmbNearBoat(s, mine) && FmbRoom(mine, followers)) return mine;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { FmbThrew("boatreboard", kFmbBoard, e); }
                Boat r = AskOrig(lot, bAddPending, followers, ref disallowedOnlyTemporary);
                if (mine != null && s.GetReservedBoat() == null && !mine.HasBeenDestroyed && mine.Driver == null)
                {
                    s.SetReservedBoat(mine);  // it was only a question: the boat stays his
                    mine.DriverInTheWaterSimId = s.SimDescription.SimDescriptionId;
                }
                return r;
            }
            public Boat AskOrig(Lot lot, bool bAddPending, List<Sim> followers, ref bool disallowedOnlyTemporary) { return null; }
        }

        static bool FmbByBoat(Route r)
        {
            uint n = r.GetNumPaths();
            for (uint i = 0u; i < n; i++) if (r.GetPathData(i).PathType == PathType.BoatPath) return true;
            return false;
        }

        // Before a route that needs a boat: EA's own way back into it (BoatHere does the same for "Boat Here"), then the same route
        // goes on from the boat, with the options EA sets after a boarding on the way (GetInBoatRouteAction).
        static void FmbReboard(SimRoutingComponent rc, Route r)
        {
            try
            {
                Sim s = rc.OwnerSim;
                BoatMultipleOccupancy b = FmbWaiting(s);
                if (b == null || r == null || s.CurrentInteraction is Boat.BoardBoat || s.CurrentInteraction is ITransitionForcesGetOutIntoWater || !r.PlanResult.Succeeded() || !FmbNearBoat(s, b) || !FmbByBoat(r) || !Simulator.CheckYieldingContext(false)) return;
                if (b.RoutingComponent == null || b.RoutingComponent.IsRouting || !FmbTry("boatreboard", kFmbBoard)) return;
                if (!b.RouteToAndGetIn(s, true, true, false))
                {
                    if (!s.HasExitReason(ExitReason.CancelExternal)) { FmbError("boatreboard", kFmbBoard, "no way back into the boat"); s.RemoveExitReason(ExitReason.RouteFailed); }
                    return;  // cancelled, or no way to the boat: EA's code runs
                }
                r.FollowerAgeGenderSpecies = (uint)b.GetBoatSpecies();
                r.Follower = b.Proxy;
                r.SetOption2(Route.RouteOption2.EnablePlanningAsBoat, true);
                r.SetOption2(Route.RouteOption2.BeginAsBoat, true);
                r.SetOption2(Route.RouteOption2.UseFollowerStartOrientation, b.UsesTurnHelperFootprint());
                r.SetOption(Route.RouteOption.RouteAsGhost, false);
                r.ReplanFromPoint(b.PositionOnFloor);
                FmbDone("boatreboard", b.Driver == s, kFmbBoard);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { FmbThrew("boatreboard", kFmbBoard, e); }
        }

        public class FmbRouteHook
        {
            public bool RouteHook(Route r)
            {
                FmbReboard((SimRoutingComponent)(object)this, r);
                return RouteOrig(r);
            }
            public bool RouteOrig(Route r) { return false; }
        }

        // ---- diveboatwait ----------------------------------------------------------------------------------------------------

        // A dive or windsurfing ends the swim posture, but the Sim comes back up to his boat.
        static bool FmbComesBack(InteractionInstance i) { return i is ScubaDive || i is WindSurfboard.GoWindsurfing; }

        public class FmbExitHook
        {
            // EA's code for a driver who goes ashore runs only while the Sim has a reserved boat. For a dive it is taken away for this
            // one call, so neither EA nor boatdriverhandoff (docs/2644) sees it, and given back.
            public void ExitHook()
            {
                Sim s = null;
                BoatOwnable b = null;
                bool dive = false;
                int seats = 0;
                try
                {
                    SwimmingInPool sw = (SwimmingInPool)(object)this;
                    s = sFmbSwimmer.GetValue(sw) as Sim;
                    b = s != null && s.SimDescription != null && sw.ContainerIsOcean ? s.GetReservedBoat() as BoatOwnable : null;
                    if (b != null && (b.HasBeenDestroyed || b.Driver != null || b.DriverInTheWaterSimId != s.SimDescription.SimDescriptionId)) b = null;
                    if (b != null && b.Passengers != null) seats = b.Passengers.Length;
                    // passengers wait only while boatkidshome watches over them: nobody is left at sea for good
                    dive = b != null && FmbComesBack(s.CurrentInteraction) && (seats == 0 || sFmbWatching) && FmbTry("diveboatwait", kFmbDive);
                    if (dive) s.SetReservedBoat(null);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { FmbThrew("diveboatwait", kFmbDive, e); dive = false; }
                try { ExitOrig(); }
                finally { if (dive && !b.HasBeenDestroyed) s.SetReservedBoat(b); }
                try
                {
                    if (dive) FmbDone("diveboatwait", !b.HasBeenDestroyed && s.GetReservedBoat() == b && b.DriverInTheWaterSimId == s.SimDescription.SimDescriptionId && (b.Passengers != null ? b.Passengers.Length : 0) == seats, kFmbDive);
                    if (b != null) FmbWatch(b);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { FmbThrew("diveboatwait", kFmbDive, e); }
            }
            public void ExitOrig() { }
        }

        // ---- boatkidshome ----------------------------------------------------------------------------------------------------

        class FmbWait { public BoatOwnable Boat; public DateAndTime Since; public int Missed; public DateAndTime Sent = DateAndTime.Invalid; }
        const float kFmbLookMinutes = 10f, kFmbAgainMinutes = 60f;  // how often our own look runs; how long a cancelled way home rests
        static readonly List<FmbWait> sFmbWaits = new List<FmbWait>();
        static bool sFmbWatching, sFmbLooking;

        static void FmbWaitersLoaded(object sender, EventArgs e)
        {
            sFmbWaits.Clear();
            sFmbLooking = false;
            foreach (BoatOwnable b in Sims3.Gameplay.Queries.GetObjects<BoatOwnable>())
                if (b != null && !b.HasBeenDestroyed && b.Driver == null && b.Parent == null && !b.InInventory && (b.DriverInTheWaterSimId != 0 || b.HasAnyOccupants())) FmbWatch(b);
        }

        public static void FmbWatch(BoatOwnable b)
        {
            if (!sFmbWatching || b == null || b.HasBeenDestroyed || b.InInventory || b.Parent != null) return;
            FmbWait w = null;
            foreach (FmbWait x in sFmbWaits) if (x.Boat == b) w = x;
            if (w == null) { w = new FmbWait(); w.Boat = b; sFmbWaits.Add(w); }
            w.Since = SimClock.CurrentTime();
            w.Missed = 0;
            if (!sFmbLooking) FmbNextLook();
        }

        static void FmbNextLook()
        {
            sFmbLooking = AlarmManager.Global != null;
            if (sFmbLooking) AlarmManager.Global.AddAlarm(kFmbLookMinutes, TimeUnit.Minutes, FmbAlarm, "Ts3Fixes.boatkidshome", Sims3.Gameplay.Utilities.AlarmType.NeverPersisted, null);
        }

        static void FmbAlarm() { Simulator.AddObject(new LoopTask(delegate { FmbLook(); sFmbLooking = false; if (sFmbWaits.Count > 0) FmbNextLook(); })); }

        // One look at every boat that waits for its driver (also from the forced repro).
        public static void FmbLook()
        {
            foreach (FmbWait w in new List<FmbWait>(sFmbWaits))
            {
                try { if (!FmbLookAt(w)) sFmbWaits.Remove(w); }
                catch (ResetException) { throw; }
                catch (Exception e) { FmbThrew("boatkidshome", kFmbKids, e); sFmbWaits.Remove(w); }
            }
        }

        static float FmbLongestDive()
        {
            float m = 0f;
            foreach (float f in (float[])sFmbDiveTime.GetValue(null)) if (f > m) m = f;  // shipped 120 to 420 sim-minutes by skill level
            return m;
        }

        // false = no need to watch this boat any more
        static bool FmbLookAt(FmbWait w)
        {
            BoatOwnable b = w.Boat;
            if (b == null || b.HasBeenDestroyed || b.Driver != null || b.InInventory || b.Parent != null) return false;
            Sim[] ps = b.Passengers ?? new Sim[0];
            ulong id = b.DriverInTheWaterSimId;
            // empty and nobody's: only a boat whose children we sent home is still ours to bring home (EA forgets the driver when he goes ashore)
            if (ps.Length == 0 && id == 0 && w.Sent == DateAndTime.Invalid) return false;
            Sim d = id != 0 ? SimDescription.GetCreatedSim(id) : null;
            bool water = FmbInWater(d);
            if (water && d.Posture is SwimmingInPool && FmbNearBoat(d, b)) w.Since = SimClock.CurrentTime();  // he is back
            Sim able = null;
            foreach (Sim p in ps) if (p != null && p.IsHuman && p.SimDescription.TeenOrAbove && p.LotHome != null && p.LotHome == b.GetOwnerLot()) { able = p; break; }
            if (ps.Length == 0 && FmbSwimmers(b, id)) water = true;  // a passenger swims beside it: he may want it back
            int act = FmbNext(ps.Length > 0, able != null, water, SimClock.ElapsedTime(TimeUnit.Minutes, w.Since), FmbLongestDive());
            if (act == 0) { w.Missed = 0; return true; }
            if (++w.Missed < 2) return true;  // two looks: never in the middle of a climb ashore
            if (act == 2 && FmbOrdered(able)) return true;  // the player has other plans for him; next look
            if (act == 3 && w.Sent != DateAndTime.Invalid && SimClock.ElapsedTime(TimeUnit.Minutes, w.Sent) < kFmbAgainMinutes) return true;
            if (!FmbTry("boatkidshome", kFmbKids)) return true;
            if (act == 1)
            {
                Lot own = b.GetOwnerLot();
                if (d != null && d.GetReservedBoat() == b) d.SetReservedBoat(null);
                if (own != null && own.Household != null)
                    foreach (Sim s in own.Household.Sims) if (s != null && s.GetReservedBoat() == b) s.SetReservedBoat(null);
                b.Park(b.LotHome ?? own, null);  // EA's park without a driver: a post at home, else a pocket of the household
                FmbDone("boatkidshome", b.InInventory || b.Parent is MooringPost, kFmbKids);  // EA's Park leaves it at sea when nobody can take it
                return false;
            }
            if (act == 2)
            {
                if (able.CurrentInteraction != null)
                {
                    able.AddExitReason(ExitReason.CanceledByScript);
                    for (int n = 0; able.CurrentInteraction != null && n < 30; n++) Simulator.Sleep(30u);  // EA's CancelAndWaitForInteractionToFinish
                }
                if (able.CurrentInteraction != null || b.Driver != null || !FmbSeated(able, b)) return b.Driver == null;
                b.BecomeDriver(able);  // EA's seat change
                if (b.Driver != able) return true;
                b.DriverInTheWaterSimId = 0uL;  // as BoardBoat does when somebody takes over
                if (d != null && d.GetReservedBoat() == b) d.SetReservedBoat(null);
                able.SetReservedBoat(b);
                FmbDone("boatkidshome", true, kFmbKids);
                return false;
            }
            bool sent = false;
            foreach (Sim p in ps)
            {
                if (p == null || p.HasBeenDestroyed || FmbOrdered(p)) continue;
                // EA's Go Home: out of the boat, into the water taxi EA calls for a child without a boat of his own
                if (Sim.MakeSimGoHome(p, false, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior))) sent = true;
            }
            if (sent) { w.Sent = SimClock.CurrentTime(); FmbDone("boatkidshome", true, kFmbKids); }
            return true;  // until the boat is empty and home too
        }

        // ---- shorehouseboat ----------------------------------------------------------------------------------------------------

        // EA's own way from a boat onto a houseboat (GetOutOfBoat with a target aboard). false = not this case, or no way: EA's Run goes on.
        static bool FmbOntoHouseboat(Boat.ReturnToShore i)
        {
            Sim a = i.Actor;
            BoatOwnable b = i.Target as BoatOwnable;
            if (b == null || !FmbSeated(a, b)) return false;
            Lot lot = b.PreviousLot();
            if (lot == null || lot.LotId == 0) lot = a.LotHome;
            Houseboat h = lot != null && lot.IsHouseboatLot() ? lot.GetHouseboat() : null;
            if (h == null || lot.IsResidentialLot && lot != a.LotHome && !a.IsGreetedOnLot(lot) || !FmbTry("shorehouseboat", kFmbShore)) return false;
            if (!((FmbNearFn)Bind(typeof(FmbNearFn), b, sFmbNear))(a, h))
            {
                if (a.HasExitReason(ExitReason.CancelExternal)) return true;  // the player cancelled the way
                a.RemoveExitReason(ExitReason.RouteFailed);
                return false;
            }
            b.GetOutEveryoneOntoHouseboat(b.Occupants, h);
            FmbDone("shorehouseboat", a.LotCurrent == lot && !FmbSeated(a, b), kFmbShore);
            return true;
        }

        public class FmbShoreHook
        {
            public bool RunHook()
            {
                Boat.ReturnToShore i = (Boat.ReturnToShore)(object)this;
                try { if (FmbOntoHouseboat(i)) return !i.Actor.HasExitReason(ExitReason.CancelExternal); }
                catch (ResetException) { throw; }
                catch (Exception e) { FmbThrew("shorehouseboat", kFmbShore, e); }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- npcboatowner --------------------------------------------------------------------------------------------------------

        // Also called by the forced repro, with a boat made as EA makes it (simler90's GetNpcBoat sets the owner itself).
        static void FmbOwn(BoatOwnable b)
        {
            if (b == null || b.GetOwnerLot() != null || b.LotHome == null || !FmbTry("npcboatowner", kFmbOwner)) return;
            b.SetOwnerLot(b.LotHome);  // as EA does later, when the boat first lies in a pocket
            FmbDone("npcboatowner", b.GetOwnerLot() == b.LotHome && b.LotHome != null, kFmbOwner);
        }

        public class FmbOwnerHook
        {
            public Boat BoatHook()
            {
                Boat r = BoatOrig();
                try { FmbOwn(r as BoatOwnable); }
                catch (ResetException) { throw; }
                catch (Exception e) { FmbThrew("npcboatowner", kFmbOwner, e); }
                return r;
            }
            public Boat BoatOrig() { return null; }
        }
    }
}
