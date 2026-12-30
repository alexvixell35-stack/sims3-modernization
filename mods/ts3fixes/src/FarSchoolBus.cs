using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using SB = Ts3Fixes.FarSchoolBusCore;

namespace Ts3Fixes
{
    // farschoolbus (F9 of the far-Sim liveness design 2026-12-18, option A: an ambient bus, cosmetic). Default on. Rules
    // without game types: FarSchoolBusCore.cs (selftest tools/selftest/farschoolbus). [not compiled] NOT RUN.
    // EA's facts (PR #3 Read 4 and its follow-ups): the school bus runs only for the active household; NPC children walk or take
    // the NPC car path; a bus with no riders is never made by EA. So this is an addition that no EA path makes.
    //   - When: once a real second on lane 2's view frame (FarWalk.cs FwkFrame, same settled view stand-in, same DrHeld and map
    //     view stops), a settled view with a road (F1's road points when farview is on, else the F6 frame's road query), a school
    //     day (the school's days, EA's HolidayManager, not on vacation), in the hour before the school starts or the hour after
    //     it finishes (the school's own hours), one run per school window.
    //   - Never with EA's buses: none while any EA carpool (CarpoolWithDriver: the household's own bus or another carpool) is on
    //     the road, and none while a household school carpool is due near its school's hours (kHhLeadH, CarpoolManager's
    //     kExtraMinutesToWait) until as many EA carpools as are due came this half day. If an EA carpool shows up while ours
    //     drives, ours is removed as soon as it is unseen. The household's carpool path is EA's and untouched: no hook on it,
    //     nothing of its data written; it is only read (Career.PickUpCarpool / TakeHomeCarpool set or not).
    //   - What: EA's school bus (CarNpcManager.CreateNpcCar(CarBusSchool) [guess: makes the same CarpoolWithDriver object as
    //     EA's private carpool maker, Read 4]) with one of EA's pool drivers (NpcDriversManager.CreateNpcDriver(Taxi), autonomy
    //     off as EA does for carpool drivers), placed at an unseen road point 80-220 m out on the far side of the view from the
    //     school (UfPosUnseen), then our FsbDrive on the driver: EA's DriveToLotInCar to the school lot, then EA's
    //     DriveOffscreenAndRelease. No child rides; no Sim of any household is cast, moved, hidden or taken (only EA's pool
    //     driver is made, and IsPlayerSim is checked on it). At most one bus of ours.
    //   - Removal: unseen once the drive ended, after kLeaseUs, or when an EA carpool is on the road; at kHardUs (8 real min)
    //     even in view (back to vanilla: no bus). The driver is released to EA's pool and destroyed, then the car destroyed, the
    //     order EA's release uses (TaxiWarm.cs notes) [guess for a car we made]. EA's own release on DriveOffscreenAndRelease is
    //     the usual end.
    //   - Save: nothing of ours is saved. The record (car, driver, school) is memory only. FsbSaveFlush runs from FpSaveFlush
    //     (a plain helper, before EA writes; the save hook body is unchanged) and removes the bus whatever the view, so neither
    //     the bus nor our interaction reaches the file. Backstop only: a bus that could not be destroyed there is taken out of
    //     the world, and EA's post-load pass destroys an out-of-world carpool car (IDeletedIfOutOfWorldOnLoad, Read 4).
    //     Exception, a household Sim aboard: the bus, its riders and our pool driver are saved (our interaction is not), the
    //     ride goes on after the save or load, and the Sim gets off by EA's own exit when it ends (FsbRide, docs/1024).
    //     Switch off and a new far driver (world) end the record and destroy what is left of the bus.
    // Fixed log lines: "farschoolbus: start", "farschoolbus: end", "farschoolbus: flush"; harness: FarSchoolBusStatus,
    // FarSchoolBusCheck. Counter slots 119177-119203 (kFsbSlots, docs/registry.md `fixes-119177`, PR #3 question 1): FarSchoolBusCore.K
    // slot i; the status line carries the counts too.
    public static partial class Fixes
    {
        const int kFsbSlots = 119177, kFsbLogCap = 120;
        const float kFsbBusRadiusM = 8f;   // unseen test radius around the start point: a bus is longer than a Sim
        static readonly SB sFsb = new SB();
        static readonly long[] sFsbArm = new long[SB.kK];
        static readonly List<FsbSchool> sFsbSchools = new List<FsbSchool>();
        static readonly List<FsbSchool> sFsbHh = new List<FsbSchool>();   // household school carpools (read only)
        static FsbRun sFsbRun;
        static object sFsbModel;
        static long sFsbScanUs = -1;
        static bool sFsbAdopt;   // a new world: look for a saved bus with a rider until there is none
        static int sFsbTaskGen;
        static long sFsbBeatUs;
        static int sFsbLines;

        sealed class FsbSchool { public Lot L; public float Start, Finish; public int Days; public bool Pick, Home; }
        sealed class FsbRun
        {
            public CarpoolWithDriver Car; public Sim Driver; public Lot School; public int Win;
            public long StartUs, TryUs; public bool Seen, Started, Ended, DriveOk, Kept, NoPlace, Resume; public int Fails;
            public long StrandUs; public bool Told;
            public readonly List<Sim> Riders = new List<Sim>();   // everybody seen aboard except our driver
        }

        static bool FsbOn() { return ShortcutOn("farschoolbus") && sFs != null && FsoLive(); }

        // From FwkFrame (FarWalk.cs) at the top of every far frame: switch off or a new world drops our bus and the state.
        static void FsbGuard(bool on)
        {
            if (sFsbModel != sFs)   // a new far driver (world): what is left of an old bus is destroyed, the state starts again
            {
                if (sFsbRun != null && !FsbHoldsHousehold(sFsbRun)) FsbDrop(sFsbRun, "world");   // held: FsbWorldLoaded forgets an old world's
                sFsb.Clear(); sFsbSchools.Clear(); sFsbHh.Clear(); sFsbScanUs = -1; sFsbModel = sFs; sFsbAdopt = true;
            }
            if (on || sFsbRun == null || DrHeld()) return;
            if (FsbHoldsHousehold(sFsbRun)) return;   // FsbHeldTick's, whatever the switches
            if (sFsbRun.Kept && !SB.RetryDue(sFsbRun.Fails, sFsbRun.TryUs, CbNowUs())) return;   // a rider is left
            if (FsbDrop(sFsbRun, "off")) sFsb.K[SB.OffDrop]++;
        }

        // At every world load, whatever the switches: the old record is forgotten (its objects are the old world's, nothing of them
        // touched), a saved bus is looked for again, and the held-bus task starts. A held bus is ours to finish with farschoolbus,
        // farsim and farsimt3 off too: it is bad saved state of our own.
        static void FsbWorldLoaded()
        {
            sFsbRun = null; sFsbAdopt = true; sFsbBeatUs = 0;
            Simulator.AddObject(new FsbTask(++sFsbTaskGen));
        }

