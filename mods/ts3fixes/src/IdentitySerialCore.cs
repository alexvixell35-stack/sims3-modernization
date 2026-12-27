using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // A key for "the same object instance" that cannot collide. RuntimeHelpers.GetHashCode is not one: on this Mono it is
    // the object's address, so a later instance allocated in a freed slot (or any two instances with one hash) read as the
    // same object and the newer one inherits the older one's memo. Of() gives each live instance a serial that is never
    // handed out twice: the instance is held by a weak reference and compared by identity; the hash only picks the bucket.
    // Two live instances with one hash take the bucket from each other (each call reads as a new instance: memos keyed by
    // the serial are forgotten, never shared). A full table drops its dead entries, then everything.
    // Users: objfailmemo (ObjFailMemo.cs), paparazzicooldown (PaparazziCooldown.cs), reachcache (ReachCache.cs).
    // Self-check: tools/selftest/identityserial.
    public sealed class IdentitySerialCore
    {
        public const int kMax = 1024;
        sealed class SerialRef { public WeakReference Inst; public int Serial; }
        readonly Dictionary<int, SerialRef> mSlots = new Dictionary<int, SerialRef>();
        int mNext;

        public int Count { get { return mSlots.Count; } }
        public void Clear() { mSlots.Clear(); }

        public int Of(object inst) { return inst == null ? 0 : Of(inst, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(inst)); }

        // hash is a parameter for the self-check (forced collisions). 0 = no instance; a serial is never 0.
        public int Of(object inst, int hash)
        {
            if (inst == null) return 0;
            SerialRef s;
            if (mSlots.TryGetValue(hash, out s))
            {
                if (object.ReferenceEquals(s.Inst.Target, inst)) return s.Serial;
            }
            else
            {
                if (mSlots.Count >= kMax) Prune();
                s = new SerialRef();
                mSlots[hash] = s;
            }
            if (++mNext <= 0) mNext = 1;
            s.Inst = new WeakReference(inst);
            s.Serial = mNext;
            return s.Serial;
        }

        void Prune()
        {
            List<int> dead = null;
            foreach (KeyValuePair<int, SerialRef> p in mSlots)
                if (p.Value.Inst.Target == null) { if (dead == null) dead = new List<int>(); dead.Add(p.Key); }
            if (dead != null) for (int i = 0; i < dead.Count; i++) mSlots.Remove(dead[i]);
            if (mSlots.Count >= kMax) mSlots.Clear();
        }
    }
}
