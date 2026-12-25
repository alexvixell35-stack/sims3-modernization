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
    //   {op: "setup"}   picks a door that answers with CommonDoor.IsAllowedThrough itself, on a resort lot or else on any community
    //                   lot (which then counts as a resort for the calls), and an NPC human Sim (not a resort worker) as the actor.
    //   {op: "trigger"} for one synchronous stretch: enters the lot as a resort (field), sets the door's lock to VIPRoom with no owner (fields, by reflection), sets
    //                   the lot's ResortManager to null and takes a deed of the active household for the lot out of its list, then calls EA's CommonDoor.IsAllowedThrough(room, room, actor),
    //                   InteractionDefinitionUtilities.ResortTests(def, actor, lot, ref cb) and
    //                   Sim.RouteToVIPRoom.Definition.AddInteractions(null, actor, actor, list); each call that throws is
    //                   caught here and counted. Lot type, manager, lock and deed are put back in a finally block. Counters taken right before.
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
        static object sRmfSub;
        static int sRmfRoom;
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

        // Answers with CommonDoor.IsAllowedThrough itself: EA's own overrides are these three classes (and their children).
        static bool RmfCommonRule(CommonDoor d)
        {
            for (Type t = d.GetType(); t != null && t != typeof(CommonDoor); t = t.BaseType)
                if (t.Name == "SecretDoor" || t.Name == "SlidingBookcase" || t.Name == "Turnstile") return false;
            return true;
        }

        // Would EA's method answer before it comes to the lock? (hidden room, one-way door)
        static bool RmfRestricted(CommonDoor d, int room)
        {
            return d.LotCurrent.IsRoomHidden(room) || (int)Convert.ToInt32(RmfField("mOneWayDestinationRoomId").GetValue(d)) != 36863;
        }

        // With no lock on it, does EA's method let the Sim through? If not, a rule before the lock answers and the VIP rule is never reached.
        static bool RmfOpenForAll(CommonDoor d, int room, Sim actor)
        {
            FieldInfo f = RmfField("mLockType");
            object was = f.GetValue(d);
            f.SetValue(d, CommonDoor.tLock.Anybody);
            try { return d.IsAllowedThrough(room, room, actor) == PortalRestriction.None; }
            finally { f.SetValue(d, was); }
        }

        static FieldInfo RmfSub()
        {
            FieldInfo f = typeof(Lot).GetField("mCommercialSubType", kRmfInst);
            if (f == null) throw new McpException("resortmgrnull_force: Lot.mCommercialSubType not found");
            return f;
        }

        static void RmfRestore()
        {
            if (!sRmfDirty) return;
            try { if (sRmfLot != null && sRmfLot.ResortManager == null) sRmfLot.ResortManager = sRmfMgr; } catch (Exception) { }
            try { if (sRmfLot != null) RmfSub().SetValue(sRmfLot, sRmfSub); } catch (Exception) { }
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
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || s.IsSelectable) continue;
                    if (s.Household == Household.ActiveHousehold || ResortManager.IsResortWorker(s) || s.SimDescription.IsBonehilda || s.Service != null) continue;
                    if (s.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks)) continue;
                    sRmfActor = s; break;
                }
                if (sRmfActor == null) throw new McpException("resortmgrnull_force: no NPC human Sim to test with");
                int doors = 0, refused = 0;
                for (int pass = 0; pass < 2 && sRmfDoor == null; pass++)  // a resort's door first, else one of any community lot
                    foreach (CommonDoor d in Sims3.Gameplay.Queries.GetObjects<CommonDoor>())
                    {
                        if (d == null || d.HasBeenDestroyed || !d.InWorld || d.LotCurrent == null || d.LotCurrent.IsWorldLot || !d.LotCurrent.IsCommunityLot) continue;
                        if (pass == 0 && d.LotCurrent.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) continue;
                        doors++;
                        int[] rooms = d.GetRoomConnections();
                        if (!RmfCommonRule(d) || rooms == null || rooms.Length < 1 || RmfRestricted(d, rooms[0])) continue;
                        if (!RmfOpenForAll(d, rooms[0], sRmfActor)) { refused++; continue; }
                        sRmfDoor = d; sRmfLot = d.LotCurrent;
                        break;
                    }
                if (sRmfDoor == null) throw new McpException("resortmgrnull_force: no plain door on a community lot, doors looked at: " + doors + ", closed to the NPC even without a lock: " + refused);
                sRmfMgr = sRmfLot.ResortManager;
                sRmfBase = (int[])RmfCounters().Clone();
                sRmfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["resort"] = sRmfLot.CommercialLotSubType == CommercialLotSubType.kEP10_Resort; r["door"] = sRmfDoor.GetType().Name;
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
                sRmfSub = RmfSub().GetValue(sRmfLot);
                sRmfRoom = sRmfDoor.GetRoomConnections()[0];
                sRmfDirty = true;
                try
                {
                    RmfSub().SetValue(sRmfLot, CommercialLotSubType.kEP10_Resort);  // only the field: no other lot type rule runs
                    RmfField("mLockType").SetValue(sRmfDoor, CommonDoor.tLock.VIPRoom);
                    RmfField("mLockOwner").SetValue(sRmfDoor, null);
                    sRmfLot.ResortManager = null;
                    sRmfDeed = Household.ActiveHousehold.RealEstateManager.FindVenueProperty(sRmfLot);  // ResortTests reads Closed only for a resort that is not owned
                    if (sRmfDeed != null) { sRmfDeedAt = RmfDeeds().IndexOf(sRmfDeed); RmfDeeds().RemoveAt(sRmfDeedAt); }
                    sRmfCalls++;
                    try { sRmfDoorAns = sRmfDoor.IsAllowedThrough(sRmfRoom, sRmfRoom, sRmfActor).ToString(); if (sRmfDoor.LockType != CommonDoor.tLock.VIPRoom || sRmfLot.ResortManager != null) sRmfDoorAns += " (lock " + sRmfDoor.LockType + ", manager there " + (sRmfLot.ResortManager != null) + ")"; }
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
            res["line"] = "resortmgrnull force (switch " + (on == true ? "on" : "off") + "): " + sRmfCalls + " EA calls on a resort lot (SIMULATED) with its ResortManager null, for an NPC: threw " + sRmfThrew + "; door " + sRmfDoorAns + ", tests " + sRmfTestsAns + ", vipmenu " + sRmfMenuAns
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30140"] = would; res["fixed_30141"] = fix; res["errors_30142"] = err; res["threw"] = sRmfThrew;
            return res;
        }
    }
}
