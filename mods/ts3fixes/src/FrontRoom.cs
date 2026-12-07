using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // frontroomonce / frontroomoncehh (docs/712 §4, default off). Lead from docs/698 §3.
    // [verified, decompiled Lot.ValidateRoomForFrontDoor] The front-door search scores each door's room by a walk over the
    // linked rooms: popped from a stack, sizes summed until kFrontRoomTotalQuadrantCount, each push counted as a connected
    // room. A linked room is pushed when it is not in the visited table, but the table is written when a room is popped, so
    // a room linked from two rooms still on the stack is pushed twice: its size is summed twice and it counts as two
    // connected rooms (and its own links are pushed again). EA's intent is clear from the table check itself (each room
    // once); the inflated sums let small entry areas pass kFrontRoomMinTotalQuadrantCount and raise a room's score, which
    // changes which door GetFrontDoor picks when a mailbox weighs the distances.
    // Fix: a swap of ValidateRoomForFrontDoor runs the same walk with rooms marked when pushed (FrontRoomCore.Walk once),
    // everything else as the game (room 0 / outside, the bathroom test, the weights from the game's tunables). The player's
    // household lot needs frontroomoncehh. Off = the game's body only. Not on the AutShadow worker.
    // Check FrontRoomCheck world: every lot's doors scored both ways (read-only), lots whose picked door would change.
    // Counters 8154-8159 (kCounterSlots 8160).
    public static partial class Fixes
    {
        const int kFroCalls = 8154, kFroFixed = 8155 /* 8156 spare */, kFroExempt = 8157, kFroErrors = 8158, kFroTwice = 8159;
        const int kFroMaxSteps = 4096;
        static string sFroLastError = "";
        static bool sFroSwapped;

        static void ApplyFrontRoom()
        {
            if (!ShortcutOn("frontroomonce")) return;  // the swap only when on at load (ApplyTuned)
            sFroSwapped = Patch(typeof(Lot), "ValidateRoomForFrontDoor", new Type[] { typeof(int), typeof(int) }, typeof(FrontRoomHook), "ValidateHook", "ValidateOrig");
            if (!sFroSwapped) AppliedLog().Add("frontroomonce: not found: Lot.ValidateRoomForFrontDoor");
        }

        public class FrontRoomHook
        {
            public float ValidateHook(int roomId, int level)
            {
                Lot lot = (object)this as Lot;
                if (lot == null || !ShortcutOn("frontroomonce") || OnWorker()) return ValidateOrig(roomId, level);
                int[] c = PatchCounters();
                try
                {
                    c[kFroCalls]++;
                    int d = FrontRoomCore.Decide(true, ShortcutOn("frontroomoncehh"), FroHouseholdLot(lot));
                    if (d != FrontRoomCore.kGo) { c[kFroExempt]++; return ValidateOrig(roomId, level); }
                    int twice;
                    float v = FroScore(lot, roomId, level, true, out twice);
                    c[kFroFixed]++;
                    if (twice > 0) c[kFroTwice]++;
                    return v;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { FroError(e); return ValidateOrig(roomId, level); }
            }
            public float ValidateOrig(int roomId, int level) { return 0f; }  // receives the game's body
        }

        static bool FroHouseholdLot(Lot lot)
        {
            Household hh = lot.Household;
            if (hh == null) return false;
            Household active = Household.ActiveHousehold;
            return active == null || hh == active;  // no active household: unknown scope counts as household
        }

        // The room score, the game's way (once = false) or with each room counted once. twice: rooms the walk popped again.
        static float FroScore(Lot lot, int roomId, int level, bool once, out int twice)
        {
            twice = 0;
            if (roomId == FrontRoomCore.kOutside || (roomId == 0 && Sims3.Gameplay.Queries.CountObjects<IElectronicGate>(lot, roomId) == 0)) return float.MaxValue;
            if (Lot.kFrontRoomInitialRoomDesiredWeight + Lot.kFrontRoomTotalWeight + Lot.kFrontRoomConnectedWeight == 0f) return 0f;
            ulong id = lot.LotId;
            uint total, first; int connected;
            FrontRoomCore.Walk(roomId, delegate(int r) { return World.GetInformationAboutRoom(id, r).roomData.sizeInTileQuadrants; },
                delegate(int r) { return World.GetConnectedRooms(id, r, level); }, Lot.kFrontRoomTotalQuadrantCount, once, kFroMaxSteps,
                out total, out first, out connected, out twice);
            if (total < Lot.kFrontRoomMinTotalQuadrantCount || connected < Lot.kFrontRoomMinConnectedRoomCount) return float.MaxValue;
            if (Sims3.Gameplay.Queries.CountObjects<IToiletOrUrinal>(lot, roomId) != 0 || Sims3.Gameplay.Queries.CountObjects<IBathtub>(lot, roomId) != 0 || Sims3.Gameplay.Queries.CountObjects<IShower>(lot, roomId) != 0)
                return float.MaxValue;
            return FrontRoomCore.Score(total, first, connected, Lot.kFrontRoomMinTotalQuadrantCount, Lot.kFrontRoomMinConnectedRoomCount,
                Lot.kFrontRoomInitialRoomDesiredWeight, Lot.kFrontRoomTotalWeight, Lot.kFrontRoomConnectedWeight,
                Lot.kFrontRoomInitialRoomDesiredQuadrantCount, Lot.kFrontRoomTotalQuadrantCount, Lot.kFrontRoomDesiredConnectedRoomCount,
                Lot.kFrontRoomSuitabilityWeight);
        }

        // The door GetFrontDoor's calculated search would pick with these room scores (its weighing: mailbox distance times
        // (1 + score), higher floors, closed electronic gates; the last of equal weights wins). Read-only.
        static Door FroPick(Lot lot, bool once, Dictionary<int, float> scores, ref int twiceRooms)
        {
            Door best = null;
            float bestW = float.MaxValue;
            Mailbox mb = Mailbox.GetMailboxOnLot(lot);
            foreach (Door d in lot.GetObjects<Door>())
            {
                if (d == null || d is IAmNotAFrontDoor || d.ObjectId == ObjectGuid.InvalidObjectGuid || d.LotCurrent == null) continue;
                int room = d.LotCurrent.GetRoomConnectedToOutside(d);
                if (room == FrontRoomCore.kOutside) continue;
                float v;
                if (!scores.TryGetValue(room, out v))
                {
                    int twice;
                    v = scores[room] = FroScore(lot, room, d.Level, once, out twice);
                    if (twice > 0) twiceRooms++;
                }
                if (v == float.MaxValue) continue;
                float w = mb == null ? 0f : d.GetDistanceToObject(mb);
                w += w * v;
                w += d.Level * Lot.kWeightForConsideringFrontDoorOnHigherFloors;
                IElectronicGate g = d as IElectronicGate;
                if (g != null)
                {
                    if (g.IsOpen) continue;
                    w *= Lot.kWeightForConsideringElectronicGates;
                }
                if (w <= bestW) { best = d; bestW = w; }
            }
            return best;
        }

        static void FroError(Exception e)
        {
            int[] c = PatchCounters();
            if (c[kFroErrors]++ < 3) { sFroLastError = e.GetType().Name + ": " + e.Message; DiagLine("frontroomonce: error " + sFroLastError); }
        }

        static string FroCounters()
        {
            int[] c = PatchCounters();
            return "frontroomonce (" + (ShortcutOn("frontroomonce") ? "on" : "off") + ", hh " + (ShortcutOn("frontroomoncehh") ? "on" : "off") + "): calls " + c[kFroCalls]
                + ", scored once " + c[kFroFixed] + " (calls where the game would walk a room twice " + c[kFroTwice] + "), exempt " + c[kFroExempt] + ", errors " + c[kFroErrors]
                + (sFroLastError.Length > 0 ? " (last " + sFroLastError + ")" : "");
        }

        // FrontRoomCheck run: the walk rules on a fixture (offline-equal). world: every lot with doors, both pickings
        // (read-only): rooms the game walks twice, scores that differ, lots whose picked door changes; the game's
        // ValidateRoomForFrontDoor as it answers now must equal the game-way score (off: replica check) or the once score
        // (on, swapped at load: the hook). result: counters.
        public static object FrontRoomCheck(string what)
        {
            try
            {
                if (what == "result") return FroCounters();
                if (what == "world") return FroWorld();
                // fixture: door room 1 links 2 and 3, 2 links 3: the game pops 3 (from 1), then 2, which pushes 3 again
                Dictionary<int, int[]> g = new Dictionary<int, int[]>();
                g[1] = new int[] { 2, 3 }; g[2] = new int[] { 1, 3 }; g[3] = new int[] { 1, 2 };
                uint t0, f0, t1, f1; int n0, n1, w0, w1;
                FrontRoomCore.Walk(1, delegate(int r) { return 10u; }, delegate(int r) { return g[r]; }, 600u, false, 100, out t0, out f0, out n0, out w0);
                FrontRoomCore.Walk(1, delegate(int r) { return 10u; }, delegate(int r) { return g[r]; }, 600u, true, 100, out t1, out f1, out n1, out w1);
                bool ok = t0 == 40 && n0 == 3 && w0 == 1 && t1 == 30 && n1 == 2 && w1 == 0 && f0 == 10 && f1 == 10
                    && FrontRoomCore.Decide(false, true, false) == FrontRoomCore.kWould && FrontRoomCore.Decide(true, false, true) == FrontRoomCore.kExempt;
                return "FrontRoomCheck run: rules " + (ok ? "ok" : "WRONG") + " (game " + t0 + "/" + n0 + ", once " + t1 + "/" + n1 + "); " + FroCounters();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "FrontRoomCheck: " + e.GetType().Name + ": " + e.Message; }
        }

        static string FroWorld()
        {
            int lots = 0, rooms = 0, roomsTwice = 0, scoreDiff = 0, picksChanged = 0, liveOk = 0, liveBad = 0, errors = 0;
            System.Text.StringBuilder ex = new System.Text.StringBuilder();
            bool was = ShortcutOn("frontroomonce") && sFroSwapped;
            foreach (object o in LotManager.AllLots)
            {
                Lot lot = o as Lot;
                if (lot == null || lot.IsWorldLot) continue;
                try
                {
                    if (lot.GetObjects<Door>().Length == 0) continue;
                    lots++;
                    Dictionary<int, float> game = new Dictionary<int, float>(), once = new Dictionary<int, float>();
                    int tw = 0, tw2 = 0;
                    Door a = FroPick(lot, false, game, ref tw), b = FroPick(lot, true, once, ref tw2);
                    rooms += game.Count;
                    roomsTwice += tw;
                    foreach (KeyValuePair<int, float> kv in game)
                    {
                        float v2;
                        if (!once.TryGetValue(kv.Key, out v2)) continue;
                        if (v2 != kv.Value) scoreDiff++;
                        // the game's method as it answers now: off = its own body (must equal the game-way replica), on (swap
                        // installed at load) = the hook (must equal the once score)
                        Door any = null;
                        foreach (Door d in lot.GetObjects<Door>()) if (d.LotCurrent != null && d.LotCurrent.GetRoomConnectedToOutside(d) == kv.Key) { any = d; break; }
                        if (any == null) continue;
                        float live = lot.ValidateRoomForFrontDoor(kv.Key, any.Level);
                        float want = was && FrontRoomCore.Decide(true, ShortcutOn("frontroomoncehh"), FroHouseholdLot(lot)) == FrontRoomCore.kGo ? v2 : kv.Value;
                        if (live == want) liveOk++; else liveBad++;
                    }
                    if (a != b)
                    {
                        picksChanged++;
                        if (picksChanged <= 8)
                            ex.Append(" | " + lot.Name + " (" + (lot.Household != null ? "household" : lot.IsCommunityLot ? "community" : "empty") + "): game picks "
                                + (a == null ? "none" : a.GetType().Name + " 0x" + a.ObjectId.Value.ToString("X")) + ", once picks "
                                + (b == null ? "none" : b.GetType().Name + " 0x" + b.ObjectId.Value.ToString("X")));
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { if (errors++ == 0) ex.Append(" | error " + e.GetType().Name + ": " + e.Message); }
            }
            return "frontroom world: lots with doors " + lots + ", door rooms " + rooms + ", rooms the game walks twice " + roomsTwice + ", scores that differ " + scoreDiff
                + ", lots whose picked door changes " + picksChanged + ", the game's method answers as expected " + liveOk + ", not " + liveBad + " (" + (was ? "on: once score" : "off: game-way replica") + "), errors " + errors + ex;
        }
    }
}
