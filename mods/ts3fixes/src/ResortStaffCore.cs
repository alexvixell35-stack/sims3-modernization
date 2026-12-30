using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Hired resort staff kept while a lot is out (docs/handoff/resort-staff-1228.md). Pure: no game types, selftest resortstaff.
    // EA deletes a staff record in two ways: the object's Dispose, and a staffing pass that does not find the object.
    public sealed class ResortStaffCore
    {
        // lot out -> ids of its objects; null = ids not known (left out at world load without a mark)
        readonly Dictionary<ulong, List<ulong>> mOut = new Dictionary<ulong, List<ulong>>();

        public void Clear() { mOut.Clear(); }
        public int Count { get { return mOut.Count; } }
        public void Out(ulong lot, List<ulong> ids)
        {
            List<ulong> old;
            if (ids != null && mOut.TryGetValue(lot, out old) && old != null) { ids = new List<ulong>(ids); ids.AddRange(old); }   // still missing from a short page-in
            mOut[lot] = ids;
        }

        // Dispose runs at a later ScriptTick than Destroy (docs/361 sec. 5), so it is answered by id, never by when it runs. An id
        // stays from our drop until its page-in (after a short one: while the object is missing) or world quit; a sale of any
        // other object deletes, whatever is out.
        public bool KeepOnDispose(ulong id)
        {
            foreach (List<ulong> ids in mOut.Values) if (ids != null && ids.Contains(id)) return true;
            return false;
        }

        // a drop that broke off: what is still in the world was not dropped
        public void StillLive(ulong lot, List<ulong> live)
        {
            List<ulong> ids;
            if (mOut.TryGetValue(lot, out ids) && ids != null) mOut[lot] = ids.FindAll(v => !live.Contains(v));
        }

        // Staffing pass: an object that is not found may be on any lot that is out; a sale never comes this way.
        public bool KeepOnPass(bool found, bool anyLotOut) { return !found && (anyLotOut || mOut.Count > 0); }

        // The lot is in again. whole: the ids to check, and the lot is forgotten. Short: nothing to check yet; the objects that are
        // there leave the list, the missing ones stay noted (records kept) until a later whole page-in, else until world quit.
        // A failed page-in never asks.
        public List<ulong> In(ulong lot, bool whole, Predicate<ulong> found)
        {
            List<ulong> ids;
            if (!mOut.TryGetValue(lot, out ids)) return new List<ulong>();
            if (!whole && ids != null)
            {
                ids = ids.FindAll(v => !found(v));
                if (ids.Count > 0) { mOut[lot] = ids; return new List<ulong>(); }
            }
            mOut.Remove(lot);
            return ids ?? new List<ulong>();   // short: null or empty here
        }

        // An object came back under a new id: its record replaces the empty one its start-up registered. The caller ends the
        // replaced record's shift (gone).
        public static bool Move<K, T>(Dictionary<K, T> records, K from, K to, out T replaced) where T : class
        {
            T rec;
            replaced = null;
            if (!records.TryGetValue(from, out rec)) return false;
            records.TryGetValue(to, out replaced);
            records.Remove(from);
            records[to] = rec;
            return true;
        }
    }
}
