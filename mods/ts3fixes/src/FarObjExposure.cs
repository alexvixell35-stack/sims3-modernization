using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // FO-9 exposure table (docs/350 §6.8 and L15, docs/331 §4.1; build notes docs/358 §14). For one parked lot: the reaction
    // broadcasters its modelled objects carry from the park on, as (kind, object, start, end) rows taken from the FO-6
    // timelines. A Sim on the lot inside a row's span would be in that broadcaster's reach (room and radius are EA's tuning,
    // not modelled). Read only (L15): every row is evaluated on a copy, so the record, the edge hash and the trace stay as
    // they were. No reader yet (docs/345 model-owned Sims read it at go-live); FarParkCheck("exposure") dumps it.
    // Pure: no EA types, compiled into tools/selftest/farobj.
    //
    // Broadcasters per class, EA bodies read 2026-12-04 [verified decompiled]: PreparedFood.ForceSpoil adds a disgusted
    // broadcaster on every spoil stage (same params; the previous one is not disposed); TrashPile Fresh -> Old adds the smelly
    // broadcaster (adult params), Old -> Ancient switches the same broadcaster to the elder params. None:
    // ServingContainer.AddDirtyCallback (sets IsDirty only), LitterPile.StartStinkEffect (a visual effect only). A row ends
    // only with its object, and taking an object away needs a Sim or an outside write, both of which wake the lot first
    // [inferred], so every row stays open (End = NoDue).
    // shortcut: rows come only from the skipped rows of a park (farobjapply), so a lot parked without them has an empty
    // table; read EA's live broadcasters at the park once a reader needs the whole lot.
    public static class FarObjExposure
    {
        public const int KFoodDisgust = 1, KTrashSmelly = 2, KTrashElder = 3, kKinds = 4;
        public static readonly string[] Kinds = { "none", "foodDisgust", "trashSmelly", "trashElder" };
        public sealed class ExposureRow { public ulong Obj; public int Kind; public long Start, End = FarObjClasses.NoDue; }

        public static int Reads, RowsOut, Bad;  // parked records read, rows built, rows outside their park (must be 0)
        static readonly List<long> sCap = new List<long>();

        // Appends the rows of one parked record whose span starts at or before `to`, in snapshot row order; returns how many.
        public static int Build(ulong lot, FarObjModel.Rec r, long to, List<ExposureRow> rows)
        {
            if (r == null || r.State != FarObjModel.FarParked || r.Cls == null || r.Row == null) return 0;
            Reads++;
            int n0 = rows.Count;
            ulong h = FarObjClasses.Hash;
            int e = FarObjClasses.Edges;
            List<long> cap = FarObjClasses.Cap;
            try
            {
                for (int i = 0; i < r.Rows; i++)
                {
                    object row = Copy(r.Cls[i], r.Row[i]);
                    if (row == null) continue;
                    bool food = r.Cls[i] == FarObjClasses.CFood;
                    int level = food ? ((FarObjClasses.FoodRow)row).Stage : ((FarObjClasses.TrashRow)row).Age;
                    sCap.Clear();
                    FarObjClasses.Cap = sCap;
                    FarObjApply.Step(r.Cls[i], row, r.Tune[i], lot, to);
                    FarObjClasses.Cap = cap;
                    // at[k]: tick the object reached level k (the park for the level it had); one edge per level step
                    long[] at = { -1, -1, -1 };
                    for (int k = 0; k <= Math.Min(level, 2); k++) at[k] = r.ParkStart;
                    for (int k = 0; k < sCap.Count && level + 1 + k <= 2; k++) at[level + 1 + k] = sCap[k];
                    if (food) { if (at[1] >= 0) Add(rows, r, r.Obj[i], KFoodDisgust, at[1], FarObjClasses.NoDue); continue; }
                    if (at[1] >= 0 && level < 2) Add(rows, r, r.Obj[i], KTrashSmelly, at[1], at[2] >= 0 ? at[2] : FarObjClasses.NoDue);
                    if (at[2] >= 0) Add(rows, r, r.Obj[i], KTrashElder, at[2], FarObjClasses.NoDue);
                }
            }
            finally { FarObjClasses.Hash = h; FarObjClasses.Edges = e; FarObjClasses.Cap = cap; }
            RowsOut += rows.Count - n0;
            return rows.Count - n0;
        }

        static void Add(List<ExposureRow> rows, FarObjModel.Rec r, ulong obj, int kind, long start, long end)
        {
            if (start < r.ParkStart || end < start) Bad++;
            ExposureRow x = new ExposureRow();
            x.Obj = obj; x.Kind = kind; x.Start = start; x.End = end;
            rows.Add(x);
        }

        // A copy of a model row of a class that carries a broadcaster; null for the others (dishes, litter piles).
        static object Copy(int c, object row)
        {
            FarObjClasses.FoodRow f = row as FarObjClasses.FoodRow;
            if (c == FarObjClasses.CFood && f != null)
            {
                FarObjClasses.FoodRow x = new FarObjClasses.FoodRow();
                x.Obj = f.Obj; x.Due = f.Due; x.Stage = f.Stage; x.Mult = f.Mult; x.InFridge = f.InFridge;
                return x;
            }
            FarObjClasses.TrashRow t = row as FarObjClasses.TrashRow;
            if (c == FarObjClasses.CTrash && t != null && !t.Litter)
            {
                FarObjClasses.TrashRow x = new FarObjClasses.TrashRow();
                x.Obj = t.Obj; x.Due = t.Due; x.Age = t.Age;
                return x;
            }
            return null;
        }

        // Order-sensitive hash of a table (diag line, selftest D2).
        public static ulong Hash(ulong lot, List<ExposureRow> rows)
        {
            ulong h = 0;
            foreach (ExposureRow x in rows) h = FarObjModel.TraceMix(h, x.Start, lot, x.Obj, (ulong)x.Kind ^ (ulong)x.End << 8);
            return h;
        }

        public static void Reset() { Reads = RowsOut = Bad = 0; sCap.Clear(); }
    }
}
