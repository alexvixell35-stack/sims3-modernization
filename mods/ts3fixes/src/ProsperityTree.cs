using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Two fixes for the Store's Tree of Prosperity (docs/6804), each behind its own switch, both ON by default. No tuning value
    // changes. Counters: would / fixed / errors. [verified, decompiled] each.
    //   treeaoeleave [57080-57082] EvaluateAOE replaces the list of Sims near the tree only when somebody is near, so the last ones to
    //     leave keep getting the tree's motive from anywhere in town. The list is emptied when nobody is near.
    //   treeaoerate  [57083-57085] every quarter minute the tree applies the whole time since its last look around (up to about two
    //     minutes), which adds up to about five times the tuned amount per hour. Each pass now applies the time since the pass before. In a
    //     light show with Fun fruit EA's loop also adds each Sim's bonus to the next Sim's: every Sim gets its own.
    public static partial class Fixes
    {
        const int kPtrLeave = 57080, kPtrRate = 57083;
        const float kPtrSleepHours = 0.25f / 60f;   // EA's own sleep between two passes (SimulateTree)
        const float kPtrLookHours = 1f / 30f;       // EA's own time between two looks around (IsTimeToEvaluateAOE)
        const BindingFlags kPtrAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sPtrNear = typeof(TreeOfProsperity).GetField("mSimsInAOE", kPtrAll);
        static readonly FieldInfo sPtrShow = typeof(TreeOfProsperity).GetField("mLightshowFX", kPtrAll);
        static readonly Dictionary<ObjectGuid, long> sPtrLast = new Dictionary<ObjectGuid, long>();  // the clock at each tree's last pass

        // One would / fixed count; true when the switch is on.
        static bool PtrOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyProsperityTree()
        {
            bool leave = ShortcutOn("treeaoeleave"), rate = ShortcutOn("treeaoerate");
            if (!leave && !rate) return;
            if (sPtrNear == null || sPtrShow == null) { AppliedLog().Add("treeaoeleave / treeaoerate: not found: TreeOfProsperity.mSimsInAOE / mLightshowFX"); return; }
            if (leave) Patch(typeof(TreeOfProsperity), "EvaluateAOE", new Type[] { typeof(float) }, typeof(PtrLookHook), "LookHook", "LookOrig");
            if (rate) Patch(typeof(TreeOfProsperity), "UpdateAOEBenefits", new Type[] { typeof(float) }, typeof(PtrRateHook), "GiveHook", "GiveOrig");
        }

        // ---- treeaoeleave ----
        public class PtrLookHook
        {
            public void LookHook(float deltaTime)
            {
                List<TreeOfProsperity.SimNearTree> before = sPtrNear.GetValue(this) as List<TreeOfProsperity.SimNearTree>;
                LookOrig(deltaTime);
                try
                {
                    // EA makes a new list whenever somebody is near: the same list means nobody is
                    if (sPtrNear.GetValue(this) != before) return;
                    if (before == null)
                    {
                        // nobody yet: an empty list lets EA look again after two minutes, as it does later on, instead of at every pass
                        if (ShortcutOn("treeaoeleave")) sPtrNear.SetValue(this, new List<TreeOfProsperity.SimNearTree>());
                    }
                    else if (before.Count > 0 && PtrOn("treeaoeleave", kPtrLeave)) before.Clear();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtrLeave + 2]++; }
            }
            public void LookOrig(float deltaTime) { } // TreeOfProsperity.EvaluateAOE
        }

        // ---- treeaoerate ----
        // Pure: the hours one pass stands for. since: hours since this tree's last pass, negative when there is none. A long gap (a load,
        // the tree in an inventory, a reset) is no time spent near the tree: it counts as one pass.
        internal static float PtrStep(float since) { return since < 0f || since > 2f * kPtrLookHours ? kPtrSleepHours : since; }

        public class PtrRateHook
        {
            public void GiveHook(float deltaTime)
            {
                List<TreeOfProsperity.SimNearTree> near = sPtrNear.GetValue(this) as List<TreeOfProsperity.SimNearTree>;
                float step = deltaTime;
                bool on = false, each = false;
                try
                {
                    ObjectGuid id = ((TreeOfProsperity)(object)this).ObjectId;
                    long now = SimClock.CurrentTicks, last;
                    float since = sPtrLast.TryGetValue(id, out last) ? SimClock.ConvertFromTicks(now - last, TimeUnit.Hours) : -1f;
                    sPtrLast[id] = now;
                    if (near == null || near.Count == 0 || deltaTime <= 0f) return;  // EA's body has nothing to do either
                    on = PtrOn("treeaoerate", kPtrRate);
                    if (on)
                    {
                        step = PtrStep(since);
                        // a Sim that left the world since the last look has no motives: EA's loop throws on it in a light show, and the tree resets
                        near.RemoveAll(delegate(TreeOfProsperity.SimNearTree n) { return n.mSim == null || n.mSim.HasBeenDestroyed || n.mSim.Motives == null; });
                        each = near.Count > 1 && sPtrShow.GetValue(this) != null;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtrRate + 2]++; }
                if (!each) { GiveOrig(step); return; }
                try
                {
                    foreach (TreeOfProsperity.SimNearTree n in near)
                    {
                        List<TreeOfProsperity.SimNearTree> one = new List<TreeOfProsperity.SimNearTree>();
                        one.Add(n);
                        sPtrNear.SetValue(this, one);
                        GiveOrig(step);
                    }
                }
                finally { sPtrNear.SetValue(this, near); }
            }
            public void GiveOrig(float deltaTime) { } // TreeOfProsperity.UpdateAOEBenefits
        }
    }
}
