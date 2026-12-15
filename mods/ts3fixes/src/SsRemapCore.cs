using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent part of savedstacks' remap (SavedStacks.cs SsRemap, docs/242): the table that points a saved frame the game
    // dropped at one of our methods by its IL checksum. Checked offline by tools/selftest/ssremap. A method is its handle value.
    // Stubs go in first (the game's original IL); then every method of our assembly, except one whose sum a stub already has (a
    // hook carries its target's sum). Two methods with one sum: refused (IntPtr.Zero), as EA's own name+sum lookup would be
    // ambiguous. An unused method (a released hook body kept as <Method>_v<release>, docs/handoff/old-hook-bodies-1214.md) needs
    // no mark: it is one of our methods like any other.
    // mutant: ["twins taken", "else if (had != m) mBySum[sum] = IntPtr.Zero;", "else mBySum[sum] = m;"]
    // mutant: ["one method listed twice refused", "else if (had != m) mBySum[sum] = IntPtr.Zero;", "else mBySum[sum] = IntPtr.Zero;"]
    // mutant: ["stub sums taken over", "if (mStubSums == null || !mStubSums.ContainsKey(sum)) Add(sum, m);", "Add(sum, m);"]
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

        public void AddOwn(uint sum, IntPtr m) { if (mStubSums == null || !mStubSums.ContainsKey(sum)) Add(sum, m); }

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
