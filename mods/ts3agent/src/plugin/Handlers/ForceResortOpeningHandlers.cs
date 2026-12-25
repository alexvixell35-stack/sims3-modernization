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
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // Forced repros for docs/9802 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The household of the player is only entered as the owner of a resort while a test needs it; its money is put back.
    public static partial class Handlers
    {
        static void RegisterForceResortOpening()
        {
            Dispatcher.Register("resortcloseowner_force", delegate (Args a) { return FzcRun(a, 0); });
            Dispatcher.Register("resortreopen_force", delegate (Args a) { return FzcRun(a, 1); });
            Dispatcher.Register("resortvaluefresh_force", delegate (Args a) { return FzcRun(a, 2); });
            Dispatcher.Register("resortextendprice_force", delegate (Args a) { return FzcRun(a, 3); });
            Dispatcher.Register("resortnocapacity_force", delegate (Args a) { return FzcRun(a, 4); });
            Dispatcher.Register("resortbuffetserved_force", delegate (Args a) { return FzcRun(a, 5); });
            Dispatcher.Register("towerpetals_force", delegate (Args a) { return FzcRun(a, 6); });
        }

        static readonly string[] kFzcSwitch = { "resortcloseowner", "resortreopen", "resortvaluefresh", "resortextendprice", "resortnocapacity", "resortbuffetserved", "towerpetals" };
        static readonly int[] kFzcWould = { 85060, 85063, 85066, 85069, 85072, 85075, 85078 };
        const BindingFlags kFzcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFzcBase;
        static bool sFzcSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FzcPick(params Sim[] not)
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
        static T FzcObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFzcMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFzcMade = new List<GameObject>();
        delegate void FzcVoidFn();
        static object FzcGet(object o, Type t, string f) { return t.GetField(f, kFzcAll).GetValue(o); }
        static void FzcSet(object o, Type t, string f, object v) { t.GetField(f, kFzcAll).SetValue(o, v); }
        static Delegate FzcFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFzcAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FzcMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFzcAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // An open resort with a tower (Isla Paradiso), as if the household of the player owned it: only the entry in its list, no event, no money.
        static Lot FzcResort(bool own)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.ResortManager == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort || l.GetObjects<IResortTower>().Length == 0 || l.ResortManager.Closed) continue;
                if (own && Household.ActiveHousehold.RealEstateManager.FindVenueProperty(l) == null)
                {
                    sFzcDeed = new Sims3.Gameplay.RealEstate.PropertyData.Venue(l, Household.ActiveHousehold.RealEstateManager);
                    FzcDeeds().Add(sFzcDeed);
                }
                return l;
            }
            throw new McpException("no open resort with a tower (Island Paradise world needed)");
        }

        static List<Sims3.Gameplay.RealEstate.PropertyData> FzcDeeds()
        {
            return (List<Sims3.Gameplay.RealEstate.PropertyData>)FzcGet(Household.ActiveHousehold.RealEstateManager, typeof(Sims3.Gameplay.RealEstate.RealEstateManager), "mAllProperties");
        }

        static void FzcGiveBack()
        {
            if (sFzcDeed != null) FzcDeeds().Remove(sFzcDeed);
            sFzcDeed = null;
        }

        static MethodInfo FzcFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFzcAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static Sims3.Gameplay.RealEstate.PropertyData sFzcDeed;
        static Lot sFzcLot;
        static bool sFzcBug;
        static string sFzcWhat;
        static readonly Sim[] sFzcSims = new Sim[2];
        static ResortTower sFzcTower;
        static object sFzcQuality;
        static int sFzcValue, sFzcFunds;
        static Vector3 sFzcAt;
        delegate bool FzcRunFn();
        delegate string FzcNameFn(Sim a, ResortFrontDesk target, InteractionObjectPair iop);

        // For one call: this Sim is the only one on the lists of Sims of all resorts, on this lot; Back() puts everything back.
        class FzcHere
        {
            readonly Sim sim;
            readonly Lot was;
            readonly List<Lot> lots = new List<Lot>();
            readonly List<object> lists = new List<object>();
            readonly List<InteractionInstance> before = new List<InteractionInstance>();

            public FzcHere(Sim s, Lot at)
            {
                sim = s;
                was = (Lot)FzcGet(s, typeof(GameObject), "mLotCurrent");
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) before.Add(i);
                foreach (Lot l in LotManager.GetCommercialLots(CommercialLotSubType.kEP10_Resort) ?? new List<Lot>())
                {
                    lots.Add(l); lists.Add(FzcGet(l, typeof(Lot), "mSims"));
                    List<Sim> only = new List<Sim>();
                    if (l == at) only.Add(s);
                    FzcSet(l, typeof(Lot), "mSims", only);
                }
                FzcSet(s, typeof(GameObject), "mLotCurrent", at);
            }

            // How many orders the call gave this Sim (with a class: only those aimed at an object of it); they are taken back.
            public int TakeNewOrders(Type target)
            {
                int n = 0;
                foreach (InteractionInstance i in new List<InteractionInstance>(sim.InteractionQueue.InteractionList))
                {
                    if (before.Contains(i)) continue;
                    if (target == null || i.Target != null && target.IsInstanceOfType(i.Target)) n++;
                    sim.InteractionQueue.RemoveInteractionByRef(i);
                }
                return n;
            }

            public void Back()
            {
                for (int i = 0; i < lots.Count; i++) FzcSet(lots[i], typeof(Lot), "mSims", lists[i]);
                FzcSet(sim, typeof(GameObject), "mLotCurrent", was);
            }
        }

        static object FzcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFzcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FzcUndo(); sFzcSet = true; FzcSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFzcSet; FzcUndo(); return r; }
            if (!sFzcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 85080) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFzcBase = (int[])c.Clone(); FzcTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFzcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFzcWould[part];
            int would = c[ws] - sFzcBase[ws], fixd = c[ws + 1] - sFzcBase[ws + 1], err = c[ws + 2] - sFzcBase[ws + 2];
            bool bug;
            string detail = FzcRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FzcSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFzcSwitch[part];
            switch (sw)
            {
                case "resortcloseowner":
                {
                    sFzcLot = FzcResort(true);
                    sFzcSims[0] = Sim.ActiveActor;
                    if (sFzcSims[0] == null) throw new McpException("resortcloseowner_force: no active Sim");
                    break;
                }
                case "resortreopen":
                {
                    foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsCommunityLot && l.GetObjects<IResortTower>().Length == 0 && l.GetAllActors().Count == 0) { sFzcLot = l; break; }
                    if (sFzcLot == null) throw new McpException("resortreopen_force: no empty community lot");
                    sFzcDeed = new Sims3.Gameplay.RealEstate.PropertyData.Venue(sFzcLot, Household.ActiveHousehold.RealEstateManager);
                    FzcDeeds().Add(sFzcDeed);
                    break;
                }
                case "resortvaluefresh":
                {
                    sFzcLot = FzcResort(true);
                    foreach (ResortTower x in sFzcLot.GetObjects<ResortTower>()) if ((ushort)FzcGet(x, typeof(ResortTower), "mQuality") < x.ResortTuning.kQualityCount - 1) { sFzcTower = x; break; }
                    if (sFzcTower == null) throw new McpException("resortvaluefresh_force: no tower that can be upgraded");
                    sFzcQuality = FzcGet(sFzcTower, typeof(ResortTower), "mQuality");
                    sFzcValue = (int)typeof(GameObject).GetProperty("ValueModifier", kFzcAll).GetValue(sFzcTower, null);
                    sFzcFunds = Household.ActiveHousehold.FamilyFunds;
                    sFzcLot.UpdateCachedCost();
                    FzcSet(sFzcDeed, typeof(Sims3.Gameplay.RealEstate.PropertyData.Venue), "mLotCost", sFzcLot.Cost);
                    break;
                }
                case "resortextendprice":
                {
                    sFzcLot = FzcResort(false);
                    sFzcSims[0] = FzcPick(); sFzcSims[1] = FzcPick(sFzcSims);
                    List<Sim> two = new List<Sim>(sFzcSims);
                    foreach (Sim s in sFzcSims) sFzcLot.ResortManager.CheckInSim(s, 2, ObjectGuid.InvalidObjectGuid, two);
                    break;
                }
                case "resortnocapacity":
                {
                    sFzcLot = FzcResort(false);
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.LotHome != null && s.IsHuman && !s.IsSelectable && s.Service == null && s.Household != null && !sFzcLot.ResortManager.IsCheckedIn(s)) { sFzcSims[0] = s; break; }
                    if (sFzcSims[0] == null) throw new McpException("resortnocapacity_force: no NPC with a home");
                    break;
                }
                case "resortbuffetserved":
                {
                    int most = 0;
                    foreach (Lot l in LotManager.GetCommercialLots(CommercialLotSubType.kEP10_Resort) ?? new List<Lot>())
                    {
                        int n = l.GetObjects<ResortBuffetTable>().Length;
                        if (n > most) { most = n; sFzcLot = l; }
                    }
                    if (most == 0) throw new McpException("resortbuffetserved_force: no resort with a buffet table");
                    if (most == 1)  // the case needs two tables: a second one of the same kind beside the first, taken away by undo
                    {
                        ResortBuffetTable first = sFzcLot.GetObjects<ResortBuffetTable>()[0];
                        GameObject second = first.Copy() as GameObject;
                        if (!(second is ResortBuffetTable)) throw new McpException("resortbuffetserved_force: no second buffet table could be made");
                        sFzcMade.Add(second);
                        second.SetPosition(first.Position);
                        second.AddToWorld();
                    }
                    Sim any = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.Household == null || s.Service != null || s.IsSleeping || s.Motives == null || !s.Motives.HasMotive(CommodityKind.Hunger)) continue;
                        any = s;
                        if (s.InteractionQueue.Count == 0) break;
                    }
                    if (any == null) throw new McpException("resortbuffetserved_force: no NPC who can be hungry");
                    sFzcSims[0] = any;
                    r["tables"] = most;
                    break;
                }
                case "towerpetals":
                {
                    sFzcLot = FzcResort(false);
                    break;
                }
            }
        }

        static void FzcTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFzcSwitch[part];
            switch (sw)
            {
                case "resortcloseowner":
                {
                    // SIMULATED: nobody walks. For this one call the owner is the only one on the resort's list of Sims and has it as his
                    // lot, and the lists of guests are set aside, so closing sends no real guest away.
                    Type t = typeof(ResortManager);
                    ResortManager m = sFzcLot.ResortManager;
                    System.Collections.IDictionary guests = (System.Collections.IDictionary)FzcGet(m, t, "mCheckedInSims");
                    Sim owner = sFzcSims[0];
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    bool order = false, accepts = false;
                    FzcHere here = new FzcHere(owner, sFzcLot);
                    try
                    {
                        FzcSet(m, t, "mCheckedInSims", Activator.CreateInstance(guests.GetType()));
                        m.Closed = true;
                        order = here.TakeNewOrders(null) > 0;
                        // The order does not show in the owner's queue (r45-ip01), so the case is EA's own call: closing asks for the owner
                        // (our hook on Sim.MakeSimGoHome counts it), and the same call made here says whether EA would send him.
                        if (c[kFzcWould[0]] > sFzcBase[kFzcWould[0]]) accepts = Sim.MakeSimGoHome(owner, true);
                        sFzcBug = order || accepts;
                    }
                    finally
                    {
                        here.TakeNewOrders(null);
                        here.Back();
                        FzcSet(m, t, "mClosed", false);
                        FzcSet(m, t, "mCheckedInSims", guests);
                    }
                    sFzcWhat = "SIMULATED, EA's closing asks the owner to go home " + sFzcBug + " (EA's go-home call says yes " + accepts + ", an order in his queue " + order + "); nobody walks";
                    break;
                }
                case "resortreopen":
                {
                    Type t = typeof(ResortManager);
                    ResortManager m = new ResortManager(sFzcLot);  // a resort whose tower was sold; it belongs to no lot, so nothing else sees it
                    System.Collections.IDictionary owners = (System.Collections.IDictionary)FzcGet(m, t, "mDaysSinceUpdatePerHousehold");
                    owners.Add(Household.ActiveHousehold, Activator.CreateInstance(t.GetNestedType("HouseholdUpdateCount", kFzcAll), true));
                    ((FzcVoidFn)FzcFn(typeof(FzcVoidFn), m, t, "DoUpdate"))();  // the next morning
                    m.Inoperative = false;  // the owner leaves build mode with a new tower
                    sFzcBug = (bool)FzcGet(m, t, "mClosed");
                    sFzcWhat = "with a new tower the resort stays closed " + sFzcBug;
                    break;
                }
                case "resortvaluefresh":
                {
                    Type t = typeof(ResortTower).GetNestedType("Upgrade", kFzcAll);
                    int before = sFzcLot.Cost;
                    ((FzcRunFn)FzcFn(typeof(FzcRunFn), FzcMake(t, sFzcTower, Sim.ActiveActor), t, "Run"))();
                    sFzcLot.UpdateCachedCost();
                    int paid = (int)FzcGet(sFzcDeed, typeof(Sims3.Gameplay.RealEstate.PropertyData.Venue), "mLotCost");
                    r["worth_before"] = before; r["worth_after"] = sFzcLot.Cost; r["sale_price"] = paid;
                    sFzcBug = sFzcLot.Cost > before && paid < sFzcLot.Cost;
                    sFzcWhat = "the upgrade raised the worth " + (sFzcLot.Cost > before) + ", the sale price leaves it out " + sFzcBug;
                    break;
                }
                case "resortextendprice":
                {
                    ResortFrontDesk[] desks = sFzcLot.GetObjects<ResortFrontDesk>();
                    if (desks.Length == 0) throw new McpException("resortextendprice_force: no front desk");
                    Type t = typeof(ResortFrontDesk).GetNestedType("AskToCheckInOffLot", kFzcAll).GetNestedType("Definition", kFzcAll);
                    object d = Activator.CreateInstance(t, kFzcAll, null, new object[] { 1, 123, false, true, true }, null);  // one more day, 123 for one Sim
                    string name = ((FzcNameFn)Delegate.CreateDelegate(typeof(FzcNameFn), d, t.GetMethod("GetInteractionName", kFzcAll, null, new Type[] { typeof(Sim), typeof(ResortFrontDesk), typeof(InteractionObjectPair) }, null)))(sFzcSims[0], desks[0], null);  // bind-ok: EA's concrete method
                    sFzcBug = !name.Contains("246");
                    sFzcWhat = "the menu shows the price of one Sim for two " + sFzcBug;
                    break;
                }
                case "resortnocapacity":
                {
                    ResortFrontDesk[] desks = sFzcLot.GetObjects<ResortFrontDesk>();
                    if (desks.Length == 0) throw new McpException("resortnocapacity_force: no front desk");
                    List<float[]> was = new List<float[]>();
                    List<ResortTower> towers = new List<ResortTower>(sFzcLot.GetObjects<ResortTower>());
                    try
                    {
                        foreach (ResortTower x in towers) { was.Add(x.ResortTuning.kMaxOccupancy); x.ResortTuning.kMaxOccupancy = new float[was[was.Count - 1].Length]; }  // room for nobody
                        sFzcBug = ResortFrontDesk.FrontDeskCheckInTestCommon(sFzcSims[0], desks[0], false, false, false);
                    }
                    finally { for (int i = was.Count - 1; i >= 0; i--) towers[i].ResortTuning.kMaxOccupancy = was[i]; }
                    sFzcWhat = "a resort without room takes a guest " + sFzcBug;
                    break;
                }
                case "resortbuffetserved":
                {
                    // SIMULATED: nobody walks. For this one call the picked NPC is the only guest of any resort, one table has breakfast and
                    // the others have no menu. EA mixes the tables, so its meal call is repeated until the guest falls to a table without one.
                    Type t = typeof(ResortBuffetTable);
                    ResortBuffetTable[] tables = sFzcLot.GetObjects<ResortBuffetTable>();
                    if (tables.Length < 2) throw new McpException("resortbuffetserved_force: the second table is not on the lot");
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    object[] was = new object[tables.Length];
                    FzcHere here = new FzcHere(sFzcSims[0], sFzcLot);
                    int calls = 0, orders = 0;
                    try
                    {
                        for (int i = 0; i < tables.Length; i++) { was[i] = FzcGet(tables[i], t, "mFoodType"); FzcSet(tables[i], t, "mFoodType", Enum.ToObject(was[i].GetType(), i == 0 ? 1 : 0)); }
                        FzcVoidFn call = (FzcVoidFn)FzcFn(typeof(FzcVoidFn), null, typeof(ResortManager), "SendNPCsToFeed");
                        while (calls < 40 && c[85075] == sFzcBase[85075] && c[85076] == sFzcBase[85076])
                        {
                            calls++;
                            call();
                            orders = here.TakeNewOrders(t);
                        }
                        sFzcBug = orders == 0;
                    }
                    finally
                    {
                        here.TakeNewOrders(null);
                        here.Back();
                        for (int i = 0; i < tables.Length; i++) if (was[i] != null) FzcSet(tables[i], t, "mFoodType", was[i]);
                    }
                    r["calls"] = calls;
                    sFzcWhat = "SIMULATED, breakfast is on one table, the only guest falls to the other and gets none " + sFzcBug;
                    break;
                }
                case "towerpetals":
                {
                    ResortTower x = sFzcLot.GetObjects<ResortTower>()[0];
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    x.TurnOnWooHooEffect();
                    if (FzcGet(x, typeof(ResortTower), "mWooHooEffect") == null) throw new McpException("towerpetals_force: this tower has no petals");
                    x.TurnOffWooHooEffect();
                    sFzcBug = c[85079] == sFzcBase[85079];
                    sFzcWhat = "the petals are dropped without being stopped " + sFzcBug;
                    break;
                }
            }
        }

        static string FzcRead(int part, out bool bug)
        {
            bug = sFzcBug;
            return sFzcWhat;
        }

        static void FzcUndo()
        {
            if (sFzcTower != null && !sFzcTower.HasBeenDestroyed)
            {
                FzcSet(sFzcTower, typeof(ResortTower), "mQuality", sFzcQuality);
                FzcSet(sFzcTower, typeof(ResortTower), "mUpgradeInProgress", false);
                typeof(GameObject).GetProperty("ValueModifier", kFzcAll).SetValue(sFzcTower, sFzcValue, null);
                sFzcLot.UpdateCachedCost();
                Household.ActiveHousehold.SetFamilyFunds(sFzcFunds);
            }
            foreach (Sim s in sFzcSims)
                if (s != null && !s.HasBeenDestroyed)
                {
                    if (sFzcLot != null && sFzcLot.ResortManager != null && sFzcLot.ResortManager.IsCheckedIn(s)) sFzcLot.ResortManager.CheckOutSim(s);
                    s.InteractionQueue.CancelAllInteractions();
                    if (sFzcAt != Vector3.Zero) s.SetPosition(sFzcAt);
                }
            foreach (GameObject g in sFzcMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFzcMade.Clear();
            FzcGiveBack();
            sFzcSims[0] = null; sFzcSims[1] = null; sFzcTower = null; sFzcQuality = null; sFzcAt = Vector3.Zero; sFzcLot = null; sFzcWhat = null; sFzcBug = false;
            sFzcSet = false; sFzcBase = null;
        }
    }
}
