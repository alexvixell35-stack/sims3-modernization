using System;

namespace Ts3Fixes
{
    // docs/385 §9 / docs/410 §7 item 3 (far-stack step 3): FO-6 as a check-only oracle for the clouding page-in catch-up.
    // Dalexlol's FO-6 named models (FarObjClasses.cs, from public PR #977) predict where a PreparedFood, ServingContainer or
    // TrashPile timer chain stands after a span with no Sim on the lot. At page-in the oracle advances the model row read
    // before the catch-up to the page-in clock and compares the predicted state with the state EA's objects hold after
    // our catch-up (CxRun). It writes nothing: the model runs on a copy, the edge hash / count it bumps are put back.
    // Pure: no EA types, compiled into tools/selftest/fo6oracle.
    public static class Fo6OracleCore
    {
        // predicted state of one row at tick `to`: food spoil stage 0-4, dish dirty 0/1, trash age 0-2; -1 = no model
        public static int Far(int cls, object row, int tune, long to)
        {
            ulong h = FarObjClasses.Hash; int e = FarObjClasses.Edges;   // the model's edge trace is far-stack state: left as found
            try
            {
                if (cls == FarObjClasses.CFood) { FarObjClasses.FoodRow f = row as FarObjClasses.FoodRow; if (f == null) return -1; FarObjClasses.EvalFood(f, tune, 0, to); return f.Stage; }
                if (cls == FarObjClasses.CDish) { FarObjClasses.DishRow d = row as FarObjClasses.DishRow; if (d == null) return -1; FarObjClasses.EvalDish(d, 0, to); return d.Dirty ? 1 : 0; }
                if (cls == FarObjClasses.CTrash) { FarObjClasses.TrashRow t = row as FarObjClasses.TrashRow; if (t == null || t.Litter) return -1; FarObjClasses.EvalTrash(t, tune, 0, to); return t.Age; }
                return -1;
            }
            finally { FarObjClasses.Hash = h; FarObjClasses.Edges = e; }
        }

        // the classes the oracle checks (FO-6 classes with a closed form and an EA state we can read back after the catch-up)
        public static bool Checks(int cls) { return cls == FarObjClasses.CFood || cls == FarObjClasses.CDish || cls == FarObjClasses.CTrash; }

        // null = equal; else the diff line (ours and far in the class's own units, diff = ours - far)
        public static string Line(ulong lot, int cls, ulong obj, int ours, int far)
        {
            if (ours == far) return null;
            return "fo6-oracle: lot=0x" + lot.ToString("X16") + " class=" + FarObjClasses.Names[cls] + " obj=0x" + obj.ToString("X16")
                + " ours=" + ours + " far=" + far + " diff=" + (ours - far);
        }

        // one summary per checked page-in
        public static string Sum(ulong lot, int rows, int equal, int differ, int refused)
        {
            return "fo6-oracle: lot=0x" + lot.ToString("X16") + " rows=" + rows + " equal=" + equal + " differ=" + differ + " refused=" + refused;
        }
    }
}
