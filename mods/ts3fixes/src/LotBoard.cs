using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // lotboard (docs/12577, on): one list for the whole town of the lots that want no visitor now, worked out again once per Sim minute. A Sim that looks
    // for somewhere to go passes such a lot by without EA's visit tests and score: the score would be 0 for every Sim, and BestScores drops a 0.
    //   a venue: as many Sims there or on the way as Lot.HowMuchItWantsSimToCome wants at this hour, or less than one missing and today's draw says no.
    //   a home: visited too lately (3 h, the player's 24 h), or as many visitors as wanted.
    // A lot with a gig today, and a venue with an opportunity of the player that is not full, go EA's way. Only the town search (not local autonomy).
    // Every 64th lot passed by is scored EA's way; a score above 0 with a fresh list that still says full ends the shortcut for the session.
    // Counters [120639-120648]: would (off) / fixed (on) / errors / compared / differed / list was old / lots looked at / list entries made / venues / homes.
    public static partial class Fixes
    {
        const int kLbSlot = 120639;
        static readonly int kSwLb = SwSlot("lotboard");
        sealed class LbEntry { public Lot Lot; public long From, Until; public bool Full; }
        static readonly Dictionary<ulong, LbEntry> sLbBoard = new Dictionary<ulong, LbEntry>(new VmIdComparer());
        static readonly FieldInfo sLbHomeNpc = typeof(Lot).GetField("kMinTimeSinceLastVisitForNPCLot", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sLbHomePlayer = typeof(Lot).GetField("kMinTimeSinceLastVisitForActiveLot", BindingFlags.Static | BindingFlags.NonPublic);
        static bool sLbOff;
        static int sLbSkips;

        static void ApplyLotBoard()
        {
            World.OnWorldLoadStartedEventHandler += delegate { sLbBoard.Clear(); };
            World.OnWorldQuitEventHandler += delegate { sLbBoard.Clear(); };
        }

        // would EA score 0 for every Sim? (EA's own steps, without the Sim)
        static bool LbFull(Lot lot) { return LbFull(lot, SimClock.HoursPassedOfDay); }
        static bool LbFull(Lot lot, float hour)
        {
            if (lot.IsWorldLot || lot.GetScheduledGigForToday() != null) return false;
            if (lot.IsResidentialLot)
            {
                bool player = lot.Household != null && lot.Household.IsActive;
                if (SimClock.ElapsedTime(TimeUnit.Hours, lot.TimeOfLastVisit) < (float)(player ? sLbHomePlayer : sLbHomeNpc).GetValue(null)) return true;
                MetaAutonomyTuning h = MetaAutonomyManager.GetTuning(lot.IsPlayerHomeLot ? MetaAutonomyVenueType.VisitPlayer : lot.IsNeighborOfPlayer() ? MetaAutonomyVenueType.VisitNeighbor : MetaAutonomyVenueType.VisitOther);
                return h != null && lot.GetNumUniqueReferences() >= h.DesiredNumSims(lot, hour, false);
            }
            MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(lot.GetMetaAutonomyVenueType());
            VmLot f = t == null ? null : VmFns(lot);
            if (f == null) return false;
            float going = f.NumSims(), want = AutonomyT.GetDesiredNumSimsForMetaObject(lot, t, hour, true);
            if (going >= want) return true;
            return want - going < 1f && !lot.HasActiveLocationOpportunity && want - going <= (float)sVmRandom.GetValue(lot);
        }

        static LbEntry LbOf(Lot lot)
        {
            LbEntry e;
            long now = SimClock.CurrentTicks;
            if (sLbBoard.TryGetValue(lot.LotId, out e) && ReferenceEquals(e.Lot, lot) && now >= e.From && now < e.Until) return e;
            if (e == null) sLbBoard[lot.LotId] = e = new LbEntry();
            e.Lot = lot;
            e.From = now;
            e.Until = now + SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
            e.Full = LbFull(lot);
            PatchCounters()[kLbSlot + 7]++;
            return e;
        }

        static bool LbSkip(AutonomyT a, IMetaObject m)
        {
            Lot lot = m as Lot;
            return lot != null && LiveOf(a) == null && LbPass(a, lot);  // a search of go-live (docs/222) has its own answers for most lots
        }

        // also asked by go-live for the lots it hands back to the game (AutLive.DirectB14)
        static bool LbPass(AutonomyT a, Lot lot)
        {
            if (lot == null || sLbOff || a.IsRunningLocalAutonomy || OnWorker() || !OnSimThread()) return false;
            int[] c = PatchCounters();
            try
            {
                c[kLbSlot + 6]++;
                if (!LbOf(lot).Full) return false;
                if (!SwOn(kSwLb)) { c[kLbSlot]++; return false; }
                if ((++sLbSkips & 63) == 0)
                {
                    c[kLbSlot + 3]++;
                    if (a.Actor != null && lot.HowMuchItWantsSimToCome(a.Actor, SimClock.HoursPassedOfDay) > 0f)
                    {
                        sLbBoard.Remove(lot.LotId);
                        if (LbFull(lot)) { c[kLbSlot + 4]++; sLbOff = true; } else c[kLbSlot + 5]++;
                        return false;
                    }
                }
                c[kLbSlot + 1]++;
                c[kLbSlot + (lot.IsResidentialLot ? 9 : 8)]++;
                return true;
            }
            catch (Exception) { c[kLbSlot + 2]++; sLbOff = true; return false; }
        }
    }
}
