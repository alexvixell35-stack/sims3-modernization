using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent part of savedstacks' remap (SavedStacks.cs SsRemap, docs/242): the table that points a saved frame the game
    // dropped at one of our methods by its IL checksum. Checked offline by tools/selftest/ssremap. A method is its handle value.
    // Stubs go in first (the game's original IL); then every method of our assembly, except one whose sum a stub already has (a
    // hook carries its target's sum). Two methods with one sum: refused (IntPtr.Zero), as EA's own name+sum lookup would be
    // ambiguous. An unused method (a released hook body kept as <Method>_v<release>, docs/1021-old-hook-bodies.md) needs
    // no mark: it is one of our methods like any other.
    // mutant: ["twins taken", "else if (had != m) mBySum[sum] = IntPtr.Zero;", "else mBySum[sum] = m;"]
    // mutant: ["one method listed twice refused", "else if (had != m) mBySum[sum] = IntPtr.Zero;", "else mBySum[sum] = IntPtr.Zero;"]
    // mutant: ["stub sums taken over", " && (mStubSums == null || !mStubSums.ContainsKey(sum))) Add(sum, m);", ") Add(sum, m);"]
    // mutant: ["refused sum taken by our method", "Array.IndexOf(Refused, sum) < 0 && ", ""]
    // mutant: ["seal ignored", "foreach (uint k in mBySum.Keys) mStubSums[k] = true;", ";"]
    public sealed class SsSumTable
    {
        readonly Dictionary<uint, IntPtr> mBySum = new Dictionary<uint, IntPtr>();
        Dictionary<uint, bool> mStubSums;

        public void AddStub(uint sum, IntPtr m) { Add(sum, m); }

        // After the last stub: the sums of the stubs, which our own methods do not take over.
        public void SealStubs()
        {
            mStubSums = new Dictionary<uint, bool>();
            foreach (uint k in mBySum.Keys) mStubSums[k] = true;
        }

        // Released (v0.2.5 to v0.3.7) sums of methods of ours that now point at ANOTHER method (same IL shape). A dropped frame has
        // no name left to tell them apart, so none of our methods takes it: the game drops the whole task and resets its
        // object; the task itself is gone, not started again.
        // tools/selftest/oldframes reads this list and fails on a new collision or an entry that catches none.
        public static readonly uint[] Refused = {
            0x08d81b80,  // LswFind(Sim, ..), would go on in SituWatchCore.Decide
            0x3cd0d8bd,  // RuNearPlan with the RuStandAt delegate, would go on in the `long test` one
            0x4add9a7c,  // the RaNear lambda, would go on in an FcTick lambda
            0x799c82e1,  // the SrNearPlan lambda, would go on in the SrTestHold lambda
            0xce86443d,  // RoutableCacheHook.RoutableHook, would go on in VnScan.FarHook
            0xfb4e1505,  // VehicleLegHook.PerformActionHook, would go on in the BoatLegHook one
            0xd4ffb0c0,  // StartErrorTrapSims, would go on in CallCensusWorldLoad
            0xa5aab5f2,  // the StartErrorTrapSims lambda, would go on in ApplyEpBatch5b
            0x02ccead1,  // DoorGenHouseholdHook.AddHook, would go on in RemoveHook
        };

        public void AddOwn(uint sum, IntPtr m) { if (Array.IndexOf(Refused, sum) < 0 && (mStubSums == null || !mStubSums.ContainsKey(sum))) Add(sum, m); }

        void Add(uint sum, IntPtr m)
        {
            IntPtr had;
            if (!mBySum.TryGetValue(sum, out had)) mBySum[sum] = m;
            else if (had != m) mBySum[sum] = IntPtr.Zero;  // two bodies, one sum: refuse
        }

        // The method a dropped frame with this sum goes on in; IntPtr.Zero = none or refused.
        public IntPtr Find(uint sum)
        {
            IntPtr m;
            return mBySum.TryGetValue(sum, out m) ? m : IntPtr.Zero;
        }

        public int Count { get { return mBySum.Count; } }
    }
}
