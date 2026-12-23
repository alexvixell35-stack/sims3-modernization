using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spprotectflags (tuning kSpProtectFlags, ON by default, EA bug; docs/4000).
    //
    // [verified, decompiled MiniSimDescription] ProtectionFlag is a plain enum (None 0, PartialFromPlayer 1,
    // FullFromOpportunities 2, FullFromOccupationJob 3), but the ProtectionFlags getter ORs the stored list of them and
    // every reader masks the result as if each value were its own bit. FullFromOccupationJob (3) therefore carries
    // PartialFromPlayer's bit: a Sim protected only by a role or a job (Role.ProtectSimFromStoryProgression,
    // Job.AddToProtectedSimDescriptionList) passes every "(flags & PartialFromPlayer) == PartialFromPlayer" test, the
    // tests EA uses for "the player knows this Sim": GrimReaperSituation keeps such a Sim's grave in a mausoleum instead of
    // removing it, KillSim / KillRoommate do the same for off-screen deaths, and the Kill* / RemovePet / RemoveRoommate /
    // MoveOutHousehold / EmigrateHousehold score multipliers for player-protected Sims apply to it.
    // Fix: when EA's OR comes out as 3 and the list does not hold PartialFromPlayer, the getter returns
    // FullFromOpportunities (2) instead: still "full" for StoryAction.IsFullProtected ((flags & 3) != 0, the rule EA uses
    // today), no longer "partial from player". Values 0, 1 and 2 mean one thing each and are returned as EA computes them;
    // a list that holds PartialFromPlayer keeps EA's 3. SaveCleanup's "!= None" test is unchanged.
    // Scope: all Sims (a read of a protection flag; the player's own Sims always hold PartialFromPlayer and keep 3).
    //
    // Counters: [37600] would (a role/job-only 3 read with the runtime switch off: EA's value kept), [37601] fixed (2
    // returned), [37602] errors. Check: SpProtectFlagsChecks.cs.
    public static partial class Fixes
    {
        const int kSpfqWould = 37600, kSpfqFixed = 37601, kSpfErrors = 37602;
        static readonly FieldInfo sSpfList = typeof(MiniSimDescription).GetField("mProtectionFlags", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplySpProtectFlags()
        {
            if (!ShortcutOn("spprotectflags")) return;
            if (sSpfList == null) { AppliedLog().Add("spprotectflags: not found: MiniSimDescription.mProtectionFlags"); return; }
            Patch(typeof(MiniSimDescription), "get_ProtectionFlags", null, typeof(SpfHook), "FlagsHook", "FlagsOrig");
        }

        // Pure: EA's getter (the OR of the stored values).
        internal static int SpfEa(bool partial, bool opportunity, bool job)
        {
            return (partial ? 1 : 0) | (opportunity ? 2 : 0) | (job ? 3 : 0);
        }

        // Pure: the getter with the fix: PartialFromPlayer's bit only for PartialFromPlayer, bit 2 for either full kind.
        internal static int SpfFixed(bool partial, bool opportunity, bool job)
        {
            return (partial ? 1 : 0) | (opportunity || job ? 2 : 0);
        }

        // Pure: the two tests EA's readers make on the value.
        internal static bool SpfFull(int v) { return (v & 3) != 0; }
        internal static bool SpfPartial(int v) { return (v & 1) == 1; }

        public class SpfHook
        {
            public MiniSimDescription.ProtectionFlag FlagsHook()
            {
                MiniSimDescription.ProtectionFlag r = FlagsOrig();
                if (r != MiniSimDescription.ProtectionFlag.FullFromOccupationJob) return r; // 0, 1 and 2 mean one thing each
                int[] c = PatchCounters();
                try
                {
                    List<MiniSimDescription.ProtectionFlag> l = sSpfList.GetValue(this) as List<MiniSimDescription.ProtectionFlag>;
                    if (l == null || l.Contains(MiniSimDescription.ProtectionFlag.PartialFromPlayer)) return r;
                    if (!ShortcutOn("spprotectflags")) { c[kSpfqWould]++; return r; } // switch flipped off after load: EA's value kept
                    c[kSpfqFixed]++;
                    return (MiniSimDescription.ProtectionFlag)SpfFixed(false, true, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSpfErrors]++; }
                return r;
            }
            public MiniSimDescription.ProtectionFlag FlagsOrig() { return MiniSimDescription.ProtectionFlag.None; } // the original
        }
    }
}