        sealed class FsbTask : Task
        {
            readonly int mGen;
            public FsbTask(int gen) { mGen = gen; }
            public override void Simulate()
            {
                try
                {
                    while (mGen == sFsbTaskGen)
                    {
                        Simulator.Sleep(0);
                        if (mGen != sFsbTaskGen) return;
                        try { FsbHeldTick(CbNowUs()); }
                        catch (ResetException) { throw; }
                        catch (Exception) { sFsb.K[SB.Errors]++; }
                    }
                }
                finally { Simulator.DestroyObject(ObjectId); }
            }
        }

        // Once a real second. Time the game is held (pause, save, CAS, build) does not count towards any wait or ceiling.
        static void FsbHeldTick(long us)
        {
            long gap = us - sFsbBeatUs;
            bool held = DrHeld();
            if (!held && gap >= 0 && gap < SB.kQuickUs) return;
            FsbRun r = sFsbRun;
            if (r != null && sFsbBeatUs != 0)
            {
                long skip = SB.NotCounted(gap, held);
                r.StartUs += skip;
                if (r.StrandUs != 0) r.StrandUs += skip;
                if (r.TryUs != 0) r.TryUs += skip;
            }
            sFsbBeatUs = us;
            if (held) return;
            FsbAdopt(us);
            if (sFsbRun != null && FsbHoldsHousehold(sFsbRun)) FsbRide(sFsbRun, us);
            else if (!FsbOn()) FsbGuard(false);   // the far frame does not run with the switches off
        }

        // From FwkFrame once a real second, after the view sample, never while DrHeld or in map view.
        static void FsbTick(long us)
        {
            sFsb.K[SB.Checks]++;
            try
            {
                float h = SimClock.HoursPassedOfDay;
                long day = (long)(SimClock.ElapsedTime(TimeUnit.Minutes) / 1440f);
                sFsb.AtHalfDay(SB.HalfDayKey(day, h));
                FsbAdopt(us);   // before the EA carpool count, which would take it for one of EA's
                bool eaCarpool = FsbEaCarpools();
                FsbTend(us, eaCarpool);
                if (sFsbScanUs < 0 || us - sFsbScanUs >= 60000000L || us < sFsbScanUs) { FsbScan(); sFsbScanUs = us; }
                Vector3 c = sFvrCentre;
                int win, why;
                FsbSchool sc = FsbTarget(c, h, out win, out why);
                if (sc == null) { sFsb.K[why]++; return; }
                sFsb.AtWindow(SB.WindowKey(day, win));
                bool block = SB.HhBlock(eaCarpool, FsbHhDue(h), sFsb.SeenCount);
                if (block) sFsb.K[SB.HhBlocked]++;
                bool settled = sFvrSettled, road = settled && !block && FsbRoadInView(c);
                if (settled && !block && !road) sFsb.K[SB.NoRoad]++;
                if (!SB.WantBus(settled, road, win, true, sFsbRun != null, block, sFsb.Runs, us, sFsb.LastTryUs)) return;
                if (!sLg.BudgetOk(sLgFrame)) return;   // the floor's build budget (docs/325); asked again next second
                if (FarRoadHeld()) return;   // no road search now: the try is not used up
                sFsb.Tried(us);
                FsbMake(sc, c, win, us);
            }
            catch (ResetException) { throw; }
            catch (Exception) { sFsb.K[SB.Errors]++; }
            finally
            {
                sFsb.K[SB.Live] = sFsbRun != null ? 1 : 0;
                if (kFsbSlots >= 0) KMirror(sFsb.K, kFsbSlots, SB.kK);
            }
        }

        // The record of a saved bus, made again; from here it is the live bus: FsbTend empties and removes it (FsbDrop). The record
        // is not ours to save: it is found again from EA's own saved state (passenger list, riders' postures).
        static void FsbAdopt(long us)
        {
            if (!sFsbAdopt || sFsbRun != null) return;
            List<Sim> seated = new List<Sim>();   // by posture: EA's exit may have dropped them from the list
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.Posture != null && s.Posture.Container is CarBusSchool) seated.Add(s);
            List<CarpoolWithDriver> buses = new List<CarpoolWithDriver>();
            foreach (CarpoolWithDriver v in Sims3.Gameplay.Queries.GetObjects<CarpoolWithDriver>())
                if (v != null && !v.HasBeenDestroyed && v.InWorld) buses.Add(v);
            foreach (Sim s in seated)
            {
                CarpoolWithDriver v = s.Posture.Container as CarpoolWithDriver;
                if (v != null && !buses.Contains(v)) buses.Add(v);   // destroyed or out of world
            }
            foreach (CarpoolWithDriver v in buses)
            {
                bool there = !v.HasBeenDestroyed;
                Sim d = there ? v.Driver : null;
                if (d != null && d.HasBeenDestroyed) d = null;
                List<Sim> riders = seated.FindAll(s => s.Posture.Container == v);
                if (there) foreach (Sim s in v.Passengers) if (s != null && !riders.Contains(s)) riders.Add(s);
                bool hh = riders.Exists(FsbHouseholdSim);
                if (!SB.Orphan(FsbEaBus(v), v.CreatedFromCarpoolManager, false, d == null, d != null && FsbPooled(d), hh, riders.Count)) continue;
                FsbRun r = new FsbRun();
                r.Car = v; r.Driver = d; r.StartUs = us; r.Ended = true;
                if (d != null)   // a held bus: the ride goes on to a household rider's school
                {
                    foreach (Sim s in riders)
                        if (r.School == null && FsbHouseholdSim(s)) r.School = FsbSchoolOf(s);
                    r.Ended = false; r.Resume = true;
                }
                r.Riders.AddRange(riders);
                sFsbRun = r;
                FsbLog("farschoolbus: adopted a saved bus riders=" + riders.Count);
                return;
            }
            sFsbAdopt = false;
        }

        // EA's own two school bus classes; a mod's subclass is not ours. A mod that drives EA's class itself looks like our bus
        // (nothing of ours is in the save to tell them apart).
        static bool FsbEaBus(CarpoolWithDriver v) { return v.GetType() == typeof(CarBusSchool) || v.GetType() == typeof(HoverCarBusSchool); }

        static Lot FsbSchoolOf(Sim s)
        {
            SimDescription d = s.SimDescription;
            School sc = d == null || d.CareerManager == null ? null : d.CareerManager.School;
            Lot l = sc == null || sc.CareerLoc == null || sc.CareerLoc.Owner == null ? null : sc.CareerLoc.Owner.LotCurrent;
            return l == null || l.IsWorldLot || l.HasBeenDestroyed || CbOut(l) ? null : l;
        }

        // Every EA carpool car in the world that is not ours (the household's bus, any other carpool): seen this half day.
        static bool FsbEaCarpools()
        {
            bool any = false;
            foreach (CarpoolWithDriver v in Sims3.Gameplay.Queries.GetObjects<CarpoolWithDriver>())
            {
                if (v == null || v.HasBeenDestroyed || !v.InWorld || (sFsbRun != null && v == sFsbRun.Car)) continue;
                any = true;
                sFsb.EaCarpoolSeen(v.ObjectId.Value);
            }
            if (any && sFsbRun != null) sFsb.K[SB.Overlap]++;
            return any;
        }

