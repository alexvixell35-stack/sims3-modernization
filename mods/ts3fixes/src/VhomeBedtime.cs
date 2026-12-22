using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // vhomebedtime (tuning kVhomeBedtime, ON by default, logic improvement; docs/4302).
    //
    // [verified, decompiled Sim.GoToVirtualHomeMeta.Definition.CalculateScore] The meta "go home" of Sims with a virtual
    // home (homeless townies and other Sims with no home lot) adds EA's late-night push (MetaAutonomyVenueType
    // GoHomeWhenItsLate intensity) only when `actor.IsTimeForBed && actor.SimDescription.IsPlayableGhost`. Its sibling,
    // GoHome.Definition.CalculateScore (every Sim with a home lot), adds the same push on IsTimeForBed for everyone (except a
    // Sim checked in at a resort, in local autonomy). So virtual-home townies never get the bedtime push and stay on
    // community lots through the night, kept there only by the GoHomeToFillQuota curve. The ghost-only test reads like a
    // slip (a playable ghost is the one Sim that has no reason to go home at bedtime); either way it is the odd one out.
    // Fix: after EA's score, the same push GoHome gives (same tuning row, same downtown choice, same resort exception) is added
    // for virtual-home Sims that are not playable ghosts (ghosts keep EA's score, which already has it). EA's tuning values are
    // read at use and not changed. Autonomy scoring only: a player order is never scored.
    //
    // A Sim who is out for the night gets no push (VhbStaysOut): a bar pulls with 40-60, the push is 3000, and it starts 8 hours
    // before the wake-up time (06:00), so from 22:00 on it would empty every bar, lounge, club and party of these townies.
    //
    // Counters: [39420] bedtime push added, [39421] would (switch off), [39422] errors (EA's score kept). Check: VhomeBedtimeChecks.cs.
    public static partial class Fixes
    {
        const int kVhbFixed = 39420, kVhbWould = 39421, kVhbErrors = 39422;

        static void ApplyVhomeBedtime()
        {
            if (!ShortcutOn("vhomebedtime")) return;
            Patch(typeof(Sim.GoToVirtualHomeMeta.Definition), "CalculateScore", null, typeof(VhbHook), "ScoreHook", "ScoreOrig");
        }

        // Pure (also used by the check): does this Sim get the push here? EA's score already has it for playable ghosts.
        internal static bool VhbApplies(bool timeForBed, bool playableGhost, bool localAutonomy, bool checkedInResort, bool staysOut)
        {
            return timeForBed && !playableGhost && (!localAutonomy || !checkedInResort) && !staysOut;
        }

        // A venue that EA keeps open past midnight: every bar, lounge and dance club, the performance venues.
        internal static bool VhbNightVenue(bool open, bool hasHours, float opens, float closes) { return open && hasHours && closes < opens; }

        // Out for the night: in a night venue that is open, at a party, or in a group that is not at this Sim's home.
        static bool VhbStaysOut(Sim a)
        {
            Lot l = a.LotCurrent;
            if (l == null || l == a.VirtualLotHome) return false;
            float opens = 0f, closes = 0f;
            if (l.IsCommunityLot && VhbNightVenue(l.IsOpenVenue(), l.GetHoursOfOperation(ref opens, ref closes), opens, closes)) return true;
            Party p = a.GetSituationOfType<Party>();
            return p != null && p.Lot == l || a.GetSituationOfType<GroupingSituation>() != null;
        }

        // The switch of a fix on another branch: false while that fix is not in the build.
        static bool VhbOther(string sw) { return ShortcutOn(sw); }

        // Pure (also used by the check): a vampire whose bed time is still that of a human, the night.
        internal static bool VhbNightSim(bool grownVampire, bool ownBedTime) { return grownVampire && !ownBedTime; }

        // The push GoHome uses: GoHomeWhenItsLate intensity, downtown value in a downtown world. 0 when the row is missing.
        internal static float VhbPush()
        {
            MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(MetaAutonomyVenueType.GoHomeWhenItsLate);
            if (t == null) return 0f;
            return GameUtils.IsDowntownWorld() ? t.Intensity_Downtown : t.Intensity;
        }

        public class VhbHook
        {
            public float ScoreHook(InteractionObjectPair interactionObjectPair, Autonomy autonomy)
            {
                float r = ScoreOrig(interactionObjectPair, autonomy);
                int[] c = PatchCounters();
                try
                {
                    Sim a = autonomy == null ? null : autonomy.Actor;
                    if (a == null || a.SimDescription == null) return r;
                    bool local = autonomy.IsRunningLocalAutonomy;
                    if (!VhbApplies(a.IsTimeForBed, a.SimDescription.IsPlayableGhost, local, local && a.LotCurrent != null && a.LotCurrent.IsCheckedInResort(a), a.IsTimeForBed && VhbStaysOut(a))) return r;
                    // By day EA lets no vampire go to a venue, so with this push a homeless one would have only the hours from sunset to 22:00.
                    // vampbedtime (docs/10801) gives him a bed time of his own; without it in the build this switch is not known.
                    if (VhbNightSim(a.SimDescription.IsVampire && a.SimDescription.YoungAdultOrAbove, VhbOther("vampbedtime"))) return r;
                    float push = VhbPush();
                    if (push == 0f) return r;
                    if (!ShortcutOn("vhomebedtime")) { c[kVhbWould]++; return r; }  // switch flipped off after load: EA's score kept
                    c[kVhbFixed]++;
                    return r + push;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVhbErrors]++; }
                return r;
            }
            public float ScoreOrig(InteractionObjectPair interactionObjectPair, Autonomy autonomy) { return 0f; } // the original
        }
    }
}
