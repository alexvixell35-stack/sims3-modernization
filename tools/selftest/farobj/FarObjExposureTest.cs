// FO-9 self-check (mods/ts3fixes/src/FarObjExposure.cs, docs/350 §6.8 and L15, docs/358 §14): the exposure table of a
// parked lot from its skipped model rows; read only (record rows, edge hash, trace untouched); D2; a model mutation moves it.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class FarObjExposureTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }
    const ulong kLot = 91;
    const long kNow = 5000;
    static FarObjClasses.FoodRow sFood;
    static FarObjClasses.TrashRow sTrash;

    // kLot parked at kNow: a row with no model far away (bounds the park), food (21), trash (22), litter (23), dish (24).
    static FarObjModel.Rec Park(int stage, long dueFood, int age, long dueTrash)
    {
        FarObjModel.Reset(); FarHoldCore.Reset(); FarObjExposure.Reset();
        FarObjModel.Judge(kLot, 1, 0, 0, 300f, 0, false, true, 0f, 0f, 0f, 10f);
        sFood = new FarObjClasses.FoodRow(); sFood.Obj = 21; sFood.Due = dueFood; sFood.Stage = stage;
        sTrash = new FarObjClasses.TrashRow(); sTrash.Obj = 22; sTrash.Due = dueTrash; sTrash.Age = age;
        FarObjClasses.TrashRow lit = new FarObjClasses.TrashRow(); lit.Obj = 23; lit.Due = kNow + 100; lit.Litter = true;
        FarObjClasses.DishRow dish = new FarObjClasses.DishRow(); dish.Obj = 24; dish.Due = kNow + 50;
        long[] due = { kNow + 30 * FarObjClasses.TicksPerDay, dueFood, dueTrash, kNow + 100, kNow + 50 };
        bool ok = FarObjModel.Park(kLot, kNow, FarObjClasses.Min(30), due, new long[5], 5, true, true, false,
            new int[] { 0, FarObjClasses.CFood, FarObjClasses.CTrash, FarObjClasses.CTrash, FarObjClasses.CDish },
            new ulong[] { 0, 21, 22, 23, 24 }, new ulong[] { 1, 2, 3, 4, 5 }, new object[] { null, sFood, sTrash, lit, dish }, new int[] { 0, 480, 90, 0, 0 });
        Check(ok, "the lot parks with its skipped rows");
        return FarObjModel.Get(kLot);
    }

    static List<FarObjExposure.ExposureRow> Table(FarObjModel.Rec r, long to)
    {
        List<FarObjExposure.ExposureRow> l = new List<FarObjExposure.ExposureRow>();
        FarObjExposure.Build(kLot, r, to, l);
        return l;
    }
    static bool Is(FarObjExposure.ExposureRow x, ulong obj, int kind, long start, long end) { return x.Obj == obj && x.Kind == kind && x.Start == start && x.End == end; }

    public static int Run()
    {
        const long N = FarObjClasses.NoDue;
        long day = FarObjClasses.TicksPerDay, a90 = FarObjClasses.Min(90);

        // fresh food and trash: disgust from the first spoil, smelly from Old to Ancient, elder from Ancient on (a fire is due + 1,
        // so Ancient = Old fire + 90 min + 1)
        FarObjModel.Rec r = Park(0, kNow + 100, 0, kNow + 200);
        FarObjClasses.Hash = 0x1234; FarObjClasses.Edges = 7;
        int tc = FarObjModel.TraceCount;
        List<FarObjExposure.ExposureRow> t = Table(r, kNow + day);
        Check(t.Count == 3 && Is(t[0], 21, FarObjExposure.KFoodDisgust, kNow + 101, N) && Is(t[1], 22, FarObjExposure.KTrashSmelly, kNow + 201, kNow + 202 + a90)
            && Is(t[2], 22, FarObjExposure.KTrashElder, kNow + 202 + a90, N), "fresh rows: food disgust, trash smelly then elder; none for litter or dish");
        Check(sFood.Stage == 0 && sFood.Due == kNow + 100 && sTrash.Age == 0 && sTrash.Due == kNow + 200, "L15: the record's model rows are not advanced");
        Check(FarObjClasses.Hash == 0x1234 && FarObjClasses.Edges == 7 && FarObjClasses.Cap == null && FarObjModel.TraceCount == tc, "L15: edge hash, edge count, capture and trace untouched");
        Check(FarObjModel.State(kLot) == FarObjModel.FarParked && FarObjExposure.Bad == 0 && FarObjExposure.Reads == 1 && FarObjExposure.RowsOut == 3, "still parked, no bad row, counted");
        ulong h1 = FarObjExposure.Hash(kLot, t), h2 = FarObjExposure.Hash(kLot, Table(r, kNow + day));
        Check(h1 == h2 && h1 != 0, "D2: the same read twice gives the same table");

        // a horizon before the first fire: no row; a horizon between Old and Ancient: smelly still open in the table's view
        Check(Table(r, kNow + 50).Count == 0, "nothing before the first fire");
        List<FarObjExposure.ExposureRow> mid = Table(r, kNow + 300);
        Check(mid.Count == 2 && Is(mid[1], 22, FarObjExposure.KTrashSmelly, kNow + 201, N), "horizon before Ancient: smelly open");

        // spoiled food and an Old pile at the park: their rows start at the park
        r = Park(2, kNow + 400, 1, kNow + 600);
        t = Table(r, kNow + day);
        Check(t.Count == 3 && Is(t[0], 21, FarObjExposure.KFoodDisgust, kNow, N) && Is(t[1], 22, FarObjExposure.KTrashSmelly, kNow, kNow + 601)
            && Is(t[2], 22, FarObjExposure.KTrashElder, kNow + 601, N), "spoiled food and Old pile: rows from the park");

        // an Ancient pile has the elder broadcaster only; a record that is not parked has no table
        r = Park(0, N, 2, N);
        t = Table(r, kNow + day);
        Check(t.Count == 1 && Is(t[0], 22, FarObjExposure.KTrashElder, kNow, N), "Ancient pile: elder from the park, food with no timer: none");
        FarObjModel.Drop(kLot, FarObjModel.WhyGone);
        Check(Table(FarObjModel.Get(kLot), kNow + day).Count == 0 && Table(null, kNow).Count == 0, "no parked record, no rows");

        // mutation: the trash model's Ancient step one minute late must move the elder row (the table follows the model)
        r = Park(0, kNow + 100, 0, kNow + 200);
        FarObjClasses.Mutate = FarObjClasses.CTrash;
        t = Table(r, kNow + day);
        FarObjClasses.Mutate = FarObjClasses.None;
        Check(t.Count == 3 && !Is(t[2], 22, FarObjExposure.KTrashElder, kNow + 202 + a90, N), "mutation of the trash model is caught by the elder row");

        FarObjModel.Reset(); FarHoldCore.Reset(); FarObjExposure.Reset(); FarObjClasses.Reset();
        Console.WriteLine(fails == 0 ? "farobj exposure: ok" : "farobj exposure: " + fails + " failed");
        return fails;
    }
}
