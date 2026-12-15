using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/389 S4, the pure half of CloudedSaveLoad's group wait (self-test tools/selftest/cloudedsaveloadgroups): a group waits while
    // any object it attaches is held and not yet post-loaded. Built once at the hold (object -> groups, per-group unresolved count),
    // then each post-loaded object decrements its groups, a group at zero joins the ready queue. No game types.
    public delegate List<int> CslHeldNow(int group);

    public sealed class CslGroupIndex
    {
        readonly Dictionary<int, int> mCount = new Dictionary<int, int>();           // group -> attached objects still held
        readonly Dictionary<int, List<int>> mRev = new Dictionary<int, List<int>>(); // held object -> groups attaching it
        readonly List<int> mReady = new List<int>();                                 // groups that reached zero since the last take
        readonly Dictionary<int, bool> mUnsure = new Dictionary<int, bool>();        // attached list unreadable: waits for the last page-in
        public int Links;

        public int Groups { get { return mCount.Count + mUnsure.Count; } }

        // heldKeys: the attached objects that are held now; unreadable: the attached list threw (the group is never ready by count)
        public void Add(int group, List<int> heldKeys, bool unreadable)
        {
            if (unreadable) { mUnsure[group] = true; return; }
            if (heldKeys.Count == 0) return;
            mCount[group] = heldKeys.Count;
            foreach (int k in heldKeys)
            {
                List<int> l;
                if (!mRev.TryGetValue(k, out l)) mRev[k] = l = new List<int>();
                l.Add(group); Links++;
            }
        }

        // the object was post-loaded (or disposed): its groups lose one waiter; idempotent
        public void Resolve(int key)
        {
            List<int> l;
            if (!mRev.TryGetValue(key, out l)) return;
            mRev.Remove(key);
            foreach (int g in l)
            {
                int n;
                if (mCount.TryGetValue(g, out n) && --n <= 0) { mCount.Remove(g); mReady.Add(g); } else if (n > 0) mCount[g] = n;
            }
        }

        public List<int> TakeReady() { List<int> r = new List<int>(mReady); mReady.Clear(); return r; }
        // groups at zero, each re-read once (heldNow: the attached objects still held now, null = unreadable): one attached after the hold
        // keeps the group waiting (re-armed); an unreadable list moves it to the old test
        public List<int> TakeReady(CslHeldNow heldNow)
        {
            List<int> r = new List<int>();
            foreach (int g in mReady)
            {
                List<int> now = heldNow(g);
                if (now == null) mUnsure[g] = true;
                else if (now.Count > 0) Add(g, now, false);
                else r.Add(g);
            }
            mReady.Clear();
            return r;
        }
        public List<int> Unsure() { return new List<int>(mUnsure.Keys); }
        public void Forget(int group) { mUnsure.Remove(group); }
        public void Clear() { mCount.Clear(); mRev.Clear(); mReady.Clear(); mUnsure.Clear(); Links = 0; }
    }
}
