using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12364. <switch>_force op run: makes a family for the test, stores it with EA's own export and reads it back with EA's own
    // import (DownloadContent.StoreHouseholdContents / ImportHouseholdContents, the two calls of the library and of a move), compares, prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; op undo clears up. "setup:" errors say nothing about the fix, "control failed"
    // ends the run. The old town's clock is played by Fixes.sMvjTestAhead: the export writes a clock that is so far ahead, and the dates are set to fit.
    public static partial class Handlers
    {
        static void RegisterForceMoveJob()
        {
            Dispatcher.Register("movepension_force", MvjfPension);
            Dispatcher.Register("movehiredate_force", MvjfDate);
            Dispatcher.Register("moveschool_force", MvjfSchool);
            Dispatcher.Register("movejob_save", MvjfSave);
        }

        const BindingFlags kMvjfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const long kMvjfDay = 54000L;
        static readonly List<Household> sMvjfMade = new List<Household>();
        // The export of the other arm, by switch and arm. Kept here: EA's own store of exports hands each one out once (every reader in EA's code takes it once).
        class MvjfFile { public byte[] Bytes; public ResKeyTable Keys; public ObjectIdTable Ids; }
        static readonly Dictionary<string, MvjfFile> sMvjfKept = new Dictionary<string, MvjfFile>();
        static Sim sMvjfPupil; static float sMvjfGrade; static List<AfterschoolActivity> sMvjfClasses;

        static FieldInfo MvjfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kMvjfAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }
        static int MvjfCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }

        static void MvjfAhead(long ticks)
        {
            FieldInfo f = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                if (t != null && t.GetField("sMvjTestAhead") != null) f = t.GetField("sMvjTestAhead");
            }
            if (f == null) throw new McpException("setup: Ts3Fixes has no sMvjTestAhead");
            f.SetValue(null, ticks);
        }

        static string sMvjfFile;
        static Dictionary<string, object> MvjfUndo()
        {
            Dictionary<string, object> r = Util.Obj();
            r["undone"] = sMvjfMade.Count;
            MvjfAhead(0L);
            foreach (Household h in sMvjfMade)
                try { h.Destroy(); }
                catch (Exception e) { sAsyncLog.Add("movejob undo: " + e.Message); }
            sMvjfMade.Clear();
            if (sMvjfPupil != null && !sMvjfPupil.HasBeenDestroyed && sMvjfPupil.School != null)
            {
                MvjfField(typeof(Career), "mPerformance").SetValue(sMvjfPupil.School, sMvjfGrade);
                sMvjfPupil.School.AfterschoolActivities = sMvjfClasses;
            }
            sMvjfPupil = null; sMvjfClasses = null;
            return r;
        }

        // ---- the family

        static Occupation MvjfJob(SimDescription d, OccupationNames name, string slot)
        {
            Occupation s = CareerManager.GetStaticOccupation(name);
            if (s == null) throw new McpException("setup: no occupation " + name);
            if (d.CareerManager == null) throw new McpException("setup: the new Sim has no career manager");
            Occupation o = s.Clone();
            o.OwnerDescription = d;
            MvjfField(typeof(CareerManager), slot).SetValue(d.CareerManager, o);
            Career c = o as Career;
            if (c != null)
            {
                // the first level as EA sets it: the import looks up branch and number together
                CareerLevel first = c.Level1;
                if (first == null) throw new McpException("setup: " + name + " has no first level");
                MvjfField(typeof(Career), "mCurLevel").SetValue(c, first);
                MvjfField(typeof(Career), "mCurLevelBranchName").SetValue(c, first.BranchName);
                MvjfField(typeof(Career), "mCurLevelVal").SetValue(c, first.Level);
                c.HighestCareerLevelAchieved = first;
                // any place will do: EA looks for the old one, does not find it and takes the first of the town
                MvjfField(typeof(Career), "mCareerLocOwnerGuid").SetValue(c, new ObjectGuid(1UL));
            }
            return o;
        }

        // [0] retired stylist: hired 100 days ago, left 20 days ago, 40000 earned. [1] working ghost hunter, a job
        // that needs no building: hired 40 days ago, 24000 earned, level 4 days ago. [4] working stylist, hired 40 days ago: EA ends this job without a salon.
        // [2] business, hired as an elder, performance 60. [3] pupil, grade 90, three days with an A in a row, one recital done. now: the old town's clock
        static Household MvjfFamily(long now)
        {
            Household h = Household.Create(false);
            sMvjfMade.Add(h);
            h.Name = "MoveJobTest";
            CASAgeGenderFlags[] ages = { CASAgeGenderFlags.Elder, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Elder, CASAgeGenderFlags.Child, CASAgeGenderFlags.Adult };
            List<SimDescription> all = new List<SimDescription>();
            foreach (CASAgeGenderFlags age in ages)
            {
                SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                if (d == null) throw new McpException("setup: no Sim was made");
                d.FirstName = "Test" + all.Count; d.LastName = "MoveJobTest";
                h.Add(d);
                all.Add(d);
            }
            Occupation a = MvjfJob(all[0], OccupationNames.Stylist, "mRetiredCareer"), b = MvjfJob(all[1], OccupationNames.GhostHunter, "mJob"), c = MvjfJob(all[2], OccupationNames.Business, "mJob");
            FieldInfo earned = MvjfField(typeof(ActiveCareer), "mLifetimeEarningsForPensionCalculation"), level = MvjfField(typeof(Occupation), "mWhenCurLevelStarted");
            Occupation e = MvjfJob(all[4], OccupationNames.Stylist, "mJob");
            earned.SetValue(a, 40000); earned.SetValue(b, 24000); earned.SetValue(e, 24000);
            e.mDateHired = new DateAndTime(now - 40 * kMvjfDay);
            a.mDateHired = new DateAndTime(now - 100 * kMvjfDay); a.mDateLeftOccupation = new DateAndTime(now - 20 * kMvjfDay);
            b.mDateHired = new DateAndTime(now - 40 * kMvjfDay); level.SetValue(b, new DateAndTime(now - 4 * kMvjfDay));
            a.mAgeWhenJobFirstStarted = b.mAgeWhenJobFirstStarted = CASAgeGenderFlags.Adult; c.mAgeWhenJobFirstStarted = CASAgeGenderFlags.Elder;
            MvjfField(typeof(XpBasedCareer), "mXp").SetValue(b, 77f);
            School s = (School)MvjfJob(all[3], OccupationNames.SchoolElementary, "mSchool");
            FieldInfo perf = MvjfField(typeof(Career), "mPerformance");
            perf.SetValue(c, 60f); perf.SetValue(s, 90f);
            MvjfField(typeof(School), "mConsecutiveDaysWithA").SetValue(s, 3);
            s.CompletedAfterschoolActivityRecitals = new List<AfterschoolActivityType>(new AfterschoolActivityType[] { AfterschoolActivityType.Scouts });
            Relationship q = Relationship.Get(all[0], all[1], true);
            if (q != null) MvjfField(typeof(LongTermRelationship), "mWhenStateStarted").SetValue(q.LTR, new DateAndTime(now - 10 * kMvjfDay));
            return h;
        }

        static ulong MvjfStore(Household h)
        {
            ulong id = DownloadContent.GenerateGUID();
            HouseholdContents c = new HouseholdContents(h);
            c.ContentId = id;
            if (!DownloadContent.StoreHouseholdContents(c, id)) throw new McpException("setup: EA's export failed");
            return id;
        }

        static Household MvjfRead(ulong id)
        {
            HouseholdContents c = new HouseholdContents();
            if (!DownloadContent.ImportHouseholdContents(c, id) || c.Household == null) throw new McpException("setup: EA's import failed");
            sMvjfMade.Add(c.Household);
            return c.Household;
        }

        // The same export and import without EA's store in between.
        static MvjfFile MvjfKeep(Household h)
        {
            MvjfFile f = new MvjfFile(); f.Keys = new ResKeyTable(); f.Ids = new ObjectIdTable();
            MemoryStream m = new MemoryStream(); PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(m));
            bool ok = new HouseholdContents(h).ExportContent(f.Keys, f.Ids, w);
            w.Close();
            if (!ok) throw new McpException("setup: EA's export for the other arm failed");
            f.Bytes = m.ToArray();
            return f;
        }

        static Household MvjfRead(MvjfFile f)
        {
            HouseholdContents c = new HouseholdContents();
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(new BinaryReader(new MemoryStream(f.Bytes)));
            try { if (!c.ImportContent(f.Keys, f.Ids, r) || c.Household == null) throw new McpException("setup: EA's import of the other arm's export failed"); }
            finally { r.Close(); }
            sMvjfMade.Add(c.Household);
            return c.Household;
        }

        static SimDescription MvjfSim(Household h, int i)
        {
            foreach (SimDescription d in h.AllSimDescriptions) if (d.FirstName == "Test" + i) return d;
            throw new McpException("setup: Test" + i + " is not in the family");
        }

        static double MvjfDays(DateAndTime from) { return Math.Round((SimClock.CurrentTicks - from.Ticks) / (double)kMvjfDay, 1); }

        // EA's import drops a job or a school when this town has no building for it (Career.OnLoadFixup). Named here, never thrown: the other parts are still judged.
        static string MvjfMissing(Household h)
        {
            string gone = (MvjfSim(h, 0).CareerManager.RetiredCareer == null ? " retired" : "") + (MvjfSim(h, 1).CareerManager.Occupation == null ? " ghost hunter" : "")
                + (MvjfSim(h, 2).CareerManager.Occupation == null ? " business (buildings in this town " + MvjfPlaces(OccupationNames.Business) + ")" : "")
                + (MvjfSim(h, 3).CareerManager.School == null ? " school (buildings in this town " + MvjfPlaces(OccupationNames.SchoolElementary) + ")" : "");
            return gone == "" ? "" : "; jobs lost on the way:" + gone;
        }

        static Occupation MvjfStylist(Household h)
        {
            CareerManager m = MvjfSim(h, 4).CareerManager;
            Occupation o = m.Occupation;
            if (o == null) m.QuitCareers.TryGetValue(OccupationNames.Stylist, out o);
            return o;
        }

        static object MvjfGet(FieldInfo f, object o) { return o == null ? "none" : f.GetValue(o); }

        static int MvjfPlaces(OccupationNames name)
        {
            Career c = CareerManager.GetStaticCareer(name);
            return c == null || c.Locations == null ? 0 : c.Locations.Count;
        }

        // field by field; ahead: the clock these dates belong to minus the clock of now
        static string MvjfState(string sw, Household h, long ahead)
        {
            Occupation a = MvjfSim(h, 0).CareerManager.RetiredCareer, b = MvjfSim(h, 1).CareerManager.Occupation, c = MvjfSim(h, 2).CareerManager.Occupation;
            School s = MvjfSim(h, 3).CareerManager.School;
            double off = ahead / (double)kMvjfDay;
            if (sw == "movepension")
            {
                FieldInfo earned = MvjfField(typeof(ActiveCareer), "mLifetimeEarningsForPensionCalculation"), age = MvjfField(typeof(Occupation), "mAgeWhenJobFirstStarted");
                return "earnings " + MvjfGet(earned, a) + "/" + MvjfGet(earned, b) + " pension " + (a == null ? "none" : a.PensionAmount().ToString()) + " age " + MvjfGet(age, b) + "/" + MvjfGet(age, c);
            }
            if (sw == "movehiredate")
            {
                if (a == null || b == null) return "hired none";
                Relationship q = Relationship.Get(MvjfSim(h, 0), MvjfSim(h, 1), false);
                double hired = MvjfDays(b.mDateHired) + off;
                // the same length, whether EA keeps the stylist in the job or ends it at the import
                Occupation e = MvjfStylist(h);
                double stay = e == null ? 0 : MvjfDays(e.mDateHired) - (e.mDateLeftOccupation.Ticks == 0L ? -off : MvjfDays(e.mDateLeftOccupation));
                return "hired " + Math.Round(MvjfDays(a.mDateHired) + off, 1) + "/" + Math.Round(hired, 1) + " days ago, level " + Math.Round(MvjfDays(b.WhenCurLevelStarted) + off, 1)
                    + ", relationship " + (q == null ? "none" : Math.Round(MvjfDays(q.LTR.WhenStateStarted) + off, 1).ToString()) + ", weekly pay " + (hired * 24 >= 24 ? "due" : "blocked")
                    + ", stylist " + (e == null ? "none" : Math.Round(stay, 1) + " days in the job");
            }
            List<AfterschoolActivityType> done = s == null ? null : s.CompletedAfterschoolActivityRecitals;
            return "grade " + MvjfGet(MvjfField(typeof(Career), "mPerformance"), s) + " recitals " + (done == null ? 0 : done.Count);
        }

        // What EA carries by itself, and what stays out in both arms: a new boss is a fresh start.
        // The stylist: EA's Stylist.RepairLocation ends the job in a town without a salon with a styling station, and keeps it among the former jobs.
        static string MvjfControl(Household h)
        {
            Occupation b = MvjfSim(h, 1).CareerManager.Occupation; Career c = MvjfSim(h, 2).CareerManager.Occupation as Career; School s = MvjfSim(h, 3).CareerManager.School;
            float xp = b == null ? 77f : (float)MvjfField(typeof(XpBasedCareer), "mXp").GetValue(b);
            int days = s == null ? 3 : (int)MvjfField(typeof(School), "mConsecutiveDaysWithA").GetValue(s);
            if (xp != 77f || days != 3) throw new McpException("control failed: EA's own fields: experience " + xp + " (77), days with an A " + days + " (3)");
            if (c != null && c.Performance != 0f) throw new McpException("control failed: the job bar came along: " + c.Performance);
            bool salon = Sims3.Gameplay.ActiveCareer.ActiveCareers.Stylist.IsStylistActiveCareerAvailable(), works = MvjfSim(h, 4).CareerManager.Occupation != null;
            if (salon != works || MvjfStylist(h) == null) throw new McpException("control failed: stylist: salon in this town " + salon + ", still in the job " + works + ", among the former jobs " + (!works && MvjfStylist(h) != null));
            return "stylist " + (works ? "kept (salon in this town)" : "ended by EA (no salon in this town), kept as a former job") + MvjfMissing(h);
        }

        static object MvjfRun(Args a, string sw, int slot, long[] aheads)
        {
            Dictionary<string, object> undone = MvjfUndo();
            if (a.Str("op", "run") == "undo") return undone;
            bool on = ModOn(sw) == true;
            int w = MvjfCount(slot), f = MvjfCount(slot + 1), e = MvjfCount(slot + 2), kept = 0, lost = 0;
            string got = "", control = ""; MvjfFile mine = null;
            foreach (long ahead in aheads)
            {
                Household h = MvjfFamily(SimClock.CurrentTicks + ahead);
                string want = MvjfState(sw, h, ahead);
                MvjfAhead(ahead);
                ulong id;
                try { id = MvjfStore(h); if (ahead == aheads[0]) mine = MvjfKeep(h); } finally { MvjfAhead(0L); }
                Household n = MvjfRead(id);
                control = MvjfControl(n);
                string is_ = MvjfState(sw, n, 0L);
                got += (got == "" ? "" : "; ") + "old clock " + (SimClock.CurrentTicks + ahead) / kMvjfDay + ", new clock " + SimClock.CurrentTicks / kMvjfDay + ": was " + want + ", is " + is_;
                if (is_ == want) kept++; else if (is_.IndexOf("none") < 0) lost++;  // a job EA dropped is not our case: neither
            }
            sMvjfKept[sw + on] = mine;
            w = MvjfCount(slot) - w; f = MvjfCount(slot + 1) - f; e = MvjfCount(slot + 2) - e;
            // The export of the other arm. Made without our keys, the switch on: EA's values, except a date in the future (movehiredate). Made with our keys,
            // the switch off: as if they were not there.
            string cross = "no export of the other arm yet";
            MvjfFile other;
            if (sMvjfKept.TryGetValue(sw + !on, out other))
            {
                Household n = MvjfRead(other);
                MvjfControl(n);
                cross = "the export of the other arm reads: " + MvjfState(sw, n, 0L);
                if (sw != "movehiredate" && cross.IndexOf(sw == "movepension" ? "earnings 0/0" : "grade 0 recitals 0") < 0) throw new McpException("control failed: " + cross);
                if (sw == "movehiredate" && cross.IndexOf(on ? "hired 80/0 days ago" : "hired -") < 0) throw new McpException("control failed: " + cross);
            }
            string verdict = lost == aheads.Length && w > 0 && f == 0 && e == 0 ? "BROKEN" : kept == aheads.Length && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + got + "; controls ok, " + control + "; " + cross + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        static object MvjfPension(Args a)
        {
            RequireLive();
            return a.Str("op", "run") == "apart" ? MvjfApart() : MvjfRun(a, "movepension", 118441, new long[] { 0L });
        }

        // movehiredate off, movepension on, the old town 200 days ahead: the hire date of the working Sims stays on the old clock, so the earnings must not come
        // along, or the pension is money divided by a negative number of days. The retired one has both days on the old clock and keeps the pension.
        static object MvjfApart()
        {
            MvjfUndo();
            if (ModOn("movepension") != true || ModOn("movehiredate") != false) throw new McpException("setup: movepension on and movehiredate off first");
            Household h = MvjfFamily(SimClock.CurrentTicks + 200 * kMvjfDay);
            int want = MvjfSim(h, 0).CareerManager.RetiredCareer.PensionAmount();
            MvjfAhead(200 * kMvjfDay);
            ulong id;
            try { id = MvjfStore(h); } finally { MvjfAhead(0L); }
            Household n = MvjfRead(id);
            string control = MvjfControl(n);
            Occupation left = MvjfSim(n, 0).CareerManager.RetiredCareer, job = MvjfSim(n, 1).CareerManager.Occupation;
            int retired = left == null ? -1 : left.PensionAmount(), working = job == null ? -1 : job.PensionAmount();
            int stylist = (int)MvjfField(typeof(ActiveCareer), "mLifetimeEarningsForPensionCalculation").GetValue(MvjfStylist(n));
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "movepension apart (movehiredate off): retired pension was " + want + ", is " + retired + "; working pension is " + working + " and the stylist's earnings are " + stylist + " (0, as EA has it); " + control + "; verdict: " + (want > 0 && retired == want && working == 0 && stylist == 0 ? "OK" : "WRONG");
            return r;
        }
        // a new town that starts at zero, then the library of a younger save
        static object MvjfDate(Args a) { RequireLive(); return MvjfRun(a, "movehiredate", 118444, new long[] { 200 * kMvjfDay, -30 * kMvjfDay }); }

        static object MvjfSchool(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op == "class") return MvjfClass();
            if (op == "joined") return MvjfJoined();
            return MvjfRun(a, "moveschool", 118447, new long[] { 0L });
        }

        // ---- the after-school class: EA's join needs a Sim in the world, so a pupil of the town goes through the export and import of the school alone

        static object MvjfClass()
        {
            MvjfUndo();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                School school = s.SimDescription == null || s.SimDescription.CareerManager == null ? null : s.SimDescription.CareerManager.School;
                if (school == null || !s.SimDescription.Child && !s.SimDescription.Teen) continue;
                AfterschoolActivityType type = s.SimDescription.Child ? AfterschoolActivityType.Scouts : AfterschoolActivityType.ArtClub;
                List<AfterschoolActivity> before = school.AfterschoolActivities;
                GreyedOutTooltipCallback why = null;
                school.AfterschoolActivities = null;
                if (!AfterschoolActivity.MeetsCommonAfterschoolActivityRequirements(s, type, ref why)) { school.AfterschoolActivities = before; continue; }
                sMvjfPupil = s; sMvjfClasses = before;
                sMvjfGrade = school.Performance;
                AfterschoolActivity c = new AfterschoolActivity(type);
                MvjfField(typeof(AfterschoolActivity), "HasHadAuditionOffered").SetValue(c, true);
                school.AfterschoolActivities = new List<AfterschoolActivity>(new AfterschoolActivity[] { c });
                ResKeyTable keys = new ResKeyTable(); ObjectIdTable ids = new ObjectIdTable(); MemoryStream m = new MemoryStream(); PropertyStreamWriter w = new PropertyStreamWriter();
                w.Open(new BinaryWriter(m));
                school.ExportContent(keys, ids, w);
                w.Close();
                school.AfterschoolActivities = null;  // the new school of the new town
                m.Position = 0L;
                PropertyStreamReader r = new PropertyStreamReader();
                r.Open(new BinaryReader(m));
                school.ImportContent(keys, ids, r);
                r.Close();
                Dictionary<string, object> d = Util.Obj();
                d["line"] = "moveschool class (switch " + (ModOn("moveschool") == true ? "on" : "off") + "): a " + (s.SimDescription.Child ? "child" : "teen") + " in " + type + " read back, classes now " + (school.AfterschoolActivities == null ? 0 : school.AfterschoolActivities.Count);
                return d;
            }
            throw new McpException("setup: nobody in town can join a class");
        }

        static object MvjfJoined()
        {
            if (sMvjfPupil == null || sMvjfPupil.School == null) throw new McpException("setup: op class first");
            List<AfterschoolActivity> l = sMvjfPupil.School.AfterschoolActivities;
            int n = l == null ? 0 : l.Count;
            bool audition = n == 1 && (bool)MvjfField(typeof(AfterschoolActivity), "HasHadAuditionOffered").GetValue(l[0]);
            Dictionary<string, object> d = Util.Obj();
            d["line"] = "moveschool joined (switch " + (ModOn("moveschool") == true ? "on" : "off") + "): classes " + n + ", audition already offered " + audition + "; verdict: " + (n == 1 && audition ? "FIXED" : n == 0 ? "BROKEN" : "NOBUG");
            return d;
        }

        // ---- the save test. plant: the family goes into a file of the library, as EA writes it, and a job in town gets a hire date in the future, as a family
        // that moved before has it. check, after the load: the file reads the same, and no job in town is dated in the future.
        static object MvjfSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check"), text;
            Household home = Household.ActiveHousehold;
            if (op == "undo")
            {
                // the library file is only for this test: gone with the undo, also after a failed run
                string[] q = (home == null ? "" : home.BioText ?? "").Split(';'); Dictionary<string, object> u = MvjfUndo();
                string gone = sMvjfFile ?? (q.Length == 2 && q[0] == "MoveJob" ? q[1] : null); sMvjfFile = null;
                u["library_file_deleted"] = gone != null && ExportBin.DeleteExportBinPackage(gone);
                return u;
            }
            if (home == null) throw new McpException("setup: no family is played");
            MvjfUndo();
            Household h = MvjfFamily(SimClock.CurrentTicks);
            string want = MvjfState("movepension", h, 0L) + ", " + MvjfState("moveschool", h, 0L);
            Dictionary<string, object> r = Util.Obj();
            if (op == "plant")
            {
                MvjfAhead(0L);
                string file = DownloadContent.ExportLotContentsToExportBin(MvjfStore(h));
                if (string.IsNullOrEmpty(file)) throw new McpException("setup: the library wrote no file");
                sMvjfFile = file;
                Occupation victim = null;
                foreach (Household x in Household.sHouseholdList)
                {
                    foreach (SimDescription d in x.AllSimDescriptions) if (d.CareerManager != null && d.CareerManager.Occupation != null) { victim = d.CareerManager.Occupation; break; }
                    if (victim != null) break;
                }
                if (victim == null) throw new McpException("setup: nobody in town works");
                victim.mDateHired = new DateAndTime(SimClock.CurrentTicks + 150 * kMvjfDay);
                home.BioText = "MoveJob;" + file;  // the save is only for this test
                text = "library file written, a job in town is dated " + -MvjfDays(victim.mDateHired) + " days ahead; verdict: OK";
            }
            else
            {
                string[] p = (home.BioText ?? "").Split(';');
                if (p.Length != 2 || p[0] != "MoveJob") throw new McpException("setup: op plant first");
                ulong id = DownloadContent.ImportHouseholdContentsFromExportBin(p[1]);
                if (id == 0UL) throw new McpException("setup: the library file was not found");
                Household n = MvjfRead(id);
                string control = MvjfControl(n), got = MvjfState("movepension", n, 0L) + ", " + MvjfState("moveschool", n, 0L);
                int future = 0, old = 0;
                foreach (Household x in Household.sHouseholdList)
                    foreach (SimDescription d in x.AllSimDescriptions)
                    {
                        Occupation o = d.CareerManager == null ? null : d.CareerManager.Occupation;
                        if (o == null) continue;
                        if (o.mDateHired.Ticks > SimClock.CurrentTicks) future++; else if (o.mDateHired.Ticks == 1L) old++;
                    }
                text = "was " + want + ", is " + got + "; jobs dated in the future " + future + ", repaired " + old + "; " + control + "; verdict: " + (got == want && future == 0 && old > 0 ? "OK" : "WRONG");
            }
            MvjfUndo();
            r["line"] = "movejob save (" + op + "): clock " + SimClock.CurrentTicks / kMvjfDay + "; " + text;
            return r;
        }
    }
}
