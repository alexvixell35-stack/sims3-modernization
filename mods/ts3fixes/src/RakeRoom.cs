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
    // (tile distance, other levels after the same level; at most kRkrTries routability tests), so Run works on the
    // set Test promised. With no such tile Run returns false as EA does. The rake itself is EA's Rake, pushed the way EA
    // pushes it. The hook goes in only when the switch is on at load.
    // Counters: [41810] runs given a rakeable tile EA would not have given (on), [41811] runs where EA's tile is missing
    // or fails Test's rule while a rakeable one exists (switch off, would), [41812] errors, [41813] runs that kept EA's
    // tile, [41814] runs with no rakeable tile (false, as EA).
    public static partial class Fixes
    {
        const int kRkrFixed = 41810, kRkrWould = 41811, kRkrErrors = 41812, kRkrKept = 41813, kRkrNone = 41814;
        const int kRkrTries = 30;

        static void ApplyRakeRoom()
        {
            if (!ShortcutOn("rakeroom")) return;
            Patch(typeof(LeafPile.AutonomousRake), "Run", Type.EmptyTypes, typeof(RkrHook), "RunHook", "RunOrig");
        }

        // EA's CanLocationBeRakedBySim (private), the rule Test applies.
        static bool RkrRakeable(Sim actor, Lot lot, LotLocation tile)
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
        internal static long RkrKey(LotLocation t, LotLocation start)
        {
            long dx = t.mX - start.mX, dz = t.mZ - start.mZ;
            return (t.mLevel == start.mLevel ? 0L : 1L << 40) + dx * dx + dz * dz;
        }

        // Pure: 0 = keep EA's tile, 1 = take ours, 2 = none (false as EA when EA has nothing).
        internal static int RkrAnswer(bool eaValid, bool eaRakeable, bool oursFound)
        {
            if (eaValid && eaRakeable) return 0;
            return oursFound ? 1 : 2;
        }

        // The tile Run should use. eaTile = EA's choice; returns Invalid when none passes.
        static LotLocation RkrChoose(Sim actor, Lot lot, LotLocation start, LotLocation eaTile, out bool eaOk)
        {
            eaOk = eaTile != LotLocation.Invalid && RkrRakeable(actor, lot, eaTile);
            if (eaOk) return eaTile;
            LotLocation[] tiles = World.GetLeavesTiles(lot.LotId, LotLocation.Invalid);
            if (tiles == null || tiles.Length == 0) return LotLocation.Invalid;
            List<KeyValuePair<long, LotLocation>> c = new List<KeyValuePair<long, LotLocation>>(tiles.Length);
            for (int i = 0; i < tiles.Length; i++) c.Add(new KeyValuePair<long, LotLocation>(RkrKey(tiles[i], start) * 4096 + i, tiles[i]));
            c.Sort(delegate(KeyValuePair<long, LotLocation> a, KeyValuePair<long, LotLocation> b) { return a.Key.CompareTo(b.Key); });
            int tried = 0;
            foreach (KeyValuePair<long, LotLocation> kv in c)
            {
                if (kv.Value == eaTile) continue;  // already failed
                if (++tried > kRkrTries) break;
                if (RkrRakeable(actor, lot, kv.Value)) return kv.Value;
            }
            return LotLocation.Invalid;
        }

        public class RkrHook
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
                    tile = RkrChoose(actor, lot, start, ea, out eaOk);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRkrErrors]++; return RunOrig(); }
                int a = RkrAnswer(eaOk, eaOk, tile != LotLocation.Invalid);
                if (a == 0) { c[kRkrKept]++; return RunOrig(); }
                if (a == 2) { c[kRkrNone]++; return RunOrig(); }
                if (!on) { c[kRkrWould]++; return RunOrig(); }
                LeafPile.Rake rake = LeafPile.Rake.Singleton.CreateInstance(Terrain.Singleton, actor, self.GetPriority(), self.Autonomous, self.CancellableByPlayer) as LeafPile.Rake;
                if (rake == null) { c[kRkrErrors]++; return RunOrig(); }
                rake.Hit = new GameObjectHit(GameObjectHitType.Terrain);
                World.GetWorldPosition(lotId, tile, ref rake.Hit.mPoint);
                c[kRkrFixed]++;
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
                string line = "rakeroom result (switch " + (on ? "on" : "off") + "): would 41811=" + c[kRkrWould] + ", fixed 41810=" + c[kRkrFixed]
                    + ", kept 41813=" + c[kRkrKept] + ", none 41814=" + c[kRkrNone] + ", errors 41812=" + c[kRkrErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                LotLocation s = new LotLocation(0, 0, 0, 3);
                bool rows = RkrAnswer(true, true, true) == 0 && RkrAnswer(true, false, true) == 1 && RkrAnswer(false, false, true) == 1 && RkrAnswer(false, false, false) == 2
                    && RkrKey(new LotLocation(1, 1, 0, 0), s) == 2 && RkrKey(new LotLocation(0, 0, 1, 0), s) > RkrKey(new LotLocation(30, 30, 0, 0), s);
                return "rakeroom check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "rakeroom <run|result|force>";
            Sim sim = Sim.ActiveActor;
            Lot lot = sim != null ? sim.LotCurrent : null;
            if (sim == null || lot == null || lot.IsWorldLot) return "rakeroom force (switch " + (on ? "on" : "off") + "): the active Sim is not on a lot; verdict: NOBUG";
            LotLocation[] tiles = World.GetLeavesTiles(lot.LotId, LotLocation.Invalid);
            for (int i = 0; i < 5 && (tiles == null || tiles.Length == 0); i++) { World.DropLeavesFromTrees(lot.LotId, 1f); tiles = World.GetLeavesTiles(lot.LotId, LotLocation.Invalid); }
            if (tiles == null || tiles.Length == 0) return "rakeroom force (switch " + (on ? "on" : "off") + "): no leaf tiles on " + lot.Name + " (no trees?); verdict: NOBUG";
            LotLocation start = LotLocation.Invalid;
            World.GetLotLocationAtFloor(sim.Position, ref start);
            short room = 0;
            foreach (LotLocation t in tiles) if (t.mRoom >= room) room = (short)(t.mRoom + 1);
            start.mRoom = room;  // a room with no leaf tile: the Sim stands indoors
            int f0 = c[kRkrFixed], w0 = c[kRkrWould], e0 = c[kRkrErrors];
            LotLocation ea = LeafPile.Rake.GetClosestLeafPuddle(lot.LotId, start);
            bool eaOk;
            LotLocation tile = RkrChoose(sim, lot, start, ea, out eaOk);
            int a = RkrAnswer(eaOk, eaOk, tile != LotLocation.Invalid);
            if (a == 1) c[on ? kRkrFixed : kRkrWould]++;
            int fixd = c[kRkrFixed] - f0, would = c[kRkrWould] - w0, err = c[kRkrErrors] - e0;
            string verdict = err > 0 || ea != LotLocation.Invalid || a != 1 ? "NOBUG" : on ? (fixd > 0 ? "FIXED" : "NOBUG") : (would > 0 ? "BROKEN" : "NOBUG");
            string line2 = "rakeroom force (switch " + (on ? "on" : "off") + "): " + sim.FullName + " on " + lot.Name + ", " + tiles.Length + " leaf tiles, start room " + room
                + ", EA tile " + (ea == LotLocation.Invalid ? "none" : "found") + ", rakeable tile " + (tile == LotLocation.Invalid ? "none" : "found") + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
