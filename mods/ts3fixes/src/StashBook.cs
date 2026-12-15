using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Whose items are in which family inventory while an NPC has no body (docs/handoff/far-belongings-review-1213.md F2, F3, F7).
    // Pure: the game side is IStashOps (UnloadDesim.cs), the offline test has its own.
    //   Rule: an item goes back to the NPC that had it, exactly once, out of the inventory it was put in. One that somebody took out
    //   meanwhile, also if it was put back, is no longer the NPC's: EA makes a new inventory entry at each add, so the entry tells.
    //   An old household that goes hands its items over to the NPC's household of now.
    public interface IStashOps
    {
        bool Gone(object o);                     // destroyed
        object Entry(object inv, object o);      // the item's inventory entry, null = not there or in use
        bool Take(object inv, object o);
        bool Put(object inv, object o);          // past EA's NPC purge
        object Family(object who);               // family inventory of the NPC's household now, null = none
        object Spare();                          // a family inventory that always exists and is not the player's, null = none
        bool Valid(object who);                  // the description is still one of the world's
        void Lost(object who, object o, string why);   // log: the item stays where it is
    }

    public sealed class StashBook
    {
        sealed class Item { public object O, Entry, From; }   // From null = between two households, held by nothing
        sealed class Rec { public object Who; public List<Item> Items = new List<Item>(); }
        readonly Dictionary<ulong, Rec> mRecs = new Dictionary<ulong, Rec>();
        int mLoose;
        public const int kPurgeAt = 512;   // from here on each new NPC first drops the ones that never come back

        public int Count { get { return mRecs.Count; } }
        public int Loose { get { return mLoose; } }
        public bool Has(ulong id) { return mRecs.ContainsKey(id); }
        public void Clear() { mRecs.Clear(); mLoose = 0; }

        // o was just put into inv for this NPC
        public void Note(ulong id, object who, object inv, object o, IStashOps ops)
        {
            Rec r;
            if (!mRecs.TryGetValue(id, out r))
            {
                if (mRecs.Count >= kPurgeAt) Purge(ops);
                mRecs[id] = r = new Rec();
            }
            r.Who = who;
            Item it = new Item(); it.O = o; it.From = inv; it.Entry = ops.Entry(inv, o);
            r.Items.Add(it);
        }

        void Purge(IStashOps ops)
        {
            foreach (ulong id in new List<ulong>(mRecs.Keys))
            {
                Rec r = mRecs[id];
                if (ops.Valid(r.Who) || r.Items.Exists(delegate(Item it) { return it.From == null; })) continue;
                mRecs.Remove(id);
            }
        }

        static bool Untouched(Item it, IStashOps ops) { return it.Entry != null && ops.Entry(it.From, it.O) == it.Entry; }

        // the NPC has a new body: its items into inv. placing = about to put o in (a fresh starter copy may go). Returns how many came back
        public int Back(ulong id, object inv, IStashOps ops, Action<object> placing)
        {
            Rec r;
            if (inv == null || !mRecs.TryGetValue(id, out r)) return 0;
            mRecs.Remove(id);
            int n = 0;
            foreach (Item it in r.Items)
            {
                if (it.From == null) mLoose--;
                if (ops.Gone(it.O)) continue;   // used or sold meanwhile
                if (it.From != null && !Untouched(it, ops)) { ops.Lost(r.Who, it.O, "touched"); continue; }
                if (it.From != null && !ops.Take(it.From, it.O)) { ops.Lost(r.Who, it.O, "held"); continue; }
                if (placing != null) placing(it.O);
                if (ops.Put(inv, it.O)) { n++; continue; }
                object back = it.From ?? ops.Family(r.Who);
                if (back != null) ops.Put(back, it.O);
                ops.Lost(r.Who, it.O, "no room");
            }
            return n;
        }

        // the household that owns inv is about to go and EA destroys what is in inv. A Sim that moves has no household for a moment
        // (EA removes it from the old one first), so its items wait for Settle or Back. A member that goes with it: EA's own loss
        public void HouseGone(object inv, IStashOps ops)
        {
            if (inv == null) return;
            foreach (Rec r in mRecs.Values)
            {
                object now = ops.Family(r.Who);
                if (now == inv || !ops.Valid(r.Who)) continue;
                foreach (Item it in r.Items)
                {
                    if (it.From != inv || ops.Gone(it.O)) continue;
                    object e = now == null ? null : ops.Entry(now, it.O);   // EA's household merge moved it already
                    if (e != null) { it.From = now; it.Entry = e; continue; }
                    if (!Untouched(it, ops) || !ops.Take(inv, it.O)) continue;
                    it.From = null; mLoose++;
                }
            }
            Settle(ops, false);
        }

        // the waiting items into the household their Sim has now; late = it found none: kept in the spare one, still noted as its own
        public void Settle(IStashOps ops, bool late)
        {
            if (mLoose == 0) return;
            foreach (Rec r in mRecs.Values)
            {
                if (!r.Items.Exists(delegate(Item it) { return it.From == null; })) continue;
                object own = ops.Family(r.Who), now = own ?? (late ? ops.Spare() : null);
                if (now == null) continue;
                foreach (Item it in r.Items)
                {
                    if (it.From != null || ops.Gone(it.O) || !ops.Put(now, it.O)) continue;
                    it.From = now; it.Entry = ops.Entry(now, it.O); mLoose--;
                    if (own == null) ops.Lost(r.Who, it.O, "no household");
                }
            }
        }
    }
}
