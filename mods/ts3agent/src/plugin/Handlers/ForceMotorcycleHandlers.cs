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

namespace Ts3Agent
{
    // Forced repros for docs/8700 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // motosnow plans a real route for its length, in a task of its own (op over: it is done): in the agent's own task the plan polled for its
    // whole limit of 1000 frames, and the agent answered nothing for 18 s (run r22-w1, taken for a hang; the game ran on).
    // The motorcycle is made for the test (EA's class on a car model) and removed in undo.
    public static partial class Handlers
    {
        static void RegisterForceMotorcycle()
        {
            Dispatcher.Register("motodeathpark_force", delegate (Args a) { return MpfRun(a, 0); });
            Dispatcher.Register("motoresetstay_force", delegate (Args a) { return MpfRun(a, 1); });
            Dispatcher.Register("motospacekeep_force", delegate (Args a) { return MpfRun(a, 2); });
            Dispatcher.Register("motosnow_force", delegate (Args a) { return MpfRun(a, 3); });
        }

        static readonly string[] kMpfSwitch = { "motodeathpark", "motoresetstay", "motospacekeep", "motosnow" };
        static readonly int[] kMpfWould = { 74000, 74003, 74006, 74009 };
        const BindingFlags kMpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sMpfBase;
        static bool sMpfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim MpfPick(params Sim[] not)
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
        static T MpfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sMpfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T MpfNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sMpfMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sMpfMade = new List<GameObject>();
        delegate void MpfVoidFn();
        static object MpfGet(object o, Type t, string f) { return t.GetField(f, kMpfAll).GetValue(o); }
        static void MpfSet(object o, Type t, string f, object v) { t.GetField(f, kMpfAll).SetValue(o, v); }
        static Delegate MpfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kMpfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance MpfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kMpfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static MotorcycleRacing sMpfBike;
        static Lot sMpfHome;
        static ParkingSpace sMpfSpace;
        static Sim sMpfSim;
        static int sMpfFunds = -1;
        static bool sMpfBug;
        static string sMpfWhat, sMpfError;
        static bool sMpfBusy;

        static ParkingSpace MpfFree(Lot lot)
        {
            foreach (ParkingSpace p in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(lot))
                if (p != null && p.ReservedVehicle == null && p.GetParkedVehicle() == null && !(p is LargeParkingSpace) && !(p is WideParkingSpace)) return p;
            return null;
        }

        static Sim MpfMember(Lot lot)
        {
            foreach (Sim s in lot.Household.Sims) if (s != null && !s.HasBeenDestroyed && s.SimDescription.TeenOrAbove) return s;
            return null;
        }

        // A lot with a free normal space: a lived-in one whose people are in the world (not == null), else any other lot.
        static Lot MpfSpaceLot(Lot not)
        {
            foreach (Lot l in LotManager.AllLots)
                if (l != not && !l.IsWorldLot && MpfFree(l) != null && (not != null || (l.Household != null && !l.Household.IsSpecialHousehold && MpfMember(l) != null))) return l;
            throw new McpException("no lot with a free parking space");
        }

        static object MpfRun(Args a, int part)
        {
            RequireLive();
            string sw = kMpfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { MpfUndo(); sMpfSet = true; MpfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sMpfSet; MpfUndo(); return r; }
            if (!sMpfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74011) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sMpfBase = (int[])c.Clone(); MpfTrigger(part, r); return r; }
            if (op != "read" && op != "over") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            if (sMpfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (op == "over") { r["over"] = !sMpfBusy; return r; }
            if (sMpfBusy) throw new McpException(sw + "_force: the route is still being planned");
            if (sMpfError != null) throw new McpException(sw + "_force: " + sMpfError);
            int ws = kMpfWould[part];
            int would = c[ws] - sMpfBase[ws], fixd = c[ws + 1] - sMpfBase[ws + 1], err = c[ws + 2] - sMpfBase[ws + 2];
            bool bug;
            string detail = MpfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void MpfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kMpfSwitch[part];
            switch (sw)
            {
                case "motodeathpark":
                {
                    sMpfBike = MpfNew<MotorcycleRacing>("CarSedan");
                    sMpfHome = MpfSpaceLot(null);
                    sMpfBike.SetOwnerLot(sMpfHome);
                    sMpfBike.LotHome = sMpfHome;

                    sMpfSim = MpfMember(sMpfHome);
                    sMpfFunds = Household.ActiveHousehold != null ? Household.ActiveHousehold.FamilyFunds : -1;
                    break;
                }
                case "motoresetstay":
                {
                    sMpfBike = MpfNew<MotorcycleRacing>("CarSedan");
                    sMpfHome = MpfSpaceLot(null);
                    sMpfBike.SetOwnerLot(sMpfHome);
                    sMpfBike.LotHome = sMpfHome;

                    sMpfSpace = MpfFree(MpfSpaceLot(sMpfHome));
                    sMpfSpace.TryParkVehicle(sMpfBike);  // it stands on another lot
                    if (sMpfBike.Parent != sMpfSpace) throw new McpException("motoresetstay_force: the motorcycle does not fit the space");
                    break;
                }
                case "motospacekeep":
                {
                    sMpfBike = MpfNew<MotorcycleRacing>("CarSedan");
                    sMpfHome = MpfSpaceLot(null);
                    sMpfBike.SetOwnerLot(sMpfHome);
                    sMpfBike.LotHome = sMpfHome;

                    sMpfSpace = MpfFree(sMpfHome);
                    break;
                }
                case "motosnow":
                {
                    sMpfBike = MpfNew<MotorcycleRacing>("CarSedan");
                    sMpfHome = MpfSpaceLot(null);
                    sMpfBike.SetOwnerLot(sMpfHome);
                    sMpfBike.LotHome = sMpfHome;

                    if (!Sims3.Gameplay.Seasons.SeasonsManager.Enabled) throw new McpException("motosnow_force: Seasons is off");
                    sMpfSim = MpfPick();
                    break;
                }
            }
        }

