using System;
using System.Collections.Generic;
using FS = Ts3Fixes.FarSimSearchCore;
using FW = Ts3Fixes.FarSimWhoCore;

static class FarSimSearchTest
{
    static int sFail, sN;
    static void Eq(object got, object want, string what) { sN++; if (!Equals(got, want)) { sFail++; Console.WriteLine("FAIL " + what + ": got " + got + ", want " + want); } }

    // a candidate list that records what was asked and built
    class Cand : FS.ICand
    {
        public bool[] May_, Fits_, Unseen_; public int[] Place_; public bool MakeOk = true;
        public List<int> Made = new List<int>(), Placed = new List<int>();
        public Cand(int n) { May_ = Fill(n, true); Fits_ = Fill(n, true); Unseen_ = Fill(n, true); Place_ = new int[n]; for (int i = 0; i < n; i++) Place_[i] = FS.PSpot; }
        static bool[] Fill(int n, bool v) { bool[] a = new bool[n]; for (int i = 0; i < n; i++) a[i] = v; return a; }
        public int Count { get { return May_.Length; } }
        public bool May(int i) { return May_[i]; }
        public bool Fits(int i) { return Fits_[i]; }
        public int Place(int i) { Placed.Add(i); return Place_[i]; }
        public bool Unseen(int i) { return Unseen_[i]; }
        public bool Make(int i) { Made.Add(i); return MakeOk; }
    }

    static bool Fits(int kind, params int[] facts) { return FS.Fits(kind, delegate(int f) { return Array.IndexOf(facts, f) >= 0; }); }

    // passes with exactly these facts; every needed one missing, and every excluded one added, fails
    static void Kind(int kind, int[] need, int[] not)
    {
        List<int> all = new List<int>(need); all.Add(FS.FOtherHousehold); all.Add(FS.FHomeWorld);
        Eq(Fits(kind, all.ToArray()), true, "kind " + kind + " fits");
        foreach (int f in all) { List<int> l = new List<int>(all); l.Remove(f); Eq(Fits(kind, l.ToArray()), false, "kind " + kind + " without fact " + f); }
        foreach (int f in not) { List<int> l = new List<int>(all); l.Add(f); Eq(Fits(kind, l.ToArray()), false, "kind " + kind + " with fact " + f); }
    }

