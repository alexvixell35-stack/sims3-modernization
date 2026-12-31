using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Per-save rows "<owner> <key> -> up to 8 values" of this world (docs/handoff/clouded-sim-rows-1228.md). They live in the
    // played store's sidecar file, never in the save. Sim thread only.
    public static partial class Fixes
    {
        static readonly SimRowsCore sRows = new SimRowsCore(RowSendLine, RowAskBit);

        static bool RowSendLine(string s) { return DiagLine("played: " + s); }
        static bool RowAskBit(uint v) { return DiagSend(6, v); }

        static void RowsOpened(bool stored) { sRows.Opened(stored, stored ? World.GetWorldFileName() : null); }
        static void RowsSave() { sRows.Save(); }   // only after a save that worked, before "ownend"

        // false = not ready, which is not "no row": keep the lot loaded
        static bool RowsReady() { return sRows.Ready; }
        static bool RowPut(string owner, ulong key, params ulong[] values) { return sRows.Put(owner, key, values); }
        // anything but Ok has values = null: keep the lot loaded
        static RowState RowGet(string owner, ulong key, out ulong[] values) { return sRows.Get(owner, key, out values); }
        static bool RowRemove(string owner, ulong key) { return sRows.Remove(owner, key); }
        static List<ulong> RowKeys(string owner) { return sRows.Keys(owner); }
    }
}