        static void MpfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kMpfSwitch[part];
            switch (sw)
            {
                case "motodeathpark":
                {
                    sMpfBike.OnReservingSimDisposed(sMpfSim);  // the call Sim.Dispose makes for the vehicle he had out
                    break;
                }
                case "motoresetstay":
                {
                    ((IOwnableVehicle)sMpfBike).Park(sMpfBike.LotHome, null);  // the call Bicycle.DoReset makes
                    sMpfBug = sMpfBike.Parent != sMpfSpace;
                    sMpfWhat = "a motorcycle parked on another lot is moved by a reset " + sMpfBug;
                    break;
                }
                case "motospacekeep":
                {
                    sMpfSpace.ParkVehicle(sMpfBike);
                    ((MpfVoidFn)MpfFn(typeof(MpfVoidFn), sMpfSpace, typeof(ParkingSpace), "FadeCarIn"))();  // the alarm at the end of the fade
                    sMpfBug = sMpfSpace.ReservedVehicle == null;
                    sMpfWhat = "the home space is held for the motorcycle " + !sMpfBug;
                    break;
                }
                case "motosnow":
                {
                    Type t = typeof(Sims3.Gameplay.Seasons.SeasonsManager);
                    object cover = MpfGet(MpfGet(null, t, "sInstance"), t, "mTerrainCoverManager");
                    Sim s = sMpfSim;
                    MotorcycleRacing bike = sMpfBike;
                    sMpfBusy = true; sMpfError = null;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try
                        {
                            Route way = s.CreateRoute();
                            way.PlanToPointRadialRange(s.Position, 3f, 9f);
                            if (way.GetRouteLength() <= 0f) { sMpfError = "no route planned"; return; }
                            float was = (float)MpfGet(cover, cover.GetType(), "mPendingSnowTrackDepthChange");
                            bike.OnRouteFinished(way, true, true);  // nobody rides it: only the end of the trip
                            sMpfBug = (float)MpfGet(cover, cover.GetType(), "mPendingSnowTrackDepthChange") == was;
                            sMpfWhat = "the ride wears the snow " + !sMpfBug;
                        }
                        catch (ResetException) { throw; }
                        catch (Exception e) { sMpfError = e.GetType().Name + ": " + e.Message; }
                        finally { sMpfBusy = false; }
                    }));
                    break;
                }
            }
        }

        static string MpfRead(int part, out bool bug)
        {
            if (kMpfSwitch[part] == "motodeathpark")
            {
                bool there = !sMpfBike.HasBeenDestroyed && (sMpfBike.Parent is ParkingSpace || sMpfBike.InInventory);
                sMpfBug = !there;
                sMpfWhat = "after its rider is gone: the motorcycle is in a space or with the family " + there;
            }
            bug = sMpfBug;
            return sMpfWhat;
        }

        static void MpfUndo()
        {
            if (sMpfSpace != null && sMpfSpace.ReservedVehicle == sMpfBike && sMpfBike != null) sMpfSpace.UnReserveSpot(sMpfBike);
            foreach (GameObject g in sMpfMade)
                if (g != null && !g.HasBeenDestroyed)
                {
                    if (g.Parent != null) g.UnParent();
                    if (g.InInventory && g.ItemComp != null && g.ItemComp.InventoryParent != null) g.ItemComp.InventoryParent.RemoveByForce(g);
                    g.Destroy();
                }
            sMpfMade.Clear();
            if (sMpfFunds >= 0 && Household.ActiveHousehold != null) Household.ActiveHousehold.SetFamilyFunds(sMpfFunds);  // a sale pays the active household
            sMpfFunds = -1;
            sMpfBike = null; sMpfHome = null; sMpfSpace = null; sMpfSim = null; sMpfWhat = null; sMpfError = null; sMpfBug = false;
            sMpfSet = false; sMpfBase = null;
        }
    }
}
