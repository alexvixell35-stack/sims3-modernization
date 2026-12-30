using System;
using Ts3Fixes;

static class PetStockTest
{
    static int sBad;
    static void Is(string what, object got, object want) { if (!Equals(got, want)) { sBad++; Console.WriteLine("FAIL " + what + ": got " + (got ?? "null") + ", want " + (want ?? "null")); } }

    // has[s] = the step whose candidates exist; cc = a step whose result fails the check
    static string Run(bool healthy, int[] counts, ulong seed, int cc, int throwing, out int step)
    {
        return PetStockCore.Pick<string>(healthy, counts, seed,
            delegate(int s, int i) { if (s == throwing) throw new Exception(); return s + ":" + i; },
            delegate(int s, string made) { return s != cc; },
            delegate(int s, Exception x) { }, out step);
    }

    static string Join(System.Collections.ArrayList l) { return l == null ? null : string.Join(",", (string[])l.ToArray(typeof(string))); }

    static PetStockCore.Part Cloth(int type, uint ags, string item) { return new PetStockCore.Part { Type = type, Ags = ags, Flags = 2 | 0x200000, Item = item }; }
    static string Types(System.Collections.Generic.List<PetStockCore.Part> l) { return l == null ? null : string.Join(",", l.ConvertAll(p => p.Type.ToString()).ToArray()); }
    static string Items(System.Collections.Generic.List<PetStockCore.Part> l) { return l == null ? null : string.Join(",", l.ConvertAll(p => (string)p.Item).ToArray()); }
    static string Join(System.Collections.Generic.List<string> l) { return l == null ? null : string.Join(",", l.ToArray()); }

    static int Main()
    {
        int step;
        for (int s = 1; s <= 5; s++)
        {
            int[] c = new int[5];
            for (int k = s - 1; k < 5; k++) c[k] = 1;
            Run(false, c, 0, 0, 0, out step);
            Is("step " + s, step, s);
        }
        int[] all = { 1, 1, 1, 1, 4 };
        Is("healthy untouched", Run(true, all, 0, 0, 0, out step), null);
        Is("CC part rejected", Run(false, all, 0, 1, 0, out step), "2:0");
        Is("a throwing step goes on", Run(false, all, 0, 0, 1, out step), "2:0");
        Is("EP5 missing", Run(false, new int[5], 7, 0, 0, out step), null);
        Is("EP5 missing step", step, 0);
        int[] only5 = { 0, 0, 0, 0, 4 };
        Is("seed picks", Run(false, only5, 6, 0, 0, out step), "5:2");
        ulong seed = PetStockCore.Seed(123, 2, 3, 4);
        Is("same pet same seed", PetStockCore.Seed(123, 2, 3, 4), seed);
        Is("other pet other seed", PetStockCore.Seed(124, 2, 3, 4) != seed, true);
        PetStockCore.OkFn ok = delegate(object o) { return ((string)o)[0] == 'v'; };
        Is("valid outfits survive", Join(PetStockCore.Mend(new[] { "v1", "v2" }, "new", ok)), "v1,v2");
        Is("unreadable replaced in place", Join(PetStockCore.Mend(new[] { "x", "v2", "x" }, "new", ok)), "new,v2");
        Is("unreadable dropped", Join(PetStockCore.Mend(new[] { "x", "v2" }, null, ok)), "v2");
        Is("empty gets made", Join(PetStockCore.Mend(null, "new", ok)), "new");
        Is("nothing left", PetStockCore.Mend(new[] { "x" }, null, ok), null);
        // Sims: stock clothes. Ags: age 0x20 adult, 0x40 elder, 0x2 toddler; gender 0x1000 male, 0x2000 female
        PetStockCore.PartFn cc = delegate(PetStockCore.Part p) { return ((string)p.Item).StartsWith("cc"); };
        foreach (uint age in new uint[] { 2, 4, 8, 16, 32, 64 })
            foreach (uint gender in new uint[] { 0x1000, 0x2000 })
            {
                var pool = new System.Collections.Generic.List<PetStockCore.Part>();
                foreach (uint a in new uint[] { 2, 4, 8, 16, 32, 64 })
                    foreach (uint g in new uint[] { 0x1000, 0x2000 })
                        foreach (int type in new int[] { 4, 5, 6, 7 }) pool.Add(Cloth(type, a | g, a + "/" + g));
                for (ulong sd = 0; sd < 6; sd++)
                {
                    var got = PetStockCore.Clothes(pool, age | gender | 0x100, 2, sd << 32, cc);
                    Is("fits " + age + "/" + gender, got != null && got.TrueForAll(p => (string)p.Item == age + "/" + gender), true);
                    Is("full or top and bottom " + sd, Types(got), sd % 3 == 0 ? "4,7" : "5,6,7");
                }
            }
        const uint am = 0x20 | 0x1000, want = am | 0x100;
        var mixed = new System.Collections.Generic.List<PetStockCore.Part> { Cloth(4, am, "cc-full"), Cloth(5, am, "cc-top"), Cloth(5, am, "top"), Cloth(6, am, "bottom"), Cloth(7, am | 0x400, "dog-shoe") };
        for (ulong sd = 0; sd < 5; sd++) Is("CC never picked " + sd, Items(PetStockCore.Clothes(mixed, want, 2, sd * 0x100000101UL, cc)), "top,bottom");
        Is("top without bottom", PetStockCore.Clothes(new[] { Cloth(5, am, "top") }, want, 2, 0, cc), null);
        foreach (uint bad in new uint[] { 0, 2, 2 | 0x200000 | 0x400000, 2 | 0x200000 | 0x1000000, 4 | 0x200000 })
            Is("not from the random wardrobe " + bad, PetStockCore.Clothes(new[] { new PetStockCore.Part { Type = 4, Ags = am, Flags = bad, Item = "x" } }, want, 2, 0, cc), null);
        PetStockCore.ThrewFn quiet = delegate(int s, Exception x) { };
        Is("all donors CC: stock", PetStockCore.Dress<string>((s, i) => s == 1 ? "random" : "default", (s, m) => true, quiet, out step), "random");
        Is("no preset: default", PetStockCore.Dress<string>((s, i) => s == 1 ? null : "default", (s, m) => true, quiet, out step), "default");
        Is("default step", step, 2);
        Is("unclean or throwing random: default", PetStockCore.Dress<string>((s, i) => { if (s == 1) throw new Exception(); return "default"; }, (s, m) => true, quiet, out step), "default");
        PetStockCore.MakeFn<string> own = (i, u) => i == 2 ? null : "cat" + i;
        Is("CC swimsuit: clean Everyday stays", Join(PetStockCore.CleanCopy<string>(4, own, (i, m) => i != 1)), "cat0,cat3");
        Is("CC Everyday: not this donor", PetStockCore.CleanCopy<string>(4, own, (i, m) => i != 0), null);
        Is("EP5 part with a layer", PetStockCore.BaseGroup(0x48000001u), 0x48000000u);
        Is("top layer", PetStockCore.BaseGroup(0x48ffffffu), 0x48000000u);
        Is("CC part with a layer", PetStockCore.BaseGroup(0x0000001eu), 0u);
        Is("first failed try keeps the pet", PetStockCore.Again(1), true);
        Is("second too", PetStockCore.Again(2), true);
        Is("third is the last", PetStockCore.Again(3), false);
        Console.WriteLine("petstock: " + (sBad == 0 ? "PASS" : sBad + " FAIL"));
        return sBad == 0 ? 0 : 1;
    }
}
