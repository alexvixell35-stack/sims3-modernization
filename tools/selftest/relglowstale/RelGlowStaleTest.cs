using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of RelGlowStaleCore (docs/2134). A small model of the game's RelationshipsPanel list: OnTick adds
// the Sims whose LTR changed, then either rebuilds (Repopulate: glow for every listed id, list kept) or shows the glows and
// clears the list. The fix runs after each Repopulate.
static class RelGlowStaleTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    sealed class Panel
    {
        public List<ulong> List = new List<ulong>();
        public Dictionary<ulong, int> Glows = new Dictionary<ulong, int>();
        public bool On;
        void Glow(ulong id) { int n; Glows.TryGetValue(id, out n); Glows[id] = n + 1; }
        public void Repopulate()
        {
            foreach (ulong id in new List<ulong>(new HashSet<ulong>(List))) Glow(id);  // rows: one glow per listed Sim
            RelGlowStaleCore.AfterRepopulate(On, List);
        }
        // OnTick: changed ids added; rebuild when something else changed too (new relationship, new talked-to Sim)
        public void Tick(ulong[] changed, bool rebuild)
        {
            foreach (ulong id in changed) List.Add(id);
            if (rebuild) { Repopulate(); return; }
            if (changed.Length == 0) return;
            foreach (ulong id in changed) Glow(id);
            List.Clear();
        }
        public int G(ulong id) { int n; Glows.TryGetValue(id, out n); return n; }
    }

    static Panel Run(bool on)
    {
        Panel p = new Panel { On = on };
        p.Tick(new ulong[] { 7 }, true);   // first chat with Sim 7: LTR changed + new talked-to Sim -> rebuild
        p.Repopulate();                    // filter click
        p.Repopulate();                    // a visitor arrives
        p.Tick(new ulong[0], true);        // a new acquaintance -> rebuild
        p.Tick(new ulong[] { 9 }, false);  // Sim 9's LTR changes, nothing else: glow + clear (the game's own path)
        p.Repopulate();
        return p;
    }

    static void Main()
    {
        Panel off = Run(false), on = Run(true);
        Check(off.G(7) == 4, "model: off, Sim 7 glows again on every rebuild (EA bug), got " + off.G(7));
        Check(on.G(7) == 1, "on: Sim 7 glows once, got " + on.G(7));
        Check(off.G(9) == 1 && on.G(9) == 1, "the no-rebuild path is the game's own in both arms");
        Check(on.List.Count == 0, "on: list empty after the passes");

        List<ulong> l = new List<ulong> { 1, 2, 2 };
        Check(RelGlowStaleCore.AfterRepopulate(false, l) == 0 && l.Count == 3, "switch off: list untouched");
        Check(RelGlowStaleCore.AfterRepopulate(true, l) == 3 && l.Count == 0, "switch on: 3 ids dropped (duplicates counted)");
        Check(RelGlowStaleCore.AfterRepopulate(true, l) == 0, "empty list: nothing counted");
        Check(RelGlowStaleCore.AfterRepopulate(true, null) == 0, "null list (field read failed): nothing done");

        Console.WriteLine(sFails == 0 ? "relglowstale selftest: ok" : "relglowstale selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