        // Schools of the town (every Sim's school building, loaded lots only) and the household's school carpools.
        static void FsbScan()
        {
            sFsbSchools.Clear(); sFsbHh.Clear();
            if (Household.sHouseholdList == null) return;
            foreach (Household hh in Household.sHouseholdList)
            {
                if (hh == null) continue;
                foreach (SimDescription d in hh.SimDescriptions)
                {
                    School s = d == null || d.CareerManager == null ? null : d.CareerManager.School;
                    if (s == null || s.CareerLoc == null || s.CareerLoc.Owner == null) continue;
                    Lot l = s.CareerLoc.Owner.LotCurrent;
                    if (l == null || l.IsWorldLot) continue;
                    float st = s.StartTime, fi = s.FinishTime;
                    int days = (int)s.DaysOfWeekToWork & 0x7F;
                    if (hh == Household.ActiveHousehold || IsPlayerDesc(d))
                    {
                        bool pick = s.PickUpCarpool != null, home = s.TakeHomeCarpool != null;
                        if (pick || home) FsbAdd(sFsbHh, l, st, fi, days, pick, home);
                    }
                    FsbAdd(sFsbSchools, l, st, fi, days, false, false);
                }
            }
        }

        static void FsbAdd(List<FsbSchool> to, Lot l, float st, float fi, int days, bool pick, bool home)
        {
            foreach (FsbSchool x in to)
                if (x.L == l && x.Start == st && x.Finish == fi) { x.Days |= days; x.Pick |= pick; x.Home |= home; return; }
            FsbSchool n = new FsbSchool();
            n.L = l; n.Start = st; n.Finish = fi; n.Days = days; n.Pick = pick; n.Home = home;
            to.Add(n);
        }

        // Household school buses due now: one per distinct school and hours (EA shares identical schedules, Read 4).
        static int FsbHhDue(float h)
        {
            if (sFsbHh.Count == 0) return 0;
            float extraH = 0.75f;
            try { extraH = (float)CarpoolManager.kExtraMinutesToWait / 60f; } catch (Exception) { }
            int n = 0;
            foreach (FsbSchool x in sFsbHh) if (SB.HhDue(h, x.Start, x.Finish, extraH, x.Pick, x.Home)) n++;
            return n;
        }

        // The nearest school in reach of the view whose window is now, on a school day, with its lot loaded (never paged in).
        // why (when null): the counter of the furthest step any school reached: no window, not a school day, no school in reach.
        static FsbSchool FsbTarget(Vector3 c, float h, out int win, out int why)
        {
            win = SB.WNone;
            why = SB.NoWindow;
            FsbSchool best = null;
            float bestD = float.MaxValue;
            bool holiday = FsbHoliday(), vacation = GameUtils.IsOnVacation();
            int today = (int)SimClock.CurrentDayOfWeek;
            foreach (FsbSchool x in sFsbSchools)
            {
                int w = SB.Window(h, x.Start, x.Finish);
                if (w == SB.WNone) continue;
                if (!SB.SchoolDay(x.Days, today, holiday, vacation)) { if (why == SB.NoWindow) why = SB.NotSchoolDay; continue; }
                why = SB.NoSchool;
                if (x.L == null || x.L.HasBeenDestroyed || CbOut(x.L)) continue;
                Vector3 e = x.L.EntryPoint();
                float d = SB.Dist(c.x, c.z, e.x, e.z);
                if (!SB.SchoolInReach(c.x, c.z, e.x, e.z) || d >= bestD) continue;
                best = x; bestD = d; win = w;
            }
            return best;
        }

        // EA's calendar (as FarCareer.cs FcHoliday reads it), today
        static bool FsbHoliday()
        {
            try { HolidayManager hm = HolidayManager.Instance; return hm != null && hm.IsThisDayAHoliday(SimClock.CurrentTime()); }
            catch (Exception) { return false; }
        }

        // The road view of farschoolbus and farviewcars: F1's road points when farview has a settled view, else the same probes
        // asked here. Never EA's road search: it plans routes on the sim thread (one call took 12 s, 2026-12-28).
        static bool FsbRoadInView(Vector3 c) { return FsbRoadHits(c) > 0; }
        static int FsbRoadHits(Vector3 c)   // probes on a road tile in view
        {
            if (VwOn() && sVw.Settled) return sVwRoads.Count;
            Vector3 q;
            int hits = 0;
            for (int i = 0; i < FarViewCore.kRoadProbes; i++) if (VwRoadAt(c, i, out q)) hits++;
            return hits;
        }

        static int sFsbCursor;
        // An unseen road point on the far side of the view from the school entry; facing toward the school.
        static bool FsbStart(Vector3 c, Vector3 e, out Vector3 spot, out Vector3 fwd)
        {
            spot = Vector3.Invalid; fwd = Vector3.Invalid;
            for (int k = 0; k < SB.kProbes; k++)
            {
                if (FarRoadHeld()) return false;
                int i = sFsbCursor % SB.kProbes;   // goes on across tries: a slow or unreachable point is not asked first again
                sFsbCursor++;
                float px, pz;
                SB.Probe(i, c.x, c.z, e.x, e.z, out px, out pz);
                Vector3[] pos;
                if (!FarRoadAsk(new Vector3(px, c.y, pz), FindPlaceOnRoadOption.Road, SB.kRoadAskM, out pos)) continue;
                foreach (Vector3 x in pos)
                {
                    if (!SB.StartOk(x.x, x.z, c.x, c.z, e.x, e.z) || !UfPosUnseen(x, kFsbBusRadiusM)) continue;
                    float dx = e.x - x.x, dz = e.z - x.z, l = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (l < 0.01f) continue;
                    spot = x; fwd = new Vector3(dx / l, 0f, dz / l);
                    FarRoadTook();
                    return true;
                }
            }
            return false;
        }

