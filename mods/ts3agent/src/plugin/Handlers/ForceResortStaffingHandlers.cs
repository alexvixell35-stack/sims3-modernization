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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.UI.Resort;
using Sims3.UI;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/9801 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs; the lists of the service are put back at once.
    public static partial class Handlers
    {
        static void RegisterForceResortStaffing()
        {
            Dispatcher.Register("resortuniformheir_force", delegate (Args a) { return FzbRun(a, 0); });
            Dispatcher.Register("resortuniformorder_force", delegate (Args a) { return FzbRun(a, 1); });
            Dispatcher.Register("resortfirstclerk_force", delegate (Args a) { return FzbRun(a, 2); });
            Dispatcher.Register("resortcrewleave_force", delegate (Args a) { return FzbRun(a, 3); });
            Dispatcher.Register("resortstandowner_force", delegate (Args a) { return FzbRun(a, 4); });
            Dispatcher.Register("resortstandfood_force", delegate (Args a) { return FzbRun(a, 5); });
        }

        static readonly string[] kFzbSwitch = { "resortuniformheir", "resortuniformorder", "resortfirstclerk", "resortcrewleave", "resortstandowner", "resortstandfood" };
        static readonly int[] kFzbWould = { 85030, 85033, 85036, 85039, 85042, 85045 };
        const BindingFlags kFzbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFzbBase;
        static bool sFzbSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FzbPick(params Sim[] not)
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
        static T FzbObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFzbMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFzbMade = new List<GameObject>();
        delegate void FzbVoidFn();
        static object FzbGet(object o, Type t, string f) { return t.GetField(f, kFzbAll).GetValue(o); }
        static void FzbSet(object o, Type t, string f, object v) { t.GetField(f, kFzbAll).SetValue(o, v); }
        // By the parameters of the delegate: a Definition has a second, inherited Test with other ones, and calling that one ends the game.
        static Delegate FzbFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] want = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) want[i] = p[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kFzbAll | BindingFlags.DeclaredOnly, null, want, null);
            if (f == null) f = t.GetMethod(m, kFzbAll, null, want, null);
            if (f == null) throw new McpException("setup: method not found: " + t.FullName + "." + m);
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        static InteractionInstance FzbMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFzbAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // An open resort with a tower (Isla Paradiso), as if the household of the player owned it: only the entry in its list, no event, no money.
        static Lot FzbResort(bool own)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.ResortManager == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort || l.GetObjects<IResortTower>().Length == 0 || l.ResortManager.Closed) continue;
                if (own && Household.ActiveHousehold.RealEstateManager.FindVenueProperty(l) == null)
                {
                    sFzbDeed = new Sims3.Gameplay.RealEstate.PropertyData.Venue(l, Household.ActiveHousehold.RealEstateManager);
                    FzbDeeds().Add(sFzbDeed);
                }
                return l;
            }
            throw new McpException("no open resort with a tower (Island Paradise world needed)");
        }

        static List<Sims3.Gameplay.RealEstate.PropertyData> FzbDeeds()
        {
            return (List<Sims3.Gameplay.RealEstate.PropertyData>)FzbGet(Household.ActiveHousehold.RealEstateManager, typeof(Sims3.Gameplay.RealEstate.RealEstateManager), "mAllProperties");
        }

        static void FzbGiveBack()
        {
            if (sFzbDeed != null) FzbDeeds().Remove(sFzbDeed);
            sFzbDeed = null;
        }

        static MethodInfo FzbFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFzbAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static Sims3.Gameplay.RealEstate.PropertyData sFzbDeed;
        static Lot sFzbLot;
        static bool sFzbBug;
        static string sFzbWhat;
        static readonly Sim[] sFzbSims = new Sim[2];
        static ResortFoodStand sFzbStand;
        static object sFzbMenu;
        static Vector3 sFzbHome;
        delegate bool FzbRunFn();
        delegate bool FzbTestFn(Sim a, ResortFoodStand target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static object FzbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFzbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FzbUndo(); sFzbSet = true; FzbSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFzbSet; FzbUndo(); return r; }
            if (!sFzbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 85047) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFzbBase = (int[])c.Clone(); FzbTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFzbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFzbWould[part];
            int would = c[ws] - sFzbBase[ws], fixd = c[ws + 1] - sFzbBase[ws + 1], err = c[ws + 2] - sFzbBase[ws + 2];
            bool bug;
            string detail = FzbRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FzbSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFzbSwitch[part];
            switch (sw)
            {
                case "resortcrewleave":
                {
                    sFzbLot = FzbResort(false);
                    break;
                }
                case "resortstandowner":
                {
                    foreach (ResortFoodStand x in Sims3.Gameplay.Queries.GetObjects<ResortFoodStand>()) if (x.InWorld && x.ResortStaffedObjectComponent != null && x.ResortStaffedObjectComponent.MoonlightingSim == null) { sFzbStand = x; break; }
                    if (sFzbStand == null) throw new McpException("resortstandowner_force: no resort food stand in town (Island Paradise world needed)");
                    sFzbSims[0] = FzbPick(); sFzbSims[1] = FzbPick(sFzbSims);
                    sFzbHome = sFzbSims[0].Position;
                    sFzbSims[0].SetPosition(sFzbStand.GetPositionOfSlot(Slot.RoutingSlot_1));
                    break;
                }
                case "resortstandfood":
                {
                    sFzbSims[0] = FzbPick();
                    ResortFoodStand[] all = Sims3.Gameplay.Queries.GetObjects<ResortFoodStand>();
                    int none = 0;
                    foreach (ResortFoodStand x in all) { if ((byte)(ResortFoodStand.FoodDrinkQuality)FzbGet(x, typeof(ResortFoodStand), "mFoodDrinkQuality") == 0) none++; if (sFzbStand == null) sFzbStand = x; }
                    r["stands"] = all.Length; r["without_menu"] = none;  // how many came out of the world file like this
                    if (sFzbStand == null) throw new McpException("resortstandfood_force: no resort food stand in town (Island Paradise world needed)");
                    sFzbMenu = FzbGet(sFzbStand, typeof(ResortFoodStand), "mFoodDrinkQuality");
                    break;
                }
            }
        }

        static void FzbTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFzbSwitch[part];
            switch (sw)
            {
                case "resortuniformheir":
                {
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = (Dictionary<ObjectGuid, ResortWorker.WorkerInfo>)FzbGet(ResortWorker.Instance, typeof(ResortWorker), "mWorkerInfo");
                    GameObject job = null;
                    foreach (ObjectGuid g in all.Keys) { job = GameObject.GetObject(g); if (job != null && job.InWorld) break; }
                    if (job == null) throw new McpException(sw + "_force: no desk or food stand with staff (Island Paradise world needed)");
                    ResortWorker.WorkerInfo w = all[job.ObjectId];
                    ulong wanted = w.DesiredSimDescriptionID, current = w.CurrentSimDescriptionID;
                    bool own = w.IsUsingCustomUniform;
                    ServiceSituation at = w.Situation;

                    try
                    {
                        w.DesiredSimDescriptionID = FzbPick().SimDescription.SimDescriptionId;  // the employee with a uniform of his own has left the service
                        w.IsUsingCustomUniform = true;
                        ResortWorker.Instance.ValidateWorkersInternal(false);
                        sFzbBug = w.IsUsingCustomUniform;
                        sFzbWhat = "the successor counts as one with a uniform of his own " + sFzbBug;
                    }
                    finally { w.DesiredSimDescriptionID = wanted; w.CurrentSimDescriptionID = current; w.IsUsingCustomUniform = own; w.Situation = at; }
                    break;
                }
                case "resortuniformorder":
                {
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = (Dictionary<ObjectGuid, ResortWorker.WorkerInfo>)FzbGet(ResortWorker.Instance, typeof(ResortWorker), "mWorkerInfo");
                    GameObject job = null;
                    foreach (ObjectGuid g in all.Keys) { job = GameObject.GetObject(g); if (job != null && job.InWorld) break; }
                    if (job == null) throw new McpException(sw + "_force: no desk or food stand with staff (Island Paradise world needed)");
                    ResortWorker.WorkerInfo w = all[job.ObjectId];
                    ulong wanted = w.DesiredSimDescriptionID, current = w.CurrentSimDescriptionID;
                    bool own = w.IsUsingCustomUniform;
                    ServiceSituation at = w.Situation;

                    try
                    {
                        if (wanted == 0UL) w.DesiredSimDescriptionID = ResortWorker.Instance.GetHireableSimDescriptions(1)[0].SimDescriptionId;
                        w.IsUsingCustomUniform = true;
                        Type t = typeof(ResortStaffedObjectComponent).GetNestedType("AssignResortUniform", kFzbAll);
                        ((FzbRunFn)FzbFn(typeof(FzbRunFn), FzbMake(t, job, Sim.ActiveActor), t, "Run"))();  // the order in the menu of the desk
                        sFzbBug = w.IsUsingCustomUniform;
                        sFzbWhat = "the order for one employee did nothing " + sFzbBug;
                    }
                    finally { w.DesiredSimDescriptionID = wanted; w.CurrentSimDescriptionID = current; w.IsUsingCustomUniform = own; w.Situation = at; }
                    break;
                }
                case "resortfirstclerk":
                {
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = (Dictionary<ObjectGuid, ResortWorker.WorkerInfo>)FzbGet(ResortWorker.Instance, typeof(ResortWorker), "mWorkerInfo");
                    GameObject job = null;
                    foreach (ObjectGuid g in all.Keys) { job = GameObject.GetObject(g); if (job != null && job.InWorld) break; }
                    if (job == null) throw new McpException(sw + "_force: no desk or food stand with staff (Island Paradise world needed)");
                    ResortWorker.WorkerInfo w = all[job.ObjectId];
                    ulong wanted = w.DesiredSimDescriptionID, current = w.CurrentSimDescriptionID;
                    bool own = w.IsUsingCustomUniform;
                    ServiceSituation at = w.Situation;

                    try
                    {
                        ulong hired = ResortWorker.Instance.GetHireableSimDescriptions(4)[0].SimDescriptionId;
                        w.Situation = (ServiceSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ResortWorkerSituation));  // he is at work
                        int n = 0;
                        do
                        {
                            w.CurrentSimDescriptionID = hired;
                            w.DesiredSimDescriptionID = 0UL;  // a new desk: nobody has the job yet
                            ResortWorker.Instance.ValidateWorkersInternal(false);
                        }
                        while (w.DesiredSimDescriptionID == hired && ModOn(sw) != true && ++n < 20);  // EA draws one of at least four
                        sFzbBug = w.DesiredSimDescriptionID != hired;
                        sFzbWhat = "the job goes to somebody else right after he was hired " + sFzbBug;
                    }
                    finally { w.DesiredSimDescriptionID = wanted; w.CurrentSimDescriptionID = current; w.IsUsingCustomUniform = own; w.Situation = at; }
                    break;
                }
                case "resortcrewleave":
                {
                    ResortMaintenanceSituation m = (ResortMaintenanceSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ResortMaintenanceSituation));
                    Type root = typeof(ResortMaintenanceSituation), t = root;
                    while (root.Name != "RootSituation") root = root.BaseType;
                    FzbSet(m, root, "mLot", sFzbLot);
                    FzbSet(m, root, "mLotId", sFzbLot.LotId);
                    AlarmHandle a = sFzbLot.AlarmManager.AddAlarm(5f, TimeUnit.Hours, delegate { }, "resortcrewleave_force", AlarmType.NeverPersisted, null);
                    FzbSet(m, t, "mHandle", a);
                    FzbSet(m, t, "mTimeUpHandle", AlarmHandle.kInvalidHandle);
                    try { m.SetToLeave(); }
                    catch (Exception) { }  // this one has no worker who could walk away; the alarms are what counts
                    sFzbBug = (AlarmHandle)FzbGet(m, t, "mHandle") != AlarmHandle.kInvalidHandle;
                    sFzbLot.AlarmManager.RemoveAlarm(a);
                    sFzbWhat = "the alarm that puts him back to work still runs " + sFzbBug;
                    break;
                }
                case "resortstandowner":
                {
                    Type c = typeof(ResortStaffedObjectComponent), buy = typeof(ResortFoodStand).GetNestedType("Buy_FoodFromResortFoodStand", kFzbAll), def = buy.GetNestedType("Definition", kFzbAll);
                    if (sFzbSims[0].LotCurrent != sFzbStand.LotCurrent) throw new McpException("resortstandowner_force: the seller is not at the stand");
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = (Dictionary<ObjectGuid, ResortWorker.WorkerInfo>)FzbGet(ResortWorker.Instance, typeof(ResortWorker), "mWorkerInfo");
                    ResortWorker.WorkerInfo w = all[sFzbStand.ObjectId];
                    ulong current = w.CurrentSimDescriptionID;
                    FieldInfo self = c.GetField("mMoonlightingSim", kFzbAll);
                    try
                    {
                        w.CurrentSimDescriptionID = 0UL;  // "Do it yourself" has sent the clerk home
                        self.SetValue(sFzbStand.ResortStaffedObjectComponent, sFzbSims[0]);
                        GreyedOutTooltipCallback tip = null;
                        object d = buy.GetField("Singleton", kFzbAll).GetValue(null);
                        sFzbBug = !((FzbTestFn)FzbFn(typeof(FzbTestFn), d, def, "Test"))(sFzbSims[1], sFzbStand, true, ref tip);
                        sFzbWhat = "with the owner at the stand a guest cannot buy " + sFzbBug;
                    }
                    finally { w.CurrentSimDescriptionID = current; self.SetValue(sFzbStand.ResortStaffedObjectComponent, null); }
                    break;
                }
                case "resortstandfood":
                {
                    FzbSet(sFzbStand, typeof(ResortFoodStand), "mFoodDrinkQuality", (ResortFoodStand.FoodDrinkQuality)0);  // as LoadWorldBuilderData leaves a stand of low quality
                    int n = sFzbStand.GetAvailibleFoodGuids(BaseFoodStand.FoodType.None, sFzbSims[0]).Count;
                    sFzbBug = n == 0;
                    sFzbWhat = "the stand has nothing to eat " + sFzbBug;
                    break;
                }
            }
        }

        static string FzbRead(int part, out bool bug)
        {
            bug = sFzbBug;
            return sFzbWhat;
        }

        static void FzbUndo()
        {
            if (sFzbMenu != null && sFzbStand != null) FzbSet(sFzbStand, typeof(ResortFoodStand), "mFoodDrinkQuality", sFzbMenu);
            if (sFzbSims[1] != null && !sFzbSims[0].HasBeenDestroyed) sFzbSims[0].SetPosition(sFzbHome);
            foreach (GameObject g in sFzbMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFzbMade.Clear();
            FzbGiveBack();
            sFzbSims[0] = null; sFzbSims[1] = null; sFzbStand = null; sFzbMenu = null; sFzbLot = null; sFzbWhat = null; sFzbBug = false;
            sFzbSet = false; sFzbBase = null;
        }
    }
}
