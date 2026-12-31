using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    public delegate bool RowSend(string line);  // one "played: " line; false = it did not go out
    public delegate bool RowAsk(uint v);        // op 6: 0 = the last line's answer, 1 + field * 64 + bit = one bit of the chosen row

    // Only Ok carries values. Anything else: the caller keeps the lot loaded.
    public enum RowState { NotReady, Missing, Damaged, Ok }

    // The managed side of simrows.cpp: line text, bit reading and when the world's rows count as read. No game types.
    public sealed class SimRowsCore
    {
        public const int kVals = 8, kMax = 200;
        readonly RowSend mSend;
        readonly RowAsk mAsk;
        string mWorld, mKeep;   // world file name once the store is open; "0" / "1" once the load kind is noted
        bool mSent, mReady;

        public SimRowsCore(RowSend send, RowAsk ask) { mSend = send; mAsk = ask; }

        public bool Ready { get { return mReady; } }

        public void Quit() { mWorld = mKeep = null; mSent = mReady = false; }

        // The store and the travel flags come from two world-load handlers in no known order: the second one sends "rowload".
        public void Opened(bool stored, string world)
        {
            if (stored && !string.IsNullOrEmpty(world)) mWorld = world;
            Load();
        }

        public void Noted(bool travelling, bool moving)
        {
            mKeep = travelling && !moving ? "1" : "0";
            Load();
        }

        // once per world load: a second "rowload" would find the save's mark used up and empty the rows
        void Load()
        {
            if (mSent || mWorld == null || mKeep == null) return;
            mSent = true;
            mReady = Done("rowload " + mKeep + " " + mWorld);
        }

        bool Done(string line) { return mSend(line) && mAsk(0); }

        public static bool OwnerOk(string owner)
        {
            if (owner == null || owner.Length < 1 || owner.Length > 15) return false;
            foreach (char c in owner)
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-')) return false;
            return true;
        }

        public bool Save() { return mReady && Done("rowsave"); }

        public bool Put(string owner, ulong key, ulong[] values)
        {
            if (!mReady || !OwnerOk(owner) || (values != null && values.Length > kVals)) return false;
            string line = "rowput " + owner + " " + key;
            if (values != null)
                foreach (ulong v in values) line += " " + v;
            return Done(line);
        }

        public bool Remove(string owner, ulong key) { return mReady && OwnerOk(owner) && Done("rowdel " + owner + " " + key); }

        public RowState Get(string owner, ulong key, out ulong[] values)
        {
            values = null;
            if (!mReady || !OwnerOk(owner) || !mSend("rowget " + owner + " " + key)) return RowState.NotReady;
            if (!mAsk(0)) return RowState.Missing;
            ulong got = Field(0), n = Field(1);
            if (got != key || n > kVals) return RowState.Damaged;
            ulong[] r = new ulong[(int)n];
            for (int i = 0; i < r.Length; i++) r[i] = Field(2 + i);
            if (!mAsk(0)) return RowState.Damaged;  // the channel stopped while the bits were read: they read as zeros
            values = r;
            return RowState.Ok;
        }

        // the owner's keys in this world; null = not known
        public List<ulong> Keys(string owner)
        {
            if (!mReady || !OwnerOk(owner)) return null;
            List<ulong> r = new List<ulong>();
            for (int i = 0; i < kMax; i++)
            {
                if (!mSend("rowat " + owner + " " + i)) return null;
                if (!mAsk(0)) break;
                r.Add(Field(0));
            }
            return r;
        }

        ulong Field(int field)
        {
            ulong v = 0;
            for (int b = 0; b < 64; b++)
                if (mAsk((uint)(1 + field * 64 + b))) v |= 1UL << b;
            return v;
        }
    }
}
