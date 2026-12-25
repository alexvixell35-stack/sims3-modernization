using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // resortmgrnull_force (repro resortmgrnull-force, docs/2804): a resort-type lot whose ResortManager the static alarms
    // have not made yet (as after placing a resort lot from the library) throws in three EA sites.
    //   {op: "setup"}   picks a resort lot, a door on it that answers with CommonDoor.IsAllowedThrough
    //                   itself, and an NPC human Sim (not a resort worker) as the actor.
    //   {op: "trigger"} for one synchronous stretch: sets the door's lock to VIPRoom with no owner (fields, by reflection), sets
    //                   the lot's ResortManager to null and takes a deed of the active household for the lot out of its list, then calls EA's CommonDoor.IsAllowedThrough(0, 0, actor),
    //                   InteractionDefinitionUtilities.ResortTests(def, actor, lot, ref cb) and
    //                   Sim.RouteToVIPRoom.Definition.AddInteractions(null, actor, actor, list); each call that throws is
    //                   caught here and counted. Manager, lock and deed are put back in a finally block. Counters taken right before.
    //   {op: "read"}    line "resortmgrnull force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = the 3 calls threw (would +3); FIXED = none threw, door answered DoorRestriction, tests true
    //                   (fixed +3). Sim.Kill (the fourth site) is not forced: it would kill a Sim.
    //   {op: "undo"}    puts manager, lock and deed back if a trigger was cut short.
    public static partial class Handlers
    {
        static void RegisterForceResortMgrNull() { Dispatcher.Register("resortmgrnull_force", ForceResortMgrNull); }

        static Lot sRmfLot;
        static CommonDoor sRmfDoor;
        static Sim sRmfActor;
        static ResortManager sRmfMgr;
        static bool sRmfDirty;
        static Sims3.Gameplay.RealEstate.PropertyData sRmfDeed;
        static int sRmfDeedAt;
        static object sRmfLockType, sRmfLockOwner;
        static int sRmfThrew, sRmfCalls;
        delegate void RmfAddFn(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results);
        static string sRmfDoorAns, sRmfTestsAns, sRmfMenuAns;
        static int[] sRmfBase, sRmfAfter;
        const int kRmfWould = 30140, kRmfFixed = 30141, kRmfErr = 30142;
        const BindingFlags kRmfInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] RmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRmfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo RmfField(string n)
        {
            FieldInfo f = typeof(CommonDoor).GetField(n, kRmfInst);
            if (f == null) throw new McpException("resortmgrnull_force: CommonDoor." + n + " not found");
            return f;
        }

        static bool RmfCommonRule(CommonDoor d)
        {
            MethodInfo m = d.GetType().GetMethod("IsAllowedThrough", kRmfInst, null, new Type[] { typeof(int), typeof(int), typeof(Sim) }, null);
            return m != null && m.DeclaringType == typeof(CommonDoor);
        }

        static void RmfRestore()
        {
            if (!sRmfDirty) return;
            try { if (sRmfLot != null && sRmfLot.ResortManager == null) sRmfLot.ResortManager = sRmfMgr; } catch (Exception) { }
            try { if (sRmfDoor != null) { RmfField("mLockType").SetValue(sRmfDoor, sRmfLockType); RmfField("mLockOwner").SetValue(sRmfDoor, sRmfLockOwner); } } catch (Exception) { }
            try { if (sRmfDeed != null) RmfDeeds().Insert(Math.Min(sRmfDeedAt, RmfDeeds().Count), sRmfDeed); } catch (Exception) { }
            sRmfDeed = null;
            sRmfDirty = false;
        }

        static List<Sims3.Gameplay.RealEstate.PropertyData> RmfDeeds()
        {
            return (List<Sims3.Gameplay.RealEstate.PropertyData>)typeof(Sims3.Gameplay.RealEstate.RealEstateManager).GetField("mAllProperties", kRmfInst).GetValue(Household.ActiveHousehold.RealEstateManager);
        }

        static bool RmfNre(Exception e)
        {
            while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
            return e is NullReferenceException;
        }

        static object ForceResortMgrNull(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sRmfDirty; RmfRestore(); Dictionary<string, object> u = Util.Obj(); u["restored"] = had; return u; }
            if (op == "setup")
            {
                RmfRestore();
                sRmfLot = null; sRmfDoor = null; sRmfActor = null;
                int resorts = 0;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) continue;
                    resorts++;
                    foreach (CommonDoor d in l.GetObjects<CommonDoor>())
                        if (d != null && !d.HasBeenDestroyed && RmfCommonRule(d)) { sRmfDoor = d; break; }
                    if (sRmfDoor != null) { sRmfLot = l; break; }
                }
                if (sRmfLot == null) throw new McpException("resortmgrnull_force: no resort lot with a plain door among " + resorts + " resorts (needs Island Paradise, e.g. Baseline-IP-Spring)");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || s.IsSelectable) continue;
                    if (s.Household == Household.ActiveHousehold || ResortManager.IsResortWorker(s) || s.SimDescription.IsBonehilda || s.Service != null) continue;
                    if (s.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks)) continue;
                    sRmfActor = s; break;
                }
                if (sRmfActor == null) throw new McpException("resortmgrnull_force: no NPC human Sim to test with");
                sRmfMgr = sRmfLot.ResortManager;
                sRmfBase = (int[])RmfCounters().Clone();
                sRmfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sRmfLot.Name; r["door"] = sRmfDoor.GetType().Name; r["actor"] = sRmfActor.FullName;
                return r;
            }
            if (sRmfLot == null || sRmfDoor == null || sRmfActor == null || sRmfBase == null) throw new McpException("resortmgrnull_force: run op setup first");
            if (op == "trigger")
            {
                Type defType = typeof(Sim.RouteToVIPRoom).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo add = defType != null ? defType.GetMethod("AddInteractions", kRmfInst, null,
                    new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Sim), typeof(List<InteractionObjectPair>) }, null) : null;
                FieldInfo single = typeof(Sim.RouteToVIPRoom).GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (add == null || single == null) throw new McpException("resortmgrnull_force: Sim.RouteToVIPRoom.Definition.AddInteractions or Singleton not found");
                object vipDef = single.GetValue(null);
                InteractionDefinition testDef = Urnstone.KillSim.Singleton;
                sRmfThrew = 0; sRmfCalls = 0; sRmfDoorAns = sRmfTestsAns = sRmfMenuAns = "-";
                sRmfLockType = RmfField("mLockType").GetValue(sRmfDoor);
                sRmfLockOwner = RmfField("mLockOwner").GetValue(sRmfDoor);
                sRmfBase = (int[])RmfCounters().Clone();  // deltas of these synchronous calls only
                sRmfDirty = true;
                try
                {
                    RmfField("mLockType").SetValue(sRmfDoor, CommonDoor.tLock.VIPRoom);
                    RmfField("mLockOwner").SetValue(sRmfDoor, null);
                    sRmfLot.ResortManager = null;
                    sRmfDeed = Household.ActiveHousehold.RealEstateManager.FindVenueProperty(sRmfLot);  // ResortTests reads Closed only for a resort that is not owned
                    if (sRmfDeed != null) { sRmfDeedAt = RmfDeeds().IndexOf(sRmfDeed); RmfDeeds().RemoveAt(sRmfDeedAt); }
                    sRmfCalls++;
                    try { sRmfDoorAns = sRmfDoor.IsAllowedThrough(0, 0, sRmfActor).ToString(); }
                    catch (Exception e) { if (!RmfNre(e)) throw; sRmfThrew++; sRmfDoorAns = "threw"; }
                    sRmfCalls++;
                    try { GreyedOutTooltipCallback cb = null; sRmfTestsAns = InteractionDefinitionUtilities.ResortTests(testDef, sRmfActor, sRmfLot, ref cb).ToString(); }
                    catch (Exception e) { if (!RmfNre(e)) throw; sRmfThrew++; sRmfTestsAns = "threw"; }
                    sRmfCalls++;
                    try { List<InteractionObjectPair> list = new List<InteractionObjectPair>(); ((RmfAddFn)Delegate.CreateDelegate(typeof(RmfAddFn), vipDef, add))(null, sRmfActor, sRmfActor, list);  /* bind-ok: EA's concrete override (hooked: Invoke throws TargetException) */ sRmfMenuAns = list.Count + " entries"; }
                    catch (Exception e) { if (!RmfNre(e)) throw; sRmfThrew++; sRmfMenuAns = "threw"; }
                }
                finally { RmfRestore(); }
                sRmfAfter = (int[])RmfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["calls"] = sRmfCalls; t["threw"] = sRmfThrew; t["door"] = sRmfDoorAns; t["tests"] = sRmfTestsAns; t["vipmenu"] = sRmfMenuAns;
                t["manager_back"] = sRmfLot.ResortManager == sRmfMgr;
                return t;
            }
            if (op != "read") throw new McpException("resortmgrnull_force: op setup|trigger|read|undo");
            if (sRmfAfter == null) throw new McpException("resortmgrnull_force: run op trigger before read");
            int would = sRmfAfter[kRmfWould] - sRmfBase[kRmfWould], fix = sRmfAfter[kRmfFixed] - sRmfBase[kRmfFixed], err = sRmfAfter[kRmfErr] - sRmfBase[kRmfErr];
            bool? on = ModOn("resortmgrnull");
            string verdict = err > 0 ? "NOBUG"
                : sRmfThrew == 3 && would == 3 && fix == 0 ? "BROKEN"
                : sRmfThrew == 0 && fix == 3 && would == 0 && sRmfDoorAns == "DoorRestriction" && sRmfTestsAns == "True" ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortmgrnull force (switch " + (on == true ? "on" : "off") + "): " + sRmfCalls + " EA calls on " + sRmfLot.Name + " with its ResortManager null for "
                + sRmfActor.FullName + ": threw " + sRmfThrew + "; door " + sRmfDoorAns + ", tests " + sRmfTestsAns + ", vipmenu " + sRmfMenuAns
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30140"] = would; res["fixed_30141"] = fix; res["errors_30142"] = err; res["threw"] = sRmfThrew;
            return res;
        }
    }
}
