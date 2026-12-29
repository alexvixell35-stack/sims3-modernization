using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // roommategone (docs/12600, on): dismissing all roommates no longer hangs the game when one of them does not exist any more. [verified, decompiled]
    // RoommateManager.KickExistingRoommates runs "while the list is not empty": it looks up the first id and takes it off only when that Sim is found. An id stays behind when
    // a roommate is removed while they have no body in the world (Household.Remove tells the manager only about Sims with one). Then the loop never ends.
    // Fix: ids that belong to nobody are taken off the list before EA's code runs. Hooked one step earlier, so roommateswitch (its own hook on the loop) is not touched.
    // Counters [120827] would (switch off) / [120828] ids dropped / [120829] errors.
    public static partial class Fixes
    {
        const int kRgSlot = 120827;
        static readonly FieldInfo sRgList = typeof(RoommateManager).GetField("mRoommates", BindingFlags.Instance | BindingFlags.NonPublic);
        static bool sRgHold;  // harness check only: do not run EA's endless loop in the arm with the switch off

        static void ApplyRoommateGone()
        {
            if (sRgList == null) { AppliedLog().Add("roommategone: RoommateManager.mRoommates not found, not patched"); return; }
            Patch(typeof(RoommateManager), "StopAcceptingRoommates", new Type[] { typeof(bool) }, typeof(RgHook), "StopHook", "StopOrig");
        }

        // ids on the list that belong to nobody; drop: take them off
        static int RgGone(RoommateManager m, bool drop)
        {
            List<ulong> ids = (List<ulong>)sRgList.GetValue(m);
            int n = 0;
            for (int i = ids.Count - 1; i >= 0; i--)
            {
                if (SimDescription.Find(ids[i]) != null) continue;
                n++;
                if (drop) ids.RemoveAt(i);
            }
            return n;
        }

        public class RgHook
        {
            public void StopHook(bool kickExistingRoommates)
            {
                if (kickExistingRoommates)
                {
                    int gone = 0;
                    bool on = ShortcutOn("roommategone");
                    try { gone = RgGone((RoommateManager)(object)this, on); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kRgSlot + 2]++; }
                    if (gone > 0)
                    {
                        PatchCounters()[on ? kRgSlot + 1 : kRgSlot] += gone;
                        if (!on && sRgHold) return;
                    }
                }
                StopOrig(kickExistingRoommates);
            }

            public void StopOrig(bool kickExistingRoommates) { } // receives RoommateManager.StopAcceptingRoommates
        }
    }
}
