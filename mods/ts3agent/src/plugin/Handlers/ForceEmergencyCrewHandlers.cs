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
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/9400 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The calls go to an empty lot of another household; every worker sent is taken back by op undo. Nothing of the player's
    // household is touched.
    public static partial class Handlers
    {
        static void RegisterForceEmergencyCrew()
        {
            Dispatcher.Register("emergencyfirst_force", delegate (Args a) { return FecRun(a, 0); });
            Dispatcher.Register("firecrew_force", delegate (Args a) { return FecRun(a, 1); });
            Dispatcher.Register("burglarwaitcop_force", delegate (Args a) { return FecRun(a, 2); });
            Dispatcher.Register("firefighterwalk_force", delegate (Args a) { return FecRun(a, 3); });
            Dispatcher.Register("firefinetwice_force", delegate (Args a) { return FecRun(a, 4); });
        }

        static readonly string[] kFecSwitch = { "emergencyfirst", "firecrew", "burglarwaitcop", "firefighterwalk", "firefinetwice" };
        static readonly int[] kFecWould = { 81000, 81003, 81006, 81009, 81012 };
        const BindingFlags kFecAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFecBase;
        static bool sFecSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FecPick(params Sim[] not)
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
        static T FecObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFecMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFecMade = new List<GameObject>();
        delegate void FecVoidFn();
        static object FecGet(object o, Type t, string f) { return t.GetField(f, kFecAll).GetValue(o); }
        static void FecSet(object o, Type t, string f, object v) { t.GetField(f, kFecAll).SetValue(o, v); }
        static Delegate FecFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFecAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FecMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFecAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A lived-in lot of another household, for a call that has nothing to do with the player.
        static Lot FecLot()
        {
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsResidentialLot && l.Household != null && !l.Household.IsActive && l.FireManager.NoFire && !l.HasVirtualResidentialSlots && l.GetSimsCount() == 0) return l;
            throw new McpException("no empty lot of another household");
        }

        delegate SimDescription FecFindFn(Lot lot);
        delegate ServiceSituation FecMakeFn(Lot lot, Sim worker, int cost, ObjectGuid asked);
        delegate void FecAddFn(Sim worker, Lot lot, ServiceSituation job);
        static readonly List<Sim> sFecSent = new List<Sim>();
        static readonly List<Service> sFecFrom = new List<Service>();

        // Sends a worker of this service to the lot by EA's own steps, without waiting for the hour or the round.
        static Sim FecSend(Service v, Lot lot)
        {
            if (v == null) throw new McpException("this service does not exist in this world");
            Type t = v.GetType();
            SimDescription d = ((FecFindFn)Delegate.CreateDelegate(typeof(FecFindFn), v, t.GetMethod("FindSimForAssignment", kFecAll)))(lot);  // bind-ok: EA's concrete methods
            if (d == null) throw new McpException("no worker for " + v.ServiceType);
            Sim s = v.CreateSim(lot, d);
            sFecSent.Add(s);
            sFecFrom.Add(v);
            ServiceSituation job = ((FecMakeFn)Delegate.CreateDelegate(typeof(FecMakeFn), v, t.GetMethod("InternalCreateSituation", kFecAll)))(lot, s, 0, ObjectGuid.InvalidObjectGuid);  // bind-ok
            ((FecAddFn)Delegate.CreateDelegate(typeof(FecAddFn), v, typeof(Service).GetMethod("AddAssignment", kFecAll)))(s, lot, job);  // bind-ok
            return s;
        }

        static Service FecOf(ServiceType type)  // for the services that are internal to the game
        {
            foreach (Service s in Services.AllServices) if (s != null && s.ServiceType == type) return s;
            return null;
        }

        static void FecBack()
        {
            for (int i = 0; i < sFecSent.Count; i++)
            {
                Sim s = sFecSent[i];
                if (s == null || s.HasBeenDestroyed) continue;
                sFecFrom[i].RemoveAssignment(s);
                if (!s.HasBeenDestroyed) s.Destroy();
            }
            sFecSent.Clear();
            sFecFrom.Clear();
        }
        static Lot sFecLot;
        static Sim sFecMan;
        static Service sFecBy;
        static bool sFecBug, sFecFired;
        static string sFecWhat;

        static object FecRun(Args a, int part)
        {
            RequireLive();
            string sw = kFecSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FecUndo(); sFecSet = true; FecSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFecSet; FecUndo(); return r; }
            if (!sFecSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 81014) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFecBase = (int[])c.Clone(); FecTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFecBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFecWould[part];
            int would = c[ws] - sFecBase[ws], fixd = c[ws + 1] - sFecBase[ws + 1], err = c[ws + 2] - sFecBase[ws + 2];
            bool bug;
            string detail = FecRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FecSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFecSwitch[part];
            switch (sw)
            {
                case "emergencyfirst":
                {
                    sFecLot = FecLot();
                    if (Police.Instance == null || Police.Instance.IsServiceRequested(sFecLot)) throw new McpException("emergencyfirst_force: no police here, or called already");
                    break;
                }
                case "firecrew":
                {
                    sFecLot = FecLot();
                    if (Firefighter.Instance == null) throw new McpException("firecrew_force: no fire department here");
                    break;
                }
                case "burglarwaitcop":
                {
                    sFecLot = FecLot();
                    sFecMan = FecSend(FecOf(ServiceType.Burglar), sFecLot);
                    Sim cop = FecSend(Police.Instance, sFecLot);
                    if (cop.LotCurrent == sFecLot) throw new McpException("burglarwaitcop_force: the officer starts on the lot");
                    break;
                }
                case "firefighterwalk":
                {
                    sFecMan = FecPick();
                    sFecBy = sFecMan.SimDescription.CreatedByService;
                    sFecMan.SimDescription.CreatedByService = Firefighter.Instance;
                    sFecFired = sFecMan.CanBeFired;
                    if (FecOf(ServiceType.FakeMetaAutonomy) == null || Firefighter.Instance == null) throw new McpException("firefighterwalk_force: the services are missing here");
                    break;
                }
                case "firefinetwice":
                {
                    sFecLot = FecLot();
                    if (Firefighter.sFirefighterDictionary != null) Firefighter.sFirefighterDictionary.Remove(sFecLot.LotId);
                    sFecMan = FecSend(Firefighter.Instance, sFecLot);
                    break;
                }
            }
        }

        static void FecTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFecSwitch[part];
            switch (sw)
            {
                case "emergencyfirst":
                {
                    object round = typeof(Services).GetField("sInstance", kFecAll).GetValue(null);
                    FieldInfo at = typeof(Services).GetField("mServiceIndex", kFecAll);
                    List<Service> all = Services.AllServices;
                    if (all.Count < 4) throw new McpException("emergencyfirst_force: too few services");
                    int n = all.IndexOf(Police.Instance) + 1;
                    at.SetValue(round, n);  // the round has just passed the police
                    Police.Instance.MakeServiceRequest(sFecLot, true, ObjectGuid.InvalidObjectGuid);
                    n = (int)at.GetValue(round);
                    sFecBug = !(n < all.Count && all[n] == Police.Instance);
                    Police.Instance.ClearServiceForLot(sFecLot);  // in the same moment, so nobody is sent
                    sFecWhat = "the police are called right after their turn: they wait for a whole round of " + all.Count + " services " + sFecBug;
                    break;
                }
                case "firecrew":
                {
                    int per = (int)FecGet(null, typeof(Firefighter), "kNumTilesPerFirefighter");
                    object fires = FecGet(sFecLot.FireManager, typeof(FireManager), "mFires");
                    List<Fire> many = new List<Fire>();
                    for (int i = 0; i <= 2 * per; i++) many.Add(null);  // enough burning tiles for three firefighters
                    try
                    {
                        FecSet(sFecLot.FireManager, typeof(FireManager), "mFires", many);
                        Firefighter.Instance.MakeServiceRequest(sFecLot, true, ObjectGuid.InvalidObjectGuid);
                        ((FecVoidFn)FecFn(typeof(FecVoidFn), Firefighter.Instance, typeof(Service), "CheckForAssignment"))();  // one turn of the fire department
                    }
                    finally { FecSet(sFecLot.FireManager, typeof(FireManager), "mFires", fires); }
                    foreach (Sim s in Firefighter.Instance.GetSimsAssignedToLot(sFecLot)) { sFecSent.Add(s); sFecFrom.Add(Firefighter.Instance); }
                    int riders = 0;
                    foreach (Sim s in sFecSent)
                    {
                        InteractionInstance i = s.InteractionQueue.GetHeadInteraction();
                        DriveToLotInServiceCar.Definition d = i == null ? null : i.InteractionDefinition as DriveToLotInServiceCar.Definition;
                        if (d != null && d.Workers != null) riders += d.Workers.Count;
                    }
                    sFecBug = sFecSent.Count < 3;
                    sFecWhat = "a fire that needs 3 firefighters: " + sFecSent.Count + " sent in one turn, " + riders + " in one engine, too few " + sFecBug;
                    break;
                }
                case "burglarwaitcop":
                {
                    BurglarSituation b = ServiceSituation.FindServiceSituationInvolving(sFecMan) as BurglarSituation;
                    if (b == null) throw new McpException("burglarwaitcop_force: the burglar has no job");
                    b.HasBeenDefeated = true;
                    BurglarSituation.SetToWaitToBeApprehendedState(sFecMan);  // the two calls of EA's "after the fight"
                    BurglarSituation.SetToLeavingUnsuccessfulState(sFecMan);
                    sFecBug = !(b.Child is BurglarSituation.WaitToBeApprehended);
                    sFecWhat = "the burglar is beaten while an officer drives here: he runs off " + sFecBug;
                    break;
                }
                case "firefighterwalk":
                {
                    FecOf(ServiceType.FakeMetaAutonomy).UpdateCreatedSim(sFecMan);  // what happens to a firefighter who comes to town on his day off
                    sFecBug = sFecMan.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.FastRun);
                    sFecWhat = "a firefighter off duty in town runs at full speed " + sFecBug;
                    break;
                }
                case "firefinetwice":
                {
                    int n = 0;
                    Firefighter.sFirefighterDictionary[sFecLot.LotId].ValidFirefighterRequest = false;  // nothing burned
                    ServiceSituation.FindServiceSituationInvolving(sFecMan).ChargeForService(delegate(Sim s, float x) { n++; });
                    sFecBug = n > 1;
                    sFecWhat = "a false call: the firefighter is sent home " + n + " times, too often " + sFecBug;
                    break;
                }
            }
        }

        static string FecRead(int part, out bool bug)
        {
            bug = sFecBug;
            return sFecWhat;
        }

        static void FecUndo()
        {
            FecBack();
            if (sFecLot != null && Police.Instance != null) Police.Instance.ClearServiceForLot(sFecLot);
            if (sFecLot != null && Firefighter.Instance != null) Firefighter.Instance.ClearServiceForLot(sFecLot);
            if (sFecLot != null && Firefighter.sFirefighterDictionary != null) Firefighter.sFirefighterDictionary.Remove(sFecLot.LotId);
            if (sFecMan != null && !sFecMan.HasBeenDestroyed)
            {
                sFecMan.SimDescription.CreatedByService = sFecBy;
                sFecMan.CanBeFired = sFecFired;
                sFecMan.SimRoutingComponent.ClearWalkStyle(Sim.WalkStyle.FastRun);
            }
            sFecLot = null; sFecMan = null; sFecBy = null; sFecBug = false; sFecWhat = null;
            sFecSet = false; sFecBase = null;
        }
    }
}
