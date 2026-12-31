// stand-in for the row store (feature/clouded-sim-rows-1228, SimRows.cs): same signatures
using System.Collections.Generic;
namespace Ts3Fixes
{
    public enum RowState { Ok, Missing, Damaged, NotReady }
    public static partial class Fixes
    {
        public static bool Ready = true, Known = true, Full, Short;
        public static RowState Get = RowState.Ok;
        static readonly Dictionary<string, ulong[]> sRows = new Dictionary<string, ulong[]>();
        static bool RowsReady() { return Ready; }
        static bool RowPut(string owner, ulong key, params ulong[] values) { if (Full) return false; sRows[owner + key] = values; return true; }
        static RowState RowGet(string owner, ulong key, out ulong[] values)
        {
            values = null;
            if (Get != RowState.Ok) return Get;
            if (!sRows.TryGetValue(owner + key, out values)) return RowState.Missing;
            if (Short) values = new ulong[] { 1 };
            return RowState.Ok;
        }
        static List<ulong> RowKeys(string owner) { return Known ? new List<ulong>() : null; }
        public static bool TestWrite() { return OsBuWrite(1, 2, 3, 4, 5); }
        public static RowState TestRead(out ulong[] v) { return OsBuRead(1, out v); }
    }
}