        static void FsbMake(FsbSchool sc, Vector3 c, int win, long us)
        {
            Vector3 e = sc.L.EntryPoint(), spot, fwd;
            if (!FsbStart(c, e, out spot, out fwd))
            {
                if (FarRoadHeld()) sFsb.Tried(-1);   // a held search is neither a missing spot nor a try
                else sFsb.K[SB.NoSpot]++;
                return;
            }
            CarNpcManager cm = CarNpcManager.Singleton;
            NpcDriversManager pool = cm != null ? cm.NpcDriversManager : null;
            if (pool == null) { sFsb.K[SB.CreateNo]++; return; }
            sLg.Spent(sLgFrame);
            CarpoolWithDriver car = null;
            Sim drv = null;
            try
            {
                Vehicle v = cm.CreateNpcCar(CarNpcManager.NpcCars.CarBusSchool);
                car = v as CarpoolWithDriver;
                if (car == null) { sFsb.K[SB.CreateNo]++; if (v != null) v.Destroy(); return; }
                drv = pool.CreateNpcDriver(NpcDriversManager.NpcDrivers.Taxi);
                if (drv == null) { sFsb.K[SB.CreateNo]++; car.Destroy(); return; }
                if (IsPlayerSim(drv)) { sFsb.K[SB.Player]++; car.Destroy(); return; }   // must be 0: EA's pool driver is an NPC; never destroyed by us
                if (drv.Autonomy != null) drv.Autonomy.IncrementAutonomyDisabled();   // as EA's carpool driver [guess: EA's own call is not read]
                FsbRun r = new FsbRun();
                r.Car = car; r.Driver = drv; r.School = sc.L; r.Win = win; r.StartUs = us;
                sFsbRun = r;   // before anybody can board: from here every end goes through FsbDrop, which keeps the record while a rider is left
                car.PutInDriver(drv);
                if (!UfPosUnseen(spot, kFsbBusRadiusM)) { sFsb.K[SB.NoSpot]++; FsbDrop(r, "nospot"); return; }   // the view moved since the pick
                car.PlaceAt(spot, fwd, drv);
                sFsb.Ran();
                sFsb.K[SB.Made]++;
                bool seen = World.IsObjectOnScreen(car.ObjectId);
                if (seen) sFsb.K[SB.MadeOnScreen]++;   // must be 0: the spot was unseen when placed
                FsbDrive inst = FsbDrive.Singleton.CreateInstance(drv, drv, new InteractionPriority(InteractionPriorityLevel.High), false, true) as FsbDrive;
                bool pushed = inst != null && drv.InteractionQueue.Add(inst);
                if (pushed) sFsb.K[SB.Pushed]++;
                else r.Ended = true;   // nothing will drive it: removed unseen at the next tend
                FsbLog("farschoolbus: start school=0x" + sc.L.LotId.ToString("X16") + " window=" + (win == SB.WMorning ? "morning" : "afternoon")
                    + " spot-m=" + (int)SB.Dist(spot.x, spot.z, c.x, c.z) + " route-m=" + (int)SB.Dist(spot.x, spot.z, e.x, e.z)
                    + " push=" + (pushed ? 1 : 0) + " onscreen=" + (seen ? 1 : 0));
            }
            catch (ResetException) { throw; }
            catch (Exception)
            {
                sFsb.K[SB.Errors]++;
                FsbRun r = sFsbRun;
                if (r == null || r.Car != car) { r = new FsbRun(); r.Car = car; r.Driver = drv; r.StartUs = us; }
                FsbDrop(r, "error");
            }
        }

        // Our bus, once a real second.
        static void FsbTend(long us, bool eaCarpool)
        {
            FsbRun r = sFsbRun;
            if (r == null) return;
            bool gone = r.Car == null || r.Car.HasBeenDestroyed;
            bool seen = !gone && r.Car.InWorld && World.IsObjectOnScreen(r.Car.ObjectId);
            if (FsbHoldsHousehold(r)) return;   // FsbHeldTick rides it
            if (seen && !r.Seen) { r.Seen = true; sFsb.K[SB.Seen]++; }
            bool ended = r.Ended || SB.NeverStarted(r.Started, r.StartUs, us);
            if (ended && !r.Started && !r.Ended) { r.Ended = true; sFsb.K[SB.NeverRan]++; }
            int a = SB.Tend(gone, ended, seen, eaCarpool, r.StartUs, us);
            if (a == SB.AKeep) return;
            if (r.Kept && !SB.RetryDue(r.Fails, r.TryUs, us)) return;
            if (a == SB.AGone) { if (FsbDrop(r, "gone")) sFsb.K[SB.Gone]++; return; }   // EA released the car: riders still in it, then the driver
            if (FsbDrop(r, a == SB.AForce ? "forced" : eaCarpool ? "carpool" : "removed")) sFsb.K[a == SB.AForce ? SB.Forced : SB.Removed]++;
        }

        static bool FsbHoldsHousehold(FsbRun r)
        {
            try { return r.Car != null && FsbHeld(r, r.Car); }
            catch (ResetException) { throw; }
            catch (Exception) { sFsb.K[SB.Errors]++; return true; }   // unreadable: kept
        }

        // A held bus, once a real second (rules: FarSchoolBusCore.HeldStep). The ride ends when the drive does (EA's own
        // OnRouteFinished lets everybody off then), at the latest at kHardUs.
        static void FsbRide(FsbRun r, long us)
        {
            CarpoolWithDriver car = r.Car;
            Sim drv = r.Driver;
            try
            {
                bool aboard = !car.HasBeenDestroyed && drv != null && !drv.HasBeenDestroyed && car.Driver == drv && FsbPooled(drv);
                bool late = us < r.StartUs || us - r.StartUs >= SB.kHardUs;
                if (!r.Ended && SB.NeverStarted(r.Started, r.StartUs, us)) r.Ended = true;
                int step = SB.HeldStep(aboard, r.Resume, r.Ended || late);
                if (step == SB.HDrive) return;
                if (step == SB.HResume)
                {
                    r.Resume = false; r.Started = false; r.StartUs = us;
                    FsbDrive inst = r.School == null ? null : FsbDrive.Singleton.CreateInstance(drv, drv, new InteractionPriority(InteractionPriorityLevel.High), false, true) as FsbDrive;
                    r.Ended = inst == null || !drv.InteractionQueue.Add(inst);   // no way on: the ride ends where the bus stands
                    FsbLog("farschoolbus: resume push=" + (r.Ended ? 0 : 1));
                    return;
                }
                // HStay: nobody to drive (no driver, or the bus is gone under the Sim). A short grace for a load still settling.
                if (step == SB.HStay)
                {
                    if (r.StrandUs == 0) r.StrandUs = us;
                    if (us - r.StrandUs < SB.kStartWaitUs) return;
                }
                if (r.TryUs != 0 && !SB.RetryDue(r.Fails, r.TryUs, us)) return;
                r.TryUs = us;
                if (step == SB.HExit && !r.Ended) { r.Ended = true; sFsbCeil++; drv.InteractionQueue.OnReset(); }   // the ceiling: the drive stops first
                int tries = r.Fails + 1;
                if (SB.ExitHeld(r.Riders, x => SB.Aboard(new FsbRider(r, car, x)), x => FsbHouseholdSim(x), x => FsbEndRide(r, car, x, tries), () => FsbKeepBus(drv)))
                {
                    FsbLog("farschoolbus: household off");   // the bus is no longer held: the next tend removes it
                    return;
                }
                r.Fails = tries;
                if (SB.TellDue(tries) && !r.Told) { r.Told = true; FsbTell(); }
            }
            catch (ResetException) { throw; }
            catch (Exception) { sFsb.K[SB.Errors]++; }
        }

        // EA's own exit while the bus exists; when that keeps failing (or there is no bus), EA's reset of the Sim where it is, which
        // drops the vehicle posture. No teleport and nothing of ours is written to the Sim.
        static void FsbEndRide(FsbRun r, CarpoolWithDriver car, Sim s, int tries)
        {
            try
            {
                if (!car.HasBeenDestroyed) car.GetOut(s, false);
                if (SB.ResetDue(car.HasBeenDestroyed, tries) && SB.Aboard(new FsbRider(r, car, s))) s.SetObjectToReset();
            }
            catch (ResetException) { throw; }
            catch (Exception) { sFsb.K[SB.Errors]++; }
        }

