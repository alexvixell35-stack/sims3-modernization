using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // politicalgift (tuning kPoliticalGift, ON by default: restores EA's coded 500 campaign-money gift; docs/3502).
    //
    // [verified, decompiled Business.TransferToPoliticalCareer.RunEvent / TransferToPoliticalCareerHigh.TankPerformanceMetrics,
    // Career.SetupTransferOfOccupation / LeaveJob / LeaveJobOnExitCheck / DoTransferCareer, CareerEventManager
    // .IsValidToTriggerCareerEvent] the "high" Business to Political card calls DoTransfer and then
    // TankPerformanceMetrics(sim.OccupationAsCareer), which adds kAmountGiftedToSimTransferingToPoliticalCareer (500) to the
    // campaign money only `if (c is Political)`. Career events only fire while the Sim is at work (WorkInRabbitHole), where
    // LeaveJob(kTransfered) defers the leave to LeaveJobOnExitCheck; the Political job is made later by DoTransferCareer. So when
    // TankPerformanceMetrics runs, the job is still Business and the gift is always skipped.
    // Fix: two swaps (installed only when on at load). TankPerformanceMetrics called with a Career whose pending transfer is to
    // Political remembers the Sim and the event; DoTransferCareer runs EA's body and then, if the Sim's job is now Political,
    // applies EA's own TankPerformanceMetrics on it once. A transfer that does not end in a Political job drops the gift.
    //
    // Counters: [34616] would (gift skipped for a pending Political transfer, runtime switch off), [34617] gift remembered,
    // [34618] gift applied after the transfer, [34619] dropped (no Political job after the transfer), [34620] errors.
    // 34621-34623 spare. Check: PoliticalGiftChecks.cs.
    public static partial class Fixes
    {
        const int kPgqWould = 34616, kPgqPending = 34617, kPgqApplied = 34618, kPgqDropped = 34619, kPgqErrors = 34620;
        static FieldInfo sPgqTransfer;
        static readonly Dictionary<ulong, Business.TransferToPoliticalCareerHigh> sPgqPending = new Dictionary<ulong, Business.TransferToPoliticalCareerHigh>();

        static void ApplyPoliticalGift()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sPgqPending.Clear(); };  // a transfer of the game played before
            if (!ShortcutOn("politicalgift")) return;
            sPgqTransfer = typeof(Career).GetField("mTransferCareer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sPgqTransfer == null) { PatchCounters()[kPgqErrors]++; AppliedLog().Add("Career.mTransferCareer: not found, politicalgift not installed"); return; }
            Patch(typeof(Business.TransferToPoliticalCareerHigh), "TankPerformanceMetrics", new Type[] { typeof(Career) }, typeof(PgqHook), "TankHook", "TankOrig");
            Patch(typeof(Career), "DoTransferCareer", Type.EmptyTypes, typeof(PgqHook), "DoHook", "DoOrig");
        }

        // Pure (also used by the check): 0 = EA's body as is (already Political, or no pending Political transfer),
        // 1 = remember the gift until the transfer.
        internal static int PgqDecide(bool isPolitical, OccupationNames pending)
        {
            if (isPolitical) return 0;
            return pending == OccupationNames.Political ? 1 : 0;
        }

        static OccupationNames PgqPending(Career c)
        {
            try { return c == null ? OccupationNames.Undefined : (OccupationNames)sPgqTransfer.GetValue(c); }
            catch (Exception) { return OccupationNames.Undefined; }
        }

        public class PgqHook
        {
            public void TankHook(Career c)
            {
                int[] k = PatchCounters();
                try
                {
                    if (PgqDecide(c is Political, PgqPending(c)) == 1 && c.OwnerDescription != null)
                    {
                        if (!ShortcutOn("politicalgift")) k[kPgqWould]++;
                        else { object self = this; sPgqPending[c.OwnerDescription.SimDescriptionId] = (Business.TransferToPoliticalCareerHigh)self; k[kPgqPending]++; }
                        return;  // EA's body would skip it too (c is not Political)
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { k[kPgqErrors]++; }
                TankOrig(c);
            }
            public void TankOrig(Career c) { } // receives Business.TransferToPoliticalCareerHigh.TankPerformanceMetrics's body

            public void DoHook()
            {
                object self = this;
                Career me = (Career)self;
                Business.TransferToPoliticalCareerHigh ev = null;
                ulong id = 0;
                try
                {
                    if (sPgqPending.Count != 0 && me.OwnerDescription != null)
                    {
                        id = me.OwnerDescription.SimDescriptionId;
                        if (sPgqPending.TryGetValue(id, out ev)) sPgqPending.Remove(id);
                    }
                }
                catch (Exception) { PatchCounters()[kPgqErrors]++; }
                DoOrig();
                if (ev == null) return;
                int[] k = PatchCounters();
                try
                {
                    Political p = me.OwnerDescription.Occupation as Political;
                    if (p == null) { k[kPgqDropped]++; return; }
                    ev.TankPerformanceMetrics(p);  // EA's own gift: p is Political now
                    k[kPgqApplied]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { k[kPgqErrors]++; }
            }
            public void DoOrig() { } // receives Career.DoTransferCareer's body
        }
    }
}
