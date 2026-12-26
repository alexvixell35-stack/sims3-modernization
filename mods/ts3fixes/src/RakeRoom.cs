using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rakeroom (tuning kRakeRoom, ON: logic fix; docs/4701).
    //
    // [verified, decompiled 1.67 LeafPile.AutonomousRake] Test passes when any leaf tile of the Sim's lot passes
    // CanLocationBeRakedBySim (routable for the Sim; a service Sim never on a public-residential tile of the active
    // household's lot). Run uses Rake.GetClosestLeafPuddle, which keeps only tiles in the Sim's own room and level and
    // checks neither rule. So a Sim indoors (any room but the outdoor room) with leaves outside, or one whose closest tile
    // is unroutable, gets Test true and Run either pushes nothing (Run false) or pushes a rake that fails its route.
    // Autonomy has no memory of that, and the ITUN advertises rake to maids, babysitters and Neat Sims (200 each), so they
    // can pick it again and again and do nothing.
    // Fix: Run keeps EA's tile when it passes Test's rule. Otherwise it takes the closest leaf tile of the lot that does
    // (tile distance, other levels after the same level; at most kRkrqTries routability tests), so Run works on the
    // set Test promised. With no such tile Run returns false as EA does. The rake itself is EA's Rake, pushed the way EA
    // pushes it. The hook goes in only when the switch is on at load.
    // Counters: [41810] runs given a rakeable tile EA would not have given (on), [41811] runs where EA's tile is missing
    // or fails Test's rule while a rakeable one exists (switch off, would), [41812] errors, [41813] runs that kept EA's
    // tile, [41814] runs with no rakeable tile (false, as EA).
    public static partial class Fixes
    {
        const int kRkrqFixed = 41810, kRkrqWould = 41811, kRkrqErrors = 41812, kRkrqKept = 41813, kRkrqNone = 41814;
        const int kRkrqTries = 30;

        static void ApplyRakeRoom()
        {
            if (!ShortcutOn("rakeroom")) return;
            Patch(typeof(LeafPile.AutonomousRake), "Run", Type.EmptyTypes, typeof(RkrqHook), "RunHook", "RunOrig");
        }

        // EA's CanLocationBeRakedBySim (private), the rule Test applies.
        static bool RkrqRakeable(Sim actor, Lot lot, LotLocation tile)
        {
            if (actor.SimDescription.IsServicePerson)
            {
                Lot home = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
                if (home == lot && lot.LotLocationIsPublicResidential(tile)) return false;
            }
            Vector3 pos = Vector3.Invalid;
            World.GetWorldPosition(lot.LotId, tile, ref pos);
            Route r = actor.CreateRoute();
            return r.IsPointRoutable(pos);
        }

        // Pure: sort key of a candidate tile (same level first, then squared tile distance).
        internal static long RkrqKey(LotLocation t, LotLocation start)
        {
            long dx = t.mX - start.mX, dz = t.mZ - start.mZ;
            return (t.mLevel == start.mLevel ? 0L : 1L << 40) + dx * dx + dz * dz;
        }

        // Pure: 0 = keep EA's tile, 1 = take ours, 2 = none (false as EA when EA has nothing).
        internal static int RkrqAnswer(bool eaValid, bool eaRakeable, bool oursFound)
        {
            if (eaValid && eaRakeable) return 0;
            return oursFound ? 1 : 2;
        }

        // The tile Run should use. eaTile = EA's choice; returns Invalid when none passes.
        static LotLocation RkrqChoose(Sim actor, Lot lot, LotLocation start, LotLocation eaTile, out bool eaOk)
        {
            eaOk = eaTile != LotLocation.Invalid && RkrqRakeable(actor, lot, eaTile);
            if (eaOk) return eaTile;
            LotLocation[] tiles = World.GetLeavesTiles(lot.LotId, LotLocation.Invalid);
            if (tiles == null || tiles.Length == 0) return LotLocation.Invalid;
            List<KeyValuePair<long, LotLocation>> c = new List<KeyValuePair<long, LotLocation>>(tiles.Length);
            for (int i = 0; i < tiles.Length; i++) c.Add(new KeyValuePair<long, LotLocation>(RkrqKey(tiles[i], start) * 4096 + i, tiles[i]));
            c.Sort(delegate(KeyValuePair<long, LotLocation> a, KeyValuePair<long, LotLocation> b) { return a.Key.CompareTo(b.Key); });
            int tried = 0;
            foreach (KeyValuePair<long, LotLocation> kv in c)
            {
                if (kv.Value == eaTile) continue;  // already failed
                if (++tried > kRkrqTries) break;
                if (RkrqRakeable(actor, lot, kv.Value)) return kv.Value;
            }
            return LotLocation.Invalid;
        }

        public class RkrqHook
        {
            public bool RunHook()
            {
                LeafPile.AutonomousRake self = (object)this as LeafPile.AutonomousRake;
                int[] c = PatchCounters();
                Sim actor = self != null ? self.Actor : null;
                Lot lot = actor != null ? actor.LotCurrent : null;
                if (actor == null || lot == null) return RunOrig();
                LotLocation start = LotLocation.Invalid;
                ulong lotId = World.GetLotLocationAtFloor(actor.Position, ref start);
                if (lotId != lot.LotId) return RunOrig();  // the Sim's floor lot is not its current lot: EA's path
                bool on = ShortcutOn("rakeroom");
                LotLocation tile;
                bool eaOk;
                try
                {
                    LotLocation ea = LeafPile.Rake.GetClosestLeafPuddle(lotId, start);
                    tile = RkrqChoose(actor, lot, start, ea, out eaOk);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRkrqErrors]++; return RunOrig(); }
                int a = RkrqAnswer(eaOk, eaOk, tile != LotLocation.Invalid);
                if (a == 0) { c[kRkrqKept]++; return RunOrig(); }
                if (a == 2) { c[kRkrqNone]++; return RunOrig(); }
                if (!on) { c[kRkrqWould]++; return RunOrig(); }
                LeafPile.Rake rake = LeafPile.Rake.Singleton.CreateInstance(Terrain.Singleton, actor, self.GetPriority(), self.Autonomous, self.CancellableByPlayer) as LeafPile.Rake;
                if (rake == null) { c[kRkrqErrors]++; return RunOrig(); }
                rake.Hit = new GameObjectHit(GameObjectHitType.Terrain);
                World.GetWorldPosition(lotId, tile, ref rake.Hit.mPoint);
                c[kRkrqFixed]++;
                return actor.InteractionQueue.TryPushAsContinuation(self, rake);
            }
            public bool RunOrig() { return false; } // receives LeafPile.AutonomousRake.Run's original header
        }

        // RakeRoomCheck run     rule rows
        //               force   the active Sim on its lot with leaf tiles (leaves dropped from trees with EA's
        //                       World.DropLeavesFromTrees when it has none): the tile choice from the Sim's floor tile moved
        //                       to a room with no leaf tile (a Sim indoors). EA's GetClosestLeafPuddle gives nothing there;
        //                       "rakeroom force (switch on|off): ... EA tile none, rakeable tile found; verdict: ..."
        //                       (off counts would 41811, on fixed 41810; no interaction is pushed)
        //               result  "rakeroom result (switch on|off): would 41811=<n>, fixed 41810=<n>, kept 41813=<n>,
        //                       none 41814=<n>, errors 41812=<n>"
        public static object RakeRoomCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rakeroom");
            if (what == "result")
            {
                string line = "rakeroom result (switch " + (on ? "on" : "off") + "): would 41811=" + c[kRkrqWould] + ", fixed 41810=" + c[kRkrqFixed]
                    + ", kept 41813=" + c[kRkrqKept] + ", none 41814=" + c[kRkrqNone] + ", errors 41812=" + c[kRkrqErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                LotLocation s = new LotLocation(0, 0, 0, 3);
                bool rows = RkrqAnswer(true, true, true) == 0 && RkrqAnswer(true, false, true) == 1 && RkrqAnswer(false, false, true) == 1 && RkrqAnswer(false, false, false) == 2
                    && RkrqKey(new LotLocation(1, 1, 0, 0), s) == 2 && RkrqKey(new LotLocation(0, 0, 1, 0), s) > RkrqKey(new LotLocation(30, 30, 0, 0), s);
                return "rakeroom check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "rakeroom <run|result|force>";
            Sim sim = Sim.ActiveActor;
            Lot lot = sim != null ? sim.LotCurrent : null;
            if (sim == null || lot == null || lot.IsWorldLot) return "rakeroom force (switch " + (on ? "on" : "off") + "): the active Sim is not on a lot; verdict: NOBUG";
            LotLocation[] tiles = World.GetLeavesTiles(lot.LotId, LotLocation.Invalid);
            for (int i = 0; i < 5 && (tiles == null || tiles.Length == 0); i++) { World.DropLeavesFromTrees(lot.LotId, 1f); tiles = World.GetLeavesTiles(lot.LotId, LotLocation.Invalid); }
            List<LotLocation> laid = new List<LotLocation>();
            if (tiles == null || tiles.Length == 0)  // no trees: leaves on a few outdoor tiles he can reach, taken away again below
            {
                for (int d = 0; d < 1600 && laid.Count < 4; d++)
                {
                    LotLocation t = LotLocation.Invalid;
                    Vector3 at = lot.Position; at.x += d % 40 - 20; at.z += d / 40 - 20;
                    if (World.GetLotLocationAtFloor(at, ref t) != lot.LotId || t.mRoom != 0 || t.mLevel != 0 || !RkrqRakeable(sim, lot, t)) continue;
                    World.SetLeaves(lot.LotId, t, true);
                    laid.Add(t);
                }
                tiles = World.GetLeavesTiles(lot.LotId, LotLocation.Invalid);
            }
            if (tiles == null || tiles.Length == 0) return "rakeroom force (switch " + (on ? "on" : "off") + "): no leaf tiles on " + lot.Name + " (no trees, " + laid.Count + " tiles tried); verdict: NOBUG";
            LotLocation start = LotLocation.Invalid;
            World.GetLotLocationAtFloor(sim.Position, ref start);
            short room = 0;
            foreach (LotLocation t in tiles) if (t.mRoom >= room) room = (short)(t.mRoom + 1);
            start.mRoom = room;  // a room with no leaf tile: the Sim stands indoors
            int f0 = c[kRkrqFixed], w0 = c[kRkrqWould], e0 = c[kRkrqErrors];
            LotLocation ea = LeafPile.Rake.GetClosestLeafPuddle(lot.LotId, start);
            bool eaOk;
            LotLocation tile = RkrqChoose(sim, lot, start, ea, out eaOk);
            int a = RkrqAnswer(eaOk, eaOk, tile != LotLocation.Invalid);
            if (a == 1) c[on ? kRkrqFixed : kRkrqWould]++;
            int fixd = c[kRkrqFixed] - f0, would = c[kRkrqWould] - w0, err = c[kRkrqErrors] - e0;
            string verdict = err > 0 || ea != LotLocation.Invalid || a != 1 ? "NOBUG" : on ? (fixd > 0 ? "FIXED" : "NOBUG") : (would > 0 ? "BROKEN" : "NOBUG");
            string line2 = "rakeroom force (switch " + (on ? "on" : "off") + "): " + tiles.Length + " leaf tiles (" + laid.Count + " laid by the test), start room " + room
                + ", EA tile " + (ea == LotLocation.Invalid ? "none" : "found") + ", rakeable tile " + (tile == LotLocation.Invalid ? "none" : "found") + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            foreach (LotLocation t in laid) World.SetLeaves(lot.LotId, t, false);
            DiagLine(line2);
            return line2;
        }
    }
}
