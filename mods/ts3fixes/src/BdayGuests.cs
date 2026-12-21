using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // bdayguests (tuning kBdayGuests, ON by default as it restores EA's intended behavior; docs/2549). EA logic that never runs, made to run; every Sim.
    //
    // [verified, decompiled BirthdayParty / HouseParty / HostedSituation] The BirthdayParty constructor calls
    // FindBirthdaySims, which loops Host.Household.Sims and then Guests, adding each Sim that IsDueToAgeUp to mBirthdaySims,
    // and SetBirthdayTopic gives each of them the "Birthday" active topic. At construction Guests (List<Sim>) is always
    // empty: the HostedSituation constructor stores only GuestDescriptions, and Guests is first filled in
    // HouseParty.Prepare.TimeToInviteGuests (its only Add in HouseParty). So EA's guest half never runs, and a guest whose
    // birthday is due never becomes a birthday Sim: no Birthday topic (Announce Birthday / Birthday Congratulations
    // socials), and BirthdaySims.Contains is false for them (dreams and challenge checks).
    // Fix: after EA's TimeToInviteGuests, for a BirthdayParty, EA's own guest loop runs on the guests now in Guests: each one
    // not yet in mBirthdaySims whose SimDescription.IsDueToAgeUp() (EA's test, unchanged) is added and gets EA's
    // ActiveTopic.AddToSim(sim, "Birthday").
    //
    // Counters: [13478] guests made birthday Sims (fixed), [13479] errors, [14240] guests that would have been made birthday
    // Sims with the switch off (would; read-only count, EA's code alone ran). Check: Fixes.BdayGuestsCheck run|result
    // (BdayGuestsChecks.cs). Forced repro: bdayguests-force (agent step bdayguests_force).
    public static partial class Fixes
    {
        const int kBdgAdded = 13478, kBdgErrors = 13479, kBdgWould = 14240;
        static readonly FieldInfo sBdgList = typeof(BirthdayParty).GetField("mBirthdaySims", kAnyAll);

        static void ApplyBdayGuests()
        {
            if (!ShortcutOn("bdayguests")) return;
            if (sBdgList == null) { AppliedLog().Add("bdayguests: BirthdayParty.mBirthdaySims not found, not patched"); return; }
            Patch(typeof(HouseParty.Prepare), "TimeToInviteGuests", typeof(BdgHook), "InviteHook", "InviteOrig");
        }

        // Pure (also used by the check): add this guest? EA's FindBirthdaySims test, once per Sim.
        internal static bool BdgAdd(bool on, bool isGuest, bool already, bool due)
        {
            return on && isGuest && !already && due;
        }

        // EA's FindBirthdaySims guest loop and SetBirthdayTopic for the guests now in Guests. Returns how many were added
        // (apply) or would be added (!apply: read-only, nothing changes; an elder's IsDueToAgeUp rolls EA's die either way).
        internal static int BdgRun(BirthdayParty p, bool apply)
        {
            List<Sim> list = sBdgList.GetValue(p) as List<Sim>;
            if (list == null || p.Guests == null) return 0;
            int n = 0;
            foreach (Sim g in new List<Sim>(p.Guests))
            {
                if (g == null || g.HasBeenDestroyed || g.SimDescription == null) continue;
                if (!BdgAdd(true, true, list.Contains(g), g.SimDescription.IsDueToAgeUp())) continue;
                n++;
                if (!apply) continue;
                list.Add(g);
                ActiveTopic.AddToSim(g, "Birthday");
            }
            return n;
        }

        public class BdgHook
        {
            public void InviteHook()
            {
                InviteOrig();
                try
                {
                    BirthdayParty p = ((HouseParty.Prepare)(object)this).Parent as BirthdayParty;
                    if (p == null) return;
                    if (!ShortcutOn("bdayguests")) { PatchCounters()[kBdgWould] += BdgRun(p, false); return; }  // runtime off: EA's result kept
                    PatchCounters()[kBdgAdded] += BdgRun(p, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBdgErrors]++; }
            }
            public void InviteOrig() { } // the original
        }
    }
}
