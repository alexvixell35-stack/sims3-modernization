using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // tombfogcache_force (repro tombfogcache-force, docs/4601): forces the five tombfogcache cases on a lot with tomb or
    // hidden rooms (Bridgeport apartment buildings in Baseline-BP-Spring) and reads the counter deltas.
    //   {op: "setup"}   picks the first lot whose TombRoomManager has rooms and one of its rooms with fog on; picks an NPC
    //                   (not in the active household) for the autonomy cache case; remembers the counters.
    //   {op: "trigger"} 1. tombportalcache: AddForbiddenPortalsToRouteForLot(route, lot, null, null) three times, and EA's own
    //                   per-door test (DoesObjectConnectAtLeastOneFoggedRoom) for the expected count.
    //                   2. tombfogalloc: IsRoomFogged(room, false) 20 times.
    //                   3. autcachehh: Autonomy.CacheValuesToOptimizeTestFunctions on the NPC twice (same list both times?).
    //                   4. explore: every room of the lot is marked visited for the active household (only rooms no member
    //                   had visited; "undo" unmarks exactly those), so nothing on the lot is fogged for it.
    //                   5. tombfogactor: the selected Sim's autonomy cache is set to ids that never visited the room (a household
    //                   switch leaves exactly this), then IsRoomFogged(room, true) from the agent (no autonomy pass runs):
    //                   EA answers fogged (the stale ids never visited), the fix answers not fogged (current ids).
    //                   6. tombadjskip: UnfogAdjacentRooms(selected Sim, room, lot) once.
    //   {op: "read"}    line "tombfogcache force (switches off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the per-switch deltas.
    //                   BROKEN (all off) = every would counter rose and no fixed one; FIXED (all on) = every fixed counter rose,
    //                   no would, the portals added equal EA's count and the stale-cache answer is "not fogged".
    //   {op: "undo"}    unmarks the rooms "trigger" marked, puts the selected Sim's cache back.
    public static partial class Handlers
    {
        static void RegisterForceTombFogCache() { Dispatcher.Register("tombfogcache_force", ForceTombFogCache); }

        delegate bool TfcfConnRcoFn(RoomConnectionObject o);
        delegate bool TfcfConnStairsFn(Stairs s);
        delegate void TfcfAddFn(Route r, Lot lot, RoomConnectionObject doorException, Stairs stairsException);
        delegate bool TfcfFogFn(short roomId, bool useCachedValues);
        delegate void TfcfCacheFn(IGameObject obj);
        delegate void TfcfAdjFn(Sim actor, short roomId, Lot lot);

        const BindingFlags kTfcfInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static Lot sTfcfLot;
        static short sTfcfRoom;
        static Sim sTfcfNpc;
        static int[] sTfcfBase, sTfcfAfter;
        static List<TombRoomInfo> sTfcfMarked = new List<TombRoomInfo>();
        static List<ulong> sTfcfMembers, sTfcfSavedCache;
        static Sim sTfcfSel;
        static bool sTfcfCacheSet, sTfcfStaleAnswer;
        static int sTfcfExpected = -1, sTfcfAdded;

        static int[] TfcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 41238) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static IDictionary TfcfTable(TombRoomManager m)
        {
            FieldInfo f = typeof(TombRoomManager).GetField("mTombRoomInfoTable", kTfcfInst);
            return f != null ? f.GetValue(m) as IDictionary : null;
        }

        static object ForceTombFogCache(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                TfcfUndo();
                sTfcfLot = null; sTfcfNpc = null; sTfcfAfter = null; sTfcfExpected = -1;
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.TombRoomManager == null || !lot.TombRoomManager.HasAnyTombOrHiddenRooms()) continue;
                    IDictionary t = TfcfTable(lot.TombRoomManager);
                    if (t == null) continue;
                    foreach (DictionaryEntry e in t)
                    {
                        TombRoomInfo i = e.Value as TombRoomInfo;
                        if (i != null && i.FogStatus == FogStatus.EnabledAndDrawing && !LotManager.RoomIdIsOutside((short)e.Key)) { sTfcfLot = lot; sTfcfRoom = (short)e.Key; break; }
                    }
                    if (sTfcfLot != null) break;
                }
                if (sTfcfLot == null) throw new McpException("tombfogcache_force: no lot with a fog-enabled tomb or hidden room in this world (use a Bridgeport or tomb-world save)");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.Autonomy != null && (s.Household == null || s.Household != Household.ActiveHousehold)) { sTfcfNpc = s; break; }
                if (sTfcfNpc == null) throw new McpException("tombfogcache_force: no NPC Sim in the world");
                sTfcfSel = PlumbBob.SelectedActor;
                if (sTfcfSel == null) throw new McpException("tombfogcache_force: no selected Sim");
                sTfcfBase = (int[])TfcfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sTfcfLot.LotId; r["room"] = sTfcfRoom; r["npc"] = sTfcfNpc.FullName;
                return r;
            }
            if (op == "undo") { int n = sTfcfMarked.Count; TfcfUndo(); Dictionary<string, object> u = Util.Obj(); u["unmarked"] = n; return u; }
            if (sTfcfLot == null || sTfcfBase == null) throw new McpException("tombfogcache_force: run op setup first");
            if (op == "trigger")
            {
                TombRoomManager m = sTfcfLot.TombRoomManager;
                if (m == null) throw new McpException("tombfogcache_force: the lot lost its TombRoomManager");
                sTfcfBase = (int[])TfcfCounters().Clone();
                // 1. portals
                MethodInfo add = typeof(TombRoomManager).GetMethod("AddForbiddenPortalsToRouteForLot", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo rco = typeof(TombRoomManager).GetMethod("DoesObjectConnectAtLeastOneFoggedRoom", kTfcfInst, null, new Type[] { typeof(RoomConnectionObject) }, null);
                MethodInfo st = typeof(TombRoomManager).GetMethod("DoesObjectConnectAtLeastOneFoggedRoom", kTfcfInst, null, new Type[] { typeof(Stairs) }, null);
                MethodInfo fog = typeof(TombRoomManager).GetMethod("IsRoomFogged", kTfcfInst, null, new Type[] { typeof(short), typeof(bool) }, null);
                MethodInfo cache = typeof(Autonomy).GetMethod("CacheValuesToOptimizeTestFunctions", kTfcfInst);
                MethodInfo adj = typeof(TombRoomManager).GetMethod("UnfogAdjacentRooms", kTfcfInst);
                if (add == null || rco == null || st == null || fog == null || cache == null || adj == null) throw new McpException("tombfogcache_force: an EA method was not found");
                // bind-ok: EA's concrete TombRoomManager and Autonomy methods (hooked: Invoke threw TargetException in the 12-22 load)
                TfcfConnRcoFn rcoFn = (TfcfConnRcoFn)Delegate.CreateDelegate(typeof(TfcfConnRcoFn), m, rco);
                // bind-ok: EA's concrete TombRoomManager and Autonomy methods (hooked: Invoke threw TargetException in the 12-22 load)
                TfcfConnStairsFn stFn = (TfcfConnStairsFn)Delegate.CreateDelegate(typeof(TfcfConnStairsFn), m, st);
                // bind-ok: EA's concrete TombRoomManager and Autonomy methods (hooked: Invoke threw TargetException in the 12-22 load)
                TfcfAddFn addFn = (TfcfAddFn)Delegate.CreateDelegate(typeof(TfcfAddFn), add);
                // bind-ok: EA's concrete TombRoomManager and Autonomy methods (hooked: Invoke threw TargetException in the 12-22 load)
                TfcfFogFn fogFn = (TfcfFogFn)Delegate.CreateDelegate(typeof(TfcfFogFn), m, fog);
                // bind-ok: EA's concrete TombRoomManager and Autonomy methods (hooked: Invoke threw TargetException in the 12-22 load)
                TfcfCacheFn cacheFn = (TfcfCacheFn)Delegate.CreateDelegate(typeof(TfcfCacheFn), sTfcfNpc.Autonomy, cache);
                // bind-ok: EA's concrete TombRoomManager and Autonomy methods (hooked: Invoke threw TargetException in the 12-22 load)
                TfcfAdjFn adjFn = (TfcfAdjFn)Delegate.CreateDelegate(typeof(TfcfAdjFn), m, adj);
                int expected = 0;
                foreach (RoomConnectionObject o in sTfcfLot.GetObjects<RoomConnectionObject>()) if (rcoFn(o)) expected++;
                foreach (Stairs s in sTfcfLot.GetObjects<Stairs>()) if (stFn(s)) expected++;
                sTfcfExpected = expected;
                int addedBefore = TfcfCounters()[41233];
                for (int k = 0; k < 3; k++)
                {
                    Route route = sTfcfSel.CreateRoute();
                    addFn(route, sTfcfLot, null, null);
                }
                sTfcfAdded = TfcfCounters()[41233] - addedBefore;
                // 2. uncached fog test
                for (int k = 0; k < 20; k++) fogFn(sTfcfRoom, false);
                // 3. autonomy cache
                cacheFn(sTfcfNpc);
                List<ulong> first = sTfcfNpc.Autonomy.CachedSimHouseholdMembers;
                cacheFn(sTfcfNpc);
                bool sameRef = first != null && ReferenceEquals(first, sTfcfNpc.Autonomy.CachedSimHouseholdMembers);
                // 4. explore for the active household
                sTfcfMembers = sTfcfSel.SimDescription.HouseholdMembers;
                IDictionary t = TfcfTable(m);
                if (t != null)
                    foreach (DictionaryEntry e in t)
                    {
                        TombRoomInfo i = e.Value as TombRoomInfo;
                        if (i == null || i.HasHouseholdBeenToThisRoom(sTfcfMembers)) continue;
                        i.SetWhetherOrNotHouseholdHasBeenToThisRoom(sTfcfMembers, true);
                        sTfcfMarked.Add(i);
                    }
                // 5. stale selected cache: ids of a household that never visited the room (an id no Sim has)
                List<ulong> stale = new List<ulong>();
                stale.Add(0xFFFFFFFFFFFF0001UL);
                sTfcfSavedCache = sTfcfSel.Autonomy.CachedSimHouseholdMembers;
                sTfcfCacheSet = true;
                sTfcfSel.Autonomy.CachedSimHouseholdMembers = stale;
                sTfcfStaleAnswer = fogFn(sTfcfRoom, true);
                sTfcfSel.Autonomy.CachedSimHouseholdMembers = sTfcfSavedCache;
                sTfcfCacheSet = false;
                // 6. adjacent rooms with nothing fogged
                adjFn(sTfcfSel, sTfcfRoom, sTfcfLot);
                sTfcfAfter = (int[])TfcfCounters().Clone();
                Dictionary<string, object> tr = Util.Obj();
                tr["expected_portals"] = expected; tr["added_portals"] = sTfcfAdded; tr["stale_answer"] = sTfcfStaleAnswer; tr["same_ref"] = sameRef; tr["marked"] = sTfcfMarked.Count;
                return tr;
            }
            if (op != "read") throw new McpException("tombfogcache_force: op setup|trigger|read|undo");
            if (sTfcfAfter == null) throw new McpException("tombfogcache_force: run op trigger before read");
            int[] c = sTfcfAfter, b = sTfcfBase;
            int actF = c[41220] - b[41220], actW = c[41221] - b[41221], alF = c[41223] - b[41223], alW = c[41224] - b[41224], auF = c[41226] - b[41226], auW = c[41227] - b[41227];
            int pF = c[41230] - b[41230], pW = c[41231] - b[41231], adF = c[41235] - b[41235], adW = c[41236] - b[41236];
            int err = c[41222] - b[41222] + c[41225] - b[41225] + c[41228] - b[41228] + c[41234] - b[41234] + c[41237] - b[41237];
            bool? s1 = ModOn("tombfogactor"), s2 = ModOn("tombfogalloc"), s3 = ModOn("autcachehh"), s4 = ModOn("tombportalcache"), s5 = ModOn("tombadjskip");
            bool on = s1 == true && s2 == true && s3 == true && s4 == true && s5 == true, off = s1 == false && s2 == false && s3 == false && s4 == false && s5 == false;
            bool broken = off && actW > 0 && alW > 0 && auW > 0 && pW > 0 && adW > 0 && actF + alF + auF + pF + adF == 0 && sTfcfStaleAnswer;
            bool fixedAll = on && actF > 0 && alF > 0 && auF > 0 && pF > 0 && adF > 0 && actW + alW + auW + pW + adW == 0 && !sTfcfStaleAnswer && sTfcfAdded == 3 * sTfcfExpected;
            string verdict = err > 0 ? "NOBUG" : broken ? "BROKEN" : fixedAll ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "tombfogcache force (switches " + (on ? "on" : off ? "off" : "mixed") + "): lot " + sTfcfLot.LotId + " room " + sTfcfRoom
                + "; tombfogactor would " + actW + " fixed " + actF + " (stale-cache answer " + (sTfcfStaleAnswer ? "fogged" : "not fogged") + ")"
                + "; tombfogalloc would " + alW + " fixed " + alF + "; autcachehh would " + auW + " fixed " + auF
                + "; tombportalcache would " + pW + " fixed " + pF + " (portals " + sTfcfAdded + " of EA's 3x" + sTfcfExpected + ")"
                + "; tombadjskip would " + adW + " fixed " + adF + "; errors " + err + "; verdict: " + verdict;
            return res;
        }

        static void TfcfUndo()
        {
            if (sTfcfCacheSet && sTfcfSel != null && sTfcfSel.Autonomy != null) sTfcfSel.Autonomy.CachedSimHouseholdMembers = sTfcfSavedCache;
            sTfcfCacheSet = false;
            if (sTfcfMembers != null) foreach (TombRoomInfo i in sTfcfMarked) if (i != null) i.SetWhetherOrNotHouseholdHasBeenToThisRoom(sTfcfMembers, false);
            sTfcfMarked.Clear();
        }
    }
}