        static void FsbTell()
        {
            FsbLog("farschoolbus: stuck, player told");
            Sims3.UI.StyledNotification.Show(new Sims3.UI.StyledNotification.Format(
                "A Sim of your household is stuck in a school bus. Reset that Sim to get it out.", Sims3.UI.StyledNotification.NotificationStyle.kSystemMessage));
        }

        // EA's release of a bus whose list emptied (CarNpcWithNpcDriver.ReleaseNpcCar, queued on the driver): taken back
        static void FsbKeepBus(Sim drv)
        {
            try
            {
                if (drv == null || drv.HasBeenDestroyed || drv.InteractionQueue == null) return;
                foreach (InteractionInstance i in new List<InteractionInstance>(drv.InteractionQueue.InteractionList))
                    if (i != null && i.GetType().Name == "ReleaseNpcCar") drv.InteractionQueue.RemoveInteractionByRef(i);
            }
            catch (ResetException) { throw; }
            catch (Exception) { sFsb.K[SB.Errors]++; }
        }

        // The record ends; what is left of the car and the driver is destroyed. False = a rider is left: nothing was destroyed, the record
        // stays (also made the live one if it was not) and the next tend, switch-off frame or save flush asks again.
        static bool FsbDrop(FsbRun r, string why)
        {
            if (SB.OldWorld(FsbHere(r.Car), FsbHere(r.Driver), r.Riders, s => FsbHere(s)))
            {
                if (sFsbRun == r) sFsbRun = null;
                FsbLog("farschoolbus: end why=oldworld");
                return true;
            }
            bool alone = r.Driver != null && !r.Driver.HasBeenDestroyed && (r.Car == null || r.Car.HasBeenDestroyed);
            r.TryUs = CbNowUs();
            if (!FsbDropObjects(r))
            {
                sFsbRun = r;
                r.Ended = true;
                if (!r.Kept) FsbLog("farschoolbus: kept why=" + why + " riders=" + r.Riders.Count);
                r.Kept = true;
                return false;
            }
            if (sFsbRun == r) sFsbRun = null;
            if (alone) sFsb.K[SB.DriverLeft]++;
            FsbLog("farschoolbus: end why=" + why + " secs=" + ((CbNowUs() - r.StartUs) / 1000000) + " seen=" + (r.Seen ? 1 : 0)
                + " drive=" + (!r.Started ? "none" : r.DriveOk ? "ok" : "no"));
            return true;
        }

        // Everybody but our own driver leaves by EA's exit (Car.GetOut: a free spot beside the car, posture popped, faded in). EA's
        // exit takes a Sim off the passenger list even when it did not get it out, so Riders remembers it. When that keeps failing,
        // FsbPlace takes the Sim off (FarSchoolBusCore.EmptyPass). True = nobody is left aboard, or EA released the car itself.
        // A household (active, so selected too) Sim aboard keeps the whole bus: nobody is let out or placed by us and nothing is
        // destroyed, on every drop path (FsbHeld). A Sim of unknown scope is moved off like an NPC. Rodney 2026-12-24, this bus
        // only: "We can page it out if we can't identify the sim. We only mind household sims" (docs/1024).
        static bool FsbEmpty(FsbRun r)
        {
            CarpoolWithDriver car = r.Car;
            if (car == null) return true;
            bool gone = car.HasBeenDestroyed;   // then only the riders already recorded are asked
            if (!gone) foreach (Sim s in car.Passengers) if (s != null && !r.Riders.Contains(s)) r.Riders.Add(s);
            Sim d = gone ? null : car.Driver;
            if (d != null && SB.DriverIsRider(d == r.Driver, IsPlayerSim(d)) && !r.Riders.Contains(d)) r.Riders.Add(d);
            if (FsbHeld(r, car)) return false;
            return SB.EmptyPass(r.Riders, s => SB.Aboard(new FsbRider(r, car, s)), s => FsbGetOut(r, car, s), s => FsbPlace(r, car, s), ref r.Fails);
        }

        // also asked right before the car is destroyed: reads the seats again
        static bool FsbHeld(FsbRun r, CarpoolWithDriver car)
        {
            if (!car.HasBeenDestroyed) foreach (Sim s in car.Passengers) if (s != null && !r.Riders.Contains(s)) r.Riders.Add(s);
            Sim d = car.HasBeenDestroyed ? null : car.Driver;
            if (d != null && FsbHouseholdSim(d) && !r.Riders.Contains(d)) r.Riders.Add(d);
            return SB.Held(r.Riders, s => SB.Aboard(new FsbRider(r, car, s)), s => FsbHouseholdSim(s));
        }

        // Rodney 2026-12-24: a distant stuck bus with an unidentified Sim aboard may be cleared; a known one holds it (docs/1024).
        // True only for a positively known household or selected Sim (not IsPlayerSim, which counts unknown as household).
        // Three reads, each on its own, so one that fails does not make a household Sim unknown.
        static bool FsbHouseholdSim(Sim s)
        {
            if (s == null) return false;
            try { if (s == Sim.ActiveActor) return true; } catch (Exception) { }
            try { if (Household.ActiveHousehold != null && s.Household == Household.ActiveHousehold) return true; } catch (Exception) { }
            try
            {
                ulong id = s.SimDescription.SimDescriptionId;
                foreach (SimDescription d in Household.ActiveHousehold.AllSimDescriptions) if (d != null && d.SimDescriptionId == id) return true;
            }
            catch (Exception) { }
            return false;
        }

        static void FsbGetOut(FsbRun r, CarpoolWithDriver car, Sim s)
        {
            try { SB.LetOut(new FsbRider(r, car, s)); }
            catch (ResetException) { throw; }
            catch (Exception) { sFsb.K[SB.Errors]++; }
        }

        // EA's exit kept failing: off the bus by hand (FarSchoolBusCore.Place). No school field is ours to reset (no ride of ours
        // boards anybody); the queue reset runs EA's cleanups.
        static bool FsbPlace(FsbRun r, CarpoolWithDriver car, Sim s)
        {
            try { return SB.Place(new FsbRider(r, car, s)); }
            catch (ResetException) { throw; }
            catch (Exception) { sFsb.K[SB.Errors]++; return false; }
        }

        // the object the loaded world knows under this id is this one [inferred: an old world's object never is]
        static bool FsbHere(Sims3.Gameplay.Abstracts.GameObject o) { return o != null && Sims3.Gameplay.Abstracts.GameObject.GetObject(o.ObjectId) == o; }

