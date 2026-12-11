using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // carpetfailmemo / carpetfailmemohh (docs/960 §4.4, both off). Found by hotcallcensus (s1401 arm a, Isla Paradiso storm):
    // Sim+PetPlayOnCarpet.GetCarpetLocation's FindGoodLocationNearby ran 32 times in 10 minutes and failed all 32 (~31 ms each).
    // [verified, decompiled] The autonomy test passes when the pet's room has any carpeted tile
    // (World.GetInformationAboutRoom ... percentageOfCarpetedFloorTiles > 0), but Run's search (SamePosition | SameRoom,
    // LocatorMustBeOnCarpet) can still find no free carpet spot; Run then returns false and the pet picks it again later.
    // Fix: when the room has no rug (so EA's body makes no random draw and goes straight to the search) and the same search
    // for the same lot, room and pet kind failed less than kCfmMinutes sim-minutes ago, answer false at once (EA's answer
    // then). A success forgets the key. Staleness: a carpet spot freed inside the window is found up to kCfmMinutes later.
    // Household and selected pets keep EA's search unless carpetfailmemohh is on (their autonomy timing could differ).
    // Counters [5736] answered from the memo / [5737] failures stored / [5738] household exempt / [5739] errors.
    public static partial class Fixes
    {
        const float kCfmMinutes = 10f;
        static readonly Dictionary<string, long> sCfmFailed = new Dictionary<string, long>();

        static void ApplyCarpetFailMemo()
        {
            Patch(typeof(Sim.PetPlayOnCarpet), "GetCarpetLocation", new Type[] { typeof(Sim), typeof(Vector3).MakeByRefType() }, typeof(CfmHook), "CarpetHook", "CarpetOrig");
        }

        public class CfmHook
        {
            public static bool CarpetHook(Sim actor, out Vector3 pos)
            {
                string key = null;
                int[] c = PatchCounters();
                try
                {
                    if (actor != null && ShortcutOn("carpetfailmemo"))
                    {
                        if (HouseholdExempt(actor) && !ShortcutOn("carpetfailmemohh")) c[5738]++;
                        else key = CfmKey(actor);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[5739]++; key = null; }
                if (key != null)
                {
                    long at, now = SimClock.CurrentTicks;
                    if (sCfmFailed.TryGetValue(key, out at) && now >= at && now - at < SimClock.ConvertToTicks(kCfmMinutes, TimeUnit.Minutes))
                    {
                        c[5736]++;
                        pos = actor.Position;
                        return false;
                    }
                }
                bool ok = CarpetOrig(actor, out pos);
                if (key != null)
                {
                    if (ok) sCfmFailed.Remove(key);
                    else
                    {
                        if (sCfmFailed.Count >= 256) sCfmFailed.Clear();  // bounded
                        sCfmFailed[key] = SimClock.CurrentTicks;
                        c[5737]++;
                    }
                }
                return ok;
            }
            public static bool CarpetOrig(Sim actor, out Vector3 pos) { pos = Vector3.Invalid; return false; } // receives Sim+PetPlayOnCarpet.GetCarpetLocation's original header
        }

        // null = not memo-able: no lot, the world lot, or a rug in the room (EA's body may draw a random number and take the rug)
        static string CfmKey(Sim actor)
        {
            Lot lot = actor.LotCurrent;
            if (lot == null || lot.IsWorldLot) return null;
            int room = actor.RoomId;
            List<IRug> rugs = lot.GetObjectsInRoom<IRug>(room);
            if (rugs != null && rugs.Count > 0) return null;
            return lot.LotId + ":" + room + ":" + actor.SimDescription.Species + ":" + actor.SimDescription.Age;
        }

        // no world-load clear needed: a key names the lot id, and a stored time ahead of the clock (another world) is ignored
    }
}
