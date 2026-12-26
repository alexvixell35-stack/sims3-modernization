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
            Dispatcher.Register("motodeathpark_force", delegate (Args a) { return MpfqRun(a, 0); });
            Dispatcher.Register("motoresetstay_force", delegate (Args a) { return MpfqRun(a, 1); });
            Dispatcher.Register("motospacekeep_force", delegate (Args a) { return MpfqRun(a, 2); });
            Dispatcher.Register("motosnow_force", delegate (Args a) { return MpfqRun(a, 3); });
        }

        static readonly string[] kMpfqSwitch = { "motodeathpark", "motoresetstay", "motospacekeep", "motosnow" };
        static readonly int[] kMpfqWould = { 74000, 74003, 74006, 74009 };
        const BindingFlags kMpfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sMpfqBase;
        static bool sMpfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim MpfqPick(params Sim[] not)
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
        static T MpfqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sMpfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T MpfqNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sMpfqMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sMpfqMade = new List<GameObject>();
        delegate void MpfqVoidFn();
        static object MpfqGet(object o, Type t, string f) { return t.GetField(f, kMpfqAll).GetValue(o); }
        static void MpfqSet(object o, Type t, string f, object v) { t.GetField(f, kMpfqAll).SetValue(o, v); }
        static Delegate MpfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kMpfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance MpfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kMpfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static MotorcycleRacing sMpfqBike;
        static Lot sMpfqHome;
        static ParkingSpace sMpfqSpace;
        static Sim sMpfqSim;
        static int sMpfqFunds = -1;
        static bool sMpfqBug;
        static string sMpfqWhat, sMpfqError;
        static bool sMpfqBusy;

        static ParkingSpace MpfqFree(Lot lot)
        {
            foreach (ParkingSpace p in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(lot))
                if (p != null && p.ReservedVehicle == null && p.GetParkedVehicle() == null && !(p is LargeParkingSpace) && !(p is WideParkingSpace)) return p;
            return null;
        }

        static Sim MpfqMember(Lot lot)
        {
            foreach (Sim s in lot.Household.Sims) if (s != null && !s.HasBeenDestroyed && s.SimDescription.TeenOrAbove) return s;
            return null;
        }

        // A lot with a free normal space: a lived-in one whose people are in the world (not == null), else any other lot.
        static Lot MpfqSpaceLot(Lot not)
        {
            foreach (Lot l in LotManager.AllLots)
                if (l != not && !l.IsWorldLot && MpfqFree(l) != null && (not != null || (l.Household != null && !l.Household.IsSpecialHousehold && MpfqMember(l) != null))) return l;
            throw new McpException("no lot with a free parking space");
        }

        static object MpfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kMpfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { MpfqUndo(); sMpfqSet = true; MpfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sMpfqSet; MpfqUndo(); return r; }
            if (!sMpfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74011) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sMpfqBase = (int[])c.Clone(); MpfqTrigger(part, r); return r; }
            if (op != "read" && op != "over") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            if (sMpfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (op == "over") { r["over"] = !sMpfqBusy; return r; }
            if (sMpfqBusy) throw new McpException(sw + "_force: the route is still being planned");
            if (sMpfqError != null) throw new McpException(sw + "_force: " + sMpfqError);
            int ws = kMpfqWould[part];
            int would = c[ws] - sMpfqBase[ws], fixd = c[ws + 1] - sMpfqBase[ws + 1], err = c[ws + 2] - sMpfqBase[ws + 2];
            bool bug;
            string detail = MpfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void MpfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kMpfqSwitch[part];
            switch (sw)
            {
                case "motodeathpark":
                {
                    sMpfqBike = MpfqNew<MotorcycleRacing>("CarSedan");
                    sMpfqHome = MpfqSpaceLot(null);
                    sMpfqBike.SetOwnerLot(sMpfqHome);
                    sMpfqBike.LotHome = sMpfqHome;

                    sMpfqSim = MpfqMember(sMpfqHome);
                    sMpfqFunds = Household.ActiveHousehold != null ? Household.ActiveHousehold.FamilyFunds : -1;
                    break;
                }
                case "motoresetstay":
                {
                    sMpfqBike = MpfqNew<MotorcycleRacing>("CarSedan");
                    sMpfqHome = MpfqSpaceLot(null);
                    sMpfqBike.SetOwnerLot(sMpfqHome);
                    sMpfqBike.LotHome = sMpfqHome;

                    sMpfqSpace = MpfqFree(MpfqSpaceLot(sMpfqHome));
                    sMpfqSpace.TryParkVehicle(sMpfqBike);  // it stands on another lot
                    if (sMpfqBike.Parent != sMpfqSpace) throw new McpException("motoresetstay_force: the motorcycle does not fit the space");
                    break;
                }
                case "motospacekeep":
                {
                    sMpfqBike = MpfqNew<MotorcycleRacing>("CarSedan");
                    sMpfqHome = MpfqSpaceLot(null);
                    sMpfqBike.SetOwnerLot(sMpfqHome);
                    sMpfqBike.LotHome = sMpfqHome;

                    sMpfqSpace = MpfqFree(sMpfqHome);
                    break;
                }
                case "motosnow":
                {
                    sMpfqBike = MpfqNew<MotorcycleRacing>("CarSedan");
                    sMpfqHome = MpfqSpaceLot(null);
                    sMpfqBike.SetOwnerLot(sMpfqHome);
                    sMpfqBike.LotHome = sMpfqHome;

                    if (!Sims3.Gameplay.Seasons.SeasonsManager.Enabled) throw new McpException("motosnow_force: Seasons is off");
                    sMpfqSim = MpfqPick();
                    break;
                }
            }
        }

        static void MpfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kMpfqSwitch[part];
            switch (sw)
            {
                case "motodeathpark":
                {
                    sMpfqBike.OnReservingSimDisposed(sMpfqSim);  // the call Sim.Dispose makes for the vehicle he had out
                    break;
                }
                case "motoresetstay":
                {
                    ((IOwnableVehicle)sMpfqBike).Park(sMpfqBike.LotHome, null);  // the call Bicycle.DoReset makes
                    sMpfqBug = sMpfqBike.Parent != sMpfqSpace;
                    sMpfqWhat = "a motorcycle parked on another lot is moved by a reset " + sMpfqBug;
                    break;
                }
                case "motospacekeep":
                {
                    sMpfqSpace.ParkVehicle(sMpfqBike);
                    ((MpfqVoidFn)MpfqFn(typeof(MpfqVoidFn), sMpfqSpace, typeof(ParkingSpace), "FadeCarIn"))();  // the alarm at the end of the fade
                    sMpfqBug = sMpfqSpace.ReservedVehicle == null;
                    sMpfqWhat = "the home space is held for the motorcycle " + !sMpfqBug;
                    break;
                }
                case "motosnow":
                {
                    Type t = typeof(Sims3.Gameplay.Seasons.SeasonsManager);
                    object cover = MpfqGet(MpfqGet(null, t, "sInstance"), t, "mTerrainCoverManager");
                    Sim s = sMpfqSim;
                    MotorcycleRacing bike = sMpfqBike;
                    sMpfqBusy = true; sMpfqError = null;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try
                        {
                            Route way = s.CreateRoute();
                            way.PlanToPointRadialRange(s.Position, 3f, 9f);
                            if (way.GetRouteLength() <= 0f) { sMpfqError = "no route planned"; return; }
                            float was = (float)MpfqGet(cover, cover.GetType(), "mPendingSnowTrackDepthChange");
                            bike.OnRouteFinished(way, true, true);  // nobody rides it: only the end of the trip
                            sMpfqBug = (float)MpfqGet(cover, cover.GetType(), "mPendingSnowTrackDepthChange") == was;
                            sMpfqWhat = "the ride wears the snow " + !sMpfqBug;
                        }
                        catch (ResetException) { throw; }
                        catch (Exception e) { sMpfqError = e.GetType().Name + ": " + e.Message; }
                        finally { sMpfqBusy = false; }
                    }));
                    break;
                }
            }
        }

        static string MpfqRead(int part, out bool bug)
        {
            if (kMpfqSwitch[part] == "motodeathpark")
            {
                bool there = !sMpfqBike.HasBeenDestroyed && (sMpfqBike.Parent is ParkingSpace || sMpfqBike.InInventory);
                sMpfqBug = !there;
                sMpfqWhat = "after its rider is gone: the motorcycle is in a space or with the family " + there;
            }
            bug = sMpfqBug;
            return sMpfqWhat;
        }

        static void MpfqUndo()
        {
            if (sMpfqSpace != null && sMpfqSpace.ReservedVehicle == sMpfqBike && sMpfqBike != null) sMpfqSpace.UnReserveSpot(sMpfqBike);
            foreach (GameObject g in sMpfqMade)
                if (g != null && !g.HasBeenDestroyed)
                {
                    if (g.Parent != null) g.UnParent();
                    if (g.InInventory && g.ItemComp != null && g.ItemComp.InventoryParent != null) g.ItemComp.InventoryParent.RemoveByForce(g);
                    g.Destroy();
                }
            sMpfqMade.Clear();
            if (sMpfqFunds >= 0 && Household.ActiveHousehold != null) Household.ActiveHousehold.SetFamilyFunds(sMpfqFunds);  // a sale pays the active household
            sMpfqFunds = -1;
            sMpfqBike = null; sMpfqHome = null; sMpfqSpace = null; sMpfqSim = null; sMpfqWhat = null; sMpfqError = null; sMpfqBug = false;
            sMpfqSet = false; sMpfqBase = null;
        }
    }
}
