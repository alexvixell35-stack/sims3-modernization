using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // musicboxreset (tuning kMusicBoxReset, off by default; docs/2411). EA bug fix.
    //
    // [verified, decompiled MusicBox / GameObject.DoReset / InteractionInstance.StandardEntry] MusicBox keeps a static per-lot
    // count, sLotAutonomousDisableCounts: AddToUseList adds 1, RemoveFromUseList takes 1 away, and TestPlayAutonomous (the
    // autonomous test of Open / Wind / Play) passes only while the lot's count is 0. GameObject.DoReset clears mActorsUsingMe
    // directly, without RemoveFromUseList. A music box reset while a Sim uses it (the Sim or the box is reset, or the box is
    // moved) leaves +1 on the lot for every user, and no Sim uses any music box on that lot autonomously again until the
    // world is reloaded (the count is static, not saved). MusicBox.DoReset only stops the playback, whose own +1 EA removes.
    // Fix: around EA's MusicBox.DoReset, the users still in the use list (each one counted once by AddToUseList) are taken off
    // the lot's count after EA's reset, never below 0, and the lot id is forgotten when EA's rule would (not in use, not
    // playing). Nothing else changes. The count is not saved and not household data, so there is no hh variant.
    //
    // Counters: [12906] use-list entries taken off the count, [12907] reset with users seen with the switch off, [12908] errors.
    // Check: MusicBoxResetChecks.cs.
    public static partial class Fixes
    {
        const int kMbrFixed = 12906, kMbrSeenOff = 12907, kMbrErrors = 12908;
        static readonly Type sMbrType = typeof(MusicBox);
        static readonly FieldInfo sMbrCounts = sMbrType.GetField("sLotAutonomousDisableCounts", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sMbrLot = sMbrType.GetField("mRegisteredLotId", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly Type sMbrResetInfo = typeof(GameObject).GetNestedType("ResetInformation", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyMusicBoxReset()
        {
            if (sMbrCounts == null || sMbrLot == null || sMbrResetInfo == null
                || sMbrType.GetMethod("DoReset", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new Type[] { sMbrResetInfo }, null) == null)
            { AppliedLog().Add("musicboxreset: MusicBox count / lot id / DoReset not found, not patched"); return; }
            Patch(typeof(MusicBox), "DoReset", new Type[] { sMbrResetInfo }, typeof(MbrHook), "ResetHook", "ResetOrig");
        }

        // Pure (also used by the check): the lot count after taking `users` off it, never below 0.
        internal static int MbrAfter(int count, int users)
        {
            if (users <= 0) return count;
            return count > users ? count - users : 0;
        }

        static void MbrAfterReset(MusicBox box, ulong lot, int users)
        {
            int[] c = PatchCounters();
            try
            {
                if (users <= 0 || lot == 0) return;
                if (!ShortcutOn("musicboxreset")) { c[kMbrSeenOff]++; return; }
                Dictionary<ulong, int> counts = sMbrCounts.GetValue(null) as Dictionary<ulong, int>;
                int n;
                if (counts == null || !counts.TryGetValue(lot, out n)) return;
                counts[lot] = MbrAfter(n, users);
                if (box.ActorsUsingMe.Count == 0 && !box.IsPlaying) sMbrLot.SetValue(box, 0UL);  // EA's DecreaseAutonomousDisableCount rule
                c[kMbrFixed] += users;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kMbrErrors]++; }
        }

        public class MbrHook
        {
            public void ResetHook(object resetInformation)
            {
                MusicBox box = (MusicBox)(object)this;
                int users = 0;
                ulong lot = 0;
                try
                {
                    List<Sim> l = box.ActorsUsingMe;
                    users = l == null ? 0 : l.Count;
                    lot = (ulong)sMbrLot.GetValue(box);
                }
                catch (Exception) { users = 0; }
                ResetOrig(resetInformation);
                MbrAfterReset(box, lot, users);
            }
            public void ResetOrig(object resetInformation) { } // MusicBox.DoReset(ResetInformation)
        }
    }
}
