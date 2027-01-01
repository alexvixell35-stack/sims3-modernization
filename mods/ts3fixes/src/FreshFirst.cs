using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // freshfirst / emptyrest (docs/12617), ON by default. No tuning change.
    // [verified, decompiled] AutonomyManager searches one Sim a pass for the whole town. Sim.DoInteraction puts an idle Sim in that queue at once
    // when Sim.CanRunAutonomyImmediately says so, and that stays true after a search that found nothing (the last action was still a successful
    // own one). EA's wait of AutonomyDelayNormal (5 sim-min) is skipped then. [verified, game run] 66-99 % of all searches were such repeats.
    // freshfirst: in the list EA (or autqueuehh) picked, a townsperson who has done something since its last search goes before those whose
    // last search found nothing; one repeat after kFreshRun of them. Order only: as many searches as before.
    // emptyrest: an unseen townsperson whose last search found nothing asks again after EA's own delay, not at once. Seen Sims, the played
    // household, service, role and pregnant Sims and Sims in a situation are left alone (UnseenParkHook.ParkExempt).
    // "Found nothing": the last search is newer than the moment the Sim's queue ran empty. Nothing is stored in a save.
    // Counters: [120980] would, [120981] done, [120982] errors, [120983] picks with something new, [120984] their wait in ticks, [120985] repeat picks,
    // [120986] their wait in ticks; emptyrest [120987] would, [120988] held (asks, not Sims), [120989] errors. Checks: FreshFirstChecks.cs.
    public static partial class Fixes
    {
        const int kFsqWould = 120980, kErqWould = 120987;
        static readonly Dictionary<ulong, bool> sFsqRepeat = new Dictionary<ulong, bool>();  // queued Sims whose last search found nothing (ids only)
        static readonly AutQueueKind<Autonomy> sFsqKind = FsqKind;
        static int sFsqRun;

        static bool FsqFoundNothing(Autonomy a)
        {
            float last = sAutonomyLastTime != null ? (float)sAutonomyLastTime.GetValue(a) : 0f;
            return AutQueueCore.FoundNothing(SimClock.ElapsedTime(TimeUnit.Minutes) - last, a.TimeSinceInteractionQueueBecameEmpty, last != 0f);
        }

        static void FsqStamp(ulong id, Autonomy a) { if (FsqFoundNothing(a)) sFsqRepeat[id] = true; else sFsqRepeat.Remove(id); }

        static int FsqKind(Autonomy a)
        {
            if (AqKind(a) == AutQueueCore.kKindHousehold) return AutQueueCore.kKindHousehold;
            return sFsqRepeat.ContainsKey(AqId(a)) ? AutQueueCore.kRepeat : AutQueueCore.kFresh;
        }

        static void FsqOrder(LinkedList<Autonomy> list, int[] c)
        {
            if (sFsqRepeat.Count == 0 || list.Count < 2 || AqKind(list.First.Value) == AutQueueCore.kKindHousehold) return;
            bool on = ShortcutOn("freshfirst"), moved;
            AutQueueCore.FreshFirst(list, sFsqKind, on, AutQueueCore.kFreshRun, ref sFsqRun, out moved);
            if (!moved) return;
            c[kFsqWould]++;
            if (on) c[kFsqWould + 1]++;
        }

        static void FsqPicked(ulong id, long wait, int[] c)
        {
            int at = sFsqRepeat.Remove(id) ? kFsqWould + 5 : kFsqWould + 3;
            c[at]++;
            c[at + 1] = AutQueueCore.SatAdd(c[at + 1], wait);
        }

        static void FsqPurge()
        {
            List<ulong> gone = null;
            foreach (ulong id in sFsqRepeat.Keys) if (!sAqStamp.ContainsKey(id)) { if (gone == null) gone = new List<ulong>(); gone.Add(id); }
            if (gone != null) foreach (ulong id in gone) sFsqRepeat.Remove(id);
        }

        // Out of view? A held Sim asks every 2 ticks: "not seen" is kept for 12 ticks (a third of a sim-minute). A Sim who comes into view is
        // queued at most that much later. "Seen" is never kept. Ids and ticks only.
        const int kErqKeepTicks = 12;
        static readonly Dictionary<ulong, long> sErqUnseen = new Dictionary<ulong, long>();
        static int sErqAsks, sErqKept;  // read by the checks

        static void ErqWorldLoad() { sErqUnseen.Clear(); sErqAsks = 0; sErqKept = 0; }

        static bool ErqOutOfView(Sim s)
        {
            sErqAsks++;
            ulong id = s.ObjectId.Value;
            long now = SimClock.CurrentTicks, at;
            if (sErqUnseen.TryGetValue(id, out at) && now >= at && now - at < kErqKeepTicks) { sErqKept++; return true; }
            if (SafeUfWhyCut(s) != 0) return false;
            if (sErqUnseen.Count > 2000) sErqUnseen.Clear();  // Sims who left town
            sErqUnseen[id] = now;
            return true;
        }

        // true: this idle Sim is not queued now; its own loop asks again
        static bool ErqHold(Autonomy a)
        {
            int[] c = PatchCounters();
            try
            {
                if (a.IsRunningLocalAutonomy || sAutonomyLastTime == null) return false;
                float last = (float)sAutonomyLastTime.GetValue(a), since = SimClock.ElapsedTime(TimeUnit.Minutes) - last;
                if (since >= Autonomy.AutonomyDelayNormal || !AutQueueCore.FoundNothing(since, a.TimeSinceInteractionQueueBecameEmpty, last != 0f)) return false;
                Sim s = a.Actor;
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || IsPlayerSim(s) || UnseenParkHook.ParkExempt(a, s) || !ErqOutOfView(s)) return false;
                if (!ShortcutOn("emptyrest")) { c[kErqWould]++; return false; }
                c[kErqWould + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kErqWould + 2]++; return false; }
        }

        static void ApplyFreshFirst()
        {
            AppliedLog().Add("freshfirst / emptyrest: townspeople who found nothing to do wait behind those who are done with something (docs/12617)");
        }
    }
}
