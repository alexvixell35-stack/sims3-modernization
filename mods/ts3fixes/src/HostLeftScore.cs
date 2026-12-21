using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hostleftscore (tuning kHostLeftScore, default ON: EA logic that never ran made to run; docs/2542, docs/554 C1).
    //
    // [verified, decompiled HouseParty / NpcParty / HostedSituation] When every host leaves the party lot, the parties'
    // AllHostsHaveLeft.Init sends each Sim still in Guests home with Sim.MakeSimGoHome and then runs OnStartedPartyFinishes,
    // but never calls RemoveGuest for them. RemoveGuest is where EA scores a leaving guest (HouseParty: mNumberOfGuests,
    // mPartyMood, celebrity count) and where OnSimGoingHome applies the host liking change, the Legendary Host AwesomeParty
    // buff and OnGoingHomeBuffCleanup. Every other way a guest leaves goes through it (HostedSituation.MakeGuestGoHome =
    // MakeSimGoHome + RemoveGuest; the end-time path in both parties). So a party whose host walks off is scored on the early
    // leavers only (Neutral with none, usually Lame with the -50 early-departure penalty), and the guests still there get no
    // liking change and keep the paused party buffs.
    // Fix: before EA's Init, each Sim still in Guests is sent home the way EA's Init does it (MakeSimGoHome, not driven) and
    // then removed with EA's own RemoveGuest(guest, false) - EA's MakeGuestGoHome order. EA's Init then finds Guests empty and
    // runs its tail (OnStartedPartyFinishes, OnOver for HouseParty, Exit) unchanged. Applies to every party and Sim: it is
    // EA's own end path, nothing is moved, skipped or faked. Hooks go in only when the switch is on at load.
    //
    // Counters: [13420] guests scored (HouseParty), [13421] guests scored (NpcParty), [13422] errors (EA's Init still runs),
    // [14170] would: guests EA's Init left unscored with the switch off at run time (the same read-only guest copy as on).
    // Check: Fixes.HostLeftScoreCheck run|result (HostLeftScoreChecks.cs).
    public static partial class Fixes
    {
        const int kHlsHouse = 13420, kHlsNpc = 13421, kHlsErrors = 13422, kHlsWould = 14170;

        static void ApplyHostLeftScore()
        {
            if (!ShortcutOn("hostleftscore")) return;
            Patch(typeof(HouseParty.AllHostsHaveLeft), "Init", typeof(HlsHook), "HouseInitHook", "HouseInitOrig");
            Patch(typeof(NpcParty.AllHostsHaveLeft), "Init", typeof(HlsHook), "NpcInitHook", "NpcInitOrig");
        }

        // Pure (also used by the check): the guests to score, a copy so RemoveGuest can change Guests while we walk it.
        // Null or destroyed Sims are left to EA's loop, as before.
        internal static List<Sim> HlsToScore(List<Sim> guests)
        {
            List<Sim> r = new List<Sim>();
            if (guests == null) return r;
            foreach (Sim g in guests)
                if (g != null && !g.HasBeenDestroyed && !r.Contains(g)) r.Add(g);
            return r;
        }

        // EA's MakeGuestGoHome order, with the not-driven go-home EA's AllHostsHaveLeft uses. Returns the guests scored.
        static int HlsScoreGuests(HostedSituation p, int slot)
        {
            int[] c = PatchCounters();
            int n = 0;
            try
            {
                if (p == null) return 0;
                List<Sim> toScore = HlsToScore(p.Guests);  // read-only copy, same on both arms
                if (!ShortcutOn("hostleftscore")) { c[kHlsWould] += toScore.Count; return 0; }  // EA's Init runs as before
                foreach (Sim g in toScore)
                {
                    if (!p.Guests.Contains(g)) continue;  // left on its own while an earlier guest was sent home
                    Sim.MakeSimGoHome(g, false);
                    if (!p.Guests.Contains(g)) continue;
                    p.RemoveGuest(g, false);
                    n++;
                    c[slot]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHlsErrors]++; }
            return n;
        }

        public class HlsHook
        {
            public void HouseInitHook(HouseParty parent)
            {
                HlsScoreGuests(parent, kHlsHouse);
                HouseInitOrig(parent);
            }
            public void HouseInitOrig(HouseParty parent) { } // the original

            public void NpcInitHook(NpcParty parent)
            {
                HlsScoreGuests(parent, kHlsNpc);
                NpcInitOrig(parent);
            }
            public void NpcInitOrig(NpcParty parent) { } // the original
        }
    }
}