        sealed class FsbRider : SB.IRider
        {
            readonly FsbRun r; readonly CarpoolWithDriver car; readonly Sim s;
            Vector3 pos, fwd;
            public FsbRider(FsbRun run, CarpoolWithDriver bus, Sim sim) { r = run; car = bus; s = sim; }
            bool There { get { return s != null && !s.HasBeenDestroyed; } }
            public bool CarGone { get { return car.HasBeenDestroyed; } }
            public bool InCar { get { return There && (s.Parent == car || (s.Posture != null && s.Posture.Container == car)); } }
            public bool Listed { get { return There && !CarGone && (car.Driver == s || Array.IndexOf(car.Passengers, s) >= 0); } }
            public bool PooledDriver { get { return !CarGone && car.Driver == s && FsbPooled(s); } }
            public int OtherPassengers { get { int n = 0; if (!CarGone) foreach (Sim p in car.Passengers) if (p != null && p != s) n++; return n; } }
            public bool DriverStays { get { Sim d = CarGone ? null : car.Driver; return d != null && d != s && !FsbPooled(d); } }
            public void GetOut() { car.GetOut(s, true); }
            public bool Spot(int at)
            {
                if (at == SB.kAtBus) return FsbSpot(s, car.Position, out pos, out fwd);
                if (at == SB.kAtAny) return FsbAnySpot(s, out pos, out fwd);
                return FsbLotSpot(s, at == SB.kAtSchool ? r.School : s.LotHome, out pos, out fwd);
            }
            public void ResetQueue() { if (s.InteractionQueue != null) s.InteractionQueue.OnReset(); }
            public void Detach()
            {
                if (s.RoutingComponent != null) s.RoutingComponent.RoutingParent = null;
                s.UnParent();
            }
            public void ReleaseRef()
            {
                if (CarGone) return;
                car.ReleaseSimRef(s);
                if (car.IsActorUsingMe(s)) car.RemoveFromUseList(s);
            }
            public void Move()
            {
                s.SetPosition(pos);   // hh-allow: never a household Sim, FsbHeld returns first (docs/1024)
                s.SetForward(fwd);
                s.RemoveFromWorld();
                s.AddToWorld();
                s.SetHiddenFlags(HiddenFlags.Nothing);
                s.SetOpacity(1f, 0f);
            }
            public void Stand() { if (s.Posture != s.Standing) s.Posture = s.Standing; }
            public void Placed(int at)
            {
                FsbLog("farschoolbus: placed sim=0x" + s.ObjectId.Value.ToString("X16") + " at=" + (at == SB.kAtBus ? "bus" : at == SB.kAtSchool ? "school" : at == SB.kAtHome ? "home" : "any"));
            }
            public void NoSpot()
            {
                if (!r.NoPlace) FsbLog("farschoolbus: noplace sim=0x" + s.ObjectId.Value.ToString("X16") + " (rider kept, asked again slowly)");
                r.NoPlace = true;
            }
        }

        static bool FsbLotSpot(Sim s, Lot l, out Vector3 pos, out Vector3 fwd)
        {
            pos = fwd = Vector3.Invalid;
            return l != null && !CbOut(l) && FsbSpot(s, l.Position, out pos, out fwd);
        }

        // Last resort, so a seated Sim is not written into a save: a routable spot by any lot, else any spot EA's search gives by
        // the Sim, routable or not. Never a clouded lot.
        static bool FsbAnySpot(Sim s, out Vector3 pos, out Vector3 fwd)
        {
            foreach (Lot l in LotManager.AllLots)
                if (FsbLotSpot(s, l, out pos, out fwd)) return true;
            return FsbSpot(s, s.Position, false, out pos, out fwd);
        }

        // Never on a clouded lot (CbOut).
        static bool FsbSpot(Sim s, Vector3 near, out Vector3 pos, out Vector3 fwd) { return FsbSpot(s, near, true, out pos, out fwd); }

        static bool FsbSpot(Sim s, Vector3 near, bool routable, out Vector3 pos, out Vector3 fwd)
        {
            World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(near);
            fgl.BooleanConstraints |= FindGoodLocationBooleans.PreferEmptyTiles
                | FindGoodLocationBooleans.AllowOnStreets | FindGoodLocationBooleans.AllowOnSideWalks | FindGoodLocationBooleans.AllowOnBridges;
            if (routable) fgl.BooleanConstraints |= FindGoodLocationBooleans.Routable;
            if (!GlobalFunctions.FindGoodLocation(s, fgl, out pos, out fwd)) return false;
            Lot l = LotManager.GetLotAtPoint(pos);
            return l == null || l.IsWorldLot || !CbOut(l);
        }

        static bool FsbPooled(Sim s)
        {
            CarNpcManager cm = CarNpcManager.Singleton;
            return cm != null && cm.NpcDriversManager != null && cm.NpcDriversManager.IsNpcDriver(s);
        }

        // Riders out first; then the driver released to EA's pool and destroyed, then the car; never a household-scope Sim.
        // False = somebody is left aboard (or it could not be read): nothing destroyed.
        static bool FsbDropObjects(FsbRun r)
        {
            CarpoolWithDriver car = r.Car;
            Sim drv = r.Driver;
            // mutant: ["bus: destroyed with a rider aboard", "try { if (!FsbEmpty(r)) return false; }", "try { FsbEmpty(r); }"]
            try { if (!FsbEmpty(r)) return false; }
            catch (ResetException) { throw; }
            // mutant: ["bus: unreadable counts as empty", "return false; }   // unreadable: not destroyed", "}"]
            catch (Exception) { sFsb.K[SB.Errors]++; return false; }   // unreadable: not destroyed
            FsbDriverGone(drv);
            // mutant: ["bus: a household Sim boarded during the drop", "if (car != null && FsbHeld(r, car)) return false;", ""]
            if (car != null && FsbHeld(r, car)) return false;
            try { if (car != null && !car.HasBeenDestroyed) car.Destroy(); }
            catch (ResetException) { throw; }
            catch (Exception)
            {
                sFsb.K[SB.Errors]++;
                try { if (car != null && !car.HasBeenDestroyed && car.InWorld) car.RemoveFromWorld(); } catch (Exception) { }   // backstop: EA destroys an out-of-world carpool car on load
            }
            return true;
        }

