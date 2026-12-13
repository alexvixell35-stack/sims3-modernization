// Offline checks of HbSailCore (docs/394 §15).
using System;
using Ts3Fixes;

static class HbSailTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // gate: household first, whatever else holds; unknown scope is passed in as householdBoat / hhSimInvolved = true
        Check(HbSailCore.Gate(true, true, false, true, true, false, false, true, true) == HbSailCore.kHousehold, "household boat never sails clouded");
        Check(HbSailCore.Gate(false, true, true, false, false, true, true, false, false) == HbSailCore.kHousehold, "household answers before switches");
        Check(HbSailCore.Gate(true, false, true, true, true, false, false, true, true) == HbSailCore.kHouseholdSim, "household Sim involved refuses");
        Check(HbSailCore.Gate(false, false, false, true, true, false, false, true, true) == HbSailCore.kSwitches, "switch chain off refuses");
        Check(HbSailCore.Gate(true, false, false, false, true, false, false, true, true) == HbSailCore.kNotLive, "paused / CAS refuses");
        Check(HbSailCore.Gate(true, false, false, true, false, false, false, true, true) == HbSailCore.kSeen, "seen refuses");
        Check(HbSailCore.Gate(true, false, false, true, true, true, false, true, true) == HbSailCore.kOddSim, "odd Sim refuses");
        Check(HbSailCore.Gate(true, false, false, true, true, false, true, true, true) == HbSailCore.kDesim, "de-sim in flight refuses");
        Check(HbSailCore.Gate(true, false, false, true, true, false, false, false, true) == HbSailCore.kNoPath, "no path refuses");
        Check(HbSailCore.Gate(true, false, false, true, true, false, false, true, false) == HbSailCore.kPortTaken, "taken port refuses");
        Check(HbSailCore.Gate(true, false, false, true, true, false, false, true, true) == HbSailCore.kOk, "all clear sails");

        // path parse: good line, bad lines refused whole
        HbSailCore.Path p = HbSailCore.ParseLine("p 1A 2B 1 30 40 1.5 0 0 0 10 10 10");
        Check(p != null && p.From == 0x1A && p.To == 0x2B && p.Size == 1 && Math.Abs(p.Length - 20f) < 1e-4, "path parse + length");
        Check(HbSailCore.ParseLine("p 1A 2B 1 30 40 1.5 0 0 0") == null, "odd coordinate count refused");
        Check(HbSailCore.ParseLine("p 1A 1A 1 30 40 1.5 0 0 0 10") == null, "same port refused");
        Check(HbSailCore.ParseLine("p 1A 2B 3 30 40 1.5 0 0 0 10") == null, "size class 3 refused");
        Check(HbSailCore.ParseLine("p 1A 2B 1 30 40 1.5 0 NaN 0 10") == null, "NaN refused");
        Check(HbSailCore.ParseLine("p 1A 2B 1 30 40 x 0 0 0 10") == null, "bad number refused");
        int bad;
        var m = HbSailCore.ParseFile("# c\np 1A 2B 1 30 40 1.5 0 0 0 10\r\nbogus\n\np 2B 1A 0 1 2 0 0 0 5 0\n", out bad);
        Check(m.Count == 2 && bad == 1 && m.ContainsKey(HbSailCore.Key(0x2B, 0x1A, 0)), "file parse counts");

        // position along the path
        float x, z, h;
        HbSailCore.PointAt(p, 5f, out x, out z, out h);
        Check(Math.Abs(x) < 1e-4 && Math.Abs(z - 5f) < 1e-4 && Math.Abs(h) < 1e-4, "mid first leg, heading +z");
        HbSailCore.PointAt(p, 15f, out x, out z, out h);
        Check(Math.Abs(x - 5f) < 1e-4 && Math.Abs(z - 10f) < 1e-4 && Math.Abs(h - Math.PI / 2) < 1e-4, "mid second leg, heading +x");
        HbSailCore.PointAt(p, 99f, out x, out z, out h);
        Check(x == 30f && z == 40f && h == 1.5f, "past the end = docking slot pose");
        HbSailCore.PointAt(p, -1f, out x, out z, out h);
        Check(x == 0f && z == 0f, "before start = first point");

        // ETA and distance
        Check(Math.Abs(HbSailCore.EtaMinutes(60f, 6f) - (HbSailCore.kLeaveMinutes + 10 + HbSailCore.kDockMinutes)) < 1e-9, "eta");
        Check(HbSailCore.DistAt(5, 60f, 6f) == 0f && Math.Abs(HbSailCore.DistAt(15, 60f, 6f) - 30f) < 1e-4 && HbSailCore.DistAt(99, 60f, 6f) == 60f, "distance at time");
        Check(HbSailCore.Arrived(30, 60f, 6f) && !HbSailCore.Arrived(29.9, 60f, 6f), "arrival at eta");
        Check(HbSailCore.EtaMinutes(60f, 0f) == HbSailCore.EtaMinutes(60f, HbSailCore.kDefaultMetresPerMin), "zero speed uses the default");

        // reservation table
        var t = new HbSailCore.Table();
        Check(t.Put(1, 7) && t.Put(1, 7) && !t.Put(1, 8) && t.Get(1) == 7, "reservation: holder again ok, another refused");
        Check(!t.Put(0, 7) && !t.Put(2, 0), "zero key / holder refused");
        t.Put(3, 7); t.Put(4, 9);
        Check(t.DropHolder(7) == 2 && t.Count == 1 && t.Get(4) == 9, "drop holder");
        t.Clear(); Check(t.Count == 0, "clear");
        Check(HbSailCore.PortFree(0, 0, 0, 5) && HbSailCore.PortFree(5, 0, 5, 5), "free / own claim");
        Check(!HbSailCore.PortFree(6, 0, 0, 5) && !HbSailCore.PortFree(0, 1, 0, 5) && !HbSailCore.PortFree(0, 0, 6, 5), "taken three ways");

        // double-booking guard (EA bug fix)
        Check(HbSailCore.MayClaimGangway(0, 5, false) && HbSailCore.MayClaimGangway(5, 5, false), "empty / own gangway may be claimed");
        Check(!HbSailCore.MayClaimGangway(6, 5, false) && !HbSailCore.MayClaimGangway(0, 5, true), "second boat refused");

        // data-loss rules: page-out only with hull and gangway kept, none dropped, all left out of the page; twins delete nothing
        Check(HbSailCore.PageOut(true, true, 0, 3, 3) == HbSailCore.kPageOk, "page-out ok");
        Check(HbSailCore.PageOut(false, true, 0, 3, 3) == HbSailCore.kPageHull && HbSailCore.PageOut(true, false, 0, 3, 3) == HbSailCore.kPageGangway, "hull / gangway not kept: refused");
        Check(HbSailCore.PageOut(true, true, 1, 3, 3) == HbSailCore.kPageDrop, "boat object dropped: refused");
        Check(HbSailCore.PageOut(true, true, 0, 3, 2) == HbSailCore.kPageOmit && HbSailCore.PageOut(true, true, 0, 3, -1) == HbSailCore.kPageOmit
            && HbSailCore.PageOut(true, true, 0, 0, 0) == HbSailCore.kPageOmit, "native would write a kept object: refused");
        Check(!HbSailCore.DropUnsafe(7, 1, 2, true, true, false, 7) && !HbSailCore.DropUnsafe(7, 1, 2, false, false, false, 7), "plain object / native-only object may be written");
        Check(HbSailCore.DropUnsafe(1, 1, 2, true, true, false, 1) && HbSailCore.DropUnsafe(2, 1, 2, false, false, false, 2), "hull / gangway id with an unexpected type: refused");
        Check(HbSailCore.DropUnsafe(7, 1, 2, true, true, true, 7), "another boat: refused");
        Check(HbSailCore.DropUnsafe(7, 1, 2, true, true, false, 1), "record id and object id differ: refused");
        Check(HbSailCore.DropUnsafe(7, 1, 2, true, false, false, 7), "unreadable script object: refused");
        Check(HbSailCore.TwinHull(9, 1, 2, 9) && !HbSailCore.TwinHull(9, 1, 1, 9) && !HbSailCore.TwinHull(9, 1, 2, 8) && !HbSailCore.TwinHull(0, 1, 2, 0), "twin hull");
        Check(HbSailCore.MayUnpair(4, 4) && !HbSailCore.MayUnpair(4, 5), "only the port's own gangway unpairs");

        // H0: every renderer bit and a real move
        Check(HbSailCore.H0Follows(61, 20) && !HbSailCore.H0Follows(61, 19) && !HbSailCore.H0Follows(-1, 99), "H0 follows");
        foreach (int b in new int[] { 1, 4, 8, 16, 32 }) Check(!HbSailCore.H0Follows(61 & ~b, 99), "H0 needs bit " + b);

        // seen save: wait with a cap, then snap; unseen finishes now
        Check(HbSailCore.SavePolicy(false, 50, 0) == HbSailCore.kSaveFinish, "unseen finishes");
        Check(HbSailCore.SavePolicy(true, 10, 0) == HbSailCore.kSaveWait, "seen, docks soon: wait");
        Check(HbSailCore.SavePolicy(true, 10, 25) == HbSailCore.kSaveSnap, "seen, cap would pass: snap");
        Check(HbSailCore.SavePolicy(true, 100, 0) == HbSailCore.kSaveSnap, "seen, long trip: snap");
        Check(HbSailCore.SavePolicy(true, 0, 0) == HbSailCore.kSaveFinish, "seen but docked: finish");

        // stand-in alarm odds
        Check(HbSailCore.Fires(0.149f, HbSailCore.kDailyChance) && !HbSailCore.Fires(0.15f, HbSailCore.kDailyChance), "0.15 daily chance");
        Check(HbSailCore.NextCheckHours(0f) == 8f && HbSailCore.NextCheckHours(1f) == 20f && HbSailCore.NextCheckHours(2f) == 20f, "8-20 h window");

        Console.WriteLine(fails == 0 ? "hbsail: all checks passed" : "hbsail: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
