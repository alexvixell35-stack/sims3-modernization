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
        const int kPgWould = 34616, kPgPending = 34617, kPgApplied = 34618, kPgDropped = 34619, kPgErrors = 34620;
        static FieldInfo sPgTransfer;
        static readonly Dictionary<ulong, Business.TransferToPoliticalCareerHigh> sPgPending = new Dictionary<ulong, Business.TransferToPoliticalCareerHigh>();

        static void ApplyPoliticalGift()
        {
            if (!ShortcutOn("politicalgift")) return;
            sPgTransfer = typeof(Career).GetField("mTransferCareer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sPgTransfer == null) { PatchCounters()[kPgErrors]++; AppliedLog().Add("Career.mTransferCareer: not found, politicalgift not installed"); return; }
            Patch(typeof(Business.TransferToPoliticalCareerHigh), "TankPerformanceMetrics", new Type[] { typeof(Career) }, typeof(PgHook), "TankHook", "TankOrig");
            Patch(typeof(Career), "DoTransferCareer", Type.EmptyTypes, typeof(PgHook), "DoHook", "DoOrig");
        }

        // Pure (also used by the check): 0 = EA's body as is (already Political, or no pending Political transfer),
        // 1 = remember the gift until the transfer.
        internal static int PgDecide(bool isPolitical, OccupationNames pending)
        {
            if (isPolitical) return 0;
            return pending == OccupationNames.Political ? 1 : 0;
        }

        static OccupationNames PgPending(Career c)
        {
            try { return c == null ? OccupationNames.Undefined : (OccupationNames)sPgTransfer.GetValue(c); }
            catch (Exception) { return OccupationNames.Undefined; }
        }

        public class PgHook
        {
            public void TankHook(Career c)
            {
                int[] k = PatchCounters();
                try
                {
                    if (PgDecide(c is Political, PgPending(c)) == 1 && c.OwnerDescription != null)
                    {
                        if (!ShortcutOn("politicalgift")) k[kPgWould]++;
                        else { object self = this; sPgPending[c.OwnerDescription.SimDescriptionId] = (Business.TransferToPoliticalCareerHigh)self; k[kPgPending]++; }
                        return;  // EA's body would skip it too (c is not Political)
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { k[kPgErrors]++; }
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
                    if (sPgPending.Count != 0 && me.OwnerDescription != null)
                    {
                        id = me.OwnerDescription.SimDescriptionId;
                        if (sPgPending.TryGetValue(id, out ev)) sPgPending.Remove(id);
                    }
                }
                catch (Exception) { PatchCounters()[kPgErrors]++; }
                DoOrig();
                if (ev == null) return;
                int[] k = PatchCounters();
                try
                {
                    Political p = me.OwnerDescription.Occupation as Political;
                    if (p == null) { k[kPgDropped]++; return; }
                    ev.TankPerformanceMetrics(p);  // EA's own gift: p is Political now
                    k[kPgApplied]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { k[kPgErrors]++; }
            }
            public void DoOrig() { } // receives Career.DoTransferCareer's body
        }
    }
}