        // Our pool driver released to EA and destroyed, its queue (FsbDrive, running or queued) with it; never a household-scope Sim.
        static void FsbDriverGone(Sim drv)
        {
            try
            {
                if (drv != null && !drv.HasBeenDestroyed && !IsPlayerSim(drv))
                {
                    if (drv.InteractionQueue != null) drv.InteractionQueue.OnReset();   // EA's reset: stops a running one now, not at the next tick
                    CarNpcManager cm = CarNpcManager.Singleton;
                    NpcDriversManager pool = cm != null ? cm.NpcDriversManager : null;
                    if (pool != null) pool.ReleaseNpcDriver(drv);
                    drv.Destroy();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { sFsb.K[SB.Errors]++; }
        }

        // FpSaveFlush (FarSimPark.cs), before EA writes: our bus never reaches the save, in view or not,
        // unless a household Sim is aboard (held: saved with rider and pool driver, the ride goes on) or a rider could not be let out
        // or placed (logged "kept", our driver goes): a destroyed seat would lose the Sim.
        static void FsbSaveFlush()
        {
            FsbRun r = sFsbRun;
            if (r == null) return;
            bool seen = r.Car != null && !r.Car.HasBeenDestroyed && r.Car.InWorld && World.IsObjectOnScreen(r.Car.ObjectId);
            // a kept bus is never saved with our interaction: FsbDrive is a ts3fixes type
            r.Fails = SB.kGetOutTries;   // no later pass before EA writes: this one places whoever EA's exit leaves aboard
            if (!FsbDrop(r, "save"))
            {
                if (!FsbHoldsHousehold(r)) { FsbDriverGone(r.Driver); return; }
                Sim drv = r.Driver;
                if (drv == null || drv.HasBeenDestroyed || drv.InteractionQueue == null) return;
                drv.InteractionQueue.OnReset();   // FsbDrive out of the file; the driver keeps the seat
                FsbKeepBus(drv);
                r.Resume = true; r.Ended = false; r.TryUs = 0; r.Fails = 0;
                return;
            }
            sFsb.K[SB.SaveDrop]++;
            if (seen) sFsb.K[SB.SaveDropSeen]++;
            FsbLog(sFsb.Line("farschoolbus: flush"));
        }

        // The drive, on the driver's own queue. EA's calls: DriveToLotInCar to the school, then DriveOffscreenAndRelease
        // (Batch589Logic.cs uses both on a carpool bus). Never saved: FsbSaveFlush takes it off the driver's queue first.
        static bool FsbDriveRun(Sim a)
        {
            FsbRun r = sFsbRun;
            if (r == null || r.Driver != a || r.Car == null || r.Car.HasBeenDestroyed || r.School == null) return false;
            r.Started = true;
            sFsb.K[SB.Drive]++;
            bool ok = false;
            try { ok = CarNpcManager.Singleton.DriveToLotInCar(r.Car, a, r.School, false); }
            finally
            {
                r.DriveOk = ok; r.Ended = true; sFsb.K[ok ? SB.DriveOk : SB.DriveNo]++;   // ended: the tend removes it once unseen
                if (FsbHoldsHousehold(r)) FsbKeepBus(a);   // EA's exit at the route's end failed for them: the bus stays
            }
            // mutant: ["bus: EA releases it with a rider aboard", "r.Car.InWorld && FsbEmpty(r) && ", "r.Car.InWorld && "]
            if (!r.Car.HasBeenDestroyed && r.Car.InWorld && FsbEmpty(r) && !r.Car.HasBeenDestroyed) r.Car.DriveOffscreenAndRelease(r.School);   // in view at the school: EA drives it off
            return ok;
        }

        [DoesntRequireTuning]
        public sealed class FsbDrive : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, FsbDrive>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Drive"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
                {
                    return a == target && sFsbRun != null && sFsbRun.Driver == a;
                }
            }

            protected override bool Run() { return FsbDriveRun(Actor); }
        }

        static void FsbLog(string s) { if (sFsbLines++ < kFsbLogCap) DiagLine(s); }

        // harness read-back (reflect_call Ts3Fixes.Fixes.FarSchoolBusStatus)
        public static string FarSchoolBusStatus()
        {
            return sFsb.Line("farschoolbus: status on=" + (FsbOn() ? 1 : 0) + " schools=" + sFsbSchools.Count + " hh-carpools=" + sFsbHh.Count + " ea-seen=" + sFsb.SeenCount);
        }

        // harness check (reflect_call Ts3Fixes.Fixes.FarSchoolBusCheck "<mode>"):
        //   "arm" keeps the counters; "aim" puts the camera on a road point 40-80 m from the entry of a school whose lot is loaded;
        //   "wait" the counts since arm (never throws, for a step's until); "bus expect fixed" a bus made and seen on screen since
        //   arm; "end expect clean" no bus of ours left, none forced; "weekend expect none" nothing made, not-a-school-day counted;
        //   "save expect clean" the save flush dropped it and none is left; "expect broken" the switch off, nothing made.
        //   Every mode: player, made-onscreen and errors stay 0 since arm. A WRONG answer throws, so the repro step fails.
        static long FsbSince(int i) { return sFsb.K[i] - sFsbArm[i]; }
        public static string FarSchoolBusCheck(string what)
        {
            string r;
            bool clean = FsbSince(SB.Player) == 0 && FsbSince(SB.MadeOnScreen) == 0 && FsbSince(SB.Errors) == 0;
            bool live = sFsbRun != null;
            if (what == "arm") { Array.Copy(sFsb.K, sFsbArm, SB.kK); r = "armed: " + FarSchoolBusStatus(); }
            else if (what == "aim") r = FsbAim();
            else if (what == "board") r = FsbTestBoard(false);
            else if (what == "board household") r = FsbTestBoard(true);
            else if (what == "ride") r = FsbTestRide();
            else if (what == "posture expect sane") r = FsbTestPosture();
            else if (what == "riders expect held") r = FsbTestHeld();
            else if (what == "riders expect aboard") r = FsbTestAboard();
            else if (what == "riders expect off" || what == "riders expect alive") r = FsbTestRiders(what == "riders expect off");
            else if (what == "wait") r = (clean ? "armed: " : "WRONG: ") + "wait made " + FsbSince(SB.Made) + " seen " + FsbSince(SB.Seen) + " live " + (live ? 1 : 0) + " ended " + (FsbSince(SB.Gone) + FsbSince(SB.Removed) + FsbSince(SB.Forced));
            else if (what == "bus expect fixed") r = (FsbSince(SB.Made) > 0 && FsbSince(SB.Seen) > 0 && clean ? "as expected: " : "WRONG: ") + "made " + FsbSince(SB.Made) + " seen " + FsbSince(SB.Seen);
            else if (what == "end expect clean") r = (!live && FsbSince(SB.Forced) == 0 && clean ? "as expected: " : "WRONG: ") + "live " + (live ? 1 : 0) + " forced " + FsbSince(SB.Forced);
            else if (what == "weekend expect none") r = (FsbSince(SB.Made) == 0 && FsbSince(SB.NotSchoolDay) > 0 && clean ? "as expected: " : "WRONG: ") + "made " + FsbSince(SB.Made) + " notschoolday " + FsbSince(SB.NotSchoolDay);
            else if (what == "save expect clean") r = (!live && FsbSince(SB.SaveDrop) > 0 && clean ? "as expected: " : "WRONG: ") + "live " + (live ? 1 : 0) + " savedrop " + FsbSince(SB.SaveDrop);
            else if (what == "expect broken") r = (!FsbOn() && !live && FsbSince(SB.Made) == 0 ? "as expected: " : "WRONG: ") + "switch off";
            else r = "WRONG: unknown mode";
            if (what != "arm" && what != "aim" && !what.StartsWith("board")) r += " player " + FsbSince(SB.Player) + " made-onscreen " + FsbSince(SB.MadeOnScreen) + " errors " + FsbSince(SB.Errors) + " (" + what + ")";
            DiagLine("farschoolbus check: " + r);
            if (!r.StartsWith("as expected") && !r.StartsWith("armed") && !r.StartsWith("aimed") && !r.StartsWith("boarded") && !r.StartsWith("hollow")) throw new InvalidOperationException("farschoolbus check: " + r);
            return r;
        }

