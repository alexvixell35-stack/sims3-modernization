using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // tombroom_force (repro tombroomstate-force, docs/4600): forces the three tombroomstate cases on a lot with tomb or
    // hidden rooms (Bridgeport apartment buildings in Baseline-BP-Spring) and reads the counter deltas.
    //   {op: "setup"}   picks a lot whose TombRoomManager has a room fogged for the active household, and an NPC (not in the
    //                   selected Sim's household) whose own room is outside that lot's table. Gives the NPC the Adventuring
    //                   buff with Origin.FromTravel (EA's AddElement; "undo" removes it) when it has none.
    //   {op: "trigger"} tombadvbuff: the lot's OnSimsRoomChanged(npc, ...) (exit branch); does the buff survive?
    //                   tombunfogguard: UnfogRoom(<room id outside the table>, npc); did it throw?
    //                   tombunfogactive: UnfogRoom(<fogged room>, npc); EA returns true (faded in), the fix false (visit
    //                   recorded for the NPC's household only).
    //   {op: "read"}    line "tombroomstate force (switches off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //   {op: "undo"}    removes the buff setup added, unmarks the NPC household's visit if trigger made it, and refogs the
    //                   lot by the active household (EA's RefogAppropriateRooms).
    public static partial class Handlers
    {
        static void RegisterForceTombRoomState() { Dispatcher.Register("tombroom_force", ForceTombRoomState); }

        const BindingFlags kTrsfAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static Lot sTrsfLot;
        static short sTrsfRoom, sTrsfOutside;
        static Sim sTrsfNpc;
        static bool sTrsfBuffAdded, sTrsfVisitedBefore, sTrsfTouched, sTrsfKept, sTrsfThrew, sTrsfUnfogged;
        static int[] sTrsfBase, sTrsfAfter;

        static int[] TrsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 41208) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceTombRoomState(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            MethodInfo fogged = typeof(TombRoomManager).GetMethod("IsRoomFogged", kTrsfAny, null, new Type[] { typeof(short) }, null);
            MethodInfo roomId = typeof(TombRoomManager).GetMethod("GetRoomId", kTrsfAny, null, new Type[] { typeof(IGameObject) }, null);
            FieldInfo table = typeof(TombRoomManager).GetField("mTombRoomInfoTable", kTrsfAny);
            if (fogged == null || roomId == null || table == null) throw new McpException("tombroom_force: an EA member was not found");
            if (op == "setup")
            {
                TrsfUndo();
                sTrsfLot = null; sTrsfNpc = null; sTrsfAfter = null;
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.TombRoomManager == null || !lot.TombRoomManager.HasAnyTombOrHiddenRooms()) continue;
                    IDictionary t = table.GetValue(lot.TombRoomManager) as IDictionary;
                    if (t == null) continue;
                    short max = 0;
                    foreach (DictionaryEntry e in t)
                    {
                        short r = (short)e.Key;
                        if (r > max) max = r;
                        if (sTrsfLot == null && (bool)fogged.Invoke(lot.TombRoomManager, new object[] { r })) { sTrsfLot = lot; sTrsfRoom = r; }
                    }
                    if (sTrsfLot != null) { sTrsfOutside = (short)(max + 1000); break; }
                }
                if (sTrsfLot == null) throw new McpException("tombroom_force: no lot with a room fogged for the active household (use a Bridgeport or tomb-world save)");
                Sim sel = PlumbBob.SelectedActor;
                if (sel == null) throw new McpException("tombroom_force: no selected Sim");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.BuffManager == null || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                    if (s.Household == null || s.Household == sel.Household) continue;
                    short r = (short)roomId.Invoke(null, new object[] { s });
                    if (sTrsfLot.TombRoomManager.GetTombRoomInfo(r) != null) continue;
                    sTrsfNpc = s; break;
                }
                if (sTrsfNpc == null) throw new McpException("tombroom_force: no NPC outside the active household and outside the lot's tomb rooms");
                if (!sTrsfNpc.BuffManager.HasElement(BuffNames.Adventuring)) sTrsfBuffAdded = sTrsfNpc.BuffManager.AddElement(BuffNames.Adventuring, Origin.FromTravel);
                TombRoomInfo info = sTrsfLot.TombRoomManager.GetTombRoomInfo(sTrsfRoom);
                sTrsfVisitedBefore = info.HasHouseholdBeenToThisRoom(sTrsfNpc.SimDescription.HouseholdMembers);
                sTrsfBase = (int[])TrsfCounters().Clone();
                Dictionary<string, object> res = Util.Obj();
                res["lot"] = sTrsfLot.LotId; res["room"] = sTrsfRoom; res["npc"] = sTrsfNpc.FullName; res["buff_added"] = sTrsfBuffAdded;
                BuffInstance b = sTrsfNpc.BuffManager.GetElement(BuffNames.Adventuring);
                res["buff_origin"] = b != null ? b.BuffOrigin.ToString() : "none";
                return res;
            }
            if (op == "undo") { TrsfUndo(); return Util.Obj(); }
            if (sTrsfLot == null || sTrsfNpc == null || sTrsfBase == null) throw new McpException("tombroom_force: run op setup first");
            if (op == "trigger")
            {
                TombRoomManager m = sTrsfLot.TombRoomManager;
                if (m == null) throw new McpException("tombroom_force: the lot lost its TombRoomManager");
                BuffInstance b = sTrsfNpc.BuffManager.GetElement(BuffNames.Adventuring);
                if (b == null || b.BuffOrigin == Origin.FromTombRoom) throw new McpException("tombroom_force: the NPC has no non-tomb Adventuring buff");
                sTrsfBase = (int[])TrsfCounters().Clone();
                short own = (short)roomId.Invoke(null, new object[] { sTrsfNpc });
                m.OnSimsRoomChanged(sTrsfNpc, own, sTrsfNpc.LotCurrent);
                sTrsfKept = sTrsfNpc.BuffManager.HasElement(BuffNames.Adventuring);
                sTrsfThrew = false;
                try { m.UnfogRoom(sTrsfOutside, sTrsfNpc); }
                catch (Exception) { sTrsfThrew = true; }
                sTrsfTouched = true;
                sTrsfUnfogged = m.UnfogRoom(sTrsfRoom, sTrsfNpc);
                sTrsfAfter = (int[])TrsfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["buff_kept"] = sTrsfKept; t["guard_threw"] = sTrsfThrew; t["unfogged"] = sTrsfUnfogged;
                return t;
            }
            if (op != "read") throw new McpException("tombroom_force: op setup|trigger|read|undo");
            if (sTrsfAfter == null) throw new McpException("tombroom_force: run op trigger before read");
            int[] c = sTrsfAfter, z = sTrsfBase;
            int aF = c[41200] - z[41200], aW = c[41201] - z[41201], gF = c[41203] - z[41203], gW = c[41204] - z[41204], vF = c[41206] - z[41206], vW = c[41207] - z[41207];
            int err = c[41202] - z[41202] + c[41205] - z[41205] + c[41208] - z[41208];
            bool? s1 = ModOn("tombadvbuff"), s2 = ModOn("tombunfogguard"), s3 = ModOn("tombunfogactive");
            bool on = s1 == true && s2 == true && s3 == true, off = s1 == false && s2 == false && s3 == false;
            bool broken = off && aW > 0 && gW > 0 && vW > 0 && aF + gF + vF == 0 && !sTrsfKept && sTrsfThrew && sTrsfUnfogged;
            bool fixedAll = on && aF > 0 && gF > 0 && vF > 0 && aW + gW + vW == 0 && sTrsfKept && !sTrsfThrew && !sTrsfUnfogged;
            string verdict = err > 0 ? "NOBUG" : broken ? "BROKEN" : fixedAll ? "FIXED" : "NOBUG";
            Dictionary<string, object> r2 = Util.Obj();
            r2["line"] = "tombroomstate force (switches " + (on ? "on" : off ? "off" : "mixed") + "): lot " + sTrsfLot.LotId + " room " + sTrsfRoom + ", " + sTrsfNpc.FullName
                + "; tombadvbuff would " + aW + " fixed " + aF + " (travel buff " + (sTrsfKept ? "kept" : "lost") + ")"
                + "; tombunfogguard would " + gW + " fixed " + gF + " (" + (sTrsfThrew ? "threw" : "no throw") + ")"
                + "; tombunfogactive would " + vW + " fixed " + vF + " (" + (sTrsfUnfogged ? "faded in for the player" : "left fogged") + ")"
                + "; errors " + err + "; verdict: " + verdict;
            return r2;
        }

        static void TrsfUndo()
        {
            try
            {
                if (sTrsfBuffAdded && sTrsfNpc != null && !sTrsfNpc.HasBeenDestroyed && sTrsfNpc.BuffManager != null) sTrsfNpc.BuffManager.RemoveElement(BuffNames.Adventuring);
                if (sTrsfTouched && sTrsfLot != null && sTrsfLot.TombRoomManager != null)
                {
                    TombRoomInfo info = sTrsfLot.TombRoomManager.GetTombRoomInfo(sTrsfRoom);
                    if (info != null && !sTrsfVisitedBefore && sTrsfNpc != null && sTrsfNpc.SimDescription != null)
                        info.SetWhetherOrNotHouseholdHasBeenToThisRoom(sTrsfNpc.SimDescription.HouseholdMembers, false);
                    MethodInfo refog = typeof(TombRoomManager).GetMethod("RefogAppropriateRooms", kTrsfAny);
                    if (refog != null) refog.Invoke(sTrsfLot.TombRoomManager, null);
                }
            }
            finally { sTrsfBuffAdded = false; sTrsfTouched = false; }
        }
    }
}
