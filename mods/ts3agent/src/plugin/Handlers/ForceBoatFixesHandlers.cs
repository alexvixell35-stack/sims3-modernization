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
using Sims3.Gameplay.Routing;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/8300 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, test boats are made for the test, the houseboat is one of another household. Nothing of the player's
    // household is touched.
    public static partial class Handlers
    {
        static void RegisterForceBoatFixes()
        {
            Dispatcher.Register("rowboatseat_force", delegate (Args a) { return FbtRun(a, 0); });
            Dispatcher.Register("boatgetinflag_force", delegate (Args a) { return FbtRun(a, 1); });
            Dispatcher.Register("boatstowfree_force", delegate (Args a) { return FbtRun(a, 2); });
            Dispatcher.Register("waterskiqueued_force", delegate (Args a) { return FbtRun(a, 3); });
            Dispatcher.Register("waterskistandin_force", delegate (Args a) { return FbtRun(a, 4); });
            Dispatcher.Register("hbentryplace_force", delegate (Args a) { return FbtRun(a, 5); });
            Dispatcher.Register("hbautopilotload_force", delegate (Args a) { return FbtRun(a, 6); });
        }

        static readonly string[] kFbtSwitch = { "rowboatseat", "boatgetinflag", "boatstowfree", "waterskiqueued", "waterskistandin", "hbentryplace", "hbautopilotload" };
        static readonly int[] kFbtWould = { 70000, 70003, 70006, 70009, 70012, 70015, 70018 };
        const BindingFlags kFbtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbtBase;
        static bool sFbtSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FbtPick(params Sim[] not)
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
        static T FbtObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFbtMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFbtMade = new List<GameObject>();
        delegate void FbtVoidFn();
        static object FbtGet(object o, Type t, string f) { return t.GetField(f, kFbtAll).GetValue(o); }
        static void FbtSet(object o, Type t, string f, object v) { t.GetField(f, kFbtAll).SetValue(o, v); }
        static Delegate FbtFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFbtAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FbtMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFbtAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFbtSims = new Sim[2];
        static BoatOwnable sFbtBoat;
        static Houseboat sFbtHouse;
        static Houseboat.Status sFbtHouseStatus;
        static object sFbtGoals;
        static Vector3 sFbtWas;
        static bool sFbtBug;
        static string sFbtWhat;
        delegate Slot FbtSeatFn(Sim a);
        delegate bool FbtAskFn(Sim s);

        // A boat of this model, on land next to the first test Sim (out of his way; nobody sails it).
        static void FbtBoat(string name)
        {
            sFbtBoat = GlobalFunctions.CreateObjectOutOfWorld(name, ProductVersion.EP10) as BoatOwnable;
            if (sFbtBoat == null) throw new McpException("no " + name + " (Island Paradise missing?)");
            sFbtMade.Add(sFbtBoat);
            sFbtBoat.SetPosition(sFbtSims[0].Position + new Vector3(6f, 0f, 0f));
            sFbtBoat.AddToWorld();
        }

        // A houseboat that is not the player's, with nobody at the helm.
        static void FbtHouse()
        {
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                Lot l = h.GetHouseboatLot();
                if (l == null || l.Household != null && l.Household.IsActive || h.CurrentRoute != null || h.IsAutopiloting || h.GetPortGangway() == null || h.GetHouseboatJig() == null) continue;
                sFbtHouse = h; sFbtHouseStatus = h.CurrentStatus;
                return;
            }
            throw new McpException("no idle houseboat of another household (Island Paradise world needed)");
        }

        static MethodInfo FbtFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFbtAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static object FbtRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbtUndo(); sFbtSet = true; FbtSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFbtSet; FbtUndo(); return r; }
            if (!sFbtSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 70020) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbtBase = (int[])c.Clone(); FbtTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbtBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbtWould[part];
            int would = c[ws] - sFbtBase[ws], fixd = c[ws + 1] - sFbtBase[ws + 1], err = c[ws + 2] - sFbtBase[ws + 2];
            bool bug;
            string detail = FbtRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbtSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFbtSwitch[part];
            switch (sw)
            {
                case "rowboatseat":
                {
                    sFbtSims[0] = FbtPick(); sFbtSims[1] = FbtPick(sFbtSims);
                    FbtBoat("BoatRowBoat");
                    break;
                }
                case "boatgetinflag":
                {
                    sFbtSims[0] = FbtPick();
                    FbtBoat("BoatRowBoat");
                    break;
                }
                case "boatstowfree":
                {
                    sFbtSims[0] = FbtPick();
                    FbtBoat("BoatRowBoat");
                    break;
                }
                case "waterskiqueued":
                {
                    sFbtSims[0] = FbtPick(); sFbtSims[1] = FbtPick(sFbtSims);
                    sFbtSims[0].SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                    FbtBoat("BoatSpeedBoat");
                    break;
                }
                case "waterskistandin":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && s.LotHome != null && s.LotCurrent != s.LotHome && s.Parent == null && !s.IsSleeping)
                        { sFbtSims[0] = s; break; }
                    if (sFbtSims[0] == null) throw new McpException("waterskistandin_force: no townie away from home");
                    sFbtSims[0].InteractionQueue.CancelAllInteractions();
                    FbtBoat("BoatSpeedBoat");
                    for (int n = 0; n < 4; n++) sFbtSims[0].InteractionQueue.Add(GoHome.Singleton.CreateInstance(sFbtSims[0].LotHome, sFbtSims[0], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
                    break;
                }
                case "hbentryplace":
                {
                    sFbtSims[0] = FbtPick();
                    FbtHouse();
                    sFbtWas = sFbtSims[0].Position;
                    break;
                }
                case "hbautopilotload":
                {
                    FbtHouse();
                    break;
                }
            }
        }

        static void FbtTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFbtSwitch[part];
            switch (sw)
            {
                case "rowboatseat":
                {
                    GameObject seat = GlobalFunctions.CreateObjectOutOfWorld("BookWritten") as GameObject;  // stands for the passenger who stayed, in the seat EA asks for
                    sFbtMade.Add(seat);
                    seat.SetPosition(sFbtBoat.Position); seat.AddToWorld();
                    seat.ParentToSlot(sFbtBoat, Slot.ContainmentSlot_4);
                    List<Sim> riders = (List<Sim>)FbtGet(sFbtBoat, typeof(BoatMultipleOccupancy), "mPassengers");
                    riders.Clear(); riders.Add(sFbtSims[1]);
                    PairedListDictionary<ulong, Slot> swimmers = new PairedListDictionary<ulong, Slot>();
                    ulong id = sFbtSims[0].SimDescription.SimDescriptionId;
                    swimmers[id] = Slot.ContainmentSlot_3;
                    sFbtBoat.PassengersInTheWater = swimmers;
                    Slot got = ((FbtSeatFn)FbtFn(typeof(FbtSeatFn), sFbtBoat, typeof(BoatRowBoat), "AddToVehiclePassenger"))(sFbtSims[0]);
                    bool listed = sFbtBoat.PassengersInTheWater != null && sFbtBoat.PassengersInTheWater.ContainsKey(id);
                    riders.Clear();
                    sFbtBug = got == Slot.None || listed;
                    sFbtWhat = "a swimmer climbs back in, seat " + got + ", still listed as swimming " + listed;
                    break;
                }
                case "boatgetinflag":
                {
                    sFbtBoat.SimIsGettingIn = true;  // left behind by a boarding that was cut off
                    Boat b = sFbtBoat; Sim s = sFbtSims[0];
                    sFbtWhat = "the wait has not ended";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        bool may = b.HaveSimWaitBeforeGettingIn(s);
                        sFbtBug = !may;
                        sFbtWhat = "the boat can be boarded " + may;
                    }));
                    break;
                }
                case "boatstowfree":
                {
                    Sim s = sFbtSims[0];
                    if (!s.Inventory.TryToAdd(sFbtBoat)) throw new McpException("boatstowfree_force: the boat does not fit the inventory");
                    sFbtBoat.PendingUse = true;  // as GetOwnedAndUsableBoat does when the walk to the shore begins
                    Route way = s.CreateRoute();
                    way.ExitReasonsInterrupt = (int)ExitReason.CanceledByScript;
                    Type t = typeof(RouteAction).Assembly.GetType("Sims3.Gameplay.Routing.GetInBoatRouteAction");
                    RouteAction act = (RouteAction)t.GetConstructor(new Type[] { typeof(Sim), typeof(Route) }).Invoke(new object[] { s, way });
                    FbtSet(act, t, "mLastFoundBoatId", sFbtBoat.ObjectId);
                    s.AddExitReason(ExitReason.CanceledByScript);  // the player cancels at the shore
                    RouteAction.ActionResult res = act.PerformAction();
                    s.ClearExitReasons();
                    sFbtBug = sFbtBoat.PendingUse;
                    sFbtWhat = "boarding ended with " + res + ", the pocketed boat is still marked as taken " + sFbtBug;
                    break;
                }
                case "waterskiqueued":
                {
                    BoatSpeedBoat b = (BoatSpeedBoat)sFbtBoat;
                    b.WaterSkier = sFbtSims[1];  // the first one is skiing, the second cancels his waiting order
                    InteractionInstance i = Boat.WaterskiSki.Singleton.CreateInstance(b, sFbtSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    i.Cleanup();
                    bool dressed = sFbtSims[0].CurrentOutfitCategory == OutfitCategories.Everyday, kept = b.WaterSkier == sFbtSims[1];
                    b.WaterSkier = null;
                    sFbtBug = !dressed || !kept;
                    sFbtWhat = "after the cancel: own clothes " + dressed + ", the other skier kept " + kept;
                    break;
                }
                case "waterskistandin":
                {
                    if (sFbtSims[0].CurrentInteraction == null || sFbtSims[0].InteractionQueue.Count < 2) throw new McpException("waterskistandin_force: the townie has no queue");
                    Sim s = sFbtSims[0];
                    FbtAskFn ask = (FbtAskFn)FbtFn(typeof(FbtAskFn), sFbtBoat, typeof(Boat), "CancelAndWaitForInteractionToFinish");
                    sFbtWhat = "the wait has not ended";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        bool ready = ask(s);
                        sFbtBug = !ready;
                        sFbtWhat = "a passenger with four actions of his own is free for the helm " + ready;
                    }));
                    break;
                }
                case "hbentryplace":
                {
                    MethodInfo no = FbtFixes("BtfNextEntryFails");
                    no.Invoke(null, null);  // the search for a free spot fails once, as at a crowded entrance
                    sFbtHouse.PlaceSimAtEntrance(sFbtSims[0]);
                    Vector3 at = sFbtHouse.GetHouseboatJig().GetPositionOfSlot(Slot.RoutingSlot_2);
                    float d = (sFbtSims[0].Position - at).Length();
                    sFbtBug = d > 2f;
                    sFbtWhat = "no free spot at the entrance: the Sim ends " + (int)d + " m from it";
                    break;
                }
                case "hbautopilotload":
                {
                    Type t = typeof(Houseboat), rt = t.GetNestedType("AutopilotReturnToPort", kFbtAll), bt = t.GetNestedType("AutopilotRoute", kFbtAll);
                    System.Collections.IList goals = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(bt));
                    goals.Add(Activator.CreateInstance(rt, true));
                    FbtSet(sFbtHouse, t, "mAutopilotRoutes", goals);  // what a load leaves when the saved worker is refused
                    FbtSet(sFbtHouse, t, "mCurrentRoute", sFbtHouse.CreateRoute());
                    FbtSet(sFbtHouse, t, "mStatus", Houseboat.Status.Routing);
                    sFbtGoals = goals;
                    FbtFixes("BtfWatchAutopilots").Invoke(null, null);  // as at the end of a load
                    break;
                }
            }
        }

        static string FbtRead(int part, out bool bug)
        {
            if (kFbtSwitch[part] == "hbautopilotload")
            {
                sFbtBug = FbtGet(sFbtHouse, typeof(Houseboat), "mAutopilotRoutes") == sFbtGoals;
                sFbtWhat = "half an hour after the load the same autopilot goals wait without a worker " + sFbtBug + ", boat " + sFbtHouse.CurrentStatus;
            }
            bug = sFbtBug;
            return sFbtWhat;
        }

        static void FbtUndo()
        {
            if (sFbtHouse != null && sFbtGoals != null)
            {
                sFbtHouse.SetObjectToReset();  // EA's own reset
                if (sFbtHouseStatus == Houseboat.Status.Docked && sFbtHouse.CurrentStatus != Houseboat.Status.Docked) sFbtHouse.RequestAutopilotReturnToPort();
            }
            if (sFbtHouse != null && sFbtGoals == null && sFbtSims[0] != null && !sFbtSims[0].HasBeenDestroyed) sFbtSims[0].SetPosition(sFbtWas);
            if (sFbtSims[0] != null && !sFbtSims[0].HasBeenDestroyed) sFbtSims[0].InteractionQueue.CancelAllInteractions();
            foreach (GameObject g in sFbtMade) if (g != null && !g.HasBeenDestroyed) { if (g.InInventory && sFbtSims[0] != null) sFbtSims[0].Inventory.RemoveByForce(g); g.Destroy(); }
            sFbtMade.Clear();
            sFbtSims[0] = null; sFbtSims[1] = null;
            sFbtBoat = null; sFbtHouse = null; sFbtGoals = null; sFbtWhat = null; sFbtBug = false;
            sFbtSet = false; sFbtBase = null;
        }
    }
}