        // harness only (queue fsbempty-riders): two NPC Sims put aboard the live bus, never a household or unknown-scope one.
        static readonly List<ulong> sFsbTest = new List<ulong>();
        // "board household" (queue fsbempty-riders, harness test save only): one household Sim, not the selected one, instead.
        static bool sFsbTestHh;
        static int sFsbCeil;   // drives stopped by the hard ceiling since the boarding (harness read-back)
        static string FsbTestBoard(bool household)
        {
            if (sFsbRun == null || sFsbRun.Car == null || sFsbRun.Car.HasBeenDestroyed) return "hollow: no bus";
            sFsbTest.Clear(); sFsbTestHh = household; sFsbCeil = 0;
            int want = household ? 1 : 2;
            string ids = "";
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (sFsbTest.Count == want) break;
                if (s == null || s.HasBeenDestroyed || (household ? !FsbHouseholdSim(s) || s == Sim.ActiveActor : IsPlayerSim(s)) || s == sFsbRun.Driver || !s.InWorld || s.Parent != null || (household && FsbSchoolOf(s) == null) || !(household ? s.SimDescription.ChildOrAbove : s.SimDescription.TeenOrAbove) || FsbPooled(s)) continue;
                s.InteractionQueue.CancelAllInteractions();
                sFsbRun.Car.PutInPassenger(s);   // hh-allow: test hook; a household Sim only in "board household", on a harness test save
                if (!SB.Aboard(new FsbRider(sFsbRun, sFsbRun.Car, s))) continue;
                sFsbTest.Add(s.SimDescription.SimDescriptionId);
                ids += " 0x" + s.SimDescription.SimDescriptionId.ToString("X16");
            }
            return sFsbTest.Count == want ? "boarded: " + want + ids : "hollow: boarded " + sFsbTest.Count + (household ? " household" : "");
        }

        // asked right before the save: a drive that ended first proves nothing (hollow); a boarded Sim that is gone is a fault
        static string FsbTestAboard()
        {
            int ok = 0, lost = 0;
            foreach (ulong id in sFsbTest)
            {
                SimDescription d = SimDescription.Find(id);
                Sim s = d != null ? d.CreatedSim : null;
                if (s == null || s.HasBeenDestroyed) lost++;
                else if (sFsbRun != null && sFsbRun.Car != null && SB.Aboard(new FsbRider(sFsbRun, sFsbRun.Car, s))) ok++;
            }
            return (lost > 0 ? "WRONG: " : ok > 0 && ok == sFsbTest.Count ? "as expected: " : "hollow: ") + "riders-aboard " + ok + " of " + sFsbTest.Count;
        }

        // asked right after a save: the household Sim is still aboard the kept bus, which has its pool driver
        static string FsbTestHeld()
        {
            if (!sFsbTestHh || sFsbTest.Count == 0) return "hollow: no household Sim boarded";
            bool held = sFsbRun != null && sFsbRun.Car != null && !sFsbRun.Car.HasBeenDestroyed && sFsbRun.Car.Driver != null && FsbHoldsHousehold(sFsbRun);
            return (held ? "as expected: " : "WRONG: ") + "held " + (held ? 1 : 0);
        }

        // the boarded Sims still there, in the world and aboard no bus
        static bool FsbTestOff(Sim s) { return s != null && !s.HasBeenDestroyed && s.InWorld && !(s.Parent is CarpoolWithDriver) && !(s.Posture != null && s.Posture.Container is CarpoolWithDriver); }

        // the ride after a reload, for a step's until: never throws while waiting. drive-ok is absolute: a new world cleared it.
        static string FsbTestRide()
        {
            int off = 0;
            foreach (ulong id in sFsbTest)
            {
                SimDescription d = SimDescription.Find(id);
                Sim s = d != null ? d.CreatedSim : null;
                if (FsbTestOff(s)) off++;
                CarpoolWithDriver c = s != null && s.Posture != null ? s.Posture.Container as CarpoolWithDriver : null;
                if (c != null && c.HasBeenDestroyed) return "WRONG: a boarded Sim sits in a destroyed bus";
            }
            return "armed: ride off=" + off + "/" + sFsbTest.Count + " drive-ok=" + sFsb.K[SB.DriveOk] + " ceiling=" + sFsbCeil + " bus=" + (sFsbRun != null ? 1 : 0);
        }

        // after a reload, once adopted: the bus is alive, its pool driver sits in it, every boarded Sim is aboard with the bus as posture container
        static string FsbTestPosture()
        {
            FsbRun r = sFsbRun;
            if (r == null) return sFsb.K[SB.DriveOk] > 0 ? "hollow: ride over before the check" : "armed: not adopted yet";
            CarpoolWithDriver car = r.Car;
            bool ok = sFsbTest.Count > 0 && car != null && !car.HasBeenDestroyed && r.Driver != null && car.Driver == r.Driver && r.Driver.Posture != null && r.Driver.Posture.Container == car;
            foreach (ulong id in sFsbTest)
            {
                SimDescription d = SimDescription.Find(id);
                Sim s = d != null ? d.CreatedSim : null;
                ok = ok && s != null && !s.HasBeenDestroyed && SB.Aboard(new FsbRider(r, car, s)) && s.Posture != null && s.Posture.Container == car;
            }
            return (ok ? "as expected: " : "WRONG: ") + "posture sane " + (ok ? 1 : 0);
        }

        // the boarded Sims are all there, in the world and aboard no bus; "off" also wants no bus of ours
        static string FsbTestRiders(bool wantNoBus)
        {
            int ok = 0;
            foreach (ulong id in sFsbTest)
            {
                SimDescription d = SimDescription.Find(id);
                Sim s = d != null ? d.CreatedSim : null;
                if (FsbTestOff(s)) ok++;
            }
            if (sFsbTest.Count == 0) return "hollow: nobody boarded";
            return (ok == sFsbTest.Count && (!wantNoBus || sFsbRun == null) ? "as expected: " : "WRONG: ") + "riders-off " + ok + " of " + sFsbTest.Count;
        }

        // The camera, close and settled, on a road point near the school whose lot is loaded and has the lowest id (the same
        // school every run of a world). The road query answers off-screen points: the camera is elsewhere when this runs.
        static string FsbAim()
        {
            FsbScan();
            FsbSchool best = null;
            foreach (FsbSchool x in sFsbSchools)
                if (x.L != null && !x.L.HasBeenDestroyed && !CbOut(x.L) && (best == null || x.L.LotId < best.L.LotId)) best = x;
            if (best == null) return "WRONG: no school with its lot loaded";
            Vector3 e = best.L.EntryPoint();
            Vector3[] pos;
            if (FarRoadAsk(e, FindPlaceOnRoadOption.Road, 80f, out pos))
                foreach (Vector3 t in pos)
                {
                    float d = SB.Dist(t.x, t.z, e.x, e.z);
                    if (d < 40f || d > 80f) continue;
                    FarRoadTook();
                    CameraController.SetPositionAndTarget(new Vector3(t.x, t.y + 40f, t.z - 30f), t);
                    return "aimed: school=0x" + best.L.LotId.ToString("X16") + " hours=" + best.Start.ToString("0.##") + "-" + best.Finish.ToString("0.##")
                        + " road=" + (int)t.x + "," + (int)t.z + " from-entry-m=" + (int)d;
                }
            return "WRONG: no road point 40-80 m from the school entry";
        }
    }
}
