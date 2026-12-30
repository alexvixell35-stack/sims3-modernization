using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 sec. 74 kCloudedRabbitHoleHousehold (default off; needs kCloudedRabbitHoleLive): the job / school lot of a household,
    // selected or unknown-scope Sim may stay clouded between commutes (Rodney 2026-12-05).
    //   park: at load the owner id of a household-scope job / school / quit career whose rabbit hole is out is masked while EA's
    //       CareerManager.OnLoadFixup runs, so EA's whole setup runs (work alarms, carpool, events) and only the building binding is
    //       skipped; the career stays in the manager unbound with its id, and RhHhBind does EA's bind step once the lot is in.
    //   rule (RhHhMust): the row stays in while a household-scope Sim it may host is at work / inside / commuting, an on-demand
    //       page-in is pending, the schedule is unknown, or the commute window is open (start - 3 h to shift end on a work day);
    //       every per-frame reader of the job building must be classified with its guard installed, else household rows stay in.
    //   readers (sec. 74.2): guarded from the mark-time record, null-safe skip, page-in first, or reachable only while the lot is
    //       in by rule. A guard that does not install makes RhHhReadersOk false (fail closed, logged once).
    //   late page-in: the Sim leaves once the lot is in; the wait is logged and compensated in the late check (sec. 74.3).
    public static partial class Fixes
    {
        static bool RhHhOn() { return RhLiveOn() && Instantiator.kCloudedRabbitHoleHousehold; }

        // parked household-scope occupations: in the manager, unbound, waiting for their lot (also in sRhHeld for the rebind)
        static readonly Dictionary<SimDescription, bool> sRhHhParked = new Dictionary<SimDescription, bool>();
        static readonly Dictionary<SimDescription, double> sRhHhDemand = new Dictionary<SimDescription, double>();   // on-demand page-in asked at (sim hour)
        static readonly Dictionary<SimDescription, DateAndTime> sRhHhWaitFrom = new Dictionary<SimDescription, DateAndTime>();   // sim time the Sim started waiting
        static readonly Dictionary<SimDescription, double> sRhHhWaitMin = new Dictionary<SimDescription, double>();  // our wait before the shift (sim minutes)
        static bool sRhHhReadersOk;
        static string sRhHhReaderFail;

        static void RhHhReset() { sRhHhMasking.Clear(); sRhParkLot.Clear(); sRhHhComp.Clear(); sRhHhParked.Clear(); sRhHhDemand.Clear(); sRhHhWaitFrom.Clear(); sRhHhWaitMin.Clear(); sRhHhPerfOwed.Clear(); sRhHhTrips.Clear(); }

        static readonly FieldInfo sRhLoc = typeof(Career).GetField("mCareerLoc", kInstAll);
        static readonly FieldInfo sRhStarted = typeof(Career).GetField("mTimeStartedWork", kInstAll);
        static readonly FieldInfo sRhBeepCount = typeof(LawEnforcement).GetField("mBeeperEventsThisWeek", kInstAll);
        static readonly FieldInfo sRhSpecial = typeof(Occupation).GetField("mIsSpecialWorkTime", kInstAll);
        static readonly FieldInfo sRhSpecialEnd = typeof(Occupation).GetField("mHourSpecialWorkTimeEnds", kInstAll);

        // the lot of career c's building (docs/370 sec. 159 owner record): the per-career record written at park (mark record of the
        // owner id, or the lot it detached from), else the mark's rabbit-hole record of the owner id, else the one out row whose
        // career bits may host it; 0 = none or more than one (fail closed)
        static ulong RhHhLotOf(Career c)
        {
            ulong rec;
            if (sRhParkLot.TryGetValue(c, out rec)) return rec;
            ObjectGuid og;
            if (!sRhHhMasking.TryGetValue(c, out og)) og = (ObjectGuid)sRhOwner.GetValue(c);
            rec = RhRecLot(og);
            if (rec != 0) { sRhParkLot[c] = rec; return rec; }
            ulong g = (ulong)c.Guid, found = 0;
            int n = CbCount();
            for (int i = 0; i < n; i++)
            {
                ulong id = CloudedIc.Id(i);
                uint f = CbRow(id);
                if ((f & CloudedReaderProxyCore.kFlagProxy) == 0 || (f & CloudedReaderProxyCore.kPxRabbitHole) == 0 || !CloudedRhLiveCore.MayHost(f, g)) continue;
                if (found != 0) return 0;
                found = id;
            }
            return found;
        }

        // park (design note sec. 74.5): FixHook masks the owner id of every household-scope career (job, school, quit careers) whose
        // building is out and whose lot is known, then EA's whole load setup runs (tones, level, work-day alarms, career events,
        // OnStartup carpool) and only the building binding is skipped; the id comes back right after, nothing is deferred
        sealed class RhHhMask { public Career C; public ObjectGuid G; }
        static List<RhHhMask> RhHhMaskAll(CareerManager cm)
        {
            if (!RhParkOn() || CbCount() <= 0) return null;   // docs/370 sec. 159: every scope parks (was household scope only)
            List<RhHhMask> r = null;
            List<Occupation> os = new List<Occupation>();
            os.Add(sRhJob.GetValue(cm) as Occupation); os.Add(sRhSchool.GetValue(cm) as Occupation);
            if (cm.QuitCareers != null) os.AddRange(cm.QuitCareers.Values);
            foreach (Occupation o in os)
            {
                Career c = o as Career;
                if (c == null || c.OwnerDescription == null) continue;
                ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
                string why = g == ObjectGuid.InvalidObjectGuid ? "no-owner-id" : GameObject.GetObject(g) != null ? "owner-exists" : RhHhNoPark(c) ? "no-park" : RhHhPsMaskThrows(c) ? "ps-mask-throws" : null;
                if (why != null) { CkNoMaskLog(c, why, g); continue; }
                if (RhHhLotOf(c) == 0) { CkNoMaskLog(c, "location-unregistered", g); CbDiag("cloudedborn: rhhh no park (owner not in the mark records, not one out row: old hold) sim=" + c.OwnerDescription.FullName); continue; }
                sRhOwner.SetValue(c, ObjectGuid.InvalidObjectGuid);
                if (r == null) r = new List<RhHhMask>();
                r.Add(new RhHhMask { C = c, G = g });
                sRhHhMasking[c] = g;
            }
            return r;
        }

        // careers masked while EA's CareerManager.OnLoadFixup runs: its last step, CreatedSim.CareerOnStartup -> Career.OnStartup ->
        // ScheduleCarpool, reads CarpoolLotEndLocation = CareerLoc.Owner... before the park is recorded; unguarded, that NRE aborts
        // SimDescription.Fixup and SimDescription.PostLoadFixUp disposes the Sim (job and household gone: sv-clouded-proxy 1208,
        // Judy Bunch / Tamara Donner / Gus Hart) [verified in the decompiled code]. RhHhCarpoolHook serves these from the row too.
        static readonly Dictionary<Career, ObjectGuid> sRhHhMasking = new Dictionary<Career, ObjectGuid>();   // career -> its masked owner id
        // ProSports.ScheduleGameDayCarpool (selectable owner) reads CareerLoc.Owner directly, no row can stand in: that career is
        // not masked at load (it takes the old hold) instead of throwing inside the fixup
        static bool RhHhPsMaskThrows(Career c)
        {
            Sim s = c is ProSports && c.OwnerDescription != null ? c.OwnerDescription.CreatedSim : null;
            return s != null && s.IsSelectable;
        }

        // FixHook after EA's fixup: ids back; a job / school EA kept is parked (in the manager, unbound) and waits in the hold
        static void RhHhUnmask(CareerManager cm, List<RhHhMask> ms)
        {
            if (ms == null) return;
            SimDescription d = null;
            foreach (RhHhMask m in ms) { sRhOwner.SetValue(m.C, m.G); sRhHhMasking.Remove(m.C); if (d == null) d = m.C.OwnerDescription; }
            if (d == null) return;
            Occupation job = null, school = null;
            foreach (RhHhMask m in ms) { if (cm.Occupation == m.C) job = m.C; if (cm.School == m.C) school = m.C; }
            if (job == null && school == null) return;
            sRhHhParked[d] = true;
            RhHeld h;
            if (!sRhHeld.TryGetValue(d, out h)) sRhHeld[d] = h = new RhHeld();
            if (job != null) h.Job = job;
            if (school != null) h.School = school;
            if (sRhHhParked.Count <= 20) CbDiag("cloudedborn: rhhh park sim=" + d.FullName + " job=" + (job != null) + " school=" + (school != null));
        }

        // RhTick, the lot is back: EA's bind step only (Career.OnLoadFixup's owner-id match: CareerLoc = that location, Sim added to
        // its Workers), for the parked job / school and the quit careers. False = the building is not in Career.Locations (the
        // caller then runs EA's own fixup: vanilla's answer for a missing building)
        static bool RhHhBind(SimDescription d)
        {
            CareerManager cm = d == null ? null : d.CareerManager;
            if (cm == null) return false;
            List<Occupation> os = new List<Occupation>();
            os.Add(cm.Occupation); os.Add(cm.School);
            if (cm.QuitCareers != null) os.AddRange(cm.QuitCareers.Values);
            bool all = true;
            sRhPaging = true;   // Career.Locations: no page-in of other rows from our own read
            try
            {
                foreach (Occupation o in os)
                {
                    Career c = o as Career;
                    if (c == null || sRhLoc.GetValue(c) != null) continue;
                    ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
                    if (g == ObjectGuid.InvalidObjectGuid) continue;
                    CareerLocation hit = null;
                    if (c.Locations != null) foreach (CareerLocation l in c.Locations) if (l != null && l.Owner != null && l.Owner.ObjectId == g) { hit = l; break; }
                    if (hit == null) { if (o == cm.Occupation || o == cm.School) all = false; continue; }
                    sRhLoc.SetValue(c, hit);
                    sRhParkLot.Remove(c);
                    if (!hit.Workers.Contains(d)) hit.Workers.Add(d);
                }
            }
            finally { sRhPaging = false; }
            return all;
        }

        static bool RhHhParkedOcc(Occupation o)
        {
            if (o == null || o.OwnerDescription == null || !sRhHhParked.ContainsKey(o.OwnerDescription)) return false;
            Career c = o as Career;
            return c != null && sRhLoc.GetValue(c) == null;   // the field: the getter hook (sec. 74.10) walks the stack for a parked career
        }

        // RhLiveMust, household scope: null = this occupation does not need its lot now
        static string RhHhMust(SimDescription d, Occupation o)
        {
            if (!sRhHhParked.ContainsKey(d)) return "rabbit hole bound job";
            if (!RhHhOn() && RhScope(d) == CloudedRhLiveCore.kHousehold) return "rabbit hole bound job";   // the household rule needs its switch
            return CloudedRhHouseholdCore.MustLoad(RhHhFacts(d, o));
        }

        static CloudedRhHouseholdCore.Facts RhHhFacts(SimDescription d, Occupation o)
        {
            CloudedRhHouseholdCore.Facts f = new CloudedRhHouseholdCore.Facts();
            try
            {
                f.ReadersOk = sRhHhReadersOk;
                Sim s = d.CreatedSim;
                Career c = o as Career;
                if (s != null && s.RabbitHoleCurrent != null) f.AtLotOrInside++;
                if (s != null && RhHhCommuting(s)) f.Commuting++;
                if (sRhHhDemand.ContainsKey(d)) f.OnDemand++;
                if (c == null || c.CurLevel == null) f.ScheduleUnknown++;
                else if (CloudedRhHouseholdCore.InWindow(c.IsWorkDay, SimClock.HoursPassedOfDay, c.StartTime, c.CurLevel.DayLength)) f.InWindow++;
                if (c is ProSports && RhHhPsWindow()) f.InWindow++;   // docs/370 §130: stadium in on game days
                f.Known = true;
            }
            catch (Exception) { f.Known = false; }
            return f;
        }

        // a work / school trip in the queue (go to work, go to school, carpool / bus ride)
        static bool RhHhCommuting(Sim s)
        {
            if (s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == null) continue;
                string n = i.GetType().Name;
                if (n.IndexOf("Work", StringComparison.Ordinal) >= 0 || n.IndexOf("School", StringComparison.Ordinal) >= 0 || n.IndexOf("Carpool", StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        // on demand (sec. 74.4): a household Sim heads for its job building outside the schedule; the rows that may host it page in
        // now (synchronous) and the rebind follows in RhTick
        static void RhHhDemand(Occupation o, string why)
        {
            if (!RhHhParkedOcc(o) || OnWorker()) return;
            SimDescription d = o.OwnerDescription;
            sRhHhDemand[d] = SimClock.HoursPassedOfDay;
            ulong g = (ulong)o.Guid;
            RhPageRows(f => CloudedRhLiveCore.MayHost(f, g), "household " + why);
            sRhAnyOut = CbRhOut();   // the rebind follows in RhTick once the page-in replayed (RabbitHole.OnLoad fills Career.Locations)
        }

        // RhTick: a parked Sim leaves the parked set once rebound; a Sim that waited for its lot gets its wait recorded
        static void RhHhAfterRebind(SimDescription d)
        {
            sRhHhParked.Remove(d); sRhHhDemand.Remove(d);
            DateAndTime from;
            if (!sRhHhWaitFrom.TryGetValue(d, out from)) return;
            sRhHhWaitFrom.Remove(d);
            double min = SimClock.ElapsedTime(TimeUnit.Minutes, from);
            sRhHhWaitMin[d] = min;
            string l = "cloudedborn: rhhh late page-in sim=" + d.FullName + " wait=" + min.ToString("F1") + " min";
            ShortcutLog(l); DiagLine(l);
        }

        // ---- commute log (both games): per household-scope worker, leave and arrive hour per shift ----
        sealed class RhHhTrip { public bool Going, AtWork; public double Start, Leave = -1, Arrive = -1; public int Day; }
        static readonly Dictionary<SimDescription, RhHhTrip> sRhHhTrips = new Dictionary<SimDescription, RhHhTrip>();
        static readonly List<string> sRhHhCommutes = new List<string>();
        static List<string> sRhHhCommuteBase;   // game 1 (vanilla control), kept across world loads (script statics), never saved

        static void RhHhTick()
        {
            if (!RhHhOn()) return;
            Household hh = Household.ActiveHousehold;
            if (hh == null) return;
            try
            {
                foreach (SimDescription d in hh.AllSimDescriptions)
                {
                    Sim s = d == null ? null : d.CreatedSim;
                    CareerManager cm = d == null ? null : d.CareerManager;
                    if (s == null || cm == null) continue;
                    Career c = (cm.Occupation as Career) ?? (cm.School as Career);
                    if (c == null || c.CurLevel == null) continue;
                    // a parked Sim whose commute starts before its lot is in: it waits (logged, compensated in the late check)
                    if (CloudedRhHouseholdCore.WaitStarts(RhHhParkedOcc(c), CloudedRhHouseholdCore.InWindow(c.IsWorkDay, SimClock.HoursPassedOfDay, c.StartTime, c.CurLevel.DayLength),
                        SimClock.HoursPassedOfDay, CloudedRhHouseholdCore.LeaveHour(c.StartTime, c.AverageTimeToReachWork), sRhHhWaitFrom.ContainsKey(d)))
                        sRhHhWaitFrom[d] = SimClock.CurrentTime();
                    RhHhTrip t;
                    if (!sRhHhTrips.TryGetValue(d, out t)) sRhHhTrips[d] = t = new RhHhTrip();
                    bool going = RhHhCommuting(s), at = s.IsAtWork;
                    double now = SimClock.HoursPassedOfDay;
                    if (going && !t.Going && t.Leave < 0) { t.Leave = now; t.Start = c.StartTime; t.Day = (int)SimClock.ElapsedTime(TimeUnit.Days); }
                    if (at && !t.AtWork) t.Arrive = now;
                    if (at) RhHhPerfTick(d, c, t.Arrive);
                    if (!at && t.AtWork && t.Leave >= 0)
                    {   // shift over: one line per shift
                        double w; sRhHhWaitMin.TryGetValue(d, out w);
                        string l = "rhhh commute sim=" + d.SimDescriptionId.ToString("X16") + " day=" + t.Day + " start=" + t.Start.ToString("F2") + " leave=" + t.Leave.ToString("F2")
                            + " arrive=" + t.Arrive.ToString("F2") + " late=" + (t.Arrive > t.Start + 0.01 ? 1 : 0) + " wait=" + w.ToString("F1") + " perf=" + c.Performance.ToString("F1");
                        sRhHhCommutes.Add(l); DiagLine("cloudedborn: " + l);
                        sRhHhWaitMin.Remove(d); sRhHhComp.Remove(d); sRhHhPerfOwed.Remove(d);
                        sRhHhTrips[d] = new RhHhTrip();
                        continue;
                    }
                    t.Going = going; t.AtWork = at;
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: rhhh tick threw " + x.GetType().Name); }
        }

        // harness ops: rhhh = parked / guard state; commute-base stores game 1's shifts; commute compares: every game-2 shift has
        // wait 0 (or a logged, compensated wait) and no more late arrivals than the control
        static string RhHhCheck(string op)
        {
            if (op == "rhhh")
            {
                int rows = 0, n = CbCount();
                for (int i = 0; i < n; i++) if (CbIsProxy(CloudedIc.Id(i), CloudedReaderProxyCore.kPxRabbitHole)) rows++;
                return "cloudedborn: rhhh parked " + sRhHhParked.Count + " rhout " + rows + " readers " + (sRhHhReadersOk ? "ok" : "FAIL " + sRhHhReaderFail)
                    + " guards " + sRhHhGuardHits + " demand " + sRhHhDemandHits + " on " + RhHhOn();
            }
            if (op == "rhhhreaders")
            {   // the career panel / tooltip paths of every household worker (parked or bound): what they read, and any throw
                int sims = 0, parked = 0, throws = 0;
                Household ah = Household.ActiveHousehold;
                if (ah != null) foreach (SimDescription d in ah.AllSimDescriptions)
                    {
                        CareerManager cm = d == null ? null : d.CareerManager;
                        if (cm == null || (cm.Occupation == null && cm.School == null)) continue;
                        sims++;
                        foreach (Occupation o in new Occupation[] { cm.Occupation, cm.School })
                        {
                            if (o == null) continue;
                            if (RhHhParkedOcc(o)) parked++;
                            try { object x = o.OfficeLocation; x = o.CareerLevel; x = o.CurLevelJobTitle; if (d.CreatedSim != null) x = d.CreatedSim.CareerLocation; }
                            catch (Exception) { throws++; }
                        }
                    }
                string l = "cloudedborn: rhhhreaders sims " + sims + " parked " + parked + " throws " + throws;
                DiagLine(l);
                return l;
            }
            if (op == "commute-base") { sRhHhCommuteBase = new List<string>(sRhHhCommutes); return "cloudedborn: commute stored " + sRhHhCommuteBase.Count; }
            if (sRhHhCommuteBase == null) return "cloudedborn: commute REFUSED no baseline";
            int late0 = 0, late1 = 0, waited = 0;
            foreach (string l in sRhHhCommuteBase) if (l.Contains(" late=1")) late0++;
            foreach (string l in sRhHhCommutes) { if (l.Contains(" late=1")) late1++; if (!l.Contains(" wait=0.0")) waited++; }
            string r = "cloudedborn: commute control " + sRhHhCommuteBase.Count + " late " + late0 + " born " + sRhHhCommutes.Count + " late " + late1 + " waited " + waited
                + (late1 <= late0 ? " ok" : " MORE-LATE");
            DiagLine(r);
            return r;
        }
        static int sRhHhGuardHits, sRhHhDemandHits;

        // ---- readers of the job building (docs/370 sec. 74.2, tools/selftest/rhhousehold/readers.tsv) ----
        // one row per reader: site, class (G guarded, S skip, P page-in first, W lot in by rule), and for G/S/P the hook that
        // installs it. A row whose hook does not install, or any F row, keeps household rows in (fail closed, logged once).
        delegate bool RhHhInstall();
        sealed class RhHhReader { public string Site; public char Cls; public RhHhInstall Install; public RhHhReader(string s, char c, RhHhInstall i) { Site = s; Cls = c; Install = i; } }

        static void ApplyCloudedRabbitHoleHousehold()
        {
            // docs/370 sec. 159: the reader guards and the occupation gate also install with the hold switch alone (every scope parks);
            // both default off: no hooks at all
            if (!Instantiator.kCloudedRabbitHoleHousehold && !Instantiator.kCloudedRabbitHoleHold) return;
            RhGateInstall();
            RhHhInstallHooks();
            List<RhHhReader> rs = RhHhReaders();
            string cls = ""; bool[] ok = new bool[rs.Count];
            for (int i = 0; i < rs.Count; i++)
            {
                cls += rs[i].Cls;
                try { ok[i] = rs[i].Install == null || rs[i].Install(); } catch (Exception) { ok[i] = false; }
                if (!ok[i] || rs[i].Cls == CloudedRhHouseholdCore.kUnclassified) sRhHhReaderFail = (sRhHhReaderFail == null ? "" : sRhHhReaderFail + ",") + rs[i].Site;
            }
            sRhHhReadersOk = CloudedRhHouseholdCore.ReadersOk(cls, ok);
            TunedLog("kCloudedRabbitHoleHousehold", sRhHhReadersOk, rs.Count + " job-building readers" + (sRhHhReadersOk ? "" : " (not ok: " + sRhHhReaderFail + ")"));
            if (!sRhHhReadersOk) ShortcutLog("cloudedborn: rhhh readers not ok, no career parks (old hold), household job lots stay in: " + sRhHhReaderFail);
        }

        // patch one method; true when the target exists and the patch went in
        static bool RhHhPatch(Type t, string method, Type hook, string repl, string stub)
        {
            if (t == null || t.GetMethod(method, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) == null) return false;
            Patch(t, method, hook, repl, stub);
            return true;
        }


        // ---- guards (sec. 74.2, built 2026-12-05) ----
        static bool sHkRepair, sHkFixUp, sHkAssign, sHkCarpool, sHkStart;
        static void RhHhInstallHooks()
        {
            sHkRepair = Patch(typeof(Career), "RepairLocation", Type.EmptyTypes, typeof(RhHhRepairHook), "RepairHook", "RepairOrig");
            sHkFixUp = Patch(typeof(CareerManager), "FixUpCareersAndCareerLocations", Type.EmptyTypes, typeof(RhHhFixUpHook), "FixUpHook", "FixUpOrig");
            sHkAssign = Patch(typeof(SimDescription), "AssignSchool", new Type[] { typeof(bool) }, typeof(RhHhSchoolHook), "AssignHook", "AssignOrig");
            sHkCarpool = Patch(typeof(Career), "get_CarpoolLotEndLocation", Type.EmptyTypes, typeof(RhHhCarpoolHook), "EndHook", "EndOrig");
            sHkStart = Patch(typeof(Career), "StartWorking", Type.EmptyTypes, typeof(RhHhStartHook), "StartHook", "StartOrig");
            sHkWork = Patch(typeof(Career), "CreateWorkInteractionInstance", Type.EmptyTypes, typeof(RhHhWorkHook), "WorkHook", "WorkOrig");
            sHkBeepLaw = Patch(typeof(LawEnforcement), "BeeperEventHandler", Type.EmptyTypes, typeof(RhHhBeepLawHook), "BeepHook", "BeepOrig");
            sHkBeepMed = Patch(typeof(Medical), "BeeperEventHandler", Type.EmptyTypes, typeof(RhHhBeepMedHook), "BeepHook", "BeepOrig");
            RhHhInstallHooks4();
            RhHhInstallHooks5();
        }

        // installs, one per guard kind (the reader table names them)
        static bool RhHhPolicy() { return true; }      // verified: our code never takes the path, or EA's null answer equals vanilla's
        static bool RhHhByWindow() { return true; }    // reachable only inside the commute window (start - 3 h to end + margin): lot in
        static bool RhHhMaskOk() { return true; }      // the FixHook owner-id mask (CloudedProxy.cs, always patched with the hold)
        static bool RhHhDetachOk() { return true; }    // RhRecloudDetach parks household workers before CareerLocation.Dispose
        static bool RhHhRepairOk() { return sHkRepair; }
        static bool RhHhFixUpOk() { return sHkFixUp && sHkRepair; }
        static bool RhHhAssignOk() { return sHkAssign; }
        static bool RhHhCarpoolOk() { return sHkCarpool; }
        static bool RhHhImportOk() { return sHkRepair; }   // mask + RepairLocation guard
        static bool RhHhWorkOk() { return sHkWork; }       // CreateWorkInteractionInstance stand-in (every caller goes through it)
        static bool RhHhBeepLawOk() { return sHkWork && sHkBeepLaw && sRhBeepCount != null; }
        static bool RhHhBeepMedOk() { return sHkWork && sHkBeepMed && sRhSpecial != null && sRhSpecialEnd != null; }
        static bool RhHhNoParkOk() { return true; }        // RhHhNoPark: that career never parks (old hold, lot stays in)

        // careers that never park: ProSports reads the live stadium any time (GamesTillSeasonEnds, career panel) and pushes its
        // game on Sim.CareerLocation from a game-day alarm outside the work-day window; no record stands in for the stadium state
        static bool RhHhNoPark(Career c) { return c is ProSports && !RhHhPsOn(); }   // docs/370 §130: parks with kCloudedRhHhProSports

        // Career.RepairLocation on a parked career: vanilla's career is bound (RepairLocation returns at once), so nothing happens
        public class RhHhRepairHook
        {
            public void RepairHook()
            {
                if (RhHhParkedOcc((Occupation)(object)this)) { sRhHhGuardHits++; return; }
                RepairOrig();
            }
            public void RepairOrig() { }
        }

        // CareerManager.FixUpCareersAndCareerLocations (every build/buy exit, edit town): a parked job / school reads as bound for
        // the call (a placeholder location nobody lists), so EA's repair and the school LeaveJob + AssignSchool branch are skipped as
        // in vanilla; the placeholder is gone before the call returns
        public static class RhHhFixUpHook
        {
            public static void FixUpHook()
            {
                List<Career> ph = null;
                CareerLocation stand = null;
                try
                {
                    if (sRhHhParked.Count > 0)
                    {
                        stand = (CareerLocation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(CareerLocation));
                        foreach (SimDescription d in sRhHhParked.Keys)
                        {
                            CareerManager cm = d == null ? null : d.CareerManager;
                            if (cm == null) continue;
                            foreach (Occupation o in new Occupation[] { cm.Occupation, cm.School })
                            {
                                Career c = o as Career;
                                if (c == null || sRhLoc.GetValue(c) != null) continue;
                                sRhLoc.SetValue(c, stand);
                                if (ph == null) ph = new List<Career>();
                                ph.Add(c);
                            }
                        }
                    }
                }
                catch (Exception x) { ShortcutLog("cloudedborn: rhhh fixup guard threw " + x.GetType().Name); }
                try { FixUpOrig(); }
                finally
                {
                    if (ph != null) { foreach (Career c in ph) if (sRhLoc.GetValue(c) == stand) sRhLoc.SetValue(c, null); sRhHhGuardHits++; }
                }
            }
            public static void FixUpOrig() { }
        }

        // SimDescription.AssignSchool(bool): a parked school pins vanilla's answer (the bound school stays, nothing is assigned); a
        // teen still in elementary school goes on to EA's high-school choice, which does not read the parked school's building
        public class RhHhSchoolHook
        {
            public bool AssignHook(bool debugCreateCareer)
            {
                SimDescription d = (SimDescription)(object)this;
                long l = RhGate(d, CloudedRhGateCore.kEnDescSchool, false);   // docs/370 sec. 159: bound (or lent) before EA's body
                try
                {
                    School s = d.CareerManager == null ? null : d.CareerManager.School;
                    if (s != null && RhHhParkedOcc(s) && !(d.Teen && s is SchoolElementary)) { sRhHhGuardHits++; return false; }   // gate yielded
                    return AssignOrig(debugCreateCareer);
                }
                finally { RhHhUnlend(l); }
            }
            public bool AssignOrig(bool debugCreateCareer) { return false; }
        }

        // Career.CarpoolLotEndLocation (ScheduleCarpool from OnStartup, OnOwnerBecameSelectable, SetLevel): the lot of the parked
        // building from the row (Lot objects stay while clouded) [inferred: the rabbit-hole proxy stands on the rabbit hole's lot]
        public class RhHhCarpoolHook
        {
            public Lot EndHook()
            {
                Career c = (Career)(object)this;
                if (RhHhParkedOcc(c) || sRhHhMasking.ContainsKey(c))   // masked: EA's own fixup, the park is recorded right after
                {
                    ulong id = RhHhLotOf(c);
                    Lot l = id == 0 ? null : LotManager.GetLot(id);
                    if (l != null) { sRhHhGuardHits++; return l; }
                }
                return EndOrig();
            }
            public Lot EndOrig() { return null; }
        }

        // Career.StartWorking: a Sim that waited for its lot (logged in RhHhAfterRebind) gets mTimeStartedWork moved back by exactly
        // that wait, so FinishWorking pays the vanilla hours (sec. 74.3)
        public class RhHhStartHook
        {
            public void StartHook() { StartOrig(); RhHhCompensate((Career)(object)this); }
            public void StartOrig() { }
        }

        // ---- work trip entry (sec. 74.6, choke point): Career.CreateWorkInteractionInstance of a parked career returns a stand-in on
        // the Sim ("wait for job lot"): the lot pages in now, the stand-in waits (frames) until RhTick has bound the job once the
        // lot's objects finished setup (sCbChecks Replayed + RhLiveReady), then runs EA's own work interaction as its continuation.
        // Callers: go-to-work alarm, HUD Go to Work / School (via CreateWorkOrCarpool / GetInteractionToTakeSimToWork), carpool and
        // bus drop-off, beepers. The leave time stays vanilla; a late page-in is paid back in RhHhCompensate.
        static bool sHkWork, sHkBeepLaw, sHkBeepMed;
        public delegate InteractionInstance RhHhThen();

        public class RhHhWorkHook
        {
            public InteractionInstance WorkHook()
            {
                Career c = (Career)(object)this;
                if (RhHhParkedOcc(c) && c.OwnerDescription.CreatedSim != null) { sRhHhGuardHits++; return RhHhStandIn(c, null); }
                return WorkOrig();
            }
            public InteractionInstance WorkOrig() { return null; }
        }

        static InteractionInstance RhHhStandIn(Career c, RhHhThen then)
        {
            RhHhDemand(c, "work trip");
            sRhHhDemandHits++;
            Sim s = c.OwnerDescription.CreatedSim;
            RhHhWaitWork w = RhHhWaitWork.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as RhHhWaitWork;
            if (w != null) { w.Job = c; w.Then = then; }
            return w;
        }

        // the stand-in's test: EA's WorkInRabbitHole / GoToSchoolInRabbitHole test without the building match (the parked job is
        // bound to its building in vanilla, so that clause holds there)
        static bool RhHhVanillaTest(Sim a, Career c, bool auto)
        {
            if (c == null || c.OwnerDescription != a.SimDescription) return false;
            if (!a.IsSelectable && Sims3.Gameplay.Situations.Party.IsGuestAtAParty(a)) return false;
            if (c is School)
            {
                if (a.School != c || a.Service != null || ((School)c).IsHavingSickDay) return false;
                return c.IsAllowedToWork() && c.DayLength != 0f;
            }
            if (a.OccupationAsCareer != c) return false;
            if (!(c.IsAllowedToWork() || c.ShouldBeAtWork()) || c.SpecialWorkDay || c.DayLength == 0f) return false;
            return !(auto && a.IsSelectable && c.CurLevel.HasCarpool && c.CarpoolEnabled && c.HoursUntilWork >= Career.kHoursBeforeStartCarpoolArrives);
        }

        // the wait for this career's lot is queued or running on its Sim
        static bool RhHhWaitQueued(Career c)
        {
            Sim s = c.OwnerDescription.CreatedSim;
            if (s == null || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                RhHhWaitWork w = i as RhHhWaitWork;
                if (w != null && w.Job == c) return true;
            }
            return false;
        }

        // one fixed line, forbidden in every queue (queue.ts NEVER_LOG): the household lost something because its lot or object is out
        static void HwMiss(string what, SimDescription d, string why)
        {
            string l = "household-miss: " + what + " lost to a lot that is out sim=" + d.FullName + " " + why;
            ShortcutLog(l); DiagLine(l);
        }

        // Interaction Run (a sim-script task): page in (again, no-op once in) and sleep a frame at a time until the job is bound
        static bool RhHhWaitBound(Career c, Sim s)
        {
            RhHhDemand(c, "wait");
            long t0 = CbNowUs();
            bool mine = s.SimDescription == c.OwnerDescription, hh = mine && IsPlayerDesc(s.SimDescription), missed = false;
            bool inTime = hh && !c.ShouldBeAtWork() && CloudedRhHouseholdCore.WaitInTime(c.HoursUntilWork, c.AverageTimeToReachWork);
            while (RhHhParkedOcc(c))
            {
                if (CloudedRhHouseholdCore.MissedStart(hh, mine, inTime, true, c.ShouldBeAtWork(), missed)) { missed = true; HwMiss(c is School ? "school" : "work", s.SimDescription, "start"); }
                if (s.HasExitReason(ExitReason.Canceled) || s.HasExitReason(ExitReason.CanceledByScript)) return false;
                if (CbNowUs() - t0 > kRhCeilingUs) { ShortcutLog("cloudedborn: rhhh wait ceiling sim=" + s.FullName); if (hh && !missed) HwMiss(c is School ? "school" : "work", s.SimDescription, "ceiling"); return false; }
                SaveSleep(1);
            }
            if (c.CareerLoc == null) { ShortcutLog("cloudedborn: rhhh wait unbound sim=" + s.FullName); return false; }   // EA's fixup dropped it
            return true;
        }

        [DoesntRequireTuning]
        public class RhHhWaitWork : Interaction<Sim, Sim>
        {
            public Career Job;
            internal RhHhThen Then;
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, RhHhWaitWork>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop)
                {
                    return a != null && a.School != null && a.Occupation == null ? "Go to School" : "Go to Work";
                }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
                {
                    return a == target;   // the real test runs on the instance (Job is set after CreateInstance)
                }
            }

            public override bool Test()
            {
                RhHhCarDef cd = InteractionDefinition as RhHhCarDef;   // car menu pick: the job rides on the definition (sec. 74.10)
                if (Job == null && cd != null) Job = cd.Job;
                return base.Test() && (Job == null || !RhHhParkedOcc(Job) || RhHhVanillaTest(Actor, Job, Autonomous));
            }

            protected override bool Run()
            {
                RhHhCarDef cd = InteractionDefinition as RhHhCarDef;
                if (Job == null && cd != null) Job = cd.Job;
                if (Job == null || !RhHhWaitBound(Job, Actor)) return false;
                InteractionInstance w = Then != null ? Then() : cd != null ? RhHhCarThen(this, cd) : Job.CreateWorkInteractionInstance();
                return w != null && Actor.InteractionQueue.PushAsContinuation(w, true);
            }
        }

        // LawEnforcement / Medical beeper (off shift, Sim at home): EA's handler sets its alarms and TNS, then pushes the work
        // interaction on CareerLoc.Owner, the only read of the building, and last; on a parked job that read throws, so the
        // stand-in is pushed in its place (same queue slot, priority and flags as EA's push)
        static void RhHhBeepStandIn(Career c)
        {
            Sim s = c.OwnerDescription.CreatedSim;
            if (s != null) { s.InteractionQueue.AddNext(RhHhStandIn(c, null)); sRhHhGuardHits++; }
        }
        public class RhHhBeepLawHook
        {
            public void BeepHook()
            {
                Career c = (Career)(object)this;
                bool parked = RhHhParkedOcc(c);
                object m0 = parked ? sRhBeepCount.GetValue(c) : null;
                try { BeepOrig(); }
                catch (NullReferenceException x)
                {
                    if (!RhHhBeepIsOurs(parked, parked && !Equals(m0, sRhBeepCount.GetValue(c)), RhHhQueueOk(c), RhHhTopFrame(x))) throw;
                    RhHhBeepStandIn(c);
                }
            }
            public void BeepOrig() { }
        }
        public class RhHhBeepMedHook
        {
            public void BeepHook()
            {
                Career c = (Career)(object)this;
                bool parked = RhHhParkedOcc(c);
                object a0 = parked ? sRhSpecial.GetValue(c) : null, b0 = parked ? sRhSpecialEnd.GetValue(c) : null;
                try { BeepOrig(); }
                catch (NullReferenceException x)
                {
                    bool marker = parked && (!Equals(a0, sRhSpecial.GetValue(c)) || !Equals(b0, sRhSpecialEnd.GetValue(c)));
                    if (!RhHhBeepIsOurs(parked, marker, RhHhQueueOk(c), RhHhTopFrame(x))) throw;
                    RhHhBeepStandIn(c);
                }
            }
            public void BeepOrig() { }
        }

        static void RhHhCompensate(Career c)
        {
            try
            {
                SimDescription d = c.OwnerDescription;
                double w;
                if (d == null || !sRhHhWaitMin.TryGetValue(d, out w) || !(w > 0) || sRhHhComp.ContainsKey(d)) return;
                DateAndTime t = (DateAndTime)sRhStarted.GetValue(c);
                long nt = CloudedRhHouseholdCore.CompensatedStartTicks(t.Ticks, w, SimClock.ConvertToTicks(1f, TimeUnit.Minutes));
                if (nt == t.Ticks) return;
                t.Ticks = nt;
                sRhStarted.SetValue(c, t);
                sRhHhComp[d] = w;
                string l = "cloudedborn: rhhh compensate sim=" + d.FullName + " back=" + w.ToString("F1") + " min";
                ShortcutLog(l); DiagLine(l);
            }
            catch (Exception x) { ShortcutLog("cloudedborn: rhhh compensate threw " + x.GetType().Name); }
        }
        static readonly Dictionary<SimDescription, double> sRhHhComp = new Dictionary<SimDescription, double>();   // compensated this shift

        // re-cloud (sec. 68.4 / 74): a household worker whose window is shut parks instead of refusing the re-cloud
        static bool RhHhCanPark(SimDescription d, Career c)
        {
            if (!RhParkOn() || c == null || d == null || RhHhNoPark(c)) return false;
            if (!RhHhOn() && RhScope(d) == CloudedRhLiveCore.kHousehold) return false;   // household lots stay in without the household rule
            // docs/370 sec. 159: RhHhDetach writes the owner record (lot of the building it leaves), so multi-building careers park too
            return CloudedRhHouseholdCore.MustLoad(RhHhFacts(d, c)) == null;
        }

        static Career RhHhCareerAt(SimDescription d, CareerLocation loc)
        {
            CareerManager cm = d == null ? null : d.CareerManager;
            if (cm == null) return null;
            if (cm.Occupation is Career && ((Career)cm.Occupation).CareerLoc == loc) return (Career)cm.Occupation;
            if (cm.School != null && cm.School.CareerLoc == loc) return cm.School;
            return null;
        }

        // RhRecloudDetach, every scope (docs/370 sec. 159): the job stays in the manager, unbound with its owner id, and leaves the location's
        // Workers, so CareerLocation.Dispose neither nulls it nor makes the Sim quit; the rebind (RhHhBind) undoes exactly this
        static void RhHhDetach(SimDescription d, CareerLocation loc)
        {
            Career c = RhHhCareerAt(d, loc);
            if (c == null) return;
            sRhLoc.SetValue(c, null);   // the field, never the CareerLoc setter (it clears the owner id)
            loc.Workers.Remove(d);
            GameObject owner = loc.Owner as GameObject;
            if (owner != null && owner.LotCurrent != null) sRhParkLot[c] = owner.LotCurrent.LotId;   // the owner record
            sRhHhParked[d] = true;
            RhHeld h;
            if (!sRhHeld.TryGetValue(d, out h)) sRhHeld[d] = h = new RhHeld();
            if (c == d.CareerManager.Occupation) h.Job = c; else h.School = c;
        }

        // ---- fourth pass (sec. 74.8): interaction-run readers wait inline, beeper catch narrowed, map view, performance credit ----
        static bool sHkTele, sHkRoutine, sHkFilm, sHkPhone, sHkCarpoolDbg, sHkBeg, sRhHhMapSub;
        static Type RhHhType(string name) { try { return Type.GetType(name); } catch (Exception) { return null; } }

        static void RhHhInstallHooks4()
        {
            Type t = RhHhType("Sims3.Gameplay.Objects.Rewards.Teleporter+TeleportToWorkOrSchool, Sims3GameplayObjects");
            sHkTele = t != null && Patch(t, "DoTeleport", null, typeof(RhHhTeleHook), "TeleHook", "TeleOrig");
            t = RhHhType("Sims3.Store.Objects.RoutineMachine+TeleportToWorkOrSchool, Sims3StoreObjects");
            sHkRoutine = t != null && Patch(t, "DoTeleport", null, typeof(RhHhRoutineHook), "TeleHook", "TeleOrig");
            sHkFilm = Patch(typeof(Sims3.Gameplay.ActorSystems.AgeUp), "RunNonPersistable", Type.EmptyTypes, typeof(RhHhFilmHook), "FilmHook", "FilmOrig");
            t = RhHhType("Sims3.Gameplay.Objects.Electronics.Phone+CallToTakeUnpaidTimeOff, Sims3GameplayObjects");
            sHkPhone = t != null && Patch(t, "OnCallFinished", Type.EmptyTypes, typeof(RhHhPhoneHook), "CallHook", "CallOrig");
            t = typeof(Terrain).GetNestedType("DEBUG_Carpool", BindingFlags.NonPublic);
            sHkCarpoolDbg = t != null && Patch(t, "Run", Type.EmptyTypes, typeof(RhHhCarpoolDbgHook), "RunHook", "RunOrig");
            sHkBeg = Patch(typeof(Sims3.Gameplay.Socializing.SocialCallback), "BeggedForJobBack", null, typeof(RhHhBegHook), "BegHook", "BegOrig");
            sHkBeg = sHkBeg && Patch(typeof(Sims3.Gameplay.Socializing.SocialTest), "TestBegForJobBack", null, typeof(RhHhBegTestHook), "TestHook", "TestOrig");
            if (!sRhHhMapSub) { CameraController.OnCameraMapViewEnabledCallback += RhHhOnMapView; sRhHhMapSub = true; }
        }
        static bool RhHhTeleOk() { return sHkTele; }
        static bool RhHhRoutineOk() { return sHkRoutine; }
        static bool RhHhFilmOk() { return sHkFilm; }
        static bool RhHhPhoneOk() { return sHkPhone; }
        static bool RhHhCarpoolDbgOk() { return sHkCarpoolDbg; }
        static bool RhHhBegOk() { return sHkBeg; }

        // an interaction's Run (a sim-script task) about to read the building of a parked job / school: page in and wait for the
        // rebind first (the same wait as the work-trip stand-in), then EA's body runs on a bound career = vanilla
        static void RhHhWaitSim(Sim waiter, Sim owner)
        {
            if (waiter == null || owner == null || owner.SimDescription == null || owner.SimDescription.CareerManager == null) return;
            CareerManager cm = owner.SimDescription.CareerManager;
            foreach (Occupation o in new Occupation[] { cm.Occupation, cm.School })
            {
                Career c = o as Career;
                if (c != null && RhHhParkedOcc(c)) { sRhHhGuardHits++; RhHhWaitBound(c, waiter); }
            }
        }
        static Sim RhHhActor(object i) { InteractionInstance ii = i as InteractionInstance; return ii == null ? null : ii.InstanceActor as Sim; }

        public class RhHhTeleHook
        {
            public bool TeleHook(Sims3.Gameplay.Interfaces.IGameObject g) { Sim a = RhHhActor(this); RhHhWaitSim(a, a); return TeleOrig(g); }
            public bool TeleOrig(Sims3.Gameplay.Interfaces.IGameObject g) { return false; }
        }
        public class RhHhRoutineHook
        {
            public bool TeleHook(Sims3.Gameplay.Interfaces.IGameObject g) { Sim a = RhHhActor(this); RhHhWaitSim(a, a); return TeleOrig(g); }
            public bool TeleOrig(Sims3.Gameplay.Interfaces.IGameObject g) { return false; }
        }
        // AgeUp, young adult in the Film career: EA looks up the Film location by the job's building
        public class RhHhFilmHook
        {
            public bool FilmHook() { Sim a = RhHhActor(this); RhHhWaitSim(a, a); return FilmOrig(); }
            public bool FilmOrig() { return false; }
        }
        // call in sick / unpaid time off: EA reads the building's ObjectId for the TNS picture
        public class RhHhPhoneHook
        {
            public void CallHook() { Sim a = RhHhActor(this); RhHhWaitSim(a, a); CallOrig(); }
            public void CallOrig() { }
        }
        // debug carpool cheat (Terrain DEBUG_Carpool.Run -> ScheduleCarpoolDebug reads CareerLoc.Owner)
        public class RhHhCarpoolDbgHook
        {
            public bool RunHook() { Sim a = RhHhActor(this); Sim s = Sims3.Gameplay.Actors.Sim.ActiveActor; RhHhWaitSim(a, s); return RunOrig(); }
            public bool RunOrig() { return false; }
        }
        // beg for job back: EA re-hires at the target's (the boss's) location only when it is bound
        public static class RhHhBegHook
        {
            public static void BegHook(Sim actor, Sim target, string interaction, Sims3.Gameplay.Socializing.ActiveTopic topic, InteractionInstance i)
            {
                RhHhWaitSim(actor, target);
                BegOrig(actor, target, interaction, topic, i);
            }
            public static void BegOrig(Sim actor, Sim target, string interaction, Sims3.Gameplay.Socializing.ActiveTopic topic, InteractionInstance i) { }
        }
        // its test (pie menu): EA asks only CareerLoc != null of the target's job; a parked job is bound in vanilla, so it reads as
        // bound for the call (an uninitialised placeholder nobody lists, gone before the call returns)
        public static class RhHhBegTestHook
        {
            public static bool TestHook(Sim actor, Sim target, Sims3.Gameplay.Socializing.ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                Career c = target == null || target.SimDescription == null || target.SimDescription.CareerManager == null ? null : target.SimDescription.CareerManager.Occupation as Career;
                if (c == null || !RhHhParkedOcc(c)) return TestOrig(actor, target, topic, isAutonomous, ref cb);
                object stand = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(CareerLocation));
                sRhLoc.SetValue(c, stand);
                sRhHhGuardHits++;
                try { return TestOrig(actor, target, topic, isAutonomous, ref cb); }
                finally { if (sRhLoc.GetValue(c) == stand) sRhLoc.SetValue(c, null); }
            }
            public static bool TestOrig(Sim actor, Sim target, Sims3.Gameplay.Socializing.ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        // map view opens: the household's parked job / school lots page in so the work map tags point at their buildings (default
        // until Rodney decides on a record stand-in, sec. 74.8); the tag is back once RhTick has rebound the job (a few frames)
        static void RhHhOnMapView(bool enabled)
        {
            if (!enabled || !RhHhOn() || sRhHhParked.Count == 0 || RhHhMapTagsC()) return;
            try
            {
                foreach (SimDescription d in new List<SimDescription>(sRhHhParked.Keys))
                {
                    CareerManager cm = d == null ? null : d.CareerManager;
                    if (cm == null) continue;
                    RhHhDemand(cm.Occupation, "map view"); RhHhDemand(cm.School, "map view");
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: rhhh map view threw " + x.GetType().Name); }
        }

        // minimal fallback only: design C (gaps/maptag-c-1205, kCloudedMapTags) serves map tags from the record; when that switch
        // exists and is on, this page-in steps aside (drop this fallback at merge if C ships)
        static bool RhHhMapTagsC()
        {
            try { FieldInfo f = typeof(Instantiator).GetField("kCloudedMapTags", BindingFlags.Public | BindingFlags.Static); return f != null && (bool)f.GetValue(null); }
            catch (Exception) { return false; }
        }

        // beeper: only the parked-job NRE of EA's last statement (the push on CareerLoc.Owner) is replaced; it is ours when the job
        // is parked, the handler reached its last block (marker field changed), the queue exists, and the throw is in the handler's
        // own frame. Every other null error surfaces as in vanilla.
        static bool RhHhBeepIsOurs(bool parked, bool markerChanged, bool queueOk, string topFrame) { return CloudedRhHouseholdCore.BeepIsOurs(parked, markerChanged, queueOk, topFrame); }
        static string RhHhTopFrame(Exception x)
        {
            try
            {
                System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(x, false);
                if (st.FrameCount == 0) return null;
                MethodBase m = st.GetFrame(0).GetMethod();
                return m == null ? null : m.Name;
            }
            catch (Exception) { return null; }
        }
        static bool RhHhQueueOk(Career c) { Sim s = c.OwnerDescription == null ? null : c.OwnerDescription.CreatedSim; return s != null && s.InteractionQueue != null; }

        // performance credit (sec. 74.8): a Sim that arrived late because it waited for its lot gets, once, the performance it would
        // have earned at work in those minutes: rate per hour (EA's LastPerfChange at the first at-work update) x lost minutes / 60
        static readonly Dictionary<SimDescription, double> sRhHhPerfOwed = new Dictionary<SimDescription, double>();   // lost minutes
        static void RhHhPerfTick(SimDescription d, Career c, double arriveHour)
        {
            double w, lost;
            if (!sRhHhPerfOwed.TryGetValue(d, out lost))
            {
                if (arriveHour < 0 || !sRhHhWaitMin.TryGetValue(d, out w)) return;
                sRhHhPerfOwed[d] = lost = CloudedRhHouseholdCore.LostWorkMinutes(arriveHour, c.StartTime, w);
            }
            if (lost <= 0 || c.LastPerfChange == 0f) return;   // wait for EA's first at-work update (sets the rate)
            float credit = (float)CloudedRhHouseholdCore.PerfCredit(c.LastPerfChange, lost);
            c.AddPerformance(credit);
            sRhHhPerfOwed[d] = 0;
            string l = "cloudedborn: rhhh perf credit sim=" + d.FullName + " lost=" + lost.ToString("F1") + " min credit=" + credit.ToString("F3");
            ShortcutLog(l); DiagLine(l);
        }

        // ---- lend (sec. 74.9): a known EA reader of a parked job's building runs with the job bound for the call. The lot pages in
        // first (synchronous: the rabbit hole object exists right after CbPageIn [I]); the career gets the building's own
        // CareerLocation when RabbitHole.OnLoad already made it, else a stand-in location whose Owner is the building (null when the
        // object is not there yet: logged, `rhhh read before init`). The field is restored after the call unless EA changed it
        // (LeaveJobNow clears it, as in vanilla). Only the field is written, never the CareerLoc setter (it clears the owner id).
        static readonly FieldInfo sRhLocOwnerF = typeof(CareerLocation).GetField("Owner", kInstAll);
        sealed class RhHhLent { public Career C; public CareerLocation L; public ObjectGuid G; public RhHhLent(Career c, CareerLocation l, ObjectGuid g) { C = c; L = l; G = g; } }
        static readonly FieldInfo sRhCmDesc = typeof(CareerManager).GetField("mSimDescription", kInstAll);
        static int sRhHhEarlyReads;
        // The answer is a SaveHold number (0 = nothing lent): the game cannot save our list in the frame of a hook whose EA body sleeps
        // (docs/1016 sec. 20). A frame resumed after a load holds a number without a record: nothing to take back, the stand-in was
        // never saved and Career.OnLoadFixup finds the building again from the owner id.
        static long RhHhLend(SimDescription only, string why) { return only == null ? 0 : SaveHold.Put(RhHhLendCore(only, why)); }
        static long RhHhJoin(long a, long b)   // two lends of one hook as one record
        {
            if (a == 0) return b;
            if (b == 0) return a;
            SaveHold.Get<List<RhHhLent>>(a).AddRange(SaveHold.Get<List<RhHhLent>>(b));
            SaveHold.Drop(b);
            return a;
        }
        static List<RhHhLent> RhHhLendCore(SimDescription only, string why)   // only == null: every parked Sim
        {
            if (sRhHhParked.Count == 0 || (only != null && !sRhHhParked.ContainsKey(only))) return null;
            List<RhHhLent> lent = null;
            try
            {
                foreach (SimDescription d in new List<SimDescription>(sRhHhParked.Keys))
                {
                    if (only != null && d != only) continue;
                    CareerManager cm = d == null ? null : d.CareerManager;
                    if (cm == null) continue;
                    foreach (Occupation o in new Occupation[] { cm.Occupation, cm.School, cm.GraduatedSchool })
                    {
                        Career c = o as Career;
                        if (c == null || sRhLoc.GetValue(c) != null) continue;
                        ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
                        if (g == ObjectGuid.InvalidObjectGuid) continue;
                        RhHhDemand(c, why);
                        sRhHhGuardHits++;
                        RabbitHole rh = GameObject.GetObject(g) as RabbitHole;
                        CareerLocation loc = null;
                        if (rh != null && rh.CareerLocations != null) rh.CareerLocations.TryGetValue((ulong)c.Guid, out loc);
                        if (loc == null)
                        {
                            loc = new CareerLocation(); sRhLocOwnerF.SetValue(loc, rh); loc.Career = c;
                            if (rh == null && ++sRhHhEarlyReads <= 20) { string l = "cloudedborn: rhhh read before init sim=" + d.FullName + " why=" + why; ShortcutLog(l); DiagLine(l + " by " + Callers()); }
                        }
                        sRhLoc.SetValue(c, loc);
                        if (lent == null) lent = new List<RhHhLent>();
                        lent.Add(new RhHhLent(c, loc, g));
                    }
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: rhhh lend threw " + x.GetType().Name + " why=" + why); }
            return lent;
        }
        // slot is unused: it changes the IL of hooks whose long local was a List in v0.3.5/v0.3.6, so their saved frames drop
        static void RhHhUnlend(long held, int slot) { RhHhUnlend(held); }

        static void RhHhUnlend(long held)
        {
            List<RhHhLent> lent = SaveHold.Get<List<RhHhLent>>(held);
            SaveHold.Drop(held);
            if (lent == null) return;
            List<SimDescription> late = null;
            foreach (RhHhLent x in lent)
            {
                if (sRhLoc.GetValue(x.C) != x.L) continue;   // EA ended or moved the job
                RhHhIdBack(x, "unlend");   // a re-set of the same stand (School.LeaveJobNow) keeps the id
                sRhLoc.SetValue(x.C, null);
                SimDescription d = x.C.OwnerDescription;
                if (d == null || sRhHhParked.ContainsKey(d)) continue;
                if (late == null) late = new List<SimDescription>();
                if (!late.Contains(d)) late.Add(d);
            }
            // The lot came in during the call: RhHhBind skipped the lent career and the Sim left sRhHhParked, so nobody else binds it.
            if (late != null) foreach (SimDescription d in late)
            {
                bool ok = false;
                try { ok = RhHhBind(d); } catch (Exception e) { ShortcutLog("cloudedborn: rhhh late bind threw " + e.GetType().Name); }
                string l = "cloudedborn: rhhh late bind " + (ok ? "ok" : "FAIL (building not found, the id is kept)") + " sim=" + d.FullName;
                ShortcutLog(l); DiagLine(l);
            }
        }
        // EA's CareerLoc setter writes an invalid owner id for a stand-in without a building. While the field is still what we lent, the id
        // from before the lend is the Sim's own. Any other valid id is not ours to judge: kept and logged.
        static void RhHhIdBack(RhHhLent x, string why)
        {
            ObjectGuid now = (ObjectGuid)sRhOwner.GetValue(x.C);
            if (now == x.G) return;
            bool lost = now == ObjectGuid.InvalidObjectGuid;
            if (lost) sRhOwner.SetValue(x.C, x.G);
            string l = "cloudedborn: rhhh owner id " + (lost ? "written back" : "changed by others, kept") + " at " + why + " sim=" + (x.C.OwnerDescription == null ? "?" : x.C.OwnerDescription.FullName);
            ShortcutLog(l); DiagLine(l);
        }
        // SbSnapshot, right before EA's write: careers lent by hooks that sleep now. Only the owner id is in the save, never the location.
        static void RhHhSaveIds()
        {
            foreach (List<RhHhLent> lent in SaveHold.All<List<RhHhLent>>())
                foreach (RhHhLent x in lent)
                    try { if (sRhLoc.GetValue(x.C) == x.L) RhHhIdBack(x, "save"); }
                    catch (Exception e) { ShortcutLog("cloudedborn: rhhh save ids threw " + e.GetType().Name); }
        }
        static SimDescription RhHhDesc(Sim s) { return s == null ? null : s.SimDescription; }

        static bool sHkOffice, sHkSimLoc, sHkWorklot, sHkGradDefault, sHkGrad, sHkReq, sHkSetup, sHkTarget, sHkCompletion, sHkCost, sHkHoliday, sHkLeave, sHkLeaveSchool, sHkAssignJob;
        static void RhHhInstallHooks5()
        {
            sHkOffice = Patch(typeof(Occupation), "get_OfficeLocation", Type.EmptyTypes, typeof(RhHhOfficeHook), "OfficeHook", "OfficeOrig");
            sHkSimLoc = Patch(typeof(Sim), "get_CareerLocation", Type.EmptyTypes, typeof(RhHhSimHook), "LocHook", "LocOrig");
            sHkWorklot = Patch(typeof(Sim), "IsScenarioForSetObjectWorklotBonus", new Type[] { typeof(Lot) }, typeof(RhHhSimHook), "WorklotHook", "WorklotOrig");
            sHkGradDefault = Patch(typeof(Sim), "SetDefaultGraduatedStateIfNeccessary", Type.EmptyTypes, typeof(RhHhSimHook), "GradHook", "GradOrig");
            sHkGrad = Patch(typeof(School), "ApplyGraduation", new Type[] { typeof(SimDescription), typeof(Sims3.SimIFace.CAS.AlmaMater), typeof(bool) }, typeof(RhHhStaticHooks), "GradHook", "GradOrig");
            sHkReq = Patch(typeof(Sims3.Gameplay.Opportunities.Opportunity), "CheckRequirement", null, typeof(RhHhOppHook), "ReqHook", "ReqOrig");
            sHkSetup = Patch(typeof(Sims3.Gameplay.Opportunities.OpportunityManager), "GetSetupObject", null, typeof(RhHhOppMgrHook), "SetupHook", "SetupOrig");
            sHkTarget = Patch(typeof(Sims3.Gameplay.Opportunities.OpportunityManager), "GetTargetForEvent", sRhTargetForEventArgs, typeof(RhHhOppMgrHook), "TargetHook", "TargetOrig");
            sHkCompletion = Patch(typeof(Sims3.Gameplay.Opportunities.OpportunityManager), "GetCompletionEventTarget", null, typeof(RhHhOppMgrHook), "DoneHook", "DoneOrig");
            Type t = RhHhType("Sims3.Gameplay.Objects.RabbitHoles.Restaurant, Sims3GameplayObjects");
            sHkCost = sFodCostOwn || t != null && Patch(t, "GetCostForSim", new Type[] { typeof(Sim), typeof(int) }, typeof(RhHhCostHook), "CostHook", "CostOrig");  // ApplyFood (Apply, earlier) may hold the swap: a second one would call itself
            sHkHoliday = Patch(typeof(Career), "CheckForHolidayBonus", Type.EmptyTypes, typeof(RhHhCareerHook), "HolidayHook", "HolidayOrig");
            sHkLeave = Patch(typeof(Career), "LeaveJobNow", new Type[] { typeof(Career.LeaveJobReason) }, typeof(RhHhCareerHook), "LeaveHook", "LeaveOrig");
            sHkLeaveSchool = Patch(typeof(School), "LeaveJobNow", new Type[] { typeof(Career.LeaveJobReason) }, typeof(RhHhSchoolLeaveHook), "LeaveHook", "LeaveOrig");
            sHkAssignJob = Patch(typeof(CareerManager), "AssignJob", new Type[] { typeof(Occupation) }, typeof(RhHhManagerHook), "JobHook", "JobOrig");
            sHkAssignJob = Patch(typeof(CareerManager), "AssignSchool", new Type[] { typeof(School) }, typeof(RhHhManagerHook), "SchoolHook", "SchoolOrig") && sHkAssignJob;
            RhHhInstallHooks6();
            RhHhInstallProSports();
        }
        static bool RhHhOfficeOk() { return sHkOffice; }
        static bool RhHhSimLocOk() { return sHkSimLoc; }
        static bool RhHhWorklotOk() { return sHkWorklot; }
        static bool RhHhGradDefaultOk() { return sHkGradDefault; }
        static bool RhHhGradOk() { return sHkGrad; }
        static bool RhHhReqOk() { return sHkReq; }
        static bool RhHhOppOk() { return sHkSetup && sHkTarget && sHkCompletion; }
        static bool RhHhCostOk() { return sHkCost; }
        static bool RhHhHolidayOk() { return sHkHoliday; }
        static bool RhHhLeaveOk() { return sHkLeave; }
        static bool RhHhLeaveSchoolOk() { return sHkLeave && sHkLeaveSchool; }
        static bool RhHhAssignJobOk() { return sHkAssignJob; }
        // Career.Locations is paged in first by rh-live (RhLiveLocHook: every row that may host the career) before
        // FindClosestCareerLocation reads it [I: the list holds the building once RabbitHole.OnLoad ran; checked live in the queue]
        static bool RhHhLiveLocOk() { return true; }
        // map tags: design C (kCloudedMapTags, other branch) serves them from the record; here the map-view page-in fallback
        static bool RhHhMapOk() { return sRhHhMapSub || RhHhMapTagsC(); }

        public class RhHhOfficeHook
        {
            public GameObject OfficeHook()
            {
                Occupation o = (Occupation)(object)this;
                long l = RhHhParkedOcc(o) ? RhHhLend(o.OwnerDescription, "office") : 0;
                try { return OfficeOrig(); } finally { RhHhUnlend(l); }
            }
            public GameObject OfficeOrig() { return null; }
        }
        public class RhHhSimHook
        {
            public Sims3.Gameplay.Interfaces.IMetaObject LocHook()
            {
                long l = RhHhLend(RhHhDesc((Sim)(object)this), "career location");
                try { return LocOrig(); } finally { RhHhUnlend(l, 0); }
            }
            public Sims3.Gameplay.Interfaces.IMetaObject LocOrig() { return null; }
            public bool WorklotHook(Lot lotToValidate)
            {
                long l = RhHhLend(RhHhDesc((Sim)(object)this), "worklot bonus");
                try { return WorklotOrig(lotToValidate); } finally { RhHhUnlend(l, 0); }
            }
            public bool WorklotOrig(Lot lotToValidate) { return false; }
            public void GradHook()
            {
                long l = RhHhLend(RhHhDesc((Sim)(object)this), "graduation name");
                try { GradOrig(); } finally { RhHhUnlend(l, 0); }
            }
            public void GradOrig() { }
        }
        public static class RhHhStaticHooks
        {
            public static bool GradHook(SimDescription simDesc, Sims3.SimIFace.CAS.AlmaMater almaMater, bool doSting)
            {
                long l = RhHhLend(simDesc, "graduation");
                try { return GradOrig(simDesc, almaMater, doSting); } finally { RhHhUnlend(l, 0); }
            }
            public static bool GradOrig(SimDescription simDesc, Sims3.SimIFace.CAS.AlmaMater almaMater, bool doSting) { return false; }
        }
        public class RhHhOppHook
        {
            public bool ReqHook(Sims3.Gameplay.Opportunities.Opportunity.OpportunitySharedData.RequirementInfo requirement, Sim s, Sims3.Gameplay.Opportunities.Opportunity.OpportunitySharedData data)
            {
                long l = RhHhLend(RhHhDesc(s), "opportunity requirement");
                try { return ReqOrig(requirement, s, data); } finally { RhHhUnlend(l, 0); }
            }
            public bool ReqOrig(Sims3.Gameplay.Opportunities.Opportunity.OpportunitySharedData.RequirementInfo requirement, Sim s, Sims3.Gameplay.Opportunities.Opportunity.OpportunitySharedData data) { return false; }
        }
        public class RhHhOppMgrHook
        {
            public GameObject SetupHook(Sims3.Gameplay.Opportunities.Opportunity toAdd, Sim Actor, Sims3.Gameplay.Opportunities.OpportunityTargetTypes setupType, string setupData, ref object setupCustomObject)
            {
                long l = RhHhLend(RhHhDesc(Actor), "opportunity setup");
                try { return SetupOrig(toAdd, Actor, setupType, setupData, ref setupCustomObject); } finally { RhHhUnlend(l, 0); }
            }
            public GameObject SetupOrig(Sims3.Gameplay.Opportunities.Opportunity toAdd, Sim Actor, Sims3.Gameplay.Opportunities.OpportunityTargetTypes setupType, string setupData, ref object setupCustomObject) { return null; }
            public GameObject TargetHook(Sims3.Gameplay.Opportunities.Opportunity op, Sims3.Gameplay.Opportunities.Opportunity.OpportunitySharedData.EventInfo eventInfo)
            {
                long l = RhHhLend(op == null ? null : RhHhDesc(op.Actor), "opportunity target");
                try { return TargetOrig(op, eventInfo); } finally { RhHhUnlend(l, 0); }
            }
            public GameObject TargetOrig(Sims3.Gameplay.Opportunities.Opportunity op, Sims3.Gameplay.Opportunities.Opportunity.OpportunitySharedData.EventInfo eventInfo) { return null; }
            public GameObject DoneHook(Sims3.Gameplay.Opportunities.Opportunity toAdd)
            {
                long l = RhHhLend(toAdd == null ? null : RhHhDesc(toAdd.Actor), "opportunity completion");
                try { return DoneOrig(toAdd); } finally { RhHhUnlend(l, 0); }
            }
            public GameObject DoneOrig(Sims3.Gameplay.Opportunities.Opportunity toAdd) { return null; }
        }
        public class RhHhCostHook
        {
            public int CostHook(Sim sim, int normalCost)
            {
                long l = RhHhLend(RhHhDesc(sim), "restaurant cost");
                int ea = 0;
                try { ea = CostOrig(sim, normalCost); } finally { RhHhUnlend(l, 0); }
                try { return FodCulinaryCost(sim, normalCost, ea); } catch (Exception) { sFodErrors++; return ea; }  // docs/2044 culinarydiscount (FoodFix.cs swaps this hook when this file does not)
            }
            public int CostOrig(Sim sim, int normalCost) { return 0; }
        }
        public class RhHhCareerHook
        {
            public void HolidayHook()
            {
                Career c = (Career)(object)this;
                long l = RhHhParkedOcc(c) ? RhHhLend(c.OwnerDescription, "holiday bonus") : 0;
                try { HolidayOrig(); } finally { RhHhUnlend(l); }
            }
            public void HolidayOrig() { }
            // EA unlinks the location's workers, adds the rabbit-hole map tag and clears CareerLoc (setter: owner id too, as vanilla)
            // docs/370 sec. 159.1: the outermost leave frame decides (resolve / defer a mod's pre-init leave, else gate); inner frames lend
            public void LeaveHook(Career.LeaveJobReason reason)
            {
                long l = RhLjEnter((Career)(object)this, (int)reason, "leave job", false);
                if (l == kLjSkip) return;
                try { LeaveOrig(reason); } finally { RhLjExit(l); }
            }
            public void LeaveOrig(Career.LeaveJobReason reason) { }
        }
        // School.LeaveJobNow keeps its CareerLoc across base.LeaveJobNow (setter: owner id of the lent building = the parked id)
        public class RhHhSchoolLeaveHook
        {
            public void LeaveHook(Career.LeaveJobReason reason)
            {
                long l = RhLjEnter((Career)(object)this, (int)reason, "leave school", false);   // sec. 159.1
                if (l == kLjSkip) return;
                try { LeaveOrig(reason); } finally { RhLjExit(l); }
            }
            public void LeaveOrig(Career.LeaveJobReason reason) { }
        }
        // AssignJob / AssignSchool: the Sim's own parked / held careers go through the occupation gate first (docs/370 sec. 159: the
        // old job reaches QuitCareers bound), then the boss / coworker careers the Sim is listed in are lent without a page-in, so
        // a parked peer's building compares with the new CareerLoc as in vanilla (an out building never equals a loaded one)
        public class RhHhManagerHook
        {
            public bool JobHook(Occupation c)
            {
                CareerManager cm = (CareerManager)(object)this;
                long g = RhGate(RhCmOwner(cm), CloudedRhGateCore.kEnAssignJob, false), p = RhHhLendPeers(cm);
                try { return JobOrig(c); } finally { RhHhUnlend(p); RhHhUnlend(g); }
            }
            public bool JobOrig(Occupation c) { return false; }
            public bool SchoolHook(School school)
            {
                CareerManager cm = (CareerManager)(object)this;
                long g = RhGate(RhCmOwner(cm), CloudedRhGateCore.kEnAssignSchool, false), p = RhHhLendPeers(cm);
                try { return SchoolOrig(school); } finally { RhHhUnlend(p); RhHhUnlend(g); }
            }
            public bool SchoolOrig(School school) { return false; }
        }

        // ---- sixth pass (sec. 74.10): the generic rabbit-hole readers and the car menu ----
        // RabbitHoleInteraction<,>.BeforeExitRabbitHoleAndRouteAway and VisitRabbitHoleBase<>.InRabbitHole read only
        // `CareerLoc.Owner == Target` (fake-sick catch, boredom buff) [V]. Our swap does not take generic types, so the hook sits on the
        // callee: Career.get_CareerLoc (virtual, reached by callvirt, never inlined: docs/293). A bound career returns EA's field at
        // once; a parked one returns null as before, except when the calling EA frame is one of those two generic methods (a mod
        // subclass that calls base keeps that frame): then a read-only stand-in whose Owner is the object with the parked id (the
        // building when it is in, else null). Target is a live rabbit hole the Sim is inside, so `Owner == Target` gives vanilla's
        // answer either way, with no page-in and no field write [I: the building keeps its ObjectGuid across page-in, as the lend uses].
        static bool sHkLocRead, sHkCarMenu;
        static Type sRhWorkDefT, sRhSchoolDefT, sRhPlayDefT;
        static int sRhHhRhReads;
        static void RhHhInstallHooks6()
        {
            sHkLocRead = Patch(typeof(Career), "get_CareerLoc", Type.EmptyTypes, typeof(RhHhLocHook), "LocHook", "LocOrig");
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic;
            sRhWorkDefT = typeof(WorkInRabbitHole).GetNestedType("Definition", all);
            sRhSchoolDefT = typeof(GoToSchoolInRabbitHole).GetNestedType("Definition", all);
            Type pg = typeof(ProSports).GetNestedType("PlayGame", all);
            sRhPlayDefT = pg == null ? null : pg.GetNestedType("Definition", all);
            Type car = typeof(Sims3.Gameplay.Objects.Vehicles.CarOwnable.GoToWorkOrSchoolProxy).GetNestedType("Definition", all);
            sHkCarMenu = car != null && sRhWorkDefT != null && sRhSchoolDefT != null && sRhPlayDefT != null
                && Patch(car, "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Sims3.Gameplay.Objects.Vehicles.IOwnableVehicle), typeof(List<InteractionObjectPair>) }, typeof(RhHhCarMenuHook), "AddHook", "AddOrig");
        }
        static bool RhHhRhExitOk() { return sHkLocRead; }
        static bool RhHhCarMenuOk() { return sHkCarMenu; }

        // the first EA frame above the getter: one of the two generic rabbit-hole readers (frames of our own assembly and the swapped
        // getter itself are skipped)
        internal static bool RhHhRhFrame(string name, Type declaring)
        {
            if (declaring == null) return false;
            Type d = declaring.IsGenericType ? declaring.GetGenericTypeDefinition() : declaring;
            return (name == "InRabbitHole" && d == typeof(RabbitHole.VisitRabbitHoleBase<>))
                || (name == "BeforeExitRabbitHoleAndRouteAway" && d == typeof(RabbitHole.RabbitHoleInteraction<,>))
                || (Instantiator.kCloudedRhHhProSports && ((name == "PlayerWinPercentage" && d == typeof(Sims3.Gameplay.Objects.RabbitHoles.Stadium))
                    || (name == "Test" && sRhPlayDefT != null && d == sRhPlayDefT)));   // docs/370 §130: Owner == stadium compares
        }
        static bool RhHhRhCaller()
        {
            try
            {
                Assembly ours = typeof(Fixes).Assembly;
                for (int i = 1; i < 8; i++)
                {
                    MethodBase m = new System.Diagnostics.StackFrame(i, false).GetMethod();
                    if (m == null) return false;
                    Type t = m.DeclaringType;
                    if (m.Name == "get_CareerLoc" || (t != null && t.Assembly == ours)) continue;
                    return RhHhRhFrame(m.Name, t);
                }
            }
            catch (Exception) { }
            return false;   // unknown caller: null, as before this hook
        }
        public class RhHhLocHook
        {
            public CareerLocation LocHook()
            {
                CareerLocation l = LocOrig();
                if (l != null || sRhHhParked.Count == 0) return l;
                Career c = (Career)(object)this;
                if (c.OwnerDescription == null || !sRhHhParked.ContainsKey(c.OwnerDescription) || !RhHhRhCaller()) return null;
                try
                {
                    ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
                    RabbitHole rh = g == ObjectGuid.InvalidObjectGuid ? null : GameObject.GetObject(g) as RabbitHole;
                    CareerLocation own = null;
                    if (rh != null && rh.CareerLocations != null) rh.CareerLocations.TryGetValue((ulong)c.Guid, out own);
                    if (own != null) return own;
                    CareerLocation s = (CareerLocation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(CareerLocation));
                    sRhLocOwnerF.SetValue(s, rh);
                    if (++sRhHhRhReads <= 5) CbDiag("cloudedborn: rhhh rabbit-hole read served sim=" + c.OwnerDescription.FullName + " in=" + (rh != null));
                    sRhHhGuardHits++;
                    return s;
                }
                catch (Exception x) { ShortcutLog("cloudedborn: rhhh rabbit-hole read threw " + x.GetType().Name); return null; }
            }
            public CareerLocation LocOrig() { return null; }
        }

        // car menu (CarOwnable.GoToWorkOrSchoolProxy.Definition.AddInteractions): EA's pairs in EA's order; a parked school / job gets
        // a stand-in pair on the Sim (name from the record: every EA rabbit hole's WorkInRabbitHoleName is the base text for a
        // non-ProSports career [V: only Stadium and ServoBotArena override it, both for ProSports, which never parks]); picking it
        // runs the wait-for-job-lot interaction, whose continuation is EA's own car work / school interaction on the bound building.
        // An occupation that is not a Career next to a parked school (not reachable in vanilla [I]) runs EA's body under the lend.
        public class RhHhCarMenuHook
        {
            public void AddHook(InteractionObjectPair iop, Sim actor, Sims3.Gameplay.Objects.Vehicles.IOwnableVehicle target, List<InteractionObjectPair> results)
            {
                Career sc = actor == null ? null : actor.School;
                Career jc = actor == null ? null : actor.OccupationAsCareer;
                bool ps = RhHhParkedOcc(sc), pj = RhHhParkedOcc(jc);
                if ((!ps && !pj) || (actor.Occupation != null && jc == null))
                {
                    long l = ps || pj ? RhHhLend(actor.SimDescription, "car menu") : 0;
                    try { AddOrig(iop, actor, target, results); } finally { RhHhUnlend(l); }
                    return;
                }
                if (!target.CanBeUsedBy(actor, false)) return;
                Sims3.Gameplay.Objects.Vehicles.Vehicle v = target as Sims3.Gameplay.Objects.Vehicles.Vehicle;
                if (sc != null) results.Add(ps ? RhHhCarPair(actor, sc, v) : new InteractionObjectPair(RhHhCarDefOf(sRhSchoolDefT, v), sc.CareerLoc.Owner));
                if (jc != null && (pj || jc.CareerLoc != null))
                {
                    if (pj) results.Add(RhHhCarPair(actor, jc, v));
                    else
                    {
                        results.Add(new InteractionObjectPair(RhHhCarDefOf(sRhWorkDefT, v), jc.CareerLoc.Owner));
                        if (jc is ProSports) results.Add(new InteractionObjectPair(RhHhCarDefOf(sRhPlayDefT, v), jc.CareerLoc.Owner));
                    }
                }
                sRhHhGuardHits++;
            }
            public void AddOrig(InteractionObjectPair iop, Sim actor, Sims3.Gameplay.Objects.Vehicles.IOwnableVehicle target, List<InteractionObjectPair> results) { }
        }
        static InteractionDefinition RhHhCarDefOf(Type t, Sims3.Gameplay.Objects.Vehicles.Vehicle v)
        {
            ConstructorInfo k = t.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Sims3.Gameplay.Objects.Vehicles.Vehicle) }, null);
            return k.Invoke(new object[] { v }) as InteractionDefinition;
        }
        static InteractionObjectPair RhHhCarPair(Sim a, Career c, Sims3.Gameplay.Objects.Vehicles.Vehicle v) { return new InteractionObjectPair(new RhHhCarDef(c, v), a); }
        // the car pick after the wait: EA's own definition with the chosen car, on the now bound building, same priority and flags
        static InteractionInstance RhHhCarThen(RhHhWaitWork w, RhHhCarDef d)
        {
            Career c = d.Job;
            if (c.CareerLoc == null || c.CareerLoc.Owner == null) return null;
            InteractionDefinition def = RhHhCarDefOf(c is School ? sRhSchoolDefT : sRhWorkDefT, d.Car);
            return def.CreateInstance(c.CareerLoc.Owner, w.Actor, w.GetPriority(), w.Autonomous, w.CancellableByPlayer);
        }
        // shortcut: the school label is the stand-in's own text, not EA's tuning-key name (needs the building's type); upgrade when
        // the record keeps the type. Work label = EA's base text. Greyed-out tooltip: EA's work text; school shows none.
        static string RhHhCarName(Sim a, Career c)
        {
            if (c is School) return "Go to School";
            return Sims3.Gameplay.Utilities.Localization.LocalizeString(a.IsFemale, "Gameplay/Abstracts/RabbitHole/WorkInRabbitHole:InteractionName");
        }
        static bool RhHhCarTest(Sim a, Career c, bool auto, ref GreyedOutTooltipCallback tip)
        {
            if (RhHhVanillaTest(a, c, auto)) return true;
            if (!(c is School) && a.OccupationAsCareer == c && !c.SpecialWorkDay && (!(c.IsAllowedToWork() || c.ShouldBeAtWork()) || c.DayLength == 0f))
                tip = delegate { return c.DayLength == 0f ? WorkInRabbitHole.LocalizeString("ZeroDayLengthError") : Sims3.Gameplay.Utilities.Localization.LocalizeString("Gameplay/Careers/WorkInRabbitHole:Closed", c.GetHoursUntilWorkStringRaw()); };
            return false;
        }
        [DoesntRequireTuning]
        public sealed class RhHhCarDef : InteractionDefinition<Sim, Sim, RhHhWaitWork>
        {
            public Career Job;
            public Sims3.Gameplay.Objects.Vehicles.Vehicle Car;
            public RhHhCarDef() { }
            public RhHhCarDef(Career c, Sims3.Gameplay.Objects.Vehicles.Vehicle v) { Job = c; Car = v; }
            protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return RhHhCarName(a, Job); }
            protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return a == target && Job != null && RhHhCarTest(a, Job, isAutonomous, ref greyedOutTooltipCallback);
            }
        }

        // generated from tools/selftest/rhhousehold/readers.tsv (census 2026-12-05, Steam 1.67); RhHhTodo = guard not built yet
        // (installs false, so household rows stay in until every G / S / P guard and every F site is handled)
        static bool RhHhTodo() { return false; }
        static List<RhHhReader> RhHhReaders()
        {
            return new List<RhHhReader>(new RhHhReader[] {
                new RhHhReader("Career.CareerLoc setter (Career.cs:1690)", 'G', RhHhPolicy),
                new RhHhReader("Career.OnLoadFixup (Career.cs:2679-2705)", 'G', RhHhMaskOk),
                new RhHhReader("CareerManager.OnLoadFixup (CareerManager.cs:1073)", 'G', RhHhMaskOk),
                new RhHhReader("CareerManager.OnLoadFixup QuitCareers loop", 'G', RhHhMaskOk),
                new RhHhReader("Career.RepairLocation (Career.cs:2754)", 'G', RhHhRepairOk),
                new RhHhReader("CareerManager.FixUpCareersAndCareerLocations (CareerManager.cs:638,644)", 'G', RhHhFixUpOk),
                new RhHhReader("CareerLocation.Dispose (CareerLocation.cs:47-89)", 'G', RhHhDetachOk),
                new RhHhReader("SimDescription.AssignSchool(bool) (SimDescription.cs:4937,4941)", 'G', RhHhAssignOk),
                new RhHhReader("Household.ImportContent (Household.cs:1119-1120)", 'G', RhHhImportOk),
                new RhHhReader("Career.FindClosestCareerLocation (Career.cs:3544-3569)", 'P', RhHhLiveLocOk),
                new RhHhReader("Career.ChooseBoss/AddCoworker (Career.cs:4527-4557,4631-4656)", 'W', null),
                new RhHhReader("Career.ChooseBossFromSet (Career.cs:4686)", 'W', null),
                new RhHhReader("Career.SetCoworkersAndBoss (Career.cs:4699)", 'W', null),
                new RhHhReader("Occupation.OccupationParametersForCoworker (Occupation.cs:3088)", 'W', null),
                new RhHhReader("Career.CreateWorkInteractionInstance (Career.cs:2238)", 'P', RhHhWorkOk),
                new RhHhReader("Career.CreateWorkOrCarpoolInteractionInstance (Career.cs:2241)", 'P', RhHhWorkOk),
                new RhHhReader("Career.GetInteractionToTakeSimToWork (Career.cs:2194)", 'P', RhHhWorkOk),
                new RhHhReader("HudModel.PushGoWork / PushGoSchool (HudModel.cs:2641,2674)", 'P', RhHhWorkOk),
                new RhHhReader("Career.RegularWorkDayGoToWorkHandle (Career.cs:2872)", 'P', RhHhByWindow),
                new RhHhReader("Career.StartWorking(Sim,Lot,bool) static (Career.cs:5031)", 'P', RhHhByWindow),
                new RhHhReader("School.StartSchool (School.cs:1720)", 'P', RhHhByWindow),
                new RhHhReader("CarpoolManager rider handler (CarpoolManager.cs:212,216)", 'P', RhHhByWindow),
                new RhHhReader("SchoolRabbitHole (SchoolRabbitHole.cs:1130)", 'P', RhHhPolicy),
                new RhHhReader("Career.CarpoolLotEndLocation (Career.cs:2122)", 'G', RhHhCarpoolOk),
                new RhHhReader("Occupation.ScheduleCarpool (Occupation.cs:3974)", 'G', RhHhCarpoolOk),
                new RhHhReader("Occupation.ScheduleCarpoolDebug (Occupation.cs:4017,4021)", 'P', RhHhCarpoolDbgOk),
                new RhHhReader("Career.OnStartup (Career.cs:2221)", 'G', RhHhCarpoolOk),
                new RhHhReader("Career.OnOwnerBecameSelectable (Career.cs:2177)", 'G', RhHhCarpoolOk),
                new RhHhReader("Career.SetLevel (Career.cs:4224)", 'G', RhHhCarpoolOk),
                new RhHhReader("Career.TransferBetweenCareerLocations (Career.cs:2796)", 'G', RhHhPolicy),
                new RhHhReader("Occupation.RegularWorkDayEndAlarmHandler fake-sick branch (Occupation.cs:3227)", 'P', RhHhByWindow),
                new RhHhReader("Occupation.RegularWorkDayEndAlarmHandler anniversary (Occupation.cs:3250)", 'P', RhHhByWindow),
                new RhHhReader("Occupation.CheckForReward (Occupation.cs:3296)", 'G', RhHhByWindow),
                new RhHhReader("Career.CheckForHolidayBonus (Career.cs:3878)", 'P', RhHhHolidayOk),
                new RhHhReader("Phone call-in-sick OnCallFinished (Phone.cs:5287)", 'P', RhHhPhoneOk),
                new RhHhReader("Career.LeaveJobNow (Career.cs:3667-3695)", 'P', RhHhLeaveOk),
                new RhHhReader("School.LeaveJobNow (School.cs:1657)", 'P', RhHhLeaveSchoolOk),
                new RhHhReader("CareerManager.AssignJob / AssignSchool (CareerManager.cs:857,868,895)", 'P', RhHhAssignJobOk),
                new RhHhReader("CareerManager.IsLocationTransfer (CareerManager.cs:580)", 'G', RhHhPolicy),
                new RhHhReader("Career.GetNewOccupationTnsText (Career.cs:3229)", 'W', null),
                new RhHhReader("Career.SetAttributesForNewJob (Career.cs:3240)", 'W', null),
                new RhHhReader("Career.StartWorking (Career.cs:3068)", 'W', null),
                new RhHhReader("Career.ExportContent (Career.cs:5077)", 'G', RhHhPolicy),
                new RhHhReader("Career.ImportContent (Career.cs:5091)", 'G', RhHhPolicy),
                new RhHhReader("Occupation.OfficeLocation (Occupation.cs:390)", 'P', RhHhOfficeOk),
                new RhHhReader("Sim.CareerLocation (Sim.cs:46665)", 'P', RhHhSimLocOk),
                new RhHhReader("WorkMapTag.Target (WorkMapTag.cs:73-75)", 'P', RhHhMapOk),
                new RhHhReader("Opportunity.MapTagTarget (Opportunity.cs:902-904)", 'P', RhHhMapOk),
                new RhHhReader("Opportunity.CheckRequirement NotWorkplace (Opportunity.cs:3124-3126)", 'P', RhHhReqOk),
                new RhHhReader("OpportunityManager.GetTargetForEvent (OpportunityManager.cs:3085-3092)", 'P', RhHhOppOk),
                new RhHhReader("OpportunityManager.GetCompletionEventTarget (OpportunityManager.cs:3609-3616)", 'P', RhHhOppOk),
                new RhHhReader("OpportunityManager.GetSetupObject Workplace/NotWorkplace (OpportunityManager.cs:4618,4626)", 'P', RhHhOppOk),
                new RhHhReader("Sim.IsScenarioForSetObjectWorklotBonus (Sim.cs:54032)", 'P', RhHhWorklotOk),
                new RhHhReader("Sim.SetDefaultGraduatedStateIfNeccessary (Sim.cs:52249)", 'P', RhHhGradDefaultOk),
                new RhHhReader("School.ApplyGraduation (School.cs:2213)", 'P', RhHhGradOk),
                new RhHhReader("AgeUp.RunNonPersistable Film (AgeUp.cs:427)", 'P', RhHhFilmOk),
                new RhHhReader("AgeUpNpcSituation ctor (AgeUpNpcSituation.cs:172)", 'S', RhHhPolicy),
                new RhHhReader("TraitFunctions.AddToInventory klepto (TraitFunctions.cs:2373)", 'W', null),
                new RhHhReader("Astronomer.StartWorking/FinishWorking (Astronomer.cs:194,203)", 'W', null),
                new RhHhReader("CareerEventManager.IsValidToTriggerCareerEvent (CareerEventManager.cs:214)", 'W', null),
                new RhHhReader("Criminal.RunEvent (Criminal.cs:182)", 'W', null),
                new RhHhReader("LawEnforcement.AddCoworker / HasValidPartner (LawEnforcement.cs:620,695)", 'W', null),
                new RhHhReader("LawEnforcement.BeeperEventHandler (LawEnforcement.cs:960)", 'P', RhHhBeepLawOk),
                new RhHhReader("Medical.BeeperEventHandler (Medical.cs:1071)", 'P', RhHhBeepMedOk),
                new RhHhReader("ProSports PlayGame push (ProSports.cs:650)", 'G', RhHhPsCarpoolOk),
                new RhHhReader("ProSports.ScheduleGameDayCarpool (ProSports.cs:746,750)", 'G', RhHhPsCarpoolOk),
                new RhHhReader("ProSports.GamesTillSeasonEnds (ProSports.cs:483)", 'G', RhHhPsSeasonOk),
                new RhHhReader("ProSports.GameDayEndAlarmHandler / StartGame (ProSports.cs:678,850)", 'G', RhHhPsGameOk),
                new RhHhReader("Stadium.PlayerWinPercentage (Stadium.cs:1267)", 'G', RhHhPsOwnerOk),
                new RhHhReader("ProSports PlayGame.Definition.Test (ProSports.cs:90)", 'G', RhHhPsOwnerOk),
                new RhHhReader("Restaurant.GetCostForSim (Restaurant.cs:391)", 'P', RhHhCostOk),
                new RhHhReader("Tablet.ShowShoppingDialog (Tablet.cs:2210)", 'G', RhHhPolicy),
                new RhHhReader("RabbitHole.BeforeExitRabbitHoleAndRouteAway (RabbitHole.cs:548)", 'G', RhHhRhExitOk),
                new RhHhReader("RabbitHole.ShouldPushOnSim (RabbitHole.cs:2456)", 'S', RhHhPolicy),
                new RhHhReader("RabbitHole.InRabbitHole (RabbitHole.cs:3290)", 'G', RhHhRhExitOk),
                new RhHhReader("ShoppingRabbitHole.InRabbitHole / RecipeShoppingRabbitHole.InRabbitHole (:289, :94)", 'G', RhHhPolicy),
                new RhHhReader("GetJobInRabbitHole.AddInteractions/Test (GetJobInRabbitHole.cs:40,44,101)", 'G', RhHhPolicy),
                new RhHhReader("WorkInRabbitHole/GoToSchool/Quit/Retire/DemandRaise/GoToPassport/Debug/Cheats .Test (WorkInRabbitHole.cs:51 etc.)", 'W', null),
                new RhHhReader("CarOwnable.GoToWorkOrSchoolProxy.AddInteractions (CarOwnable.cs:571-580)", 'P', RhHhCarMenuOk),
                new RhHhReader("Teleporter.DoTeleport (Teleporter.cs:145)", 'P', RhHhTeleOk),
                new RhHhReader("RoutineMachine.DoTeleport (RoutineMachine.cs:919-923)", 'P', RhHhRoutineOk),
                new RhHhReader("PickUpFoodAtRabbitholeJob.Run (PickUpFoodAtRabbitholeJob.cs:69)", 'S', RhHhPolicy),
                new RhHhReader("FireEngine.Run / ActiveFireFighter (FireEngine.cs:165, ActiveFireFighter.cs:713)", 'S', RhHhPolicy),
                new RhHhReader("ActiveCareer.FixUpActiveCareers (ActiveCareer.cs:1518)", 'S', RhHhPolicy),
                new RhHhReader("FieldTripSituation ctor (FieldTripSituation.cs:330)", 'W', null),
                new RhHhReader("School.SetCoworkersAndBoss (School.cs:1669)", 'W', null),
                new RhHhReader("SocialCallback.BeggedForJobBack / SocialTest.TestBegForJobBack (SocialCallback.cs:1811, SocialTest.cs:598)", 'P', RhHhBegOk),
                new RhHhReader("Career.ShouldBeAtWork / IsWorkHour (Career.cs:4835)", 'G', RhHhPolicy),
                new RhHhReader("Career.AverageTimeToReachWork (Career.cs:1885)", 'G', RhHhPolicy),
                new RhHhReader("Career.IsAtWork (Career.cs:1866)", 'G', RhHhPolicy),
                new RhHhReader("UI dll (Sims3.UI.Hud CareerPanel etc.)", 'G', RhHhPolicy),
            });
        }
    }
}
