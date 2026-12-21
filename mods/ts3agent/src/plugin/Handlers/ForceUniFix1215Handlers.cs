using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros of the University fixes (docs/2055, UniFix1215.cs): classsocializetime-force, scholarshipprobation-force,
    // academiccoworkers-force. Each step runs EA's hooked method on throw-away objects: a fresh SocializeTone (not the shared
    // one in sClassToneList), blank AttendUniversityClassInRabbitHole instances (no course, a blank InteractionObjectPair so
    // EA's commodity updates find no tuning and do nothing), a fresh AcademicDegreeManager, and a blank AcademicCareer that
    // is put into an NPC's CareerManager only for the length of one synchronous call (the NPC's own job is put back).
    //   {op: "setup"}   picks the NPC(s), builds the state, remembers the counters.
    //   {op: "trigger"} runs EA's method(s).
    //   {op: "read"}    line "<sw> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    // classsocializetime_force: EA's SocializeTone.Begin for two NPC students on one tone object, one game hour
    //   (SimClock.AddOneHour, as the clock_hour step), then EA's Update for both; minutes = the drop of each blank career's
    //   CoworkerMeetTime (EA subtracts its elapsed minutes). Off: A 60, B 0 (A's Update reset the shared clock). On: 60 / 60.
    // scholarshipprobation_force: EA's RenewSholarship on a fresh manager (PartialScholarship, onProbation true) for a
    //   passing term (12 credits, grade at least 92 and at least the tuned C). Off: still on probation. On: cleared.
    // academiccoworkers_force: EA's AttendUniversityClassInRabbitHole.InRabbitHole on a blank instance (no course: EA
    //   returns false at once) for an NPC holding a blank AcademicCareer (Coworkers null). Off: Coworkers still null (what
    //   EA's chatty-TNS loop after class dereferences). On: an empty list. EA's exception itself is not replayed.
    public static partial class Handlers
    {
        static void RegisterForceUniFix1215()
        {
            Dispatcher.Register("classsocializetime_force", ForceClassSocializeTime);
            Dispatcher.Register("scholarshipprobation_force", ForceScholarshipProbation);
            Dispatcher.Register("academiccoworkers_force", ForceAcademicCoworkers);
        }

        const int kU15Would = 24040, kU15Fixed = 24043, kU15Err = 24046;
        const float kU15MeetTime = 100000f;  // far from 0: EA's meet-a-classmate branch stays shut
        delegate bool U15BoolFn();  // EA's protected InRabbitHole, called so the swapped hook runs
        static int[] sU15Base, sU15After;
        static Sim sU15A, sU15B;
        static AcademicCourse.SocializeTone sU15Tone;
        static AcademicCourse.AttendUniversityClassInRabbitHole sU15IiA, sU15IiB;
        static float sU15MinA = -1f, sU15MinB = -1f;
        static string sU15Prob = "?", sU15Cow = "?";

        static int[] U15Counters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kU15Err + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Dictionary<string, object> U15Read(string sw, int fix, string facts, bool broken, bool fixedOk)
        {
            if (sU15Base == null || sU15After == null) throw new McpException(sw + "_force: run op setup and trigger before read");
            int would = sU15After[kU15Would + fix] - sU15Base[kU15Would + fix], fixd = sU15After[kU15Fixed + fix] - sU15Base[kU15Fixed + fix];
            int err = sU15After[kU15Err + fix] - sU15Base[kU15Err + fix];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : broken && would > 0 && fixd == 0 ? "BROKEN" : fixedOk && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + facts + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would_" + (kU15Would + fix)] = would; r["fixed_" + (kU15Fixed + fix)] = fixd; r["errors_" + (kU15Err + fix)] = err;
            return r;
        }

        // NPC Sims (never household or selectable ones), teen or older, with a CareerManager; strangers first for two.
        static Sim[] U15Npcs(int want, string sw)
        {
            List<Sim> all = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                if (!s.SimDescription.TeenOrAbove || s.SimDescription.CareerManager == null) continue;
                if (s.Household == null || s.Household == Household.ActiveHousehold || s.IsSelectable) continue;
                all.Add(s);
            }
            if (all.Count < want) throw new McpException(sw + "_force: needs " + want + " NPC Sim(s) (teen or older, not in the active household), found " + all.Count);
            if (want == 1) return new Sim[] { all[0] };
            for (int i = 0; i < all.Count && i < 30; i++)
                for (int j = i + 1; j < all.Count && j < 30; j++)
                    if (Relationship.Get(all[i].SimDescription, all[j].SimDescription, false) == null) return new Sim[] { all[i], all[j] };
            return new Sim[] { all[0], all[1] };  // they know each other: EA's Update may nudge their liking a little
        }

        static FieldInfo U15JobField()
        {
            FieldInfo f = typeof(CareerManager).GetField("mJob", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("CareerManager.mJob not found");
            return f;
        }

        // a blank AcademicCareer, kept out of Occupation.sLoadedOccupations (EA's load fixup list)
        static AcademicCareer U15BlankCareer()
        {
            AcademicCareer c = new AcademicCareer();
            if (Occupation.sLoadedOccupations != null) Occupation.sLoadedOccupations.Remove(c);
            c.CoworkerMeetTime = kU15MeetTime;
            c.Coworkers = null;
            return c;
        }

        static AcademicCourse.AttendUniversityClassInRabbitHole U15BlankClass(Sim actor)
        {
            AcademicCourse.AttendUniversityClassInRabbitHole ii = (AcademicCourse.AttendUniversityClassInRabbitHole)Activator.CreateInstance(typeof(AcademicCourse.AttendUniversityClassInRabbitHole), true);
            ii.Actor = actor;
            ii.InstanceActor = actor;
            ii.InteractionObjectPair = (InteractionObjectPair)Activator.CreateInstance(typeof(InteractionObjectPair), true);  // no tuning: EA's commodity updates return
            return ii;
        }

        // ---- classsocializetime ------------------------------------------------------------------------------------
        static object ForceClassSocializeTime(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim[] two = U15Npcs(2, "classsocializetime");
                sU15A = two[0]; sU15B = two[1];
                sU15Tone = new AcademicCourse.SocializeTone();
                sU15IiA = U15BlankClass(sU15A); sU15IiB = U15BlankClass(sU15B);
                sU15Base = (int[])U15Counters().Clone(); sU15After = null; sU15MinA = sU15MinB = -1f;
                sU15Tone.Begin(sU15IiA);  // both students start on the tone now
                sU15Tone.Begin(sU15IiB);
                Dictionary<string, object> r = Util.Obj(); r["a"] = sU15A.FullName; r["b"] = sU15B.FullName; return r;
            }
            if (op == "trigger")
            {
                if (sU15Tone == null || sU15A == null || sU15B == null) throw new McpException("classsocializetime_force: run op setup first");
                if (sU15A.HasBeenDestroyed || sU15B.HasBeenDestroyed) throw new McpException("classsocializetime_force: a picked NPC left the world");
                FieldInfo job = U15JobField();
                CareerManager cmA = sU15A.CareerManager, cmB = sU15B.CareerManager;
                object jobA = job.GetValue(cmA), jobB = job.GetValue(cmB);
                AcademicCareer ca = U15BlankCareer(), cb = U15BlankCareer();
                SimClock.AddOneHour();  // one game hour on the tone for both
                job.SetValue(cmA, ca); job.SetValue(cmB, cb);
                try
                {
                    sU15Tone.Update(sU15IiA);
                    sU15Tone.Update(sU15IiB);
                }
                finally { job.SetValue(cmA, jobA); job.SetValue(cmB, jobB); }
                sU15MinA = kU15MeetTime - ca.CoworkerMeetTime; sU15MinB = kU15MeetTime - cb.CoworkerMeetTime;
                sU15Tone.End(sU15IiA, null);  // the fix's per-instance entries go
                sU15Tone.End(sU15IiB, null);
                sU15After = (int[])U15Counters().Clone();
                Dictionary<string, object> t = Util.Obj(); t["minutesA"] = sU15MinA; t["minutesB"] = sU15MinB; return t;
            }
            if (op != "read") throw new McpException("classsocializetime_force: op setup|trigger|read");
            string facts = "two NPC students on one Socialize tone for 60 game minutes, EA's minutes A " + Math.Round(sU15MinA) + ", B " + Math.Round(sU15MinB);
            bool broken = sU15MinA >= 30f && sU15MinB < sU15MinA / 2f;
            bool fixedOk = sU15MinA >= 30f && sU15MinB >= sU15MinA * 0.9f;
            return U15Read("classsocializetime", 0, facts, broken, fixedOk);
        }

        // ---- scholarshipprobation ----------------------------------------------------------------------------------
        static AcademicDegreeManager sU15Mgr;
        static Sim sU15Student;

        static object ForceScholarshipProbation(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            FieldInfo aid = typeof(AcademicDegreeManager).GetField("mFinacialAidType", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            FieldInfo prob = typeof(AcademicDegreeManager).GetField("onProbation", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (aid == null || prob == null) throw new McpException("scholarshipprobation_force: AcademicDegreeManager.mFinacialAidType / onProbation not found");
            float grade = Math.Max(92f, AcademicsUtility.kGradeCPercent);
            if (op == "setup")
            {
                sU15Student = U15Npcs(1, "scholarshipprobation")[0];
                sU15Mgr = new AcademicDegreeManager();  // throw-away, owned by no Sim
                aid.SetValue(sU15Mgr, Enum.Parse(aid.FieldType, "PartialScholarship"));
                prob.SetValue(sU15Mgr, true);  // warned after an earlier term under C
                sU15Base = (int[])U15Counters().Clone(); sU15After = null; sU15Prob = "?";
                Dictionary<string, object> r = Util.Obj(); r["sim"] = sU15Student.FullName; return r;
            }
            if (op == "trigger")
            {
                if (sU15Mgr == null || sU15Student == null) throw new McpException("scholarshipprobation_force: run op setup first");
                sU15Mgr.RenewSholarship(sU15Student.SimDescription, 12, grade);
                sU15After = (int[])U15Counters().Clone();
                sU15Prob = ((bool)prob.GetValue(sU15Mgr) ? "still on" : "cleared") + ", aid " + aid.GetValue(sU15Mgr);
                Dictionary<string, object> t = Util.Obj(); t["probation"] = sU15Prob; return t;
            }
            if (op != "read") throw new McpException("scholarshipprobation_force: op setup|trigger|read");
            string facts = "PartialScholarship on probation, EA's RenewSholarship for a passing term (12 credits, grade " + grade + ", C " + AcademicsUtility.kGradeCPercent + "): probation " + sU15Prob;
            bool aidKept = sU15Prob.EndsWith("PartialScholarship");
            return U15Read("scholarshipprobation", 1, facts, aidKept && sU15Prob.StartsWith("still on"), aidKept && sU15Prob.StartsWith("cleared"));
        }

        // ---- academiccoworkers -------------------------------------------------------------------------------------
        static object ForceAcademicCoworkers(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sU15Student = U15Npcs(1, "academiccoworkers")[0];
                sU15Base = (int[])U15Counters().Clone(); sU15After = null; sU15Cow = "?";
                Dictionary<string, object> r = Util.Obj(); r["sim"] = sU15Student.FullName; return r;
            }
            if (op == "trigger")
            {
                if (sU15Student == null || sU15Student.HasBeenDestroyed) throw new McpException("academiccoworkers_force: run op setup first");
                MethodInfo inRh = typeof(AcademicCourse.AttendUniversityClassInRabbitHole).GetMethod("InRabbitHole", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (inRh == null) throw new McpException("academiccoworkers_force: AttendUniversityClassInRabbitHole.InRabbitHole not found");
                FieldInfo job = U15JobField();
                CareerManager cm = sU15Student.CareerManager;
                object own = job.GetValue(cm);
                AcademicCareer blank = U15BlankCareer();
                object ret;
                job.SetValue(cm, blank);
                try { ret = ((U15BoolFn)Delegate.CreateDelegate(typeof(U15BoolFn), U15BlankClass(sU15Student), inRh))(); }  // bind-ok: the class's own (DeclaredOnly) concrete override; MethodInfo.Invoke on the swapped body throws TargetException. No course: EA returns false right after the hook
                finally { job.SetValue(cm, own); }
                sU15After = (int[])U15Counters().Clone();
                sU15Cow = blank.Coworkers == null ? "null" : "a list of " + blank.Coworkers.Count;
                Dictionary<string, object> t = Util.Obj(); t["coworkers"] = sU15Cow; t["returned"] = ret; return t;
            }
            if (op != "read") throw new McpException("academiccoworkers_force: op setup|trigger|read");
            string facts = "NPC with a blank AcademicCareer (Coworkers null), EA's InRabbitHole on a class with no course: Coworkers " + sU15Cow;
            return U15Read("academiccoworkers", 2, facts, sU15Cow == "null", sU15Cow == "a list of 0");
        }
    }
}
