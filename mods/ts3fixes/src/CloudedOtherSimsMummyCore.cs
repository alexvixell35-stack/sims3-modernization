// Package MU (tomb mummy, clouded movers design section 3): when the body may be taken, what a row means at give-back, the row's values.
// Pure; game side in CloudedOtherSimsMummy.cs.
namespace Ts3Fixes
{
    public static class OtherSimsMummyCore
    {
        // null = take the body now; else the why of the hold.
        // returnBusy: a return, follow or disintegrate interaction is current or queued (its clean-up ends the mummy's description)
        public static string MuTakePlan(bool rowsReady, bool sarcFound, bool seen, bool slot, bool returnBusy, bool targetNull, double sinceMin, double limitMin)
        {
            if (!rowsReady) return "rows not ready";
            if (!sarcFound) return "no sarcophagus";
            if (seen) return "seen";
            if (slot) return "slot";
            if (returnBusy) return "return queued";
            if (!targetNull && sinceMin < limitMin) return "chase";   // over the limit: the target is no household Sim, or the lot is held
            return null;
        }

        // the take's writes, in the order MuTakeRun calls them
        public interface IMuBody
        {
            bool Put(); bool ReadBack(); void Broadcaster(); void Target(); void Field(); void Destroy();
            bool Destroyed(); void Restore(); void RemoveRow();
        }

        // null = taken. A throw goes on to the caller and leaves the mummy as it was, or a row that gives it back: never neither.
        // The row goes only after the fields are back; whether the body is gone not known (a throw there) = the row stays
        public static string MuTakeRun(IMuBody b)
        {
            if (!b.Put()) return "row not stored";
            if (!b.ReadBack()) { b.RemoveRow(); return "row read back"; }
            bool done = false;
            try { b.Broadcaster(); b.Target(); b.Field(); b.Destroy(); done = true; }
            finally { if (!done && !b.Destroyed()) { b.Restore(); b.RemoveRow(); } }
            // the destroy returned but the body stays: the sarcophagus gets it back. The row stays in case the destroy only comes later
            // (give-back counts a destroyed body in the field as none, a living one drops the row)
            if (!b.Destroyed()) { b.Restore(); return "body stays"; }
            return null;
        }

        // the give-back's writes, in the order MuGiveRun calls them
        public interface IMuGive
        {
            bool PutTries(int tries); bool Make(); void Setup(); bool Push(); void Undo(); void End(); void Name(); void RemoveRow();
        }

        // plan = MuGivePlan's. null = done (row gone, or none). Else the why; the row stays, so the next call goes on.
        // A throw goes on to the caller, after Undo for a half-made body
        public static string MuGiveRun(int plan, int tries, IMuGive g)
        {
            if (plan == kNone) return null;
            if (plan == kWait) return "wait";
            if (plan == kName) { g.Name(); g.RemoveRow(); return null; }
            if (plan == kEnd) g.End();
            if (plan != kMake) { g.RemoveRow(); return null; }
            if (!g.PutTries(tries + 1)) return "try not stored";   // counted before the try: a throwing one ends too
            bool made = false, done = false;
            try
            {
                made = g.Make();
                if (made) { g.Setup(); done = g.Push(); }
            }
            finally { if (!done) g.Undo(); }
            if (!made) return "no body";
            if (!done) return "push refused";
            g.RemoveRow();   // only after the push was accepted
            return null;
        }

        // give-back of one row. kDrop: the row only. kEnd: EA's own ending (description out of the NPC household), then the row.
        // kName: the living body of this row's description goes back into the sarcophagus field, then the row goes
        public const int kNone = 0, kWait = 1, kDrop = 2, kMake = 3, kEnd = 4, kName = 5, kMaxTries = 3;
        // fieldNull: that sarcophagus has no mTombMummy (not looked at without a sarcophagus); saveGuard: the save guard holds the lot.
        // hasBody: a living body of the description; taken: another sarcophagus names it
        public static int MuGivePlan(bool hasRow, bool lotWhole, bool saving, bool sarcFound, bool fieldNull, bool descFound, bool hasBody, bool taken, bool saveGuard, int tries)
        {
            if (!hasRow) return kNone;
            if (!lotWhole) return kWait;
            if (saving) return kWait;
            if (sarcFound && !fieldNull) return kDrop;
            if (!descFound) return kDrop;
            // a body is never made twice and its description never ended: it is named again, or the row goes
            if (hasBody && sarcFound) return taken ? kDrop : kName;
            if (!sarcFound && saveGuard) return kWait;
            if (hasBody) return kDrop;
            if (!sarcFound) return kEnd;
            if (tries >= kMaxTries) return kEnd;
            return kMake;
        }

        // EA's create has no test of mTombMummy: while a row names this sarcophagus it would make a second mummy
        public static bool MuCreateAllowed(bool hasRow) { return !hasRow; }

        // a damaged row cannot give the body back: after this long it goes, and EA's create makes a mummy again
        public const int kDamagedMin = 120;   // sim minutes, counted from the first damaged read of this world load
        public static bool MuDamagedOver(double sinceMin)
        {
            if (sinceMin < kDamagedMin) return false;
            return true;
        }

        // row of owner "mummy", key = sarcophagus object id. Save and world are the store's own
        public static ulong[] MuPack(ulong descId, ulong lotId, int tries) { return new ulong[] { descId, lotId, (ulong)tries }; }

        public static bool MuUnpack(ulong[] values, out ulong descId, out ulong lotId, out int tries)
        {
            descId = 0; lotId = 0; tries = 0;
            if (values == null || values.Length != 3) return false;
            if (values[0] == 0) return false;
            if (values[2] > int.MaxValue) return false;
            descId = values[0]; lotId = values[1]; tries = (int)values[2];
            return true;
        }
    }
}
