using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rhjobnext (tuning kRhJobNext, ON by default, a logic improvement; docs/4810). A random rabbit-hole job goes on to the
    // next rabbit hole when the household already has a job at the first one, instead of giving up.
    //
    // [verified, decompiled Occupation] InitializeBaseJobCreationSpec, RabbitHole and RabbitHoleLot destinations: the rabbit
    // holes of the job's type(s) are shuffled, and the first one whose lot passes IsJobValidForCreation is taken. When
    // AnySimInHouseholdHasJobOnLot is true for that lot, the loop breaks: no job, although other valid rabbit holes exist.
    // The lot destinations (SelectDestinationLotForRandomJob(lots, household)) try every candidate. So Ghost Hunter
    // rabbit-hole investigations and Firefighter rabbit-hole rescues are offered less often when the household already works
    // one of those rabbit holes (a second career, a second Sim).
    // Fix: the same lists, shuffle and tests; a rabbit hole the household already works is passed over and the next valid one
    // is used. Runs only when EA's own pick returned no job, so EA's pick stands whenever it found one.
    //
    // No second hook: this rides combojob's ComboJobHook on the same method (ComboRabbitHole.cs, always installed): EA's body
    // first, then this pass, then combojob's piece pass (which, with this on, also passes over a piece the household works).
    //
    // Counters: [42500] would: switch off, EA gave no job although an untaken valid rabbit hole existed (and the pure probe, off),
    // [42501] fixed: jobs placed at a later rabbit hole (and the pure probe, on), [42502] errors, [42503] piece jobs placed
    // after a worked piece was passed over (combojob).
    // Check: RhJobNextChecks.cs.
    public static partial class Fixes
    {
        const int kRjnWould = 42500, kRjnFixed = 42501, kRjnErrors = 42502, kRjnPiece = 42503;

        static void ApplyRhJobNext()
        {
            if (!ShortcutOn("rhjobnext")) return;
            AppliedLog().Add("tuned: kRhJobNext on: rides combojob's Occupation.InitializeBaseJobCreationSpec hook (ComboJobHook), members "
                + (sRhJobValid != null && sRhJobDestType != null && sRhHouseholdJobOnLot != null ? "found" : "MISSING"));
        }

        // Pure (live pass, probe and check): the entry EA's loop takes from a shuffled list. EA (next = false): the first valid
        // entry, or nothing when the household works it. Fixed (next = true): the first valid entry the household does not work.
        internal static T RjnScan<T>(List<T> list, Predicate<T> valid, Predicate<T> taken, bool next) where T : class
        {
            foreach (T x in list)
            {
                if (!valid(x)) continue;
                if (!taken(x)) return x;
                if (!next) return null;
            }
            return null;
        }

        // EA's rule in RemoveRabbitHolesThatCantHaveJobs.
        static bool RjnCanHaveJobs(RabbitHole rh)
        {
            RabbitHole proxy = rh == null ? null : rh.RabbitHoleProxy;
            Lot lot = proxy == null ? null : proxy.LotCurrent;
            return lot != null && !lot.IsWorldLot && rh.Guid != RabbitHoleType.Subway;
        }

        // EA's RabbitHole / RabbitHoleLot selection with the household's worked rabbit holes passed over. shuffle = false only
        // for the off path's count, which must not draw from the game's random stream. Null = no job.
        static JobCreationSpec RjnSelect(Occupation occ, JobId jobId, JobStaticData data, bool validate, bool shuffle)
        {
            if (occ == null || data == null || !validate) return null;  // without validation EA takes the first valid one: nothing to fix
            if ((data.DaysAvailable & SimClock.CurrentDayOfWeek) != SimClock.CurrentDayOfWeek) return null;
            JobDestinaitonType dest = (JobDestinaitonType)sRhJobDestType.Invoke(occ, new object[] { jobId, data });
            List<RabbitHole> list = new List<RabbitHole>();
            bool byProxy = dest == JobDestinaitonType.RabbitHoleLot;
            if (dest == JobDestinaitonType.RabbitHole)
            {
                if (data.RabbitHoleType == RabbitHoleType.None) return null;
                list.AddRange(RabbitHole.GetRabbitHolesOfType(data.RabbitHoleType));
            }
            else if (byProxy)
            {
                RabbitHoleType[] types = data.RabbitHoleTypes;
                if (types == null) return null;
                foreach (RabbitHoleType t in types) list.AddRange(RabbitHole.GetRabbitHolesOfType(t));
            }
            else return null;
            list.RemoveAll(delegate (RabbitHole rh) { return !RjnCanHaveJobs(rh); });
            if (list.Count == 0) return null;
            if (shuffle) RandomUtil.RandomizeListOfObjects(list);
            Household hh = Household.ActiveHousehold;
            RabbitHole pick = RjnScan(list,
                delegate (RabbitHole rh) { return RhJobValid(occ, jobId, RjnLot(rh, byProxy)); },
                delegate (RabbitHole rh) { return (bool)sRhHouseholdJobOnLot.Invoke(occ, new object[] { hh, RjnLot(rh, byProxy) }); },
                true);
            if (pick == null) return null;
            JobCreationSpec spec = new JobCreationSpec(occ, jobId);
            spec.mLot = RjnLot(pick, byProxy);
            spec.mRabbitHole = pick;
            if (data.JobStartTime != -1f) spec.mStartTime = SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, SimClock.HoursUntil(data.JobStartTime));
            return spec;
        }

        // EA reads item.LotCurrent in the RabbitHole branch and item.RabbitHoleProxy.LotCurrent in the RabbitHoleLot branch.
        static Lot RjnLot(RabbitHole rh, bool byProxy) { return byProxy ? rh.RabbitHoleProxy.LotCurrent : rh.LotCurrent; }

        // After EA's body returned no job (ComboJobHook): the job at the next rabbit hole the household does not work (on), or
        // the count of a case EA gave up on (off). Null = EA's answer stands.
        static JobCreationSpec RjnAfterEa(Occupation occ, JobId jobId, JobStaticData data, bool validate)
        {
            int[] c = PatchCounters();
            try
            {
                if (sRhJobValid == null || sRhJobDestType == null || sRhHouseholdJobOnLot == null) return null;
                bool on = ShortcutOn("rhjobnext");
                JobCreationSpec spec = RjnSelect(occ, jobId, data, validate, on);
                if (spec == null) return null;
                if (!on) { c[kRjnWould]++; return null; }
                c[kRjnFixed]++;
                return spec;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRjnErrors]++; return null; }
        }
    }
}
