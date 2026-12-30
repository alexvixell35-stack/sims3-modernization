using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // resetspot (docs/2284, tuning kResetSpot, on). A Sim who is reset (EA, NRaas Overwatch, StuckWatchdog) is put on a free spot near by, and for each
    // spot he tries EA plans a route from there to the edge of the lot, at once: a Sim in the middle of a reset cannot wait for a job, so the
    // whole town waits. [measured, Icopolis: the first 200 resets of a run took 6.4 s, 29 of them 50 ms or more]
    // With this on EA's cheap tests stay (the right lot, no water) and a spot that a check found bad is refused. A spot nobody has checked is taken,
    // and a task of its own plans that route right after, by a job of the worker (RouteAsync) like any other plan. Without a way off the lot from there
    // the Sim is reset once more, and that reset plans as the game does. Every Sim, household too.
    public static partial class Fixes
    {
        static readonly int kSwResetSpot = SwSlot("resetspot");
        static Sim sRspSim;    // the Sim whose reset looks for a spot now
        static Lot sRspLot;    // the lot whose spot it took without a plan, null = none
        static int sRspTaken, sRspBad, sRspJobs, sRspBusy, sRspLines;
        static readonly List<ulong> sRspFull = new List<ulong>();   // Sims whose next reset plans as the game does

        // Check: reflect_call Ts3Fixes.Fixes.ResetSpotState
        public static string ResetSpotState()
        {
            return "resetspot: " + sRspTaken + " spots taken without a plan, " + sRspJobs + " checked by a job, "
                + sRspBusy + " times the job was refused, " + sRspBad + " without a way off the lot";
        }

        // Sim.AttemptToPutInSafeLocation (HrResetHook.PutHook, HiddenRoomSpawn.cs)
        static bool RspPut(HrResetHook self, Sim s, bool sendHome)
        {
            if (!SwOn(kSwResetSpot) || sRspFull.Remove(s.ObjectId.Value)) return self.PutHook_v037(sendHome);
            bool r;
            Lot at;
            uint t0 = SrcNowUs();
            sRspSim = s;
            sRspLot = null;
            try { r = self.PutHook_v037(sendHome); }
            finally { at = sRspLot; sRspSim = null; sRspLot = null; }
            if (at != null) RspStart(s, at, t0);
            return r;
        }

        // Apart from RspPut, which can sleep: an object of ours in a sleeping frame loses the Sim's action at a save (SaveHold.cs)
        static void RspStart(Sim s, Lot at, uint t0)
        {
            if (sRspLines++ < 200) DiagLine("resetspot: " + s.FullName + " put on a spot in " + unchecked(SrcNowUs() - t0) / 1000 + " ms, plan later");
            Vector3 pos = s.Position;
            Simulator.AddObject(new LoopTask(delegate { RspLater(s, at, pos); }));
        }

        // IsPointInLotSafelyRoutable without its route (RoutableCacheHook.RoutableCheck, FewerPlans.cs)
        static bool RspTake(Sim s, Lot lot, Vector3 pos)
        {
            if (lot.Corners == null || pos.IsSimilarTo(Vector3.Zero) || pos.IsSimilarTo(Vector3.OutOfWorld)) return false;
            LotLocation at = LotLocation.Invalid;
            if (World.GetLotLocation(pos, ref at) != lot.LotId) return false;
            TerrainType t = World.GetTerrainType(pos);
            if (t == TerrainType.WorldSea || t == TerrainType.WorldPond || t == TerrainType.LotPool || t == TerrainType.LotPond) return false;
            RouteProfile p = ProfileOf(s);
            bool ok;
            if (p.Ok && Verdicts(lot).Cells.TryGetValue(KeyOf(p, pos), out ok) && !ok) return false;
            sRspTaken++;
            sRspLot = lot;
            return true;
        }

        static void RspLater(Sim s, Lot lot, Vector3 pos)
        {
            int tries = 0, way;
            do
            {
                Simulator.Sleep(tries == 0 ? 0u : 5u);
                if (s.HasBeenDestroyed || lot.HasBeenDestroyed || (s.Position - pos).Length() > 0.5f) return;   // it walked on meanwhile
                way = RspAsk(s, lot, pos);
            }
            while (way == 2 && ++tries < 20);
            if (way != 0 || s.HasBeenDestroyed || (s.Position - pos).Length() > 0.5f) return;
            sRspBad++;
            sRspFull.Add(s.ObjectId.Value);
            DiagLine("resetspot: " + s.FullName + " has no way off the lot from its new spot, reset again");
            s.SetObjectToReset();
        }

        // The route off the lot, planned by the worker like a spot check (Fixes.cs SpvRun): 1 there is one (or the search was cut), 0 none, 2 the worker was busy
        static int RspAsk(Sim s, Lot lot, Vector3 pos)
        {
            ulong task = Simulator.CurrentTask.Value;
            int starts;
            bool ok;
            sSpotAsyncTasks[task] = 0;
            sSpotDeferred.Remove(task);
            sSpotCut.Remove(task);
            sInOwnCheck = true;
            try { ok = s.IsPointInLotSafelyRoutable(lot, pos); }
            finally
            {
                sInOwnCheck = false;
                sSpotAsyncTasks.TryGetValue(task, out starts);
                sSpotAsyncTasks.Remove(task);
            }
            if (SpotDeferTake(task)) { sRspBusy++; return 2; }
            if (starts > 0) sRspJobs++;
            if (SpotCutTake(task)) return 1;
            RouteProfile p = ProfileOf(s);
            if (p.Ok) Verdicts(lot).Cells[KeyOf(p, pos)] = ok;
            return ok ? 1 : 0;
        }
    }
}
