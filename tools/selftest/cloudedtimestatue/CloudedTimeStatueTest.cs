using System;
using Ts3Fixes;

// Self-check of the clouded time-statue hold (mods/ts3fixes/src/CloudedTimeStatueCore.cs, docs/370 §72).
// A small model of one statue (EA's BuildStatue as read in the 1.67 scripts: create when no task pending and another Sim, else
// re-add the proxy interaction) runs vanilla and clouded sequences; the end states must be equal.
static class CloudedTimeStatueTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    class Statue { public ulong Shown; public bool Sculpture; public int Proxies; public int Creates; }

    // EA's BuildStatue on a live statue (create runs at once: our replay calls it synchronously, EA one pass later)
    static void EaBuild(Statue s, ulong holder)
    {
        if (CloudedTimeStatueCore.Create(false, holder, s.Shown)) { s.Shown = holder; s.Sculpture = true; s.Proxies = 1; s.Creates++; }
        else if (s.Sculpture) s.Proxies++;
    }
    // EA's pass on one statue: an unresolvable holder (0 here, or resolvable=false) is skipped
    static void EaPass(Statue s, ulong holder, bool resolvable) { if (holder != 0 && resolvable) EaBuild(s, holder); }
    // a load from the save: sculpture and shown Sim kept, runtime interactions not
    static Statue Reload(Statue s) { return new Statue { Shown = s.Shown, Sculpture = s.Sculpture, Proxies = 0 }; }
    // our page-in replay (CtsReplay): world-file statue, holder of the last pass (or of the load)
    static void Replay(Statue s, ulong holder, bool resolvable, int passes)
    {
        if (!CloudedTimeStatueCore.Replay(true, true, true, holder, s.Sculpture, false) || !resolvable) return;
        EaBuild(s, holder);
        s.Proxies = 0;
        for (int i = 0; i < CloudedTimeStatueCore.ProxiesAfterReplay(passes); i++) EaBuild(s, holder);
    }
    static bool Same(Statue a, Statue b) { return a.Shown == b.Shown && a.Sculpture == b.Sculpture && a.Proxies == b.Proxies; }

    static int Main()
    {
        // row bits: every type survives the row, pick rows and unread rows hold none, no overlap with the lever 3c / houseboat bits
        uint all = 0;
        for (int t = 1; t <= CloudedTimeStatueCore.kMaxType; t++)
        {
            uint b = CloudedTimeStatueCore.TypeBit(t);
            Check(b != 0 && (all & b) == 0, "type bit " + t + " unique");
            all |= b;
            uint ext = 0x10u | CloudedTimeStatueCore.Row(b);
            Check(CloudedTimeStatueCore.RowMask(ext) == b, "row round trip type " + t);
        }
        Check(CloudedTimeStatueCore.RowMask(0x10u | CloudedTimeStatueCore.Row(all)) == all, "row keeps all five types");
        Check(CloudedTimeStatueCore.TypeBit(0) == 0 && CloudedTimeStatueCore.TypeBit(6) == 0, "Undefined / Count are no types");
        Check(CloudedTimeStatueCore.RowMask(0x20u | (12345u << 8)) == 0, "pick row cost is no statue mask");
        Check(CloudedTimeStatueCore.RowMask(~0u) == 0 && CloudedTimeStatueCore.RowMask(0) == 0, "unread / empty row");
        Check((CloudedTimeStatueCore.kMaskBits & 0xFFu) == 0, "mask clear of houseboat unit + lever 3c bits");
        Check(CloudedTimeStatueCore.kRowPick == CloudedWorldTypes.kRowPick, "pick bit equals lever 3c");

        // mark: pin lifted only unused, off pick lots, known type
        Check(CloudedTimeStatueCore.Pin(false, 1, false) == null, "free statue lifted");
        Check(CloudedTimeStatueCore.Pin(false, 1, true) == CloudedTimeStatueCore.kPinUsed, "household / selected / unknown user refuses");
        Check(CloudedTimeStatueCore.Pin(true, 1, false) == CloudedTimeStatueCore.kPinPickLot, "pick lot keeps the pin");
        Check(CloudedTimeStatueCore.Pin(false, 0, false) != null, "unknown type keeps the pin");

        Check(!CloudedTimeStatueCore.Create(true, 7, 0) && CloudedTimeStatueCore.Create(false, 7, 0) && !CloudedTimeStatueCore.Create(false, 7, 7), "EA create branch");
        // replay gate
        Check(CloudedTimeStatueCore.Replay(true, true, true, 7, false, false), "unbuilt statue replays");
        Check(!CloudedTimeStatueCore.Replay(true, true, true, 7, true, false), "built statue left to EA");
        Check(!CloudedTimeStatueCore.Replay(true, true, true, 7, false, true), "pending create left alone");
        Check(!CloudedTimeStatueCore.Replay(true, true, true, 0, false, false), "no holder: EA skips it too");
        Check(!CloudedTimeStatueCore.Replay(true, true, false, 7, false, false), "unknown holders");
        Check(!CloudedTimeStatueCore.Replay(false, true, true, 7, false, false) && !CloudedTimeStatueCore.Replay(true, false, true, 7, false, false), "off / not future");
        Check(CloudedTimeStatueCore.PageInOnChange(true, 7, 8) && !CloudedTimeStatueCore.PageInOnChange(true, 7, 7) && !CloudedTimeStatueCore.PageInOnChange(false, 7, 8), "holder change pages in");

        // active (built): arrival pass while born, page-in later == vanilla pass on the live statue
        Statue v = new Statue(); EaPass(v, 7, true);
        Statue c = new Statue(); Replay(c, 7, true, 1);
        Check(Same(v, c) && c.Creates == 1, "active: pass while born, page-in equal");
        // BuildTimeStatues again (debug call / next pass) on both: still equal, no extra create
        EaPass(v, 7, true); EaPass(c, 7, true);
        Check(Same(v, c) && c.Creates == 1, "second BuildTimeStatues: equal, no duplicate create");
        // born through two passes (arrival + a debug BuildTimeStatues), then paged in == vanilla's two calls on the live statue
        v = new Statue(); EaPass(v, 7, true); EaPass(v, 7, true);
        c = new Statue(); Replay(c, 7, true, 2);
        Check(Same(v, c) && v.Proxies == 2 && c.Creates == 1, "two passes while born: equal");
        // page-in before the pass: replay, then EA's pass on the live statue == vanilla's one pass
        v = new Statue(); EaPass(v, 7, true);
        c = new Statue(); Replay(c, 7, true, 0); EaPass(c, 7, true);
        Check(Same(v, c) && v.Proxies == 1 && c.Creates == 1, "page-in before the pass: one create, one proxy");
        // holder changed between the pre-pass page-in and the pass: EA rebuilds on both sides
        v = new Statue(); EaPass(v, 8, true);
        c = new Statue(); Replay(c, 7, true, 0); EaPass(c, 8, true);
        Check(Same(v, c), "holder changed before the pass: equal");
        // save -> reload, lot born through it: vanilla loads the built statue without proxy; replay matches
        v = new Statue(); EaPass(v, 7, true); v = Reload(v);
        c = new Statue(); Replay(c, 7, true, 0);
        Check(Same(v, c), "reload: page-in equal to the loaded statue");
        // re-cloud stand-in: paged in, saved, reloaded with the lot live == vanilla
        c = new Statue(); Replay(c, 7, true, 1); c = Reload(c);
        Check(Same(v, c), "paged in, saved, reloaded: equal");

        // inactive (unbuilt): holder unresolvable or none
        v = new Statue(); EaPass(v, 7, false);
        c = new Statue(); Replay(c, 7, false, 1);
        Check(Same(v, c) && !c.Sculpture, "inactive: unresolvable holder stays unbuilt");
        v = new Statue(); EaPass(v, 0, true);
        c = new Statue(); Replay(c, 0, true, 1);
        Check(Same(v, c) && !c.Sculpture, "inactive: no holder stays unbuilt");
        // inactive at the pass, BuildTimeStatues later with a holder: same build on both
        EaPass(v, 7, true); EaPass(c, 7, true);
        Check(Same(v, c) && c.Creates == 1, "inactive then built: equal");

        Console.WriteLine(sFail == 0 ? "cloudedtimestatue selftest OK" : "cloudedtimestatue selftest FAILED " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}
