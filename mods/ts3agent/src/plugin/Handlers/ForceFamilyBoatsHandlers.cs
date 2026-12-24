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
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11100 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, boats, cars and posts are made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceFamilyBoats()
        {
            Dispatcher.Register("gohomeboat_force", delegate (Args a) { return FmfRun(a, 0); });
            Dispatcher.Register("boathomereturn_force", delegate (Args a) { return FmfRun(a, 1); });
            Dispatcher.Register("boathomepark_force", delegate (Args a) { return FmfRun(a, 2); });
            Dispatcher.Register("boatreboard_force", delegate (Args a) { return FmfRun(a, 3); });
            Dispatcher.Register("diveboatwait_force", delegate (Args a) { return FmfRun(a, 4); });
            Dispatcher.Register("boatkidshome_force", delegate (Args a) { return FmfRun(a, 5); });
            Dispatcher.Register("shorehouseboat_force", delegate (Args a) { return FmfRun(a, 6); });
            Dispatcher.Register("npcboatowner_force", delegate (Args a) { return FmfRun(a, 7); });
        }

        static readonly string[] kFmfSwitch = { "gohomeboat", "boathomereturn", "boathomepark", "boatreboard", "diveboatwait", "boatkidshome", "shorehouseboat", "npcboatowner" };
        static readonly int[] kFmfWould = { 98000, 98003, 98006, 98009, 98012, 98015, 98018, 98021 };
        const BindingFlags kFmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmfBase;
        static bool sFmfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FmfPick(params Sim[] not)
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
        static T FmfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFmfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFmfMade = new List<GameObject>();
        delegate void FmfVoidFn();
        static object FmfGet(object o, Type t, string f) { return t.GetField(f, kFmfAll).GetValue(o); }
        static void FmfSet(object o, Type t, string f, object v) { t.GetField(f, kFmfAll).SetValue(o, v); }
        static Delegate FmfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFmfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FmfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFmfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFmfSims = new Sim[2];
        static BoatOwnable sFmfBoat;
        static Houseboat sFmfHouse;
        static bool sFmfBug, sFmfVoid, sFmfReady, sFmfNoPost;  // sFmfNoPost: boathomepark, a home without a free post
        static GameObject sFmfCar;       // boathomepark: a car in the same pocket (free play of 12-23: such a Sim threw at every homecoming)
        static string sFmfMixed;         // boathomepark: what EA's FindAll with two classes gives for that pocket
        static DateAndTime sFmfLeft;     // boathomepark: when he was sent away again
        static bool sFmfEmpty;  // boatkidshome: EA has forgotten the driver; the boat must come home after the child
        static string sFmfWhat, sFmfFail;
        static Lot sFmfFrom, sFmfReal;  // the lot the first Sim counts as coming from, and the one he is really on
        delegate Boat FmfBoatFn();

        static MethodInfo FmfFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFmfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static bool FmfNpc(Sim s, bool adult)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.Household != null && !s.Household.IsActive && !s.Household.IsTouristHousehold && s.LotHome != null && !s.LotHome.IsHouseboatLot()
                && (adult ? s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder : s.SimDescription.ChildOrAbove) && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsMummy && !s.SimDescription.IsRobot && !s.SimDescription.IsMermaid
                && s.Service == null && s.SimDescription.AssignedRole == null && s.Parent == null && !s.IsSleeping && s.GetObjectInRightHand() == null;
        }

        static void FmfAdult()
        {
            foreach (Sim s in FmfHomeFirst()) { sFmfSims[0] = s; FmfCalm(s); return; }
            throw new McpException("no free adult NPC with a home");
        }

        // Two of one home: the first an adult.
        static void FmfPair()
        {
            Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
            foreach (Sim a in all)
                if (FmfNpc(a, true))
                    foreach (Sim b in all) if (b != a && FmfNpc(b, false) && b.LotHome == a.LotHome) { sFmfSims[0] = a; sFmfSims[1] = b; FmfCalm(a); FmfCalm(b); return; }
            throw new McpException("no two free NPCs of one home");
        }

        // An adult and a child of one home, else of two.
        static void FmfChild()
        {
            Sim any = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (FmfNpc(c, false) && c.SimDescription.Child)
                    foreach (Sim a in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (FmfNpc(a, true) && (a.LotHome == c.LotHome || any == null)) { sFmfSims[0] = any = a; sFmfSims[1] = c; if (a.LotHome == c.LotHome) break; }
            if (any == null) throw new McpException("no free NPC child and adult");
            FmfCalm(sFmfSims[0]); FmfCalm(sFmfSims[1]);
        }

        static void FmfCalm(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", s.SimDescription.SimDescriptionId.ToString() }, { "enabled", false } }));
        }

        static Vector3 FmfSpot(Lot l)
        {
            Vector3 p = l.GetRandomPosition(true, true, TerrainType.LotTerrain | TerrainType.LotFloor);
            return p != Vector3.Invalid ? p : l.EntryPoint();
        }

        static Lot FmfAwayLot()
        {
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && l.IsCommunityLot && !l.IsHouseboatLot() && !l.IsDivingLot && l.CommercialLotSubType != CommercialLotSubType.kEP10_Port) return l;
            throw new McpException("no community lot");
        }

        // SIMULATED: the object counts as on this lot, nobody is moved.
        static void FmfCountsOn(GameObject g, Lot l) { FmfSet(g, typeof(GameObject), "mLotCurrent", l); }

        // SIMULATED homecoming (or leaving): the Sim counts as on lot "from", then EA's own Sim.InternalOnSetLotCurrent runs, which
        // parks the reserved car and tells the listeners. In a task, because EA's Park may wait.
        static void FmfLotChange(Sim s, Lot from, Lot to)
        {
            sFmfReady = false; sFmfFail = null;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try
                {
                    FmfCountsOn(s, from);
                    s.InternalOnSetLotCurrent(to);
                    sFmfReady = true;
                }
                catch (Exception e) { sFmfFail = e.GetType().Name; }
            }));
        }

        static void FmfNeedLotChange()
        {
            if (sFmfFail != null) throw new McpException("setup: EA's lot change threw " + sFmfFail);
            if (!sFmfReady) throw new McpException("setup: EA's lot change has not ended yet");
        }

        // Sims who are at home come first.
        static List<Sim> FmfHomeFirst()
        {
            List<Sim> l = new List<Sim>(), rest = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (FmfNpc(s, true)) (s.LotCurrent == s.LotHome ? l : rest).Add(s);
            l.AddRange(rest);
            return l;
        }

        static BoatOwnable FmfBoat(string name, Vector3 at, Lot owner)
        {
            BoatOwnable b = GlobalFunctions.CreateObjectOutOfWorld(name, ProductVersion.EP10) as BoatOwnable;
            if (b == null) throw new McpException("no " + name + " (Island Paradise missing?)");
            sFmfMade.Add(b);
            b.SetOwnerLot(owner); b.LotHome = owner;
            b.SetPosition(at); b.AddToWorld();
            return b;
        }

        // Somebody whose home has a free mooring post; without one a post is put on the first home.
        static void FmfPostOwner()
        {
            Sim first = null;
            foreach (Sim s in FmfHomeFirst())
            {
                if (first == null) first = s;
                foreach (MooringPost p in Sims3.Gameplay.Queries.GetObjects<MooringPost>(s.LotHome))
                    if (p.ReservedVehicle == null && p.GetParkedBoat() == null) { sFmfSims[0] = s; FmfCalm(s); return; }
            }
            if (first == null) throw new McpException("no free adult NPC with a home");
            MooringPost made = null;
            foreach (string n in new string[] { "MooringPostLand", "mooringPostLand", "MooringPostWater", "mooringPostWater", "MooringPost" })
            {
                made = GlobalFunctions.CreateObjectOutOfWorld(n, ProductVersion.EP10) as MooringPost;
                if (made != null) break;
            }
            if (made == null) throw new McpException("boathomepark_force: no home of an NPC has a free mooring post, and none could be made");
            sFmfMade.Add(made);
            made.SetPosition(FmfSpot(first.LotHome)); made.AddToWorld();
            sFmfSims[0] = first; FmfCalm(first);
        }

        // Somebody whose home has no free mooring post.
        static void FmfNoPostOwner()
        {
            foreach (Sim s in FmfHomeFirst())
            {
                bool free = false;
                foreach (MooringPost p in Sims3.Gameplay.Queries.GetObjects<MooringPost>(s.LotHome)) if (p.ReservedVehicle == null && p.GetParkedBoat() == null) free = true;
                if (!free) { sFmfSims[0] = s; FmfCalm(s); return; }
            }
            throw new McpException("boathomepark_force: every home of a free adult NPC has a free mooring post");
        }

        static Vector3 FmfSeaSpot()
        {
            Vector3 shore, dir;
            if (!BgsShore(sFmfSims[1] != null ? sFmfSims[1].Position : sFmfSims[0].Position, out shore, out dir) && !BgsShore(Util.ActiveSim().Position, out shore, out dir)) throw new McpException("no sea within 400 m of the Sims");
            return shore + dir * 30f;
        }

        static Vector3 FmfDiveSpot()
        {
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsDivingLot) return l.Position;
            throw new McpException("no dive lot in this world (Isla Paradiso needed)");
        }

        // A houseboat that is not the player's, with somebody of its household in the world.
        static void FmfHouseSim()
        {
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                Lot l = h.GetHouseboatLot();
                if (l == null || l.Household == null || l.Household.IsActive || h.CurrentRoute != null || h.IsAutopiloting || h.GetHouseboatJig() == null) continue;
                foreach (Sim s in l.Household.Sims)
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.TeenOrAbove && s.Parent == null && !s.SimDescription.IsMermaid && !s.IsSleeping) { sFmfHouse = h; sFmfSims[0] = s; FmfCalm(s); return; }
            }
            throw new McpException("no houseboat of another household with a Sim in the world");
        }

        // A speedboat at sea with this driver and this passenger; then the driver jumps in when asked. EA's own seat and get-out code.
        static void FmfCrew(Sim driver, Sim passenger, Vector3 at, bool jump)
        {
            Vector3 fwd = Vector3.UnitZ;
            Sim one = driver ?? passenger;
            BoatOwnable b = FmfBoat("BoatSpeedBoat", at, one.LotHome);
            at.y = World.GetSeaLevel();
            if (!GlobalFunctions.FindGoodLocationNearby(b, ref at, ref fwd)) throw new McpException("no spot for the boat at sea");
            b.SetPosition(at); b.SetForward(fwd);
            sFmfBoat = b; sFmfReady = false;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                for (int n = 0; n < 200; n++)
                {
                    if ((driver == null || driver.CurrentInteraction == null && driver.Parent == null) && (passenger == null || passenger.CurrentInteraction == null && passenger.Parent == null)) break;
                    Simulator.Sleep(10u);
                }
                if (driver != null) { driver.SetPosition(at); b.PutInDriver(driver); }
                if (passenger != null) { passenger.SetPosition(at); b.PutInPassenger(passenger); }
                if (jump) b.GetOut(driver, false, true);
                sFmfReady = true;
            }));
        }

        static void FmfNeedCrew(Sim driver, Sim passenger, bool jumped)
        {
            if (!sFmfReady) throw new McpException("the boat is not manned yet");
            if (passenger != null && !(passenger.Posture is SittingInBoat && passenger.Posture.Container == sFmfBoat)) throw new McpException("the passenger is not in the boat (posture " + passenger.Posture.GetType().Name + ")");
            if (driver != null && !jumped && sFmfBoat.Driver != driver) throw new McpException("the driver is not at the helm");
            if (driver != null && jumped && !(driver.Posture is SwimmingInPool && sFmfBoat.DriverInTheWaterSimId == driver.SimDescription.SimDescriptionId)) throw new McpException("the driver does not swim beside his boat (posture " + driver.Posture.GetType().Name + ")");
        }

        static object FmfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmfUndo(); sFmfSet = true; sFmfNoPost = !a.Bool("post", true); sFmfEmpty = a.Bool("empty", false); FmfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmfSet; FmfUndo(); return r; }
            if (!sFmfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 98024) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmfBase = (int[])c.Clone(); FmfTrigger(part, r); return r; }
            if (op == "leave" || op == "left") return FmfLeave(sw, op == "left", c, r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmfWould[part];
            int would = c[ws] - sFmfBase[ws], fixd = c[ws + 1] - sFmfBase[ws + 1], err = c[ws + 2] - sFmfBase[ws + 2];
            bool bug;
            string detail = FmfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            if (sFmfNoPost) verdict = !sFmfVoid && !bug && would == 0 && fixd == 0 && err == 0 && c[98024] == sFmfBase[98024] ? "KEPT" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // boathomepark: he leaves home with a car in the pocket. EA's last line of the lot change sets WhenArrivedOnLot; an exception
        // in our listener would leave out everything after it.
        static object FmfLeave(string sw, bool look, int[] c, Dictionary<string, object> r)
        {
            Sim s = sFmfSims[0];
            if (sw != "boathomepark" || s == null || sFmfCar == null) throw new McpException(sw + "_force: op leave and left are for boathomepark, after trigger");
            if (!look)
            {
                if (s.LotCurrent != s.LotHome || !s.Inventory.Contains(sFmfCar)) throw new McpException("setup: he is not at home with the car in his pocket");
                sFmfBase = (int[])c.Clone(); sFmfLeft = SimClock.CurrentTime();
                FmfLotChange(s, s.LotHome, sFmfFrom);
                return r;
            }
            FmfNeedLotChange();
            bool away = s.LotCurrent != s.LotHome, whole = s.WhenArrivedOnLot >= sFmfLeft;
            int err = c[kFmfWould[2] + 2] - sFmfBase[kFmfWould[2] + 2];
            r["line"] = sw + " leave: away " + away + ", a car in the pocket " + s.Inventory.Contains(sFmfCar) + ", EA's lot change ran to its end " + whole + ", errors " + err + "; verdict: " + (!away ? "VOID" : whole && err == 0 ? "KEPT" : "NOBUG");
            return r;
        }

        static void FmfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmfSwitch[part];
            switch (sw)
            {
                case "gohomeboat":
                {
                    FmfPair();
                    break;
                }
                case "boathomereturn":
                {
                    FmfAdult();
                    break;
                }
                case "boathomepark":
                {
                    if (sFmfNoPost) FmfNoPostOwner(); else FmfPostOwner();
                    break;
                }
                case "boatreboard":
                {
                    FmfPair();
                    FmfCrew(sFmfSims[0], sFmfSims[1], FmfSeaSpot(), true);
                    break;
                }
                case "diveboatwait":
                {
                    FmfPair();
                    FmfCrew(sFmfSims[0], sFmfSims[1], FmfDiveSpot(), true);
                    break;
                }
                case "boatkidshome":
                {
                    FmfChild();
                    FmfCrew(null, sFmfSims[1], FmfSeaSpot(), false);
                    break;
                }
                case "shorehouseboat":
                {
                    FmfHouseSim();
                    Vector3 at = sFmfHouse.GetPositionOfSlot(Slot.RoutingSlot_0) - sFmfHouse.GetForwardOfSlot(Slot.RoutingSlot_0) * 40f;
                    FmfCrew(sFmfSims[0], null, at, false);
                    break;
                }
                case "npcboatowner":
                {
                    FmfAdult();
                    break;
                }
            }
        }

        static void FmfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmfSwitch[part];
            switch (sw)
            {
                case "gohomeboat":
                {
                    Sim a = sFmfSims[0], b = sFmfSims[1];
                    Lot beach = FmfAwayLot(), la = (Lot)FmfGet(a, typeof(GameObject), "mLotCurrent"), lb = (Lot)FmfGet(b, typeof(GameObject), "mLotCurrent");
                    BoatOwnable boat = FmfBoat("BoatSpeedBoat", FmfSpot(beach), a.LotHome);
                    FmfSet(boat, typeof(BoatOwnable), "mPreviousPassengers", new Sim[] { b });  // what the end of the trip to this lot leaves
                    CarOwnable car = GlobalFunctions.CreateObjectOutOfWorld("CarUsed1") as CarOwnable;
                    if (car == null) throw new McpException("setup: no car CarUsed1");
                    sFmfMade.Add(car);
                    car.SetOwnerLot(a.LotHome);
                    Boat hadBoat = a.GetReservedBoat();
                    IOwnableVehicle liked = a.GetPreferredVehicle();
                    try
                    {
                        FmfCountsOn(a, beach); FmfCountsOn(b, beach);
                        a.SetReservedBoat(boat);
                        a.SetPreferredVehicle(car);  // the family's car, as EA's search for a car finds it
                        Vehicle ride = a.GetOwnedAndUsableVehicle(a.LotCurrent);
                        if (ride == null || ride is Boat) throw new McpException("setup: EA finds no car for him (in use " + car.InUse + ", may use it " + a.CanUseVehicleRightNow(car, true, false) + ")");
                        a.InteractionQueue.CancelAllInteractions();
                        foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i is GoHome) throw new McpException("setup: he is going home already");
                        bool ok = Sim.MakeSimGoHome(a, true);  // what the Home button does
                        GoHome g = null;
                        foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i is GoHome) g = (GoHome)i;
                        if (!ok || g == null) throw new McpException("setup: EA gave no Go Home (answer " + ok + ")");
                        int n = g.SimFollowers != null ? g.SimFollowers.Count : 0;
                        sFmfBug = n == 0;
                        sFmfWhat = "SIMULATED: Go Home after a boat trip, EA's search finds a " + ride.GetType().Name + " first: passengers taken along " + n + " of 1";
                    }
                    finally
                    {
                        a.InteractionQueue.CancelAllInteractions();
                        a.SetPreferredVehicle(liked); a.SetReservedBoat(hadBoat);
                        FmfCountsOn(a, la); FmfCountsOn(b, lb);
                    }
                    break;
                }
                case "boathomereturn":
                {
                    Sim a = sFmfSims[0];
                    sFmfReal = a.LotCurrent; sFmfFrom = FmfAwayLot();
                    sFmfBoat = FmfBoat("BoatSpeedBoat", FmfSpot(sFmfFrom), a.LotHome);
                    FmfCountsOn(sFmfBoat, sFmfFrom);
                    a.SetReservedBoat(sFmfBoat);
                    FmfLotChange(a, sFmfFrom, a.LotHome);  // he comes home another way
                    break;
                }
                case "boathomepark":
                {
                    Sim a = sFmfSims[0];
                    sFmfReal = a.LotCurrent; sFmfFrom = FmfAwayLot();
                    sFmfBoat = FmfBoat("BoatSpeedBoat", FmfSpot(sFmfFrom), a.LotHome);
                    sFmfCar = GlobalFunctions.CreateObjectOutOfWorld("CarUsed1") as GameObject;
                    if (!(sFmfCar is IOwnableVehicle) || sFmfCar is BoatOwnable) throw new McpException("setup: no car CarUsed1");
                    sFmfMade.Add(sFmfCar);
                    if (!a.Inventory.TryToAdd(sFmfCar) || !a.Inventory.Contains(sFmfCar)) throw new McpException("setup: the car does not fit the pocket");
                    if (!a.Inventory.TryToAdd(sFmfBoat) || !a.Inventory.Contains(sFmfBoat)) throw new McpException("setup: the boat does not fit the pocket");
                    int all = 0, no = 0;
                    foreach (IOwnableVehicle v in a.Inventory.FindAll<IOwnableVehicle, BoatOwnable>(false)) { all++; if (!(v is BoatOwnable)) no++; }
                    sFmfMixed = "EA's FindAll<IOwnableVehicle, BoatOwnable> gives " + all + ", no boat " + no;
                    FmfLotChange(a, sFmfFrom, a.LotHome);
                    break;
                }
                case "boatreboard":
                {
                    Sim a = sFmfSims[0], b = sFmfSims[1];
                    BoatOwnable boat = sFmfBoat;
                    FmfNeedCrew(a, b, true);
                    sFmfBug = true; sFmfWhat = "the trip has not begun";
                    if (!Sim.MakeSimGoHome(a, true)) throw new McpException("boatreboard_force: Go Home was refused");
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 900; n++)
                        {
                            if (boat.Driver == a) { sFmfBug = false; sFmfWhat = "Go Home beside the own boat with a passenger in it: the driver climbed back in, passenger aboard " + (b.Posture is SittingInBoat); return; }
                            SittingInBoat other = a.Posture as SittingInBoat;
                            if (other != null && other.Container != boat) { sFmfWhat = "Go Home beside the own boat with a passenger in it: the driver left in a " + other.Container.GetType().Name + ", own boat still his " + (a.GetReservedBoat() == boat); return; }
                            Simulator.Sleep(10u);
                        }
                        sFmfWhat = "the driver neither boarded his boat nor another one (posture " + a.Posture.GetType().Name + ")";
                    }));
                    break;
                }
                case "diveboatwait":
                {
                    Sim a = sFmfSims[0], b = sFmfSims[1];
                    BoatOwnable boat = sFmfBoat;
                    FmfNeedCrew(a, b, true);
                    Vector3 was = boat.Position;
                    sFmfBug = true; sFmfWhat = "the dive has not begun";
                    a.BuffManager.RemoveElement(BuffNames.Repressurizing);
                    if (!a.InteractionQueue.Add(Sims3.Gameplay.Scuba.ScubaDive.Singleton.CreateInstance(a, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("diveboatwait_force: the dive was refused");
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 900 && !(a.Posture is ScubaDiving); n++) Simulator.Sleep(10u);
                        if (!(a.Posture is ScubaDiving)) { sFmfWhat = "the driver never went down (posture " + a.Posture.GetType().Name + ")"; sFmfVoid = true; return; }
                        Simulator.Sleep(60u);
                        bool seated = b.Posture is SittingInBoat && b.Posture.Container == boat && !b.InteractionQueue.HasInteractionOfType(Boat.GetOutOfBoat.GetOutIntoWaterSingleton);
                        bool there = !boat.HasBeenDestroyed && !boat.InInventory && (boat.Position - was).LengthSqr() < 4f, his = a.GetReservedBoat() == boat && boat.DriverInTheWaterSimId == a.SimDescription.SimDescriptionId;
                        sFmfBug = !(seated && there && his);
                        sFmfWhat = "the driver dives: passenger still seated " + seated + ", boat still there " + there + ", still his " + his;
                    }));
                    break;
                }
                case "boatkidshome":
                {
                    Sim d = sFmfSims[0], child = sFmfSims[1];
                    FmfNeedCrew(null, child, false);
                    sFmfBoat.DriverInTheWaterSimId = sFmfEmpty ? 0uL : d.SimDescription.SimDescriptionId;  // the driver jumped off and stands somewhere on land
                    MethodInfo watch = FmfFixes("FmbWatch"), look = FmfFixes("FmbLook");
                    watch.Invoke(null, new object[] { sFmfBoat });
                    look.Invoke(null, null); look.Invoke(null, null);
                    bool home = child.InteractionQueue.HasInteractionOfType(GoHome.Singleton);
                    sFmfBug = !home;
                    sFmfWhat = "a child alone in a boat at sea, the driver on land: on the way home " + home;
                    if (!sFmfEmpty) break;
                    BoatOwnable left = sFmfBoat;
                    if (!home) { sFmfVoid = true; break; }
                    sFmfBug = true; sFmfVoid = true; sFmfWhat = "the child has not left the boat and the water yet";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 3000 && (left.HasAnyOccupants() || child.Posture is SwimmingInPool); n++) Simulator.Sleep(10u);
                        if (left.HasAnyOccupants() || child.Posture is SwimmingInPool) return;
                        look.Invoke(null, null); look.Invoke(null, null); look.Invoke(null, null);
                        bool came = left.InInventory || left.Parent is MooringPost;
                        sFmfVoid = false; sFmfBug = !came;
                        sFmfWhat = "the child was sent home and nobody is the boat's driver: the empty boat came home too " + came;
                    }));
                    break;
                }
                case "shorehouseboat":
                {
                    Sim a = sFmfSims[0];
                    BoatOwnable boat = sFmfBoat;
                    Lot lot = sFmfHouse.GetHouseboatLot();
                    FmfNeedCrew(a, null, false);
                    boat.mPreviousLot = lot;  // the trip began on the houseboat
                    sFmfBug = true; sFmfWhat = "the way back has not ended";
                    if (!a.InteractionQueue.Add(Boat.ReturnToShore.Singleton.CreateInstance(boat, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("shorehouseboat_force: Return to Shore was refused");
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 1500 && (n < 20 || a.InteractionQueue.Count > 0); n++) Simulator.Sleep(10u);
                        sFmfBug = a.LotCurrent != lot;
                        sFmfWhat = "Return to Shore in a boat of a houseboat: the Sim ended on the houseboat " + !sFmfBug;
                    }));
                    break;
                }
                case "npcboatowner":
                {
                    Boat made = ((FmfBoatFn)FmfFn(typeof(FmfBoatFn), sFmfSims[0], typeof(Sim), "GetNpcBoat"))();
                    BoatOwnable own = made as BoatOwnable;
                    if (own == null) { if (made != null) made.Destroy(); throw new McpException("npcboatowner_force: this NPC gets a water taxi"); }
                    bool set = own.GetOwnerLot() != null;  // True beside simler90's core mod, or with the switch on
                    own.Destroy();
                    // SIMULATED: a boat as EA's GetNpcBoat leaves it (made for an NPC, home set, no owner), then our hook's own step.
                    BoatOwnable raw = GlobalFunctions.CreateObjectOutOfWorld("BoatSpeedBoat", ProductVersion.EP10) as BoatOwnable;
                    if (raw == null) throw new McpException("setup: no BoatSpeedBoat");
                    sFmfMade.Add(raw);
                    raw.GeneratedOwnableForNpc = true; raw.LotHome = sFmfSims[0].LotHome;
                    if (raw.GetOwnerLot() != null) throw new McpException("setup: the new boat has an owner already");
                    FmfFixes("FmbOwn").Invoke(null, new object[] { raw });
                    bool may = raw.CanBeUsedBy(sFmfSims[0], false);  // EA's question: is the owner lot his home?
                    sFmfBug = !may;
                    sFmfWhat = "SIMULATED: a boat as EA makes it for an NPC: owner set " + (raw.GetOwnerLot() != null) + ", EA lets him use it " + may + "; the installed GetNpcBoat sets the owner " + set;
                    break;
                }
            }
        }

        static string FmfRead(int part, out bool bug)
        {
            string sw = kFmfSwitch[part];
            if (sw == "boathomereturn")
            {
                FmfNeedLotChange();
                bool came = sFmfBoat.InInventory || sFmfBoat.Parent is MooringPost;
                sFmfBug = !came;
                sFmfWhat = "SIMULATED: EA's lot change says the driver came home without his boat: the boat came home too " + came + ", still reserved " + (sFmfSims[0].GetReservedBoat() == sFmfBoat);
            }
            if (sw == "boathomepark")
            {
                FmfNeedLotChange();
                bool moored = sFmfBoat.Parent is MooringPost;
                sFmfBug = !moored; sFmfVoid = false;
                sFmfWhat = "SIMULATED: EA's lot change says he came home with a boat in the pocket, a post is free: moored " + moored;
                if (sFmfNoPost)
                {
                    sFmfBug = !sFmfBoat.InInventory;
                    sFmfWhat = "SIMULATED: EA's lot change says he came home with a boat in the pocket, no post is free: still in the pocket " + sFmfBoat.InInventory;
                }
                bool car = sFmfSims[0].Inventory.Contains(sFmfCar);
                if (!car) sFmfVoid = true;
                sFmfWhat += ", a car beside it " + car + "; " + sFmfMixed;
            }
            bug = sFmfBug;
            if (sFmfVoid) sFmfWhat += " (VOID: the case did not arise)";
            return sFmfWhat;
        }

        static void FmfUndo()
        {
            if (sFmfReal != null && sFmfSims[0] != null && !sFmfSims[0].HasBeenDestroyed) FmfCountsOn(sFmfSims[0], sFmfReal);
            foreach (Sim s in sFmfSims)
                if (s != null && !s.HasBeenDestroyed)
                {
                    if (s.GetReservedBoat() != null && sFmfMade.Contains(s.GetReservedBoat())) s.SetReservedBoat(null);
                    s.InteractionQueue.CancelAllInteractions();
                    if (s.Posture is SittingInBoat || s.Posture is SwimmingInPool || s.Posture is ScubaDiving) s.SetObjectToReset();
                    AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", s.SimDescription.SimDescriptionId.ToString() }, { "enabled", true } }));
                }
            foreach (GameObject g in sFmfMade)
                if (g != null && !g.HasBeenDestroyed)
                {
                    Boat manned = g as Boat;
                    if (manned != null && manned.HasAnyOccupants()) { g.SetObjectToReset(); continue; }
                    if (g.InInventory && sFmfSims[0] != null && sFmfSims[0].Inventory != null) sFmfSims[0].Inventory.RemoveByForce(g);
                    if (g.Parent != null) g.UnParent();
                    g.Destroy();
                }
            sFmfMade.Clear();
            sFmfSims[0] = null; sFmfSims[1] = null;
            sFmfBoat = null; sFmfHouse = null; sFmfWhat = null; sFmfBug = false; sFmfVoid = false; sFmfReady = false; sFmfNoPost = false; sFmfCar = null; sFmfMixed = null;
            sFmfSet = false; sFmfBase = null; sFmfFail = null; sFmfFrom = null; sFmfReal = null;
        }
    }
}