    static int Main()
    {
        const long Gap = 100;
        int big = int.MaxValue;
        // nobody away, switch off, an NPC asks, a type not handled, enough found: EA's answer
        Eq(FS.Decide(true, 0, true, FS.KStranger, 0, 1, 500, -1, Gap), FS.AOff, "nobody away");
        Eq(FS.Decide(false, 5, true, FS.KStranger, 0, 1, 500, -1, Gap), FS.AOff, "switch off");
        Eq(FS.Decide(true, 5, false, FS.KStranger, 0, 1, 500, -1, Gap), FS.ANotHousehold, "NPC asks");
        Eq(FS.Decide(true, 5, true, FS.KNone, 0, 1, 500, -1, Gap), FS.AType, "type not handled");
        Eq(FS.Decide(true, 5, true, FS.kK, 0, 1, 500, -1, Gap), FS.AType, "type out of range");
        Eq(FS.Decide(true, 5, true, FS.KStranger, 1, 1, 500, -1, Gap), FS.AEnough, "enough");
        Eq(FS.Decide(true, 5, true, FS.KStranger, 0, 1, 500, -1, Gap), FS.ASearch, "too few");
        // rate limit: exactly one per gap, also after the clock went back
        Eq(FS.Decide(true, 5, true, FS.KStranger, 0, 1, 500, 500, Gap), FS.ALimited, "same tick");
        Eq(FS.Decide(true, 5, true, FS.KStranger, 0, 1, 599, 500, Gap), FS.ALimited, "gap - 1");
        Eq(FS.Decide(true, 5, true, FS.KStranger, 0, 1, 600, 500, Gap), FS.ASearch, "gap over");
        Eq(FS.Decide(true, 5, true, FS.KStranger, 0, 1, 10, 500, Gap), FS.ASearch, "clock went back");
        Eq(FS.Decide(true, 5, true, FS.KStranger, 0, 1, 50, 0, Gap), FS.ALimited, "last at tick 0 counts");
        int wakes = 0; long last = -1;
        for (long t = 0; t < 1000; t++) if (FS.Decide(true, 5, true, FS.KStranger, 0, 1, t, last, Gap) == FS.ASearch) { wakes++; last = t; }
        Eq(wakes, 10, "a search every tick: one wake per gap");

        Eq(FS.TooFew(FS.KStranger, 1, 3), true, "1 of 3");
        Eq(FS.TooFew(FS.KStranger, 3, 3), false, "3 of 3");
        Eq(FS.TooFew(FS.KStranger, 19, FS.kCounted), true, "max at the counted limit");
        Eq(FS.TooFew(FS.KStranger, 1, FS.kCounted + 1), false, "above it one is enough");
        Eq(FS.TooFew(FS.KStranger, 1, big), false, "all asked, one found");
        Eq(FS.TooFew(FS.KStranger, 0, big), true, "all asked, none found");
        Eq(FS.TooFew(FS.KStranger, 0, 0), true, "max 0, none");
        Eq(FS.TooFew(FS.KStranger, 1, 0), false, "max 0, one");
        Eq(FS.TooFew(FS.KSpecific, 1, 3), false, "a named Sim is one Sim");
        Eq(FS.TooFew(FS.KSpecific, 0, 3), true, "named Sim missing");

        // household, selected and unknown scope arrive as player = true
        Eq(FS.MayWake(false, false, true), true, "NPC without a body");
        Eq(FS.MayWake(true, false, true), false, "household, selected or unknown");
        Eq(FS.MayWake(false, true, true), false, "has a body");
        Eq(FS.MayWake(false, false, false), false, "deleted description");
        Eq(FS.LiveLine(0x1AUL), "farsimsearch: 0x000000000000001A made live", "proof line");

        // place: never one that pages a lot in
        Eq(FS.Place(false, false, false, false, false), FS.PSpot, "own spot, lot in");
        Eq(FS.Place(false, true, false, false, false), FS.PSpot, "placeholder, lot in");
        Eq(FS.Place(false, false, true, true, false), FS.PFootpath, "lot out: footpath");
        Eq(FS.Place(false, false, true, false, false), FS.PPageIn, "lot out, no footpath");
        Eq(FS.Place(false, false, true, true, true), FS.PPageIn, "footpath on a lot that is out");
        Eq(FS.Place(false, true, true, true, false), FS.PPageIn, "placeholder on a lot that is out");
        Eq(FS.Place(true, false, false, true, false), FS.PPageIn, "proxy home pages in wherever the Sim stands");

        int who;
        Cand c = new Cand(3);
        Eq(FS.Wake(c, out who), FS.WLive, "first fits"); Eq(who, 0, "who"); Eq(c.Made.Count, 1, "one wake per call"); Eq(c.Placed.Count, 1, "one place asked");
        c = new Cand(3); c.MakeOk = false;
        Eq(FS.Wake(c, out who), FS.WFailed, "build failed"); Eq(c.Made.Count, 1, "a failed build is the one try");
        c = new Cand(4); c.May_[0] = false; c.Fits_[1] = false; c.Place_[2] = FS.PPageIn;
        Eq(FS.Wake(c, out who), FS.WLive, "fourth"); Eq(who, 3, "player, unfit and page-in skipped"); Eq(string.Join(",", c.Placed.ConvertAll(delegate(int i) { return i.ToString(); }).ToArray()), "2,3", "no place asked for a player or unfit Sim");
        c = new Cand(2); c.May_[0] = c.May_[1] = false;
        Eq(FS.Wake(c, out who), FS.WNoFit, "only player Sims"); Eq(who, -1, "nobody"); Eq(c.Made.Count, 0, "player Sims never built");
        c = new Cand(2); c.Place_[0] = c.Place_[1] = FS.PPageIn;
        Eq(FS.Wake(c, out who), FS.WPageIn, "only with a page-in: EA's answer"); Eq(c.Made.Count, 0, "no page-in");
        c = new Cand(2); c.Unseen_[0] = c.Unseen_[1] = false;
        Eq(FS.Wake(c, out who), FS.WSeen, "only seen places"); Eq(c.Made.Count, 0, "nothing built in view");
        c = new Cand(2); c.Unseen_[0] = false; c.Place_[1] = FS.PPageIn;
        Eq(FS.Wake(c, out who), FS.WSeen, "seen wins over page-in");
        c = new Cand(2); c.Place_[0] = FS.PFootpath;
        Eq(FS.Wake(c, out who), FS.WLive, "footpath"); Eq(who, 0, "footpath who");
        c = new Cand(0);
        Eq(FS.Wake(c, out who), FS.WNoFit, "empty"); Eq(who, -1, "empty who");
        c = new Cand(50); for (int i = 0; i < 50; i++) c.Place_[i] = FS.PPageIn;
        FS.Wake(c, out who); Eq(c.Placed.Count, FS.kPlaceTries, "footpath queries bounded");

        // the Sim an accepted household opportunity names stays live
        object sim = new object(), other = new object();
        Eq(FS.Named(true, sim, null, sim), true, "target"); Eq(FS.Named(true, other, sim, sim), true, "source");
        Eq(FS.Named(true, other, other, sim), false, "other"); Eq(FS.Named(false, sim, sim, sim), false, "switch off"); Eq(FS.Named(true, null, null, null), false, "no Sim");

        int[] none = { };
        Kind(FS.KAcquaintance, new[] { FS.FChildUp, FS.FMet }, new[] { FS.FWrongLtr });
        Kind(FS.KYaAcquaintance, new[] { FS.FYaUp, FS.FMet }, new[] { FS.FWrongLtr });
        Kind(FS.KNonFriendCoworker, new[] { FS.FSchoolCoworker, FS.FStrangerOrAcquaintance }, none);
        Kind(FS.KInvitableCoworker, new[] { FS.FCoworker, FS.FInvitable }, none);
        Kind(FS.KCelebrity, new[] { FS.FCelebrity }, new[] { FS.FFriends });
        Kind(FS.KStranger, new[] { FS.FYaUp, FS.FStrangers, FS.FSkill }, none);
        Kind(FS.KJoblessStranger, new[] { FS.FYaUp, FS.FJobless, FS.FStrangers, FS.FSkill }, none);
        Kind(FS.KJobless, new[] { FS.FYaUp, FS.FJobless }, none);
        Kind(FS.KPregnant, new[] { FS.FPregnant }, new[] { FS.FWrongLtr });
        Kind(FS.KNonHouseholdAdult, new[] { FS.FYaUp, FS.FHasHome }, new[] { FS.FBlood, FS.FWrongLtr });
        Kind(FS.KRandomAdult, new[] { FS.FYaUp }, new[] { FS.FWrongLtr });
        foreach (int age in new[] { FS.FChild, FS.FTeen })
        {
            Kind(FS.KChildTeenAcquaintance, new[] { age, FS.FMet }, new[] { FS.FWrongLtr });
            Kind(FS.KChildTeen, new[] { age }, new[] { FS.FWrongLtr });
        }
        Kind(FS.KChild, new[] { FS.FChild }, new[] { FS.FWrongLtr });
        Kind(FS.KHasBoyfriend, new[] { FS.FPartnerIsMale }, none);
        Kind(FS.KHasGirlfriend, new[] { FS.FPartnerIsFemale }, none);
        Kind(FS.KSpecific, new[] { FS.FNamed }, none);
        Kind(FS.KSingle, new[] { FS.FYaOrAdult, FS.FNoPartner }, none);
        Eq(FS.Fits(FS.KNone, delegate { return true; }), false, "no kind"); Eq(FS.Fits(FS.kK, delegate { return true; }), false, "kind out of range");

        // occults: by EA's manager; unknown refused, also with the switch open
        Eq(FW.OccultOk(false, 0, true, 0, false), true, "plain Sim"); Eq(FW.OccultOk(false, 0, true, 4, false), false, "occult"); Eq(FW.OccultOk(false, 0, true, 0, true), false, "alien");
        Eq(FW.OccultOk(false, 0, false, 0, false), false, "unknown"); Eq(FW.OccultOk(true, 0, false, 0, false), false, "unknown, switch open");
        Eq(FW.OccultOk(true, 0, true, 4, false), true, "switch opens occults"); Eq(FW.OccultOk(true, 0, true, 0, true), true, "switch opens aliens");
        // per-type mask (docs/2020 §3): every type of the Sim must be in it; aliens have their own bit; unknown stays refused
        Eq(FW.OccultOk(false, 4, true, 4, false), true, "mask allows its type"); Eq(FW.OccultOk(false, 4, true, 64, false), false, "mask refuses another type");
        Eq(FW.OccultOk(false, 4, true, 4 | 64, false), false, "hybrid: one type outside the mask"); Eq(FW.OccultOk(false, 4 | 64, true, 4 | 64, false), true, "hybrid: both in the mask");
        Eq(FW.OccultOk(false, 4, true, 0, true), false, "occult mask does not open aliens"); Eq(FW.OccultOk(false, FW.kAlienBit, true, 0, true), true, "alien bit opens aliens");
        Eq(FW.OccultOk(false, FW.kAlienBit, true, 4, false), false, "alien bit does not open occults"); Eq(FW.OccultOk(false, FW.kAlienBit, true, 4, true), false, "alien vampire: needs both bits");
        Eq(FW.OccultOk(false, FW.kAlienBit | 4, true, 4, true), true, "alien vampire: both bits"); Eq(FW.OccultOk(false, 4, true, 0, false), true, "mask keeps plain Sims");
        Eq(FW.OccultOk(false, 0xffffffffu, false, 4, false), false, "unknown, full mask");
        Eq(FW.Reason(3, false, false, false), 3, "exclusion first"); Eq(FW.Reason(0, false, false, false), FW.RAge, "age"); Eq(FW.Reason(0, true, false, false), FW.ROccult, "occult");
        Eq(FW.Reason(0, true, true, false), FW.RCareer, "career"); Eq(FW.Reason(0, true, true, true), FW.RSeen, "seen"); Eq(FW.Reason(FW.RAge, true, true, true), FW.RSeen, "exclusion out of range");
        Eq(FW.OnlyBuff(FW.kBuff, true, true, true), true, "only the buff");
        Eq(FW.OnlyBuff(FW.kBuff, false, true, true), false, "buff, age"); Eq(FW.OnlyBuff(FW.kBuff, true, false, true), false, "buff, occult");
        Eq(FW.OnlyBuff(FW.kBuff, true, true, false), false, "buff, career"); Eq(FW.OnlyBuff(3, true, true, true), false, "other exclusion");

        Console.WriteLine((sFail == 0 ? "farsimsearch core: " : "FAIL farsimsearch core: ") + (sN - sFail) + " of " + sN + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
