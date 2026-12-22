using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // venueambclosed / venueambskip (tunings kVenueAmbClosed / kVenueAmbSkip, both ON by default; docs/3000).
    //
    // [verified, decompiled Sims3.Gameplay.Controllers.VenueAmbienceManager] Every lot gets a manager (Lot startup); every
    // room or lot change of every Sim calls RemoveSimFromRoom(previous room) and AddSimToRoom(sim) (Sim.RoomChanged).
    // A RoomAmbience counts the Sims of one room and plays the venue's crowd loop at the tuned thresholds (shipped ITUN:
    // low 3, mid 6, high 8; bar_amb_dive_*, bar_amb_lounge_*, bar_amb_dance_*). AddSim counts and plays only while
    // mLot.IsOpenVenue(); RemoveSim has no such test.
    //
    // venueambclosed (bug): at closing time Bartending / VenueFlowUtility.Close call StopSounds(), which stops the loops but
    //   keeps the counts. As the patrons leave, RemoveSim meets the thresholds on the way down (count == high -> PlayMid,
    //   count == mid -> PlayLow) and starts a crowd loop again in the closed, emptying venue, until the count passes the
    //   low threshold. Fix: while the lot is not an open venue and no loop is playing, RemoveSim only lowers the count and
    //   starts nothing. A loop that is still playing (a bachelor party's extended hours, where EA never called StopSounds)
    //   goes through EA's own steps unchanged.
    // venueambskip (exact for the sound): AddSimToRoom on a lot that is not an open venue (every home, every closed venue)
    //   does nothing audible in EA's code: AddSim neither counts nor plays there. But when the room has no entry yet EA
    //   first runs GetRoomAmbience: a lot object query for IBarAdvanced (and, with a bar on that level, a portal query, a
    //   room lookup per portal opening and maybe a lot Sim query) to make a count-0 entry. The skip returns before that.
    //   Same counts and same loops as EA from then on (a count-0 entry and no entry behave alike: AddSim makes both 1,
    //   RemoveSim drops both); every opening rebuilds the rooms through StartSounds.
    //
    // Counters: venueambclosed [31600] would (closed venue, no loop playing, EA starts one; runtime switch off), [31601] fixed
    // (start skipped, count lowered), [31602] errors, 31603 spare; venueambskip [31604] would (EA's path on a lot that is
    // not an open venue; runtime switch off), [31605] fixed (skipped), [31606] errors, 31607 spare.
    // Check: VenueAmbienceChecks.cs.
    public static partial class Fixes
    {
        const int kVacWould = 31600, kVacFixed = 31601, kVacErrors = 31602;
        const int kVasWould = 31604, kVasFixed = 31605, kVasErrors = 31606;
        const BindingFlags kVaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static readonly Type sVaRoom = typeof(VenueAmbienceManager).GetNestedType("RoomAmbience", BindingFlags.NonPublic | BindingFlags.Public);
        internal static readonly FieldInfo sVaMgrLot = typeof(VenueAmbienceManager).GetField("mLot", kVaAll);
        internal static readonly FieldInfo sVaRooms = typeof(VenueAmbienceManager).GetField("mRoomAmbiences", kVaAll);
        internal static readonly FieldInfo sVaLow = typeof(VenueAmbienceManager).GetField("kLowAmbienceThreshold", kVaAll);
        internal static readonly FieldInfo sVaMid = typeof(VenueAmbienceManager).GetField("kMidAmbienceThreshold", kVaAll);
        internal static readonly FieldInfo sVaHigh = typeof(VenueAmbienceManager).GetField("kHighAmbienceThreshold", kVaAll);
        internal static readonly FieldInfo sVaPop = sVaRoom != null ? sVaRoom.GetField("mPopulationSize", kVaAll) : null;
        internal static readonly FieldInfo sVaHandle = sVaRoom != null ? sVaRoom.GetField("mSoundHandle", kVaAll) : null;
        internal static readonly FieldInfo sVaRoomLot = sVaRoom != null ? sVaRoom.GetField("mLot", kVaAll) : null;

        static string VaMissing()
        {
            if (sVaRoom == null) return "VenueAmbienceManager+RoomAmbience";
            if (sVaPop == null || sVaHandle == null || sVaRoomLot == null) return "RoomAmbience fields";
            if (sVaMgrLot == null || sVaRooms == null) return "VenueAmbienceManager fields";
            if (sVaLow == null || sVaMid == null || sVaHigh == null) return "VenueAmbienceManager thresholds";
            return null;
        }

        static void ApplyVenueAmbience()
        {
            string miss = VaMissing();
            if (miss != null) { if (ShortcutOn("venueambclosed") || ShortcutOn("venueambskip")) AppliedLog().Add("venueambience: missing " + miss + ", not patched"); return; }
            if (ShortcutOn("venueambclosed")) Patch(sVaRoom, "RemoveSim", Type.EmptyTypes, typeof(VaRemoveHook), "RemoveSimHook", "RemoveSimOrig");
            if (ShortcutOn("venueambskip")) Patch(typeof(VenueAmbienceManager), "AddSimToRoom", new Type[] { typeof(Sim) }, typeof(VaAddHook), "AddSimToRoomHook", "AddSimToRoomOrig");
        }

        // Pure (also used by the check): does EA's RemoveSim start a loop from silence here? EA tests low first, then mid,
        // then high: count == low only stops; count == mid starts the low loop, count == high the mid loop.
        internal static bool VaClosedStart(int count, bool playing, bool closed, int low, int mid, int high)
        {
            return closed && !playing && count != low && (count == mid || count == high);
        }

        // Pure (also used by the check): is AddSimToRoom skipped? Only on a lot that is not an open venue (AddSim neither
        // counts nor plays there), with a Sim and a lot (EA's own null faults are left to EA).
        internal static bool VaSkipAdd(bool haveSim, bool haveLot, bool openVenue, bool on)
        {
            return on && haveSim && haveLot && !openVenue;
        }

        public class VaRemoveHook
        {
            public void RemoveSimHook()
            {
                object me = this;
                bool done = false;
                int[] c = PatchCounters();
                try
                {
                    int n = (int)sVaPop.GetValue(me);
                    bool playing = (uint)sVaHandle.GetValue(me) != 0u;
                    Lot lot = sVaRoomLot.GetValue(me) as Lot;
                    if (VaClosedStart(n, playing, lot != null && !lot.IsOpenVenue(), (int)sVaLow.GetValue(null), (int)sVaMid.GetValue(null), (int)sVaHigh.GetValue(null)))
                    {
                        if (ShortcutOn("venueambclosed")) { sVaPop.SetValue(me, n - 1); c[kVacFixed]++; done = true; }
                        else c[kVacWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVacErrors]++; }
                if (!done) RemoveSimOrig();
            }
            public void RemoveSimOrig() { } // receives VenueAmbienceManager+RoomAmbience.RemoveSim's original body
        }

        public class VaAddHook
        {
            public void AddSimToRoomHook(Sim sim)
            {
                object me = this;
                bool skip = false;
                int[] c = PatchCounters();
                try
                {
                    Lot lot = sVaMgrLot.GetValue(me) as Lot;
                    if (sim != null && lot != null && !lot.IsOpenVenue())
                    {
                        skip = VaSkipAdd(true, true, false, ShortcutOn("venueambskip"));
                        c[skip ? kVasFixed : kVasWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVasErrors]++; skip = false; }
                if (!skip) AddSimToRoomOrig(sim);
            }
            public void AddSimToRoomOrig(Sim sim) { } // receives VenueAmbienceManager.AddSimToRoom's original body
        }
    }
}
