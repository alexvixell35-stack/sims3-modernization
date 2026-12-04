// FO-6 named models (mods/ts3fixes/src/FarObjClasses.cs, docs/358 §11). Per class: golden vector over 30 sim days,
// D2 (same inputs twice: same edge hash), D5 (one Eval at t equals the model stepped hour by hour, for 1, 3 and 30 days)
// and a mutation the golden vector must catch (FarObjClasses.Mutate).
using System;
using Ts3Fixes;

static class FarObjClassTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }
    const ulong kLot = 6493412208435789842UL, kObj = 1111198233795652UL;
    const long D = FarObjClasses.TicksPerDay, H = FarObjClasses.TicksPerHour, T0 = 10 * D;
    static long Mn(long m) { return FarObjClasses.Min(m); }
    static ulong Seed(ulong obj) { return FarObjModel.SeedObj(0x9c41d2e07b53a611UL, kLot, obj, FarObjModel.ModelVersion); }

    // The edge hash runs in evaluation order: one object's edges are in tick order, so a two-row scenario evaluates its
    // rows one after the other (the (tick, lot, object) sort of docs/350 §13.1 is FO-7's go-near log).
    // One scenario: a fresh row, evaluated from T0 to T0 + days in `steps` equal pieces; row summary + edge count and hash.
    delegate string Scenario(int days, int steps);
    static long[] Cuts(int days, int steps) { long[] c = new long[steps]; for (int i = 0; i < steps; i++) c[i] = T0 + days * D * (i + 1) / steps; return c; }
    static string Tail() { return " e" + FarObjClasses.Edges + " h" + FarObjClasses.Hash.ToString("x16"); }

    static string Plant(int days, int steps)
    {
        FarObjClasses.PlantRow r = new FarObjClasses.PlantRow(); r.Obj = kObj; r.Seed = Seed(kObj); r.Stage = 2; r.Alive = false; r.Due = T0 + Mn(307);
        long[] ht = { T0 + 20 * D, T0 + 23 * D }; int[] hv = { 1, 0 };
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalPlant(r, new FarObjClasses.PlantTune(), ht, hv, 2, kLot, c);
        return "stage " + r.Stage + " alive " + r.Alive + " dormant " + r.Dormant + " yield " + r.Yield + " q " + r.Qual[0] + "/" + r.Qual[1] + "/" + r.Qual[2] + " days " + r.Days + " harv " + r.HarvDue + " end " + r.EndAt + Tail();
    }
    static string Spawner(int days, int steps)
    {
        FarObjClasses.SpawnerRow r = new FarObjClasses.SpawnerRow(); r.Obj = kObj; r.Seed = Seed(kObj); r.Pre = 2; r.Due = T0 + Mn(60);
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalSpawner(r, 5, 30, 180, 900000, 180, kLot, c);
        return "pre " + r.Pre + " new " + r.New + " del " + r.DeleteArmed + " due " + r.Due + Tail();
    }
    static string Flower(int days, int steps)
    {
        FarObjClasses.FlowerRow a = new FarObjClasses.FlowerRow(), b = new FarObjClasses.FlowerRow();
        a.Obj = kObj; a.Due = T0 + 10 * D; a.Jitter = Mn(3 * 1440 + 7); a.At = T0;
        b.Obj = kObj + 1; b.Due = T0 + 6 * D; b.Jitter = Mn(2 * 1440); b.At = T0;
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalFlower(a, T0 + 5 * D, kLot, c);
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalFlower(b, FarObjClasses.NoDue, kLot, c);
        return "a " + a.Phase + " " + a.Due + " b " + b.Phase + " " + b.Due + Tail();
    }
    static string Food(int days, int steps)
    {
        FarObjClasses.FoodRow a = new FarObjClasses.FoodRow(), b = new FarObjClasses.FoodRow();
        a.Obj = kObj; a.Due = T0 + Mn(480); a.InFridge = true; a.Mult = 10;
        b.Obj = kObj + 1; b.Stage = 1; b.Due = T0 + Mn(100);
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalFood(a, 480, kLot, c);
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalFood(b, 480, kLot, c);
        return "a " + a.Stage + " " + a.Due + " b " + b.Stage + " " + b.Due + Tail();
    }
    static string Dish(int days, int steps)
    {
        FarObjClasses.DishRow r = new FarObjClasses.DishRow(); r.Obj = kObj; r.Due = T0 + Mn(45);
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalDish(r, kLot, c);
        return "dirty " + r.Dirty + " due " + r.Due + Tail();
    }
    static string Trash(int days, int steps)
    {
        FarObjClasses.TrashRow a = new FarObjClasses.TrashRow(), b = new FarObjClasses.TrashRow();
        a.Obj = kObj; a.Due = T0 + Mn(30); b.Obj = kObj + 1; b.Litter = true; b.Due = T0 + Mn(60);
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalTrash(a, 90, kLot, c);
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalTrash(b, 90, kLot, c);
        return "a " + a.Age + " " + a.Due + " b " + b.Age + " " + b.Due + Tail();
    }
    static string Spot(int days, int steps)
    {
        FarObjClasses.SpotRow r = new FarObjClasses.SpotRow(); r.Obj = kObj; r.At = T0 + 3 * H;
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalSpot(r, 360, 720, 1080, kLot, c);
        return "active " + r.Active + " depl " + r.Depl + Tail();
    }
    static string Tree(int days, int steps)
    {
        FarObjClasses.TreeRow r = new FarObjClasses.TreeRow(); r.Obj = kObj; r.Seed = Seed(kObj); r.Arr = new int[] { 1, 2, 3, 4, 5 }; r.Due = T0 + Mn(100);
        foreach (long c in Cuts(days, steps)) FarObjClasses.EvalTree(r, 1440, 5, 20, 4, kLot, c);
        return "next " + r.Next + " idx " + r.Idx + " arr " + string.Join(",", Array.ConvertAll(r.Arr, x => x.ToString())) + " due " + r.Due + Tail();
    }

    // FO-9 read of EA's setters (docs/handoff/fo8-fo9-1204.md): the five FO-6 model bugs plus the mushroom yield gate.
    // Each case fails on the FO-6 model.
    static FarObjClasses.PlantRow Harv(int yield, int lifeUsed, bool alive)
    {
        FarObjClasses.PlantRow r = new FarObjClasses.PlantRow(); r.Obj = kObj; r.Seed = Seed(kObj); r.Stage = 5; r.Yield = yield; r.LifeUsed = lifeUsed; r.Alive = alive; r.Due = T0;
        return r;
    }
    static void ModelFixes()
    {
        FarObjClasses.Reset();
        FarObjClasses.PlantTune grow = new FarObjClasses.PlantTune(), still = new FarObjClasses.PlantTune();
        grow.GrowPpm = 1000000; still.GrowPpm = 0;
        long f = T0 + 1;  // the first daily fire
        // 1. Tree: EA's GetInt(3) is 0..3, so a reshuffle can put the old 4th fruit first
        bool fourth = false;
        for (ulong o = 0; o < 64 && !fourth; o++)
        {
            FarObjClasses.TreeRow t = new FarObjClasses.TreeRow(); t.Obj = kObj + o; t.Seed = Seed(kObj + o); t.Arr = new int[] { 1, 2, 3, 4, 5 }; t.Idx = 5; t.Due = T0;
            FarObjClasses.EvalTree(t, 1440, 0, 20, 4, kLot, f);
            fourth = t.Next == 4;
        }
        Check(fourth, "fix 1: tree reshuffle draws 0..3 (GetInt(3) inclusive)");
        // 2. revived while in Harvest: Mature
        FarObjClasses.PlantRow p = Harv(0, 0, false);
        FarObjClasses.EvalPlant(p, still, null, null, 0, kLot, f);
        Check(p.Alive && p.Stage == 4, "fix 2: a plant revived in Harvest goes to Mature (stage " + p.Stage + ")");
        // 3. harvest quality: + region boost (Great 0.1) + Green Thumb 0.1
        p = new FarObjClasses.PlantRow(); p.Obj = kObj; p.Seed = Seed(kObj); p.Stage = 4; p.Due = T0; p.Boost = 10; p.GreenThumb = true;
        FarObjClasses.EvalPlant(p, grow, null, null, 0, kLot, f);
        int qs = 0; for (int i = 0; i < p.Yield; i++) { qs += p.Qual[i]; Check(p.Qual[i] >= 310 && p.Qual[i] <= 330, "fix 3: quality " + p.Qual[i] + " in 320 +- 10"); }
        Check(p.Stage == 5 && p.Yield > 0 && qs > 310 * p.Yield, "fix 3: harvest quality takes the region boost and the Green Thumb bonus");
        // 4. delete with no items ends at once
        p = Harv(0, 0, true);
        FarObjClasses.EvalPlant(p, grow, null, null, 0, kLot, f);
        Check(p.Stage == 4 && p.EndAt == FarObjClasses.NoDue, "fix 4: a delete with no items ends on its tick (stage " + p.Stage + ")");
        // 5. lifetime spent: barren and dead, stays in Harvest; the next day's revive keeps it there
        p = Harv(2, 10, true);
        FarObjClasses.EvalPlant(p, grow, null, null, 0, kLot, f + Mn(2));
        Check(p.Barren && !p.Alive && p.Stage == 5, "fix 5: lifetime spent: barren and dead");
        FarObjClasses.EvalPlant(p, grow, null, null, 0, kLot, f + FarObjClasses.TicksPerDay);
        Check(p.Barren && p.Alive && p.Stage == 5 && p.Days == 2, "fix 5: a barren plant revives in Harvest and stays there");
        // 5b. a spent mushroom grows no mushrooms (GetYield gates the count)
        FarObjClasses.PlantTune shroom = new FarObjClasses.PlantTune(); shroom.GrowPpm = 1000000; shroom.Mycelium = 1;
        p = new FarObjClasses.PlantRow(); p.Obj = kObj; p.Seed = Seed(kObj); p.Stage = 4; p.Due = T0; p.LifeUsed = 10; p.ShroomYield = 3;
        FarObjClasses.EvalPlant(p, shroom, null, null, 0, kLot, f);
        Check(p.Stage == 5 && p.Yield == 0, "fix 5b: a spent mushroom yields " + p.Yield + ", want 0");
        FarObjClasses.Reset();
    }

    static string Run(Scenario s, int days, int steps, int mutate) { FarObjClasses.Reset(); FarObjClasses.Mutate = mutate; string r = s(days, steps); FarObjClasses.Reset(); return r; }

    static void Class(int c, Scenario s, string gold)
    {
        string n = FarObjClasses.Names[c], g = Run(s, 30, 1, 0);
        if (g != gold) Console.WriteLine("GOLD " + n + ": " + g);
        Check(g == gold, n + ": golden vector, 30 days");
        Check(Run(s, 30, 1, 0) == g, n + ": D2, same inputs twice give the same hash");
        foreach (int d in new int[] { 1, 3, 30 }) Check(Run(s, d, 1, 0) == Run(s, d, d * 24, 0), n + ": D5, lazy equals stepped hourly, " + d + " days");
        Check(Run(s, 30, 1, c) != gold, n + ": the mutation is caught");
        Check(FarObjClasses.Built(c) && FarObjClasses.ClassOf(n) == c, n + ": built and mapped");
    }

    public static int Run()
    {
        ModelFixes();
        // Re-pinned 2026-12-04 (FO-9 model fixes): FarObjModel.ModelVersion 1 -> 2 (a changed model bumps it) changes every
        // seed, so Plant, ObjectSpawner and Tree draw new values; on top, Plant quality takes the Good region's +0.05 (fix 3)
        // and Tree EA's 0..3 reshuffle draws (fix 1). The closed-form classes draw nothing: unchanged.
        Class(FarObjClasses.CPlant, Plant, "stage 5 alive True dormant False yield 2 q 306/297/0 days 27 harv 2195363 end 9223372036854775807 e35 h1f971a5e20b295b0");
        Class(FarObjClasses.CSpawner, Spawner, "pre 0 new 5 del True due 2165590 e291 hb52aed703540a51e");
        Class(FarObjClasses.CWildflower, Flower, "a 2 9223372036854775807 b 2 9223372036854775807 e4 h5b6d41a5a6a00202");
        Class(FarObjClasses.CFood, Food, "a 4 9223372036854775807 b 4 9223372036854775807 e7 h3f27b777cd182478");
        Class(FarObjClasses.CDish, Dish, "dirty True due 9223372036854775807 e1 hdbaf0d493cb4353c");
        Class(FarObjClasses.CTrash, Trash, "a 2 9223372036854775807 b 1 9223372036854775807 e3 h36ec8e552d7e34f7");
        Class(FarObjClasses.CFishingSpot, Spot, "active False depl True e119 h8b98d4abfde453b3");
        Class(FarObjClasses.CTree, Tree, "next 4 idx 5 arr 2,5,1,3,4 due 2163780 e30 ha602d8097bcc0276");
        // HarvestPlant runs inside the plant model (its entry is the plant's stage change): its edges are in Plant's vector
        Check(FarObjClasses.Built(FarObjClasses.CHarvest) && FarObjClasses.ClassOf("HarvestPlant") == FarObjClasses.CHarvest, "HarvestPlant built and mapped");
        Check(!FarObjClasses.Built(FarObjClasses.CFishTank) && !FarObjClasses.Built(FarObjClasses.CFire) && FarObjClasses.ClassOf("Sim") == FarObjClasses.None, "unbuilt classes and unknown types");
        ulong v = FarObjClasses.Vector();
        if (v != FarObjClasses.kVector) Console.WriteLine("GOLD vector: " + v.ToString("x16"));
        Check(v == FarObjClasses.kVector && FarObjClasses.Edges == 0 && FarObjClasses.Hash == 0, "in-game vector (FarParkCheck models) pinned, edge log untouched");
        Check(FarObjModel.TraceMix(0, 1834200, kLot, 0, 3 << 12 | 2 << 8 | 5) == FarObjModel.M(FarObjModel.M(FarObjModel.M(1834200UL) ^ kLot) ^ (3 << 12 | 2 << 8 | 5)), "trace: a lot line hashes as FO-4's");
        Console.WriteLine("farobj classes: " + FarObjClasses.BuiltCount + " built, " + (fails == 0 ? "ok" : fails + " failed"));
        return fails;
    }
}
