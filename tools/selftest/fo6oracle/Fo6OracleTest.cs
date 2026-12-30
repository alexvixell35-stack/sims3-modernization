using System;
using Ts3Fixes;

// Offline cases of the FO-6 page-in oracle (mods/ts3fixes/src/FarFo6OracleCore.cs, docs/385 §9).
static class Fo6OracleTest
{
    static int fails;
    static void Eq(object want, object got, string what)
    {
        if (!object.Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + ", got " + got); }
    }
    static FarObjClasses.FoodRow Food(long due, int stage) { FarObjClasses.FoodRow f = new FarObjClasses.FoodRow(); f.Due = due; f.Stage = stage; return f; }

    static int Main()
    {
        const int F = FarObjClasses.CFood, D = FarObjClasses.CDish, T = FarObjClasses.CTrash;
        const ulong lot = 0x6C11003475223B90UL, obj = 0xA1UL;
        // food: due 1000, 480 min a stage (18000 ticks): fires at 1001 (Bad) and 19002 (Foul); 37003 is past 20000
        Eq(2, Fo6OracleCore.Far(F, Food(1000, 0), 480, 20000), "food two stages in the span");
        Eq(0, Fo6OracleCore.Far(F, Food(1000, 0), 480, 1000), "food: fire is due + 1, none at due");
        Eq(4, Fo6OracleCore.Far(F, Food(1000, 2), 480, 10000000), "food stops at Horrifying");
        // agree: our catch-up left stage 2 where the model says 2 -> no line
        Eq(null, Fo6OracleCore.Line(lot, F, obj, 2, Fo6OracleCore.Far(F, Food(1000, 0), 480, 20000)), "agree: no diff line");
        // known delta: a GC-9 once-fire gives one stage where the model gives two -> diff -1
        Eq("fo6-oracle: lot=0x6C11003475223B90 class=PreparedFood obj=0x00000000000000A1 ours=1 far=2 diff=-1",
            Fo6OracleCore.Line(lot, F, obj, 1, Fo6OracleCore.Far(F, Food(1000, 0), 480, 20000)), "once-fire delta reported");
        // dish: one AddDirtyCallback
        FarObjClasses.DishRow d = new FarObjClasses.DishRow(); d.Due = 500;
        Eq(1, Fo6OracleCore.Far(D, d, 0, 600), "dish dirty after its due");
        FarObjClasses.DishRow d2 = new FarObjClasses.DishRow(); d2.Due = 500;
        Eq(0, Fo6OracleCore.Far(D, d2, 0, 500), "dish clean at its due");
        Eq("fo6-oracle: lot=0x6C11003475223B90 class=ServingContainer obj=0x00000000000000A1 ours=0 far=1 diff=-1",
            Fo6OracleCore.Line(lot, D, obj, 0, 1), "dish left clean is reported");
        // trash: Fresh -> Old at due + 1, Ancient 480 min later
        FarObjClasses.TrashRow t = new FarObjClasses.TrashRow(); t.Due = 100;
        Eq(2, Fo6OracleCore.Far(T, t, 480, 100 + 1 + 18000 + 1), "trash Old then Ancient");
        FarObjClasses.TrashRow t2 = new FarObjClasses.TrashRow(); t2.Due = 100;
        Eq(1, Fo6OracleCore.Far(T, t2, 480, 100 + 1 + 18000), "trash one tick before Ancient");
        FarObjClasses.TrashRow lit = new FarObjClasses.TrashRow(); lit.Due = 100; lit.Litter = true;
        Eq(-1, Fo6OracleCore.Far(T, lit, 480, 1000000), "litter is not checked");
        // no model / wrong row
        Eq(-1, Fo6OracleCore.Far(FarObjClasses.CPlant, Food(0, 0), 480, 1000), "plant not checked");
        Eq(-1, Fo6OracleCore.Far(F, d, 480, 1000), "wrong row type");
        Eq(true, Fo6OracleCore.Checks(F) && Fo6OracleCore.Checks(D) && Fo6OracleCore.Checks(T), "checked classes");
        Eq(false, Fo6OracleCore.Checks(FarObjClasses.CFishingSpot) || Fo6OracleCore.Checks(FarObjClasses.CPlant) || Fo6OracleCore.Checks(FarObjClasses.None), "unchecked classes");
        // check-only: the far stack's edge trace is left as found
        FarObjClasses.Hash = 0x1234UL; FarObjClasses.Edges = 7;
        Fo6OracleCore.Far(F, Food(1000, 0), 480, 20000);
        Eq(0x1234UL, FarObjClasses.Hash, "edge hash restored"); Eq(7, FarObjClasses.Edges, "edge count restored");
        Eq("fo6-oracle: lot=0x6C11003475223B90 rows=3 equal=1 differ=1 refused=1", Fo6OracleCore.Sum(lot, 3, 1, 1, 1), "summary line");
        Console.WriteLine(fails == 0 ? "fo6oracle: all cases pass" : "fo6oracle: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
