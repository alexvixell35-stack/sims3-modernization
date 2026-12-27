using System;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rakedeadpos (tuning kRakeDeadPos, ON: performance, exact; docs/4706).
    //
    // [verified, decompiled 1.67 LeafPile.Rake.GetClosestLeafPuddle] For every leaf tile in the start tile's room and
    // level the loop asks World.GetWorldPosition (a native call) for the tile's world position and never reads it; the
    // distance is from the tile's own X / Z. It runs once per rake cycle (Rake's TryFindNextLeafPuddleAndRoute) and in
    // AutonomousRake.Run; a lot in Fall has hundreds of leaf tiles.
    // Fix: the same loop (same tiles, same order, the same squared tile distance, the first closest wins) without the
    // dead native call. The hook goes in only when the switch is on at load.
    // Counters: [41860] native calls saved (on), [41861] native calls EA makes for nothing (switch off), [41862] errors,
    // [41863] check runs whose answer differed from the reference loop (must stay 0).
    public static partial class Fixes
    {
        const int kRdpFixed = 41860, kRdpWould = 41861, kRdpErrors = 41862, kRdpMismatch = 41863;

        static void ApplyRakeDeadPos()
        {
            if (!ShortcutOn("rakedeadpos")) return;
            Patch(typeof(LeafPile.Rake), "GetClosestLeafPuddle", new Type[] { typeof(ulong), typeof(LotLocation) }, typeof(RdpHook), "ClosestHook", "ClosestOrig");
        }

        // Pure: EA's choice over the tiles (tiles in the start's room and level; smallest squared X/Z distance, the first
        // one wins a tie). Also counts the tiles EA asks a position for.
        internal static LotLocation RdpClosest(LotLocation[] tiles, LotLocation start, out int asked)
        {
            int best = int.MaxValue;
            LotLocation result = LotLocation.Invalid;
            asked = 0;
            if (tiles == null) return result;
            for (int i = 0; i < tiles.Length; i++)
            {
                LotLocation t = tiles[i];
                if (t.mRoom != start.mRoom || t.mLevel != start.mLevel) continue;
                asked++;
                int dx = t.mX - start.mX, dz = t.mZ - start.mZ, d = dx * dx + dz * dz;
                if (d < best) { best = d; result = t; }
            }
            return result;
        }

        public static class RdpHook
        {
            public static LotLocation ClosestHook(ulong lotId, LotLocation startLocation)
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("rakedeadpos"))
                {
                    try { int n; RdpClosest(World.GetLeavesTiles(lotId, startLocation), startLocation, out n); c[kRdpWould] += n; }
                    catch (Exception) { c[kRdpErrors]++; }
                    return ClosestOrig(lotId, startLocation);
                }
                int asked;
                LotLocation r = RdpClosest(World.GetLeavesTiles(lotId, startLocation), startLocation, out asked);
                c[kRdpFixed] += asked;
                return r;
            }
            public static LotLocation ClosestOrig(ulong lotId, LotLocation startLocation) { return LotLocation.Invalid; } // receives Rake.GetClosestLeafPuddle's original header
        }

        // RakeDeadPosCheck run     rule rows
        //                  force   a lot with leaf tiles (one that has some, else leaves dropped from trees on up to 20
        //                          lots with EA's World.DropLeavesFromTrees); then EA's GetClosestLeafPuddle from that lot's
        //                          first leaf tile; its answer is compared with the reference loop. "rakedeadpos force
        //                          (switch on|off): lot <id>, <t> tiles, saved +a, would +b, same answer; verdict: ..."
        //                  result  "rakedeadpos result (switch on|off): would 41861=<n>, fixed 41860=<n>, mismatch 41863=<n>,
        //                          errors 41862=<n>"
        public static object RakeDeadPosCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rakedeadpos");
            if (what == "result")
            {
                string line = "rakedeadpos result (switch " + (on ? "on" : "off") + "): would 41861=" + c[kRdpWould] + ", fixed 41860=" + c[kRdpFixed]
                    + ", mismatch 41863=" + c[kRdpMismatch] + ", errors 41862=" + c[kRdpErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                LotLocation s = new LotLocation(0, 0, 0, 1);
                LotLocation[] t = { new LotLocation(5, 0, 0, 1), new LotLocation(1, 1, 0, 1), new LotLocation(1, 0, 0, 2), new LotLocation(0, 1, 0, 1) };
                int n;
                LotLocation r = RdpClosest(t, s, out n);
                bool rows = n == 3 && r == t[3] && RdpClosest(null, s, out n) == LotLocation.Invalid && n == 0;
                return "rakedeadpos check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "rakedeadpos <run|result|force>";
            ulong lotId = 0;
            LotLocation[] tiles = null;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                LotLocation[] lt = World.GetLeavesTiles(lot.LotId, LotLocation.Invalid);
                if (lt != null && lt.Length > 0) { lotId = lot.LotId; tiles = lt; break; }
            }
            int dropped = 0;
            if (tiles == null)
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || dropped >= 20) continue;
                    dropped++;
                    for (int i = 0; i < 5; i++) World.DropLeavesFromTrees(lot.LotId, 1f);
                    LotLocation[] lt = World.GetLeavesTiles(lot.LotId, LotLocation.Invalid);
                    if (lt != null && lt.Length > 0) { lotId = lot.LotId; tiles = lt; break; }
                }
            if (tiles == null) return "rakedeadpos force (switch " + (on ? "on" : "off") + "): no lot with leaf tiles (" + dropped + " lots tried); verdict: NOBUG";
            LotLocation start = tiles[0];
            int f0 = c[kRdpFixed], w0 = c[kRdpWould], e0 = c[kRdpErrors];
            LotLocation got = LeafPile.Rake.GetClosestLeafPuddle(lotId, start);
            int expectN;
            LotLocation expect = RdpClosest(World.GetLeavesTiles(lotId, start), start, out expectN);
            bool same = got == expect;
            if (!same) c[kRdpMismatch]++;
            int saved = c[kRdpFixed] - f0, would = c[kRdpWould] - w0, err = c[kRdpErrors] - e0;
            string verdict = err > 0 || !same ? "NOBUG" : on ? (saved > 0 && would == 0 ? "FIXED" : "NOBUG") : (would > 0 && saved == 0 ? "BROKEN" : "NOBUG");
            string line2 = "rakedeadpos force (switch " + (on ? "on" : "off") + "): lot " + lotId + ", " + tiles.Length + " tiles, saved +" + saved + ", would +" + would
                + ", errors +" + err + ", " + (same ? "same answer" : "ANSWER DIFFERS") + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
