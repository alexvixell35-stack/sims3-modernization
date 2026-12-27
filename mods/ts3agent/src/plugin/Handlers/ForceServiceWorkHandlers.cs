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
using Sims3.Gameplay.UI;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/9401 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The workers go to an empty lot of another household and are taken back by op undo. Nothing of the player's household is
    // touched. servicesenter and mailreachnote have no step (docs/9401).
    public static partial class Handlers
    {
        static void RegisterForceServiceWork()
        {
            Dispatcher.Register("svcbirthdayjob_force", delegate (Args a) { return FswRun(a, 0); });
            Dispatcher.Register("sitterbutler_force", delegate (Args a) { return FswRun(a, 1); });
            Dispatcher.Register("servicereorder_force", delegate (Args a) { return FswRun(a, 2); });
            Dispatcher.Register("deliveryretry_force", delegate (Args a) { return FswRun(a, 3); });
            Dispatcher.Register("maidchecklazy_force", delegate (Args a) { return FswRun(a, 4); });
        }

        static readonly string[] kFswSwitch = { "svcbirthdayjob", "sitterbutler", "servicereorder", "deliveryretry", "maidchecklazy" };
        static readonly int[] kFswWould = { 81030, 81033, 81036, 81039, 81048 };
        const BindingFlags kFswAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFswBase;
        static bool sFswSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FswPick(params Sim[] not)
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
        static T FswObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFswMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFswMade = new List<GameObject>();
        delegate void FswVoidFn();
        static object FswGet(object o, Type t, string f) { return t.GetField(f, kFswAll).GetValue(o); }
        static void FswSet(object o, Type t, string f, object v) { t.GetField(f, kFswAll).SetValue(o, v); }
        static Delegate FswFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFswAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FswMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFswAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A lived-in lot of another household, for a call that has nothing to do with the player.
        static Lot FswLot()
        {
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsResidentialLot && l.Household != null && !l.Household.IsActive && l.FireManager.NoFire && !l.HasVirtualResidentialSlots && l.GetSimsCount() == 0) return l;
            throw new McpException("no empty lot of another household");
        }

        delegate SimDescription FswFindFn(Lot lot);
        delegate ServiceSituation FswMakeFn(Lot lot, Sim worker, int cost, ObjectGuid asked);
        delegate void FswAddFn(Sim worker, Lot lot, ServiceSituation job);
        static readonly List<Sim> sFswSent = new List<Sim>();
        static readonly List<Service> sFswFrom = new List<Service>();

        // Sends a worker of this service to the lot by EA's own steps, without waiting for the hour or the round.
        static Sim FswSend(Service v, Lot lot)
        {
            if (v == null) throw new McpException("this service does not exist in this world");
            Type t = v.GetType();
            SimDescription d = ((FswFindFn)Delegate.CreateDelegate(typeof(FswFindFn), v, t.GetMethod("FindSimForAssignment", kFswAll)))(lot);  // bind-ok: EA's concrete methods
            if (d == null) throw new McpException("no worker for " + v.ServiceType);
            Sim s = v.CreateSim(lot, d);
            sFswSent.Add(s);
            sFswFrom.Add(v);
            ServiceSituation job = ((FswMakeFn)Delegate.CreateDelegate(typeof(FswMakeFn), v, t.GetMethod("InternalCreateSituation", kFswAll)))(lot, s, 0, ObjectGuid.InvalidObjectGuid);  // bind-ok
            ((FswAddFn)Delegate.CreateDelegate(typeof(FswAddFn), v, typeof(Service).GetMethod("AddAssignment", kFswAll)))(s, lot, job);  // bind-ok
            return s;
        }

        static Service FswOf(ServiceType type)  // for the services that are internal to the game
        {
            foreach (Service s in Services.AllServices) if (s != null && s.ServiceType == type) return s;
            return null;
        }

        static void FswBack()
        {
            for (int i = 0; i < sFswSent.Count; i++)
            {
                Sim s = sFswSent[i];
                if (s == null || s.HasBeenDestroyed) continue;
                sFswFrom[i].RemoveAssignment(s);
                if (!s.HasBeenDestroyed) s.Destroy();
            }
            sFswSent.Clear();
            sFswFrom.Clear();
        }
        static Lot sFswLot;
        static Sim sFswMan;
        static string sFswWork;
        // Orders the first cleaning work in town that EA accepts (a glass, for one, is put away only out of her own hand).
        static string FswClean(Sim s)
        {
            string no = "";
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (!g.InWorld || g.HasBeenDestroyed || g.Interactions == null) continue;
                foreach (InteractionObjectPair p in g.Interactions)
                {
                    if (p.Tradeoff == null || !p.Tradeoff.SatisfiesCommodity(CommodityKind.BeMaid)) continue;
                    InteractionInstance work = p.InteractionDefinition.CreateInstance(p.Target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    work.InteractionObjectPair = p;
                    if (s.InteractionQueue.AddNext(work)) return work.GetType().FullName;
                    if (no.Length < 600) no += " " + work.GetType().FullName;
                }
            }
            return "cleaning work in town, all refused or none:" + no;
        }
        static Household sFswKid, sFswHad;
        static float sFswAge = -1f;
        static bool sFswBug;
        static string sFswWhat;
        delegate bool FswBoolFn();
        static float FswYears(SimDescription d, float set)
        {
            if (set >= 0f) FswSet(d, typeof(SimDescription), "AgingYearsSinceLastAgeTransition", set);
            return d.YearsSinceLastAgeTransition;
        }

        static object FswRun(Args a, int part)
        {
            RequireLive();
            string sw = kFswSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FswUndo(); sFswSet = true; FswSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFswSet; FswUndo(); return r; }
            if (!sFswSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 81050) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFswBase = (int[])c.Clone(); FswTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFswBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFswWould[part];
            int would = c[ws] - sFswBase[ws], fixd = c[ws + 1] - sFswBase[ws + 1], err = c[ws + 2] - sFswBase[ws + 2];
            bool bug;
            string detail = FswRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FswSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFswSwitch[part];
            switch (sw)
            {
                case "svcbirthdayjob":
                {
                    sFswLot = FswLot();
                    if (Butler.Instance == null) throw new McpException("svcbirthdayjob_force: no butler here (Late Night not installed)");
                    sFswMan = FswSend(Butler.Instance, sFswLot);
                    SimDescription d = sFswMan.SimDescription;
                    sFswAge = FswYears(d, -1f);
                    FswYears(d, sFswAge + AgingManager.Singleton.SimDaysToAgingYears(AgingManager.NumDaysBeforeAging(d) - 0.5f));  // half a day before his birthday
                    if (AgingManager.NumDaysBeforeAging(d) > 1f) throw new McpException("svcbirthdayjob_force: the age could not be set");
                    break;
                }
                case "sitterbutler":
                {
                    sFswLot = FswLot();
                    if (Butler.Instance == null || Babysitter.Instance == null) throw new McpException("sitterbutler_force: no butler here (Late Night not installed)");
                    sFswMan = FswSend(Butler.Instance, sFswLot);
                    sFswKid = Household.Create();
                    SimDescription kid = Genetics.MakeSim(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, WorldName.SunsetValley, uint.MaxValue);
                    sFswKid.Add(kid);
                    sFswHad = sFswLot.Household;
                    break;
                }
                case "servicereorder":
                {
                    sFswLot = FswLot();
                    sFswMan = FswSend(Maid.Instance, sFswLot);
                    Maid.Instance.MakeServiceRequest(sFswLot, false, ObjectGuid.InvalidObjectGuid);  // cancelled by mistake
                    break;
                }
                case "deliveryretry":
                {
                    sFswLot = FswLot();
                    sFswMan = FswSend(Maid.Instance, sFswLot);
                    Maid.Instance.MakeServiceRequest(sFswLot, true, ObjectGuid.InvalidObjectGuid, false, 0);
                    ServiceSituation job = ServiceSituation.FindServiceSituationInvolving(sFswMan);
                    foreach (Type t in typeof(MaidSituation).GetNestedTypes(kFswAll))
                        if (t.Name == "RouteToLot" && !t.IsGenericTypeDefinition) job.SetState((Situation)Activator.CreateInstance(t, new object[] { job }));
                    if (!job.GetLeaf().GetType().Name.StartsWith("RouteToLot")) job.SetState(new ServiceSituation.RouteToLot<MaidSituation, MaidSituation.Cleaning>((MaidSituation)job));
                    break;
                }
                case "maidchecklazy":
                {
                    sFswLot = FswLot();
                    FswMaid();
                    break;
                }
            }
        }

        // A maid whose job is at its cleaning stage
        static void FswMaid()
        {
            sFswMan = FswSend(Maid.Instance, sFswLot);
            ServiceSituation job = ServiceSituation.FindServiceSituationInvolving(sFswMan);
            job.SetState(new MaidSituation.Cleaning((MaidSituation)job));
            sFswMan.InteractionQueue.CancelAllInteractions();
        }

        static void FswTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFswSwitch[part];
            switch (sw)
            {
                case "svcbirthdayjob":
                {
                    SimDescription d = sFswMan.SimDescription;
                    ((FswVoidFn)FswFn(typeof(FswVoidFn), Butler.Instance, typeof(Service), "CheckIfSimsShouldBeRemovedFromPool"))();  // the first step of his turn in the round
                    sFswBug = !Butler.Instance.IsServiceAssigned(d);
                    sFswWhat = "half a day before his birthday: the butler is gone " + sFswBug;
                    break;
                }
                case "sitterbutler":
                {
                    FswSet(sFswLot, typeof(Lot), "mHousehold", sFswKid);
                    Sim child = sFswKid.AllSimDescriptions[0].Instantiate(sFswLot.EntryPoint());
                    sFswKid.SetLot(sFswLot);
                    bool said = sFswLot.CheckIfLotNeedsBabysitter();  // what a switch to this family does
                    sFswBug = Babysitter.Instance.IsServiceRequested(sFswLot);
                    Babysitter.Instance.ClearServiceForLot(sFswLot);  // in the same moment, so nobody is sent
                    sFswWhat = "a child alone with the butler: a babysitter is called too " + sFswBug + " (told the player " + said + ", child at home " + child.IsAtHome + ")";
                    break;
                }
                case "servicereorder":
                {
                    ServicesModel m = new ServicesModel();
                    m.Lot = sFswLot;
                    Sims3.UI.ServiceInfo i = m.GetServiceInfo(Maid.Instance);
                    i.mActive = !i.mActive;  // the player chooses the row
                    m.MakeServiceRequest(i);
                    sFswBug = !Maid.Instance.IsServiceRequested(sFswLot);
                    sFswWhat = "the maid is ordered again while today's maid is still here: refused " + sFswBug;
                    break;
                }
                case "deliveryretry":
                {
                    ServiceSituation.FindServiceSituationInvolving(sFswMan).Exit();  // the drive failed for the last time
                    sFswBug = Maid.Instance.WhenLastAssignedToLot(sFswLot) == SimClock.ElapsedCalendarDays();
                    sFswWhat = "the maid never got here: the day counts as done " + sFswBug;
                    break;
                }
                case "maidchecklazy":
                {
                    int[] n = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int had = n[81049];
                    ServiceSituation at = sFswMan.HasBeenDestroyed || sFswMan.InteractionQueue == null ? null : ServiceSituation.FindServiceSituationInvolving(sFswMan);
                    if (at == null || !(at.Child is MaidSituation.Cleaning)) { FswBack(); FswMaid(); }  // the game took her away
                    InteractionInstance i = sFswMan.InteractionQueue.GetHeadInteraction();
                    if (i == null || !i.SatisfiesCommodity(CommodityKind.BeMaid)) { sFswWork = FswClean(sFswMan); i = sFswMan.InteractionQueue.GetHeadInteraction(); }  // ordered here: a short work is over before the next step
                    if (i == null || !i.SatisfiesCommodity(CommodityKind.BeMaid))
                        throw new McpException("maidchecklazy_force: she does not clean" + (sFswWork == null ? "" : ", asked for " + sFswWork) + "; first in the queue of " + sFswMan.InteractionQueue.Count + ": " + (i == null ? "nothing" : i.GetType().Name + " yet"));
                    bool go = ((FswBoolFn)FswFn(typeof(FswBoolFn), ServiceSituation.FindServiceSituationInvolving(sFswMan).Child, typeof(MaidSituation.Cleaning), "ShouldMaidContinueCleaning"))();
                    if (!go) throw new McpException("maidchecklazy_force: the answer changed");
                    sFswBug = n[81049] == had;  // the search itself leaves no trace; the counter says that it was left out
                    sFswWhat = "the maid is at work: the whole house is searched for more work " + sFswBug;
                    break;
                }
            }
        }

        static string FswRead(int part, out bool bug)
        {
            bug = sFswBug;
            return sFswWhat;
        }

        static void FswUndo()
        {
            if (sFswMan != null && sFswAge >= 0f) FswYears(sFswMan.SimDescription, sFswAge);
            if (sFswHad != null && sFswLot != null) FswSet(sFswLot, typeof(Lot), "mHousehold", sFswHad);
            if (sFswKid != null) { sFswKid.SetLot(null); sFswKid.Destroy(); }
            FswBack();
            if (sFswLot != null) foreach (Service v in new Service[] { Maid.Instance, Butler.Instance, Babysitter.Instance }) if (v != null) v.ClearServiceForLot(sFswLot);
            sFswLot = null; sFswMan = null; sFswKid = null; sFswHad = null; sFswAge = -1f; sFswBug = false; sFswWhat = null;
            sFswSet = false; sFswBase = null;
        }
    }
}
