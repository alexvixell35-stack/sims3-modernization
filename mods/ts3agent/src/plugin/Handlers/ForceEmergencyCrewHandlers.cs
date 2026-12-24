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
            Dispatcher.Register("emergencyfirst_force", delegate (Args a) { return FecqRun(a, 0); });
            Dispatcher.Register("firecrew_force", delegate (Args a) { return FecqRun(a, 1); });
            Dispatcher.Register("burglarwaitcop_force", delegate (Args a) { return FecqRun(a, 2); });
            Dispatcher.Register("firefighterwalk_force", delegate (Args a) { return FecqRun(a, 3); });
        }

        static readonly string[] kFecqSwitch = { "emergencyfirst", "firecrew", "burglarwaitcop", "firefighterwalk" };
        static readonly int[] kFecqWould = { 81000, 81003, 81006, 81009 };
        const BindingFlags kFecqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFecqBase;
        static bool sFecqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FecqPick(params Sim[] not)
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
        static T FecqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFecqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFecqMade = new List<GameObject>();
        delegate void FecqVoidFn();
        static object FecqGet(object o, Type t, string f) { return t.GetField(f, kFecqAll).GetValue(o); }
        static void FecqSet(object o, Type t, string f, object v) { t.GetField(f, kFecqAll).SetValue(o, v); }
        static Delegate FecqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFecqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FecqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFecqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A lived-in lot of another household, for a call that has nothing to do with the player: an empty one, else the one with the fewest Sims.
        static Lot FecqLot()
        {
            Lot best = null;
            int lived = 0, fire = 0, flats = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsResidentialLot || l.Household == null || l.Household.IsActive) continue;
                lived++;
                if (!l.FireManager.NoFire) { fire++; continue; }
                if (l.HasVirtualResidentialSlots) { flats++; continue; }
                if (best == null || l.GetSimsCount() < best.GetSimsCount()) best = l;
            }
            if (best == null) throw new McpException("no lot of another household: " + lived + " lived in, of them " + fire + " on fire, " + flats + " with flats");
            return best;
        }

        delegate SimDescription FecqFindFn(Lot lot);
        delegate ServiceSituation FecqMakeFn(Lot lot, Sim worker, int cost, ObjectGuid asked);
        delegate void FecqAddFn(Sim worker, Lot lot, ServiceSituation job);
        static readonly List<Sim> sFecqSent = new List<Sim>();
        static readonly List<Service> sFecqFrom = new List<Service>();

        // Sends a worker of this service to the lot by EA's own steps, without waiting for the hour or the round.
        static Sim FecqSend(Service v, Lot lot)
        {
            if (v == null) throw new McpException("this service does not exist in this world");
            Type t = v.GetType();
            SimDescription d = ((FecqFindFn)Delegate.CreateDelegate(typeof(FecqFindFn), v, t.GetMethod("FindSimForAssignment", kFecqAll)))(lot);  // bind-ok: EA's concrete methods
            if (d == null) d = (FecqGet(v, typeof(Service), "mPool") as List<SimDescription>).Find(delegate (SimDescription x) { return x.CreatedSim == null; });
            if (d == null) throw new McpException("no worker for " + v.ServiceType);
            Sim s = v.CreateSim(lot, d);
            sFecqSent.Add(s);
            sFecqFrom.Add(v);
            ServiceSituation job = ((FecqMakeFn)Delegate.CreateDelegate(typeof(FecqMakeFn), v, t.GetMethod("InternalCreateSituation", kFecqAll)))(lot, s, 0, ObjectGuid.InvalidObjectGuid);  // bind-ok
            ((FecqAddFn)Delegate.CreateDelegate(typeof(FecqAddFn), v, typeof(Service).GetMethod("AddAssignment", kFecqAll)))(s, lot, job);  // bind-ok
            return s;
        }

        static Service FecqOf(ServiceType type)  // for the services that are internal to the game
        {
            foreach (Service s in Services.AllServices) if (s != null && s.ServiceType == type) return s;
            return null;
        }

        static void FecqBack()
        {
            for (int i = 0; i < sFecqSent.Count; i++)
            {
                Sim s = sFecqSent[i];
                if (s == null || s.HasBeenDestroyed) continue;
                sFecqFrom[i].RemoveAssignment(s);
                if (!s.HasBeenDestroyed) s.Destroy();
            }
            sFecqSent.Clear();
            sFecqFrom.Clear();
        }
        static Lot sFecqLot;
        static Sim sFecqMan;
        static Service sFecqBy;
        static bool sFecqBug, sFecqFired;
        static string sFecqWhat;

        static object FecqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFecqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FecqUndo(); sFecqSet = true; FecqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFecqSet; FecqUndo(); return r; }
            if (!sFecqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 81011) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFecqBase = (int[])c.Clone(); FecqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFecqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFecqWould[part];
            int would = c[ws] - sFecqBase[ws], fixd = c[ws + 1] - sFecqBase[ws + 1], err = c[ws + 2] - sFecqBase[ws + 2];
            bool bug;
            string detail = FecqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FecqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFecqSwitch[part];
            switch (sw)
            {
                case "emergencyfirst":
                {
                    sFecqLot = FecqLot();
                    if (Police.Instance == null || Police.Instance.IsServiceRequested(sFecqLot)) throw new McpException("emergencyfirst_force: no police here, or called already");
                    break;
                }
                case "firecrew":
                {
                    sFecqLot = FecqLot();
                    if (Firefighter.Instance == null) throw new McpException("firecrew_force: no fire department here");
                    break;
                }
                case "burglarwaitcop":
                {
                    sFecqLot = FecqLot();
                    if (FecqOf(ServiceType.Burglar) == null || Police.Instance == null) throw new McpException("burglarwaitcop_force: no burglars or no police here");
                    break;
                }
                case "firefighterwalk":
                {
                    sFecqMan = FecqPick();
                    sFecqBy = sFecqMan.SimDescription.CreatedByService;
                    sFecqMan.SimDescription.CreatedByService = Firefighter.Instance;
                    sFecqFired = sFecqMan.CanBeFired;
                    if (FecqOf(ServiceType.FakeMetaAutonomy) == null || Firefighter.Instance == null) throw new McpException("firefighterwalk_force: the services are missing here");
                    break;
                }
            }
        }

        static void FecqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFecqSwitch[part];
            switch (sw)
            {
                case "emergencyfirst":
                {
                    object round = typeof(Services).GetField("sInstance", kFecqAll).GetValue(null);
                    FieldInfo at = typeof(Services).GetField("mServiceIndex", kFecqAll);
                    List<Service> all = Services.AllServices;
                    if (all.Count < 4) throw new McpException("emergencyfirst_force: too few services");
                    int n = all.IndexOf(Police.Instance) + 1;
                    at.SetValue(round, n);  // the round has just passed the police
                    Police.Instance.MakeServiceRequest(sFecqLot, true, ObjectGuid.InvalidObjectGuid);
                    n = (int)at.GetValue(round);
                    sFecqBug = !(n < all.Count && all[n] == Police.Instance);
                    Police.Instance.ClearServiceForLot(sFecqLot);  // in the same moment, so nobody is sent
                    sFecqWhat = "the police are called right after their turn: they wait for a whole round of " + all.Count + " services " + sFecqBug;
                    break;
                }
                case "firecrew":
                {
                    int per = (int)FecqGet(null, typeof(Firefighter), "kNumTilesPerFirefighter");
                    object fires = FecqGet(sFecqLot.FireManager, typeof(FireManager), "mFires");
                    List<Fire> many = new List<Fire>();
                    // SIMULATED: no request and no turn of the fire department, which may serve another lot or send a man between two tries.
                    // Each firefighter is made by EA's own steps for one assignment (FecqSend); EA's sign for one more man at once
                    // (AssignAnother) is read after each, as CheckForAssignment does.
                    Firefighter dept = Firefighter.Instance;
                    List<Sim> before = new List<Sim>();
                    foreach (Lot l in LotManager.AllLots) foreach (Sim s in dept.GetSimsAssignedToLot(l)) before.Add(s);
                    if (dept.NumSimsAssignedToLot(sFecqLot) > 0) throw new McpException("setup: a firefighter is on duty at the test lot already");
                    FecqFree(3, before);
                    // SIMULATED fire: one tile, counted often enough for three firefighters. EA asks the tiles where they burn while the men
                    // get their orders, so it has to be a real one. It is never registered with the lot, and gone again in this same step.
                    Fire tile = GlobalFunctions.CreateObject("FireTile", sFecqLot.EntryPoint(), 0, Vector3.UnitZ) as Fire;
                    if (tile == null) throw new McpException("setup: no burning tile could be made");
                    if (tile.LotCurrent == null) tile.InternalOnSetLotCurrent(sFecqLot);
                    for (int i = 0; i <= 2 * per; i++) many.Add(tile);
                    bool more = dept.AssignAnother;
                    try
                    {
                        FecqSet(sFecqLot.FireManager, typeof(FireManager), "mFires", many);
                        do { dept.AssignAnother = false; FecqSend(dept, sFecqLot); }
                        while (dept.AssignAnother && sFecqSent.Count < 5);  // EA's pool is smaller than that
                    }
                    finally
                    {
                        FecqSet(sFecqLot.FireManager, typeof(FireManager), "mFires", fires);
                        dept.AssignAnother = more;
                        Simulator.DestroyObject(tile.ObjectId);  // not Fire.Destroy, which marks the rooms of the lot the tile was registered with
                    }
                    int crew = sFecqSent.Count;
                    int riders = 0;
                    foreach (Sim s in sFecqSent)
                    {
                        InteractionInstance i = s.InteractionQueue.GetHeadInteraction();
                        DriveToLotInServiceCar.Definition d = i == null ? null : i.InteractionDefinition as DriveToLotInServiceCar.Definition;
                        if (d != null && d.Workers != null) riders += d.Workers.Count;
                    }
                    sFecqBug = crew < 3;
                    sFecqWhat = "a fire that needs 3 firefighters: " + crew + " sent at once, " + riders + " in one engine, too few " + sFecqBug;
                    break;
                }
                case "burglarwaitcop":
                {
                    // SIMULATED: both are made by EA's own steps for one assignment, judged and taken away again in this one call, so the
                    // people of the lot never meet them. The officer counts as still on the road (the world lot).
                    int last;
                    Service burglars = FecqOf(ServiceType.Burglar);
                    Dictionary<ulong, int> days = (Dictionary<ulong, int>)FecqGet(burglars, burglars.GetType(), "WhenLastBurgled");
                    bool burgled = days.TryGetValue(sFecqLot.LotId, out last);
                    try
                    {
                        sFecqMan = FecqSend(burglars, sFecqLot);
                        Sim cop = FecqSend(Police.Instance, sFecqLot);
                        typeof(GameObject).GetField("mLotCurrent", kFecqAll).SetValue(cop, LotManager.GetWorldLot());
                        if (cop.LotCurrent == null || cop.LotCurrent == sFecqLot) throw new McpException("burglarwaitcop_force: the officer does not count as on the road");
                        BurglarSituation b = ServiceSituation.FindServiceSituationInvolving(sFecqMan) as BurglarSituation;
                        if (b == null) throw new McpException("burglarwaitcop_force: the burglar has no job");
                        b.HasBeenDefeated = true;
                        BurglarSituation.SetToWaitToBeApprehendedState(sFecqMan);  // the two calls of EA's "after the fight"
                        if (!(b.Child is BurglarSituation.WaitToBeApprehended)) throw new McpException("burglarwaitcop_force: EA's first call does not make him wait");
                        BurglarSituation.SetToLeavingUnsuccessfulState(sFecqMan);
                        sFecqBug = !(b.Child is BurglarSituation.WaitToBeApprehended);
                        sFecqWhat = "the burglar is beaten while an officer drives here: he runs off " + sFecqBug;
                    }
                    finally
                    {
                        FecqBack();
                        if (burgled) days[sFecqLot.LotId] = last; else days.Remove(sFecqLot.LotId);
                    }
                    break;
                }
                case "firefighterwalk":
                {
                    FecqOf(ServiceType.FakeMetaAutonomy).UpdateCreatedSim(sFecqMan);  // what happens to a firefighter who comes to town on his day off
                    sFecqBug = sFecqMan.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.FastRun);
                    sFecqWhat = "a firefighter off duty in town runs at full speed " + sFecqBug;
                    break;
                }
            }
        }

        static string FecqRead(int part, out bool bug)
        {
            bug = sFecqBug;
            return sFecqWhat;
        }

        // EA sends only firefighters who are not in town (FindSimForAssignment). One who strolls about off duty is taken out of the world, as
        // EA does with every service worker after his work, until enough are free.
        static int FecqFree(int want, List<Sim> onDuty)
        {
            List<SimDescription> pool = FecqGet(Firefighter.Instance, typeof(Service), "mPool") as List<SimDescription>;
            if (pool == null) return -1;
            int free = 0;
            foreach (SimDescription d in pool) if (d.CreatedSim == null) free++;
            foreach (SimDescription d in new List<SimDescription>(pool))
            {
                if (free >= want) break;
                if (d.CreatedSim == null || onDuty.Contains(d.CreatedSim) || d.Household == null || !d.Household.IsServiceNpcHousehold || d.CreatedSim == PlumbBob.SelectedActor) continue;
                d.CreatedSim.Destroy();
                if (d.CreatedSim == null) free++;
            }
            return free;
        }

        static void FecqUndo()
        {
            FecqBack();
            if (sFecqLot != null && Police.Instance != null) Police.Instance.ClearServiceForLot(sFecqLot);
            if (sFecqLot != null && Firefighter.Instance != null) Firefighter.Instance.ClearServiceForLot(sFecqLot);
            if (sFecqLot != null && Firefighter.sFirefighterDictionary != null) Firefighter.sFirefighterDictionary.Remove(sFecqLot.LotId);
            if (sFecqMan != null && !sFecqMan.HasBeenDestroyed)
            {
                sFecqMan.SimDescription.CreatedByService = sFecqBy;
                sFecqMan.CanBeFired = sFecqFired;
                sFecqMan.SimRoutingComponent.ClearWalkStyle(Sim.WalkStyle.FastRun);
            }
            sFecqLot = null; sFecqMan = null; sFecqBy = null; sFecqBug = false; sFecqWhat = null;
            sFecqSet = false; sFecqBase = null;
        }
    }
}
