// Package BU: the butler's sidecar row, one per lot: family, butler, bed, days owed. Calls of the row store only, no game types.
namespace Ts3Fixes
{
    public static partial class Fixes
    {
        const string kOsBuOwner = "butler";

        // true = stored and read back; anything else keeps the lot loaded
        static bool OsBuWrite(ulong lot, ulong family, ulong butler, ulong bed, int owed)
        {
            if (!RowsReady() || RowKeys(kOsBuOwner) == null) return false;
            if (!RowPut(kOsBuOwner, lot, family, butler, bed, (ulong)owed)) return false;
            ulong[] v;
            return OsBuRead(lot, out v) == RowState.Ok;
        }

        static RowState OsBuRead(ulong lot, out ulong[] v)
        {
            RowState r = RowGet(kOsBuOwner, lot, out v);
            if (r == RowState.Ok && (v == null || v.Length != 4)) return RowState.Damaged;
            return r;
        }
    }
}
