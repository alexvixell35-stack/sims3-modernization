using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Loft beds (docs/8703). Two switches, all ON by default. No tuning value changes. [verified,
    // decompiled]. Counters are would / fixed / errors.
    //
    //   loftbedgone       [74090-74092] a loft bed that is sold or put away stops taking part in every route plan of children and toddlers
    //   loftbedslotcheck  [74093-74095] a slot check near a loft bed rebuilds the bed's list of neighbours only when one of them moved
    public static partial class Fixes
    {
        const int kLfbGone = 74090, kLfbSlot = 74093;
        const BindingFlags kLfbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). LfbDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool LfbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void LfbDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool LfbHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void LfbVoidFn();
        delegate void LfbSyncFn(GameObject obj, bool inWorld);
        static readonly FieldInfo sLfbMode = typeof(BunkBedContainer).GetField("mLoftBedMode", kLfbAll), sLfbLarge = typeof(BunkBedContainer).GetField("mLoftBedFootprintLarge", kLfbAll), sLfbSmall = typeof(BunkBedContainer).GetField("mLoftBedFootprintSmall", kLfbAll);
        static readonly MethodInfo sLfbUpdate = typeof(BunkBedContainer).GetMethod("UpdateFootprintCallbacks", kLfbAll, null, Type.EmptyTypes, null), sLfbSync = typeof(BunkBedContainer).GetMethod("SyncSubObject", kLfbAll, null, new Type[] { typeof(GameObject), typeof(bool) }, null),
            sLfbPrints = typeof(BunkBedContainer).GetMethod("UpdateFootprints", kLfbAll, null, Type.EmptyTypes, null);

        static void ApplyLoftBeds()
        {
            bool gone = ShortcutOn("loftbedgone"), slot = ShortcutOn("loftbedslotcheck");
            if ((gone || slot) && LfbHave("loftbedgone", sLfbMode, "BunkBedContainer.mLoftBedMode") && LfbHave("loftbedgone", sLfbUpdate, "BunkBedContainer.UpdateFootprintCallbacks") && LfbHave("loftbedslotcheck", sLfbLarge, "BunkBedContainer.mLoftBedFootprintLarge")
                && LfbHave("loftbedslotcheck", sLfbSmall, "BunkBedContainer.mLoftBedFootprintSmall") && LfbHave("loftbedslotcheck", sLfbSync, "BunkBedContainer.SyncSubObject") && LfbHave("loftbedslotcheck", sLfbPrints, "BunkBedContainer.UpdateFootprints"))
            {
                Patch(typeof(BunkBedContainer), "UpdateFootprintCallbacks", Type.EmptyTypes, typeof(LfbUpdateHook), "UpdateHook", "UpdateOrig");
                if (ShortcutOn("loftbedgone"))
                {
                    Patch(typeof(BunkBedContainer), "Dispose", Type.EmptyTypes, typeof(LfbDisposeHook), "DisposeHook", "DisposeOrig");
                    Patch(typeof(BunkBedContainer), "AboutToPlanCallback", new Type[] { typeof(Route), typeof(string), typeof(Vector3) }, typeof(LfbPlanHook), "PlanHook", "PlanOrig");
                }
                if (ShortcutOn("loftbedslotcheck"))
                    Patch(typeof(BunkBedContainer), "IsSlotUnobstructedCallback", new Type[] { typeof(ObjectGuid), typeof(ObjectGuid), typeof(Slot), typeof(bool) }, typeof(LfbSlotHook), "SlotHook", "SlotOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // One number for the neighbours of a bed: which objects, where, and how they are turned. Order does not matter.
        internal static ulong LfbMix(ulong sum, ulong id, float x, float y, float z, float fx, float fz)
        {
            ulong h = id * 0x9E3779B97F4A7C15UL;
            foreach (float f in new float[] { x, y, z, fx, fz }) h = (h ^ (uint)f.GetHashCode()) * 0x100000001B3UL;
            return sum + (h ^ (h >> 29));
        }

        // ---- loftbedgone -------------------------------------------------------------------------------------------------

        static bool LfbHere(BunkBedContainer b) { return !b.HasBeenDestroyed && b.InWorld && b.LotCurrent != null; }

        // Takes every callback of this bed back, with EA's own code: that method first removes all and then stops when the bed is no loft bed.
        static void LfbOff(BunkBedContainer b)
        {
            object was = sLfbMode.GetValue(b);
            sLfbMode.SetValue(b, false);
            try { ((LfbVoidFn)Bind(typeof(LfbVoidFn), b, sLfbUpdate))(); }
            finally { sLfbMode.SetValue(b, was); }
            sLfbSeen.Remove(b.ObjectId.Value);
        }

        public class LfbUpdateHook
        {
            public void UpdateHook()
            {
                BunkBedContainer b = (BunkBedContainer)(object)this;
                bool off = false;
                try { off = (bool)sLfbMode.GetValue(b) && !LfbHere(b) && LfbTry("loftbedgone", kLfbGone); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLfbGone + 2]++; }
                if (off)
                {
                    LfbOff(b);  // not in the world: remove, do not add again
                    LfbDone(true, kLfbGone);
                    return;
                }
                UpdateOrig();
                LfbRemember(b);
            }
            public void UpdateOrig() { }
        }

        public class LfbDisposeHook
        {
            public void DisposeHook()
            {
                try
                {
                    BunkBedContainer b = (BunkBedContainer)(object)this;
                    if ((bool)sLfbMode.GetValue(b) && LfbTry("loftbedgone", kLfbGone)) { LfbOff(b); sLfbMode.SetValue(b, false); LfbDone(true, kLfbGone); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLfbGone + 2]++; }
                DisposeOrig();
            }
            public void DisposeOrig() { }
        }

        public class LfbPlanHook
        {
            // for a bed whose world was left without a Dispose
            public void PlanHook(Route r, string routeType, Vector3 point)
            {
                try
                {
                    BunkBedContainer b = (BunkBedContainer)(object)this;
                    if (!LfbHere(b) && LfbTry("loftbedgone", kLfbGone)) { LfbOff(b); LfbDone(true, kLfbGone); return; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLfbGone + 2]++; }
                PlanOrig(r, routeType, point);
            }
            public void PlanOrig(Route r, string routeType, Vector3 point) { }
        }

        // ---- loftbedslotcheck --------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, ulong> sLfbSeen = new Dictionary<ulong, ulong>();  // bed -> its neighbours when the list was last built

        // The same objects EA's rebuild looks at (5 m, no Sims), and the bed itself.
        static ulong LfbLook(BunkBedContainer b)
        {
            Vector3 p = b.Position, f = b.ForwardVector;
            ulong sum = LfbMix(0UL, b.ObjectId.Value, p.x, p.y, p.z, f.x, f.z);
            object large = sLfbLarge.GetValue(b), small = sLfbSmall.GetValue(b);  // these two come and go with every check; EA leaves them out too
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>(p, 5f))
            {
                if (g is Sim || g is PlumbBob || g == large || g == small) continue;
                Vector3 q = g.Position, w = g.ForwardVector;
                sum = LfbMix(sum, g.ObjectId.Value, q.x, q.y, q.z, w.x, w.z);
            }
            return sum;
        }

        static void LfbRemember(BunkBedContainer b)
        {
            try
            {
                if ((bool)sLfbMode.GetValue(b) && LfbHere(b)) sLfbSeen[b.ObjectId.Value] = LfbLook(b);
                else sLfbSeen.Remove(b.ObjectId.Value);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLfbSlot + 2]++; }
        }

        public class LfbSlotHook
        {
            public void SlotHook(ObjectGuid simId, ObjectGuid target, Slot slot, bool beforeCheck)
            {
                if (!beforeCheck)
                {
                    try
                    {
                        BunkBedContainer b = (BunkBedContainer)(object)this;
                        ulong seen;
                        if (LfbHere(b) && sLfbSeen.TryGetValue(b.ObjectId.Value, out seen) && seen == LfbLook(b) && LfbTry("loftbedslotcheck", kLfbSlot))
                        {
                            // SyncSubObjects without its last step: the two footprints that stepped aside come back
                            LfbSyncFn sync = (LfbSyncFn)Bind(typeof(LfbSyncFn), b, sLfbSync);
                            bool loft = (bool)sLfbMode.GetValue(b);
                            GameObject large = sLfbLarge.GetValue(b) as GameObject, small = sLfbSmall.GetValue(b) as GameObject;
                            sync(large, loft);
                            sync(small, loft);
                            ((LfbVoidFn)Bind(typeof(LfbVoidFn), b, sLfbPrints))();
                            LfbDone(large == null || large.InWorld == loft, kLfbSlot);
                            return;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kLfbSlot + 2]++; }
                }
                SlotOrig(simId, target, slot, beforeCheck);
            }
            public void SlotOrig(ObjectGuid simId, ObjectGuid target, Slot slot, bool beforeCheck) { }
        }
    }
}
