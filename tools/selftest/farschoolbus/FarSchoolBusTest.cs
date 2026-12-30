using System;
using Ts3Fixes;

// Offline self-check of FarSchoolBusCore (farschoolbus, F9 option A; docs/handoff/farsim-liveness-design-1218.md): school
// windows, school days, the household bus block, start probes and acceptance, the want rule, the tend of our bus, the
// per-window and per-half-day state, the counter line.
static class FarSchoolBusTest
{
    static int sFail;
    static void Eq(string what, object want, object got)
    {
        if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); }
    }
    const long S = 1000000;
    const int Mon = 2, Sat = 64, Weekdays = 2 | 4 | 8 | 16 | 32;   // any one-bit-per-day mask; the rule only ANDs them

    // forced failures: fake riders; outOk = EA's exit works for that rider, placeOk = a routable spot is found
    sealed class R { public string Name; public bool Aboard = true, OutOk, PlaceOk = true; public int Asked, Placed; }
    static bool Pass(System.Collections.Generic.List<R> l, ref int fails)
    {
        return FarSchoolBusCore.EmptyPass(l, x => x.Aboard, x => { x.Asked++; if (x.OutOk) x.Aboard = false; },
            x => { x.Placed++; if (x.PlaceOk) x.Aboard = false; return x.PlaceOk; }, ref fails);
    }
    static System.Collections.Generic.List<R> L(params R[] r) { return new System.Collections.Generic.List<R>(r); }

    static void Empties()
    {
        int n = FarSchoolBusCore.kGetOutTries, fails = 0;
        R a = new R { OutOk = true };
        Eq("empty: EA's exit", true, Pass(L(a), ref fails)); Eq("empty: no fail counted", 0, fails); Eq("empty: not placed", 0, a.Placed);

        // GetOut fails: kept for n - 1 passes, placed on pass n
        R hh = new R { Name = "household" };   // the rule has no scope test: a household rider is taken off like any other
        var l = L(hh); fails = 0;
        for (int i = 1; i < n; i++) Eq("empty: kept pass " + i, false, Pass(l, ref fails));
        Eq("empty: not placed early", 0, hh.Placed);
        Eq("empty: placed on pass n", true, Pass(l, ref fails)); Eq("empty: household placed", 1, hh.Placed);

        // no routable spot: kept for good, fails capped, the retry slow
        R stuck = new R { PlaceOk = false }; l = L(stuck); fails = 0;
        for (int i = 0; i < n + 20; i++) Eq("empty: no spot keeps", false, Pass(l, ref fails));
        Eq("empty: fails capped", n, fails); Eq("empty: still aboard", true, stuck.Aboard);
        Eq("retry quick", true, FarSchoolBusCore.RetryDue(n - 1, 0, S));
        Eq("retry quick early", false, FarSchoolBusCore.RetryDue(n - 1, 0, S - 1));
        Eq("retry slow early", false, FarSchoolBusCore.RetryDue(n, 0, 29 * S));
        Eq("retry slow", true, FarSchoolBusCore.RetryDue(n, 0, 30 * S));
        Eq("retry clock back", true, FarSchoolBusCore.RetryDue(n, 100 * S, S));
        stuck.PlaceOk = true;
        Eq("empty: a later pass empties", true, Pass(l, ref fails));

        // two passengers, one fails: the other leaves, the bus stays for the one
        R ok = new R(), bad = new R { PlaceOk = false }; fails = n - 1;
        Eq("two: one fails", false, Pass(L(bad, ok), ref fails)); Eq("two: the other is off", false, ok.Aboard); Eq("two: the one stays", true, bad.Aboard);

        // save during emptying: the flush sets fails to n, so its one pass places
        R mid = new R(); l = L(mid); fails = 0;
        Pass(l, ref fails);
        fails = n;
        Eq("save: one pass places", true, Pass(l, ref fails)); Eq("save: placed", 1, mid.Placed);
    }

    static void Adopts()
    {
        Eq("adopt: saved bus with a rider", true, FarSchoolBusCore.Orphan(true, false, false, true, false, false, 1));
        Eq("adopt: not a school bus", false, FarSchoolBusCore.Orphan(false, false, false, true, false, false, 1));
        Eq("adopt: EA's running ride", false, FarSchoolBusCore.Orphan(true, true, false, true, false, false, 1));
        Eq("adopt: our live bus", false, FarSchoolBusCore.Orphan(true, false, true, true, false, false, 1));
        Eq("adopt: somebody else drives it", false, FarSchoolBusCore.Orphan(true, false, false, false, false, false, 1));
        Eq("adopt: no riders", false, FarSchoolBusCore.Orphan(true, false, false, true, false, false, 0));
    }

    // a fake rider on a fake bus. EA's Car.GetOut takes the Sim off the list even when it fails (ReleaseSim in a finally), and
    // the bus is destroyed when its last passenger goes and no driver stays.
    sealed class Bus
    {
        public bool Gone, Driver;
        public readonly System.Collections.Generic.List<F> On = new System.Collections.Generic.List<F>();
        public F Board(F f) { f.B = this; On.Add(f); return f; }
    }
    sealed class F : FarSchoolBusCore.IRider
    {
        public Bus B;
        public bool Parented = true, Seated = true, Pooled, OutOk, MoveThrows, NoRelease, NoStand;
        public int Spots = 7, At = -1, GetOuts, NoSpots;   // Spots: one bit per spot kind that routes
        public string Did = "";
        public bool CarGone { get { return B.Gone; } }
        public bool InCar { get { return Parented || Seated; } }
        public bool Listed { get { return B.On.Contains(this); } }
        public bool PooledDriver { get { return Pooled; } }
        public int OtherPassengers { get { return B.On.Count - (Listed ? 1 : 0); } }
        public bool DriverStays { get { return B.Driver; } }
        public void GetOut()
        {
            GetOuts++;
            if (OutOk) Parented = Seated = false;
            B.On.Remove(this);
            if (B.On.Count == 0 && !B.Driver) B.Gone = true;
        }
        public bool Spot(int at) { return (Spots & (1 << at)) != 0; }
        public void ResetQueue() { Did += "q"; }
        public void Detach() { Did += "d"; Parented = false; }
        public void ReleaseRef() { Did += "r"; if (!NoRelease) B.On.Remove(this); }
        public void Move() { if (MoveThrows) throw new InvalidOperationException("move"); Did += "m"; }
        public void Stand() { Did += "s"; if (!NoStand) Seated = false; }
        public void Placed(int at) { At = at; }
        public void NoSpot() { NoSpots++; }
    }

    static void Places()
    {
        F a = new Bus().Board(new F());
        Eq("place: done", true, FarSchoolBusCore.Place(a)); Eq("place: order", "qdrms", a.Did); Eq("place: at the bus", FarSchoolBusCore.kAtBus, a.At);
        Eq("place: off", false, FarSchoolBusCore.Aboard(a));
        F b = new Bus().Board(new F { Spots = 4 });
        Eq("place: home", true, FarSchoolBusCore.Place(b)); Eq("place: at home", FarSchoolBusCore.kAtHome, b.At);
        F any = new Bus().Board(new F { Spots = 8 });
        Eq("place: any spot in the world", true, FarSchoolBusCore.Place(any)); Eq("place: at any", FarSchoolBusCore.kAtAny, any.At);
        F none = new Bus().Board(new F { Spots = 0 });
        Eq("place: no spot", false, FarSchoolBusCore.Place(none)); Eq("place: not touched", "", none.Did); Eq("place: told", 1, none.NoSpots);
        F thrown = new Bus().Board(new F { MoveThrows = true });
        try { FarSchoolBusCore.Place(thrown); Eq("place: throws", true, false); } catch (InvalidOperationException) { }
        Eq("place: a failed move still counts as aboard", true, FarSchoolBusCore.Aboard(thrown));
        F seat = new Bus().Board(new F { NoStand = true });
        Eq("place: still seated is not done", false, FarSchoolBusCore.Place(seat)); Eq("place: not reported", -1, seat.At);
        F listed = new Bus().Board(new F { NoRelease = true });
        Eq("place: still listed is not done", false, FarSchoolBusCore.Place(listed));
        Eq("driver: ours goes with the car", false, FarSchoolBusCore.DriverIsRider(true, false));
        Eq("driver: household is a rider", true, FarSchoolBusCore.DriverIsRider(true, true));
        Eq("driver: foreign is a rider", true, FarSchoolBusCore.DriverIsRider(false, false));
        System.Predicate<bool> here = x => x;
        Eq("old world: destroyed bus, stale rider", true, FarSchoolBusCore.OldWorld(false, false, new[] { false }, here));
        Eq("old world: destroyed bus, rider here", false, FarSchoolBusCore.OldWorld(false, false, new[] { false, true }, here));
        Eq("old world: bus here", false, FarSchoolBusCore.OldWorld(true, false, new[] { false }, here));
        Eq("old world: driver here", false, FarSchoolBusCore.OldWorld(false, true, new bool[0], here));
        // riders as bits: 1 = aboard, 2 = positively known household or selected; unknown scope has no bit 2, like an NPC
        System.Predicate<int> aboard = x => (x & 1) != 0, hh = x => (x & 2) != 0;
        Eq("adopt: a held bus with its pool driver", true, FarSchoolBusCore.Orphan(true, false, false, false, true, true, 1));
        Eq("adopt: a pool driver, NPCs only", false, FarSchoolBusCore.Orphan(true, false, false, false, true, false, 1));
        Eq("step: no driver stays parked", FarSchoolBusCore.HStay, FarSchoolBusCore.HeldStep(false, true, true));
        Eq("step: after a save or load the ride goes on", FarSchoolBusCore.HResume, FarSchoolBusCore.HeldStep(true, true, false));
        Eq("step: driving", FarSchoolBusCore.HDrive, FarSchoolBusCore.HeldStep(true, false, false));
        Eq("step: ride over", FarSchoolBusCore.HExit, FarSchoolBusCore.HeldStep(true, false, true));
        // EA's exit as read: the Sim leaves the list even when it did not get out; an empty list with the pool driver queues the release
        foreach (bool fails in new[] { false, true })
        {
            var seated = new System.Collections.Generic.List<int> { 3, 1 };   // 3 household, 1 NPC or unknown scope
            var list = new System.Collections.Generic.List<int>(seated);
            bool release = false;
            bool off = FarSchoolBusCore.ExitHeld(seated.ToArray(), x => seated.Contains(x), x => x == 3,
                x => { if (!fails) seated.Remove(x); list.Remove(x); seated.Remove(1); list.Remove(1); if (list.Count == 0) release = true; },
                () => release = false);
            Eq("exit: off " + fails, !fails, off);
            Eq("exit: the bus is released only when the household Sim is out " + fails, !fails, release);
        }
        {
            int exits = 0;
            Eq("exit: an NPC-only bus lets nobody out here", true, FarSchoolBusCore.ExitHeld(new[] { 1, 1 }, x => true, x => x == 3, x => exits++, () => { }));
            Eq("exit: NPC exits", 0, exits);
        }
        Eq("held: household aboard", true, FarSchoolBusCore.Held(new[] { 3 }, aboard, hh));
        Eq("held: mixed with NPCs", true, FarSchoolBusCore.Held(new[] { 1, 1, 3 }, aboard, hh));
        Eq("held: NPCs and unknown scope only", false, FarSchoolBusCore.Held(new[] { 1, 1 }, aboard, hh));
        Eq("held: household Sim already off", false, FarSchoolBusCore.Held(new[] { 2, 1 }, aboard, hh));
        F pool = new Bus().Board(new F { Pooled = true });
        FarSchoolBusCore.LetOut(pool); Eq("let out: never a pool driver", 0, pool.GetOuts); Eq("let out: a pool driver is not placed by hand", "", pool.Did);
    }

    // the whole pass as the game side runs it, until the bus reports empty (kept = false)
    static bool Emptied(System.Collections.Generic.List<F> riders)
    {
        int fails = 0;
        for (int i = 0; i < FarSchoolBusCore.kGetOutTries + 1; i++)
            if (FarSchoolBusCore.EmptyPass(riders, FarSchoolBusCore.Aboard, FarSchoolBusCore.LetOut, FarSchoolBusCore.Place, ref fails)) return true;
        return false;
    }
    static System.Collections.Generic.List<F> Fs(params F[] f) { return new System.Collections.Generic.List<F>(f); }

    // EA's exit fails: it drops the Sim from the list and may destroy the bus, the Sim stays seated
    static void Lost()
    {
        F hh = new Bus().Board(new F());   // a household rider, alone on a bus with no driver
        Eq("lost: one rider emptied", true, Emptied(Fs(hh))); Eq("lost: one rider is off", false, hh.InCar); Eq("lost: placed at the bus", FarSchoolBusCore.kAtBus, hh.At);
        Eq("lost: no exit call that destroys the bus", 0, hh.GetOuts); Eq("lost: the bus stays", false, hh.B.Gone);

        Bus two = new Bus(); F a = two.Board(new F()), b = two.Board(new F());
        Eq("lost: two riders emptied", true, Emptied(Fs(a, b))); Eq("lost: both off", false, a.InCar || b.InCar);

        Bus gone = new Bus(); F posture = gone.Board(new F()); gone.On.Clear(); gone.Gone = true;   // seated, unlisted, bus destroyed
        Eq("lost: seen aboard after the bus is gone", true, FarSchoolBusCore.Aboard(posture));
        Eq("lost: placed from a gone bus", true, Emptied(Fs(posture))); Eq("lost: at the school", FarSchoolBusCore.kAtSchool, posture.At);
        Eq("lost: no seat release on a gone bus", "qdms", posture.Did);

        Bus driven = new Bus { Driver = true }; F ok = driven.Board(new F { OutOk = true });
        Eq("lost: EA's exit while a driver stays", true, Emptied(Fs(ok))); Eq("lost: EA's exit used", 1, ok.GetOuts);
    }

    static int Main()
    {
        if (FarSchoolBusCore.NotCounted(60000000, true) != 60000000 || FarSchoolBusCore.NotCounted(60000000, false) != 58000000
            || FarSchoolBusCore.NotCounted(1000000, false) != 0 || FarSchoolBusCore.NotCounted(-5, true) != 0) throw new System.Exception("beat");
        if (FarSchoolBusCore.ResetDue(false, 4) || !FarSchoolBusCore.ResetDue(false, 5) || !FarSchoolBusCore.ResetDue(true, 1)
            || FarSchoolBusCore.TellDue(7) || !FarSchoolBusCore.TellDue(8)) throw new System.Exception("strand");
        // windows: [start-1, start) and [finish, finish+1); odd hours give none
        Eq("w 6.9", FarSchoolBusCore.WNone, FarSchoolBusCore.Window(6.9f, 8f, 14f));
        Eq("w 7", FarSchoolBusCore.WMorning, FarSchoolBusCore.Window(7f, 8f, 14f));
        Eq("w 7.99", FarSchoolBusCore.WMorning, FarSchoolBusCore.Window(7.99f, 8f, 14f));
        Eq("w 8", FarSchoolBusCore.WNone, FarSchoolBusCore.Window(8f, 8f, 14f));
        Eq("w 11", FarSchoolBusCore.WNone, FarSchoolBusCore.Window(11f, 8f, 14f));
        Eq("w 14", FarSchoolBusCore.WAfternoon, FarSchoolBusCore.Window(14f, 8f, 14f));
        Eq("w 14.9", FarSchoolBusCore.WAfternoon, FarSchoolBusCore.Window(14.9f, 8f, 14f));
        Eq("w 15", FarSchoolBusCore.WNone, FarSchoolBusCore.Window(15f, 8f, 14f));
        Eq("w 22", FarSchoolBusCore.WNone, FarSchoolBusCore.Window(22f, 8f, 14f));
        Eq("w odd hours", FarSchoolBusCore.WNone, FarSchoolBusCore.Window(7.5f, 8f, 8f));
        Eq("w finish before start", FarSchoolBusCore.WNone, FarSchoolBusCore.Window(7.5f, 8f, 6f));
        Eq("w unknown start", FarSchoolBusCore.WNone, FarSchoolBusCore.Window(14.5f, -1f, 14f));

        // school days
        Eq("day monday", true, FarSchoolBusCore.SchoolDay(Weekdays, Mon, false, false));
        Eq("day saturday", false, FarSchoolBusCore.SchoolDay(Weekdays, Sat, false, false));
        Eq("day holiday", false, FarSchoolBusCore.SchoolDay(Weekdays, Mon, true, false));
        Eq("day vacation", false, FarSchoolBusCore.SchoolDay(Weekdays, Mon, false, true));

        // household bus due: morning [start-2, start+extra), afternoon [finish-extra, finish+2+extra), per scheduled carpool
        Eq("due morning 6", true, FarSchoolBusCore.HhDue(6f, 8f, 14f, 0.75f, true, true));
        Eq("due morning 5.9", false, FarSchoolBusCore.HhDue(5.9f, 8f, 14f, 0.75f, true, true));
        Eq("due morning 8.7", true, FarSchoolBusCore.HhDue(8.7f, 8f, 14f, 0.75f, true, false));
        Eq("due morning 8.75", false, FarSchoolBusCore.HhDue(8.75f, 8f, 14f, 0.75f, true, false));
        Eq("due morning, no pick-up carpool", false, FarSchoolBusCore.HhDue(7f, 8f, 14f, 0.75f, false, true));
        Eq("due afternoon 13.3", true, FarSchoolBusCore.HhDue(13.3f, 8f, 14f, 0.75f, false, true));
        Eq("due afternoon 13.2", false, FarSchoolBusCore.HhDue(13.2f, 8f, 14f, 0.75f, false, true));
        Eq("due afternoon 16.7", true, FarSchoolBusCore.HhDue(16.7f, 8f, 14f, 0.75f, false, true));
        Eq("due afternoon 16.75", false, FarSchoolBusCore.HhDue(16.75f, 8f, 14f, 0.75f, false, true));
        Eq("due afternoon, no home carpool", false, FarSchoolBusCore.HhDue(14.5f, 8f, 14f, 0.75f, true, false));
        Eq("due noon", false, FarSchoolBusCore.HhDue(11f, 8f, 14f, 0.75f, true, true));

        // household block: an EA carpool on the road, or fewer seen than due
        Eq("block on road", true, FarSchoolBusCore.HhBlock(true, 0, 0));
        Eq("block due unseen", true, FarSchoolBusCore.HhBlock(false, 1, 0));
        Eq("block due came and went", false, FarSchoolBusCore.HhBlock(false, 1, 1));
        Eq("block two due one seen", true, FarSchoolBusCore.HhBlock(false, 2, 1));
        Eq("block nothing", false, FarSchoolBusCore.HhBlock(false, 0, 0));

        // probes: on the far side of the view from the school, 110 / 170 m
        float px, pz;
        FarSchoolBusCore.Probe(0, 0f, 0f, 300f, 0f, out px, out pz);
        Eq("probe 0 x", -110, (int)Math.Round(px)); Eq("probe 0 z", 0, (int)Math.Round(pz));
        FarSchoolBusCore.Probe(1, 0f, 0f, 300f, 0f, out px, out pz);
        Eq("probe 1 x", -170, (int)Math.Round(px));
        FarSchoolBusCore.Probe(2, 0f, 0f, 300f, 0f, out px, out pz);
        Eq("probe 2 x", -95, (int)Math.Round(px)); Eq("probe 2 z", -55, (int)Math.Round(pz));
        FarSchoolBusCore.Probe(4, 0f, 0f, 300f, 0f, out px, out pz);
        Eq("probe 4 z", 55, (int)Math.Round(pz));
        FarSchoolBusCore.Probe(0, 5f, 5f, 5f, 5f, out px, out pz);
        Eq("probe school at centre", 115, (int)Math.Round(px));

        // start acceptance: 80-220 m out, beyond the centre from the school, route under 700 m, line within 40 m of the centre
        Eq("start ok", true, FarSchoolBusCore.StartOk(-110f, 0f, 0f, 0f, 300f, 0f));
        Eq("start ok, 30 m off line", true, FarSchoolBusCore.StartOk(-110f, 30f, 0f, 0f, 300f, 0f));
        Eq("start too near", false, FarSchoolBusCore.StartOk(-60f, 0f, 0f, 0f, 300f, 0f));
        Eq("start too far", false, FarSchoolBusCore.StartOk(-230f, 0f, 0f, 0f, 300f, 0f));
        Eq("start on the school side", false, FarSchoolBusCore.StartOk(110f, 0f, 0f, 0f, 300f, 0f));
        Eq("start line misses the view", false, FarSchoolBusCore.StartOk(-100f, 100f, 0f, 0f, 300f, 0f));
        Eq("start route too long", false, FarSchoolBusCore.StartOk(-200f, 0f, 0f, 0f, 550f, 0f));
        Eq("school in reach", true, FarSchoolBusCore.SchoolInReach(0f, 0f, 600f, 0f));
        Eq("school out of reach", false, FarSchoolBusCore.SchoolInReach(0f, 0f, 640f, 0f));

        // want: settled road view, window, school day, none of ours, no block, run cap, retry gap
        int M = FarSchoolBusCore.WMorning;
        Eq("want", true, FarSchoolBusCore.WantBus(true, true, M, true, false, false, 0, 100 * S, -1));
        Eq("want not settled", false, FarSchoolBusCore.WantBus(false, true, M, true, false, false, 0, 100 * S, -1));
        Eq("want no road", false, FarSchoolBusCore.WantBus(true, false, M, true, false, false, 0, 100 * S, -1));
        Eq("want no window", false, FarSchoolBusCore.WantBus(true, true, FarSchoolBusCore.WNone, true, false, false, 0, 100 * S, -1));
        Eq("want weekend", false, FarSchoolBusCore.WantBus(true, true, M, false, false, false, 0, 100 * S, -1));
        Eq("want ours live", false, FarSchoolBusCore.WantBus(true, true, M, true, true, false, 0, 100 * S, -1));
        Eq("want household block", false, FarSchoolBusCore.WantBus(true, true, M, true, false, true, 0, 100 * S, -1));
        Eq("want ran this window", false, FarSchoolBusCore.WantBus(true, true, M, true, false, false, 1, 100 * S, -1));
        Eq("want retry 9 s", false, FarSchoolBusCore.WantBus(true, true, M, true, false, false, 0, 109 * S, 100 * S));
        Eq("want retry 10 s", true, FarSchoolBusCore.WantBus(true, true, M, true, false, false, 0, 110 * S, 100 * S));
        Eq("want clock back", true, FarSchoolBusCore.WantBus(true, true, M, true, false, false, 0, 50 * S, 100 * S));

        // tend
        Eq("tend gone", FarSchoolBusCore.AGone, FarSchoolBusCore.Tend(true, false, false, false, 0, 10 * S));
        Eq("tend driving", FarSchoolBusCore.AKeep, FarSchoolBusCore.Tend(false, false, false, false, 0, 10 * S));
        Eq("tend ended unseen", FarSchoolBusCore.ARemove, FarSchoolBusCore.Tend(false, true, false, false, 0, 10 * S));
        Eq("tend ended seen", FarSchoolBusCore.AKeep, FarSchoolBusCore.Tend(false, true, true, false, 0, 10 * S));
        Eq("tend lease unseen", FarSchoolBusCore.ARemove, FarSchoolBusCore.Tend(false, false, false, false, 0, 240 * S));
        Eq("tend lease 239 s", FarSchoolBusCore.AKeep, FarSchoolBusCore.Tend(false, false, false, false, 0, 239 * S));
        Eq("tend lease seen", FarSchoolBusCore.AKeep, FarSchoolBusCore.Tend(false, false, true, false, 0, 300 * S));
        Eq("tend carpool unseen", FarSchoolBusCore.ARemove, FarSchoolBusCore.Tend(false, false, false, true, 0, 10 * S));
        Eq("tend carpool seen", FarSchoolBusCore.AKeep, FarSchoolBusCore.Tend(false, false, true, true, 0, 10 * S));
        Eq("tend ceiling seen", FarSchoolBusCore.AForce, FarSchoolBusCore.Tend(false, false, true, false, 0, 480 * S));
        Eq("tend ceiling 479 s", FarSchoolBusCore.AKeep, FarSchoolBusCore.Tend(false, false, true, false, 0, 479 * S));
        Eq("tend clock back", FarSchoolBusCore.AForce, FarSchoolBusCore.Tend(false, false, true, false, 100 * S, 10 * S));
        Eq("never started 14 s", false, FarSchoolBusCore.NeverStarted(false, 0, 14 * S));
        Eq("never started 15 s", true, FarSchoolBusCore.NeverStarted(false, 0, 15 * S));
        Eq("started", false, FarSchoolBusCore.NeverStarted(true, 0, 60 * S));

        // state: one run per window, retry clock, distinct EA carpools per half day
        FarSchoolBusCore c = new FarSchoolBusCore();
        Eq("keys", 9L, FarSchoolBusCore.WindowKey(2, 1));
        Eq("half key am", 4L, FarSchoolBusCore.HalfDayKey(2, 7.5f));
        Eq("half key pm", 5L, FarSchoolBusCore.HalfDayKey(2, 14f));
        c.AtWindow(9); c.Tried(5 * S); c.Ran();
        Eq("runs", 1, c.Runs); Eq("last try", 5 * S, c.LastTryUs);
        c.AtWindow(9);
        Eq("same window keeps", 1, c.Runs);
        c.AtWindow(10);
        Eq("new window resets runs", 0, c.Runs); Eq("new window resets retry", -1L, c.LastTryUs);
        c.AtHalfDay(4); c.EaCarpoolSeen(7); c.EaCarpoolSeen(7); c.EaCarpoolSeen(8);
        Eq("seen distinct", 2, c.SeenCount);
        c.AtHalfDay(4);
        Eq("same half keeps", 2, c.SeenCount);
        c.AtHalfDay(5);
        Eq("new half forgets", 0, c.SeenCount);

        Empties();
        Places();
        Lost();
        Adopts();

        // counters line
        c.K[FarSchoolBusCore.Made] = 3;
        string line = c.Line("farschoolbus: status");
        Eq("line names", true, line.StartsWith("farschoolbus: status checks=0 ") && line.Contains(" made=3 made-onscreen=0 ") && line.EndsWith(" driver-left=0"));
        Eq("names", FarSchoolBusCore.kK, FarSchoolBusCore.kName.Length);
        c.Clear();
        Eq("clear", 0L, c.K[FarSchoolBusCore.Made]);

        Console.WriteLine(sFail == 0 ? "farschoolbus: all pure checks passed" : "farschoolbus: " + sFail + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}
