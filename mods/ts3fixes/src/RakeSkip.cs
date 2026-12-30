using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rakeskip / rakeskiphh (docs/895 §7, default off; hh only with rakeskip). Autonomous raking went back to the same leaf
    // tile it could not reach.
    //
    // [verified, decompiled] LeafPile.AutonomousRake.Run takes LeafPile.Rake.GetClosestLeafPuddle from the Sim's tile (the
    // nearest leaf tile in its room and level) and pushes a Rake on it. Rake.Run places its jig on that tile
    // (FindGoodLocationNearby, routable) and routes to it; a failure ends the rake, as does a failed step to the next tile
    // (TryFindNextLeafPuddleAndRoute). The next autonomous pick starts from the same spot and takes the same nearest tile
    // again. Leaf tiles are not objects, so objfailmemo (failed objects) does not cover them.
    //
    // Fix: Rake.Run and AutonomousRake.Run swapped. A rake that ends at a leaf tile it could not place its jig on or route
    // to (the tile Run last aimed at is still set; RouteFailed or no exit reason; not a cancel) remembers that tile for
    // the Sim for the rest of the sim hour (TendSkipCore, scope = the hour, up to 4 tiles). AutonomousRake.Run whose
    // nearest tile is remembered takes the nearest tile that is not (same room and level, as EA's pick), or ends as EA's
    // Run does with no tile. A rake the player clicks keeps its tile (never redirected); EA's pick runs unchanged when its
    // tile is not remembered.
    // Scope: rakeskip = Sims the player does not control, rakeskiphh = household and selected Sims (needs rakeskip).
    // Off = compare mode ("would"). Installed only when rakeskip is on at load (ApplyTuned).
    // With choreclip on (ChoreClip.cs, docs/895 §9) a rake whose route to its jig fails clips first (after the grace,
    // through at most 3 blocking objects); only a rake that still fails ends here and remembers its tile.
    // Counters 8646-8651: other tile taken / no other tile / would / exempt / remembered / errors.
    public static partial class Fixes
    {
        const int kRkOther = 8646, kRkNone = 8647, kRskWould = 8648, kRkExempt = 8649, kRkRemembered = 8650, kRkErrors = 8651;
        static readonly TendSkipCore sRk = new TendSkipCore();
        static FieldInfo sRkLotId, sRkLoc;
        static bool sRkPatched;
        static string sRkLast = "none";
        static long sRkTicksPerHour;

        static void ApplyRakeSkip()
        {
            if (!Instantiator.kRakeSkip) return;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            sRkLotId = typeof(LeafPile.Rake).GetField("mCurrentPuddleLotID", f);
            sRkLoc = typeof(LeafPile.Rake).GetField("mCurrentPuddleLotLoc", f);
            if (sRkLotId == null || sRkLoc == null) { TunedLog("kRakeSkip", false, "rakeskip: Rake tile fields not found"); return; }
            sRkPatched = Patch(typeof(LeafPile.Rake), "Run", Type.EmptyTypes, typeof(RkHook), "RakeHook", "RakeOrig")
                & Patch(typeof(LeafPile.AutonomousRake), "Run", Type.EmptyTypes, typeof(RkHook), "AutoHook", "AutoOrig");
        }

        static int RkScope()
        {
            if (sRkTicksPerHour <= 0) { long t = SimClock.ConvertToTicks(1f, TimeUnit.Hours); sRkTicksPerHour = t > 0 ? t : 1; }
            return TendSkipCore.HourScope(SimClock.CurrentTicks, sRkTicksPerHour);
        }

        static ulong RkKey(ulong lotId, LotLocation l) { return TendSkipCore.TileKey(lotId, l.mX, l.mZ, l.mLevel); }

        // the nearest leaf tile in the Sim's room and level that the Sim has not failed this hour; Invalid = none
        static LotLocation RkNearest(ulong simId, int scope, ulong lotId, LotLocation from)
        {
            LotLocation best = LotLocation.Invalid;
            int bestD = int.MaxValue;
            foreach (LotLocation l in World.GetLeavesTiles(lotId, from))
            {
                if (l.mRoom != from.mRoom || l.mLevel != from.mLevel || sRk.Skip(simId, scope, RkKey(lotId, l))) continue;
                int dx = l.mX - from.mX, dz = l.mZ - from.mZ, d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = l; }
            }
            return best;
        }

        static void RkLine(string s)
        {
            sRkLast = s;
            if (sTsLines++ < kTsLineMax) DiagLine("rakeskip: " + s);
        }

        public abstract class RkHook : InteractionInstance
        {
            public bool RakeHook()
            {
                bool ok = RakeOrig();
                try
                {
                    Sim sim = InstanceActor;
                    if (sim == null || sim.HasBeenDestroyed) return ok;
                    if (!sim.HasExitReason(ExitReason.RouteFailed) && sim.HasExitReason()) return ok;  // cancelled or interrupted while raking
                    LotLocation loc = (LotLocation)sRkLoc.GetValue(this);
                    ulong lotId = (ulong)sRkLotId.GetValue(this);
                    if (loc == LotLocation.Invalid || lotId == 0) return ok;  // no leaf tile left: a normal end
                    if (sRk.Failed(sim.ObjectId.Value, RkScope(), RkKey(lotId, loc))) PatchCounters()[kRkRemembered]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRkErrors]++; }
                return ok;
            }
            public bool RakeOrig() { return false; }  // receives LeafPile.Rake.Run

            public bool AutoHook()
            {
                LeafPile.Rake rake = null;
                try
                {
                    Sim sim = InstanceActor;
                    if (sRk.Count == 0 || sim == null || sim.HasBeenDestroyed) return AutoOrig();
                    LotLocation from = LotLocation.Invalid;
                    ulong lotId = World.GetLotLocationAtFloor(sim.Position, ref from);
                    LotLocation ea = LeafPile.Rake.GetClosestLeafPuddle(lotId, from);
                    int scope = RkScope();
                    ulong id = sim.ObjectId.Value;
                    if (ea == LotLocation.Invalid || !sRk.Skip(id, scope, RkKey(lotId, ea))) return AutoOrig();
                    int[] c = PatchCounters();
                    int d = TendSkipCore.Decide(ShortcutOn("rakeskip"), ShortcutOn("rakeskiphh"), IsPlayerSim(sim));
                    if (d == TendSkipCore.kWould) { c[kRskWould]++; return AutoOrig(); }
                    if (d == TendSkipCore.kExempt) { c[kRkExempt]++; return AutoOrig(); }
                    LotLocation other = RkNearest(id, scope, lotId, from);
                    string head = BuWho(sim) + " " + sim.FullName + ": leaf tile " + ea.mX + "," + ea.mZ + " failed this hour";
                    if (other == LotLocation.Invalid)
                    {
                        c[kRkNone]++;
                        RkLine(head + ", no other tile: no rake");
                        return false;  // EA's Run with no tile
                    }
                    rake = LeafPile.Rake.Singleton.CreateInstance(Terrain.Singleton, sim, GetPriority(), Autonomous, CancellableByPlayer) as LeafPile.Rake;
                    if (rake == null) return AutoOrig();
                    rake.Hit = new GameObjectHit(GameObjectHitType.Terrain);
                    World.GetWorldPosition(lotId, other, ref rake.Hit.mPoint);
                    c[kRkOther]++;
                    RkLine(head + ", rakes " + other.mX + "," + other.mZ);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRkErrors]++; return AutoOrig(); }
                return InstanceActor.InteractionQueue.TryPushAsContinuation(this, rake);
            }
            public bool AutoOrig() { return false; }  // receives LeafPile.AutonomousRake.Run
        }

        // repro rakeskip-check: "run" the rule with controls, "result" counters and the last line
        public static string RakeSkipCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                // one log line: fixed = another leaf tile taken; none = ended as EA's run with no tile
                string line = "rakeskip result (switch " + (ShortcutOn("rakeskip") ? "on" : "off") + "): would " + kRskWould + "=" + c[kRskWould]
                    + ", fixed " + kRkOther + "=" + c[kRkOther] + ", errors " + kRkErrors + "=" + c[kRkErrors] + ", none " + kRkNone + "=" + c[kRkNone]
                    + ", exempt " + kRkExempt + "=" + c[kRkExempt] + ", remembered " + kRkRemembered + "=" + c[kRkRemembered]
                    + "; patched=" + sRkPatched + " hh=" + (ShortcutOn("rakeskiphh") ? "on" : "off");
                DiagLine(line);
                return line + "; last: " + sRkLast;
            }
            TendSkipCore m = new TendSkipCore();
            ulong a = TendSkipCore.TileKey(5, 1, 2, 0), b = TendSkipCore.TileKey(5, 2, 2, 0);
            m.Failed(1, 3, a);
            bool controls = a != b && m.Skip(1, 3, a) && !m.Skip(1, 3, b) && !m.Skip(1, 4, a);
            int d = TendSkipCore.Decide(ShortcutOn("rakeskip"), ShortcutOn("rakeskiphh"), true);
            return "rakeskip check: controls ok=" + controls + ", members found=" + sRkPatched + ", household decision " + d + ", verdict: " + (controls && d == TendSkipCore.kGo ? "FIXED" : "BROKEN");
        }
    }
}
