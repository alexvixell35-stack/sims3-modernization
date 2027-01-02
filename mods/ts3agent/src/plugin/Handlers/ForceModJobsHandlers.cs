using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // modjobs_force (docs/2325, ts3fixes ModJobs.cs). For a scratch save with NRaas Careers, on a weekday. {"case": "demote"|"reward"|"stipend"|"train"|"home"|"daycare", "op": ...}
    //   all setup = two adults and a child join the household. Each case gives its Sim the job and the state again, so that both halves of the test can use the same Sims.
    //   The custom career and the home school are the mod's classes, built from the game's own Medical and SchoolElementary rows as the mod's career files do.
    public static partial class Handlers
    {
        static void RegisterForceModJobs() { Dispatcher.Register("modjobs_force", ModJobsForce); }

        delegate bool MjfCollect(Sim sim, Sim target);

        static readonly List<SimDescription> sMjfSims = new List<SimDescription>();
        const BindingFlags kMjf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        static object ModJobsForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            switch (a.Str("case") + " " + a.Str("op"))
            {
                case "all setup":
                    for (int i = 0; i < 3; i++) MjfSim(i < 2 ? CASAgeGenderFlags.YoungAdult : CASAgeGenderFlags.Child);
                    Household.ActiveHousehold.ModifyFamilyFunds(20000);
                    r["line"] = "two adults and a child live in the household";
                    break;
                case "all ready":
                {
                    bool ready = true;
                    foreach (SimDescription d in sMjfSims) ready = ready && d.CreatedSim != null && d.CreatedSim.CareerManager != null;
                    r["ready"] = ready;
                    break;
                }
                case "demote read": r["line"] = MjfDemote(out bad); break;
                case "reward read": r["line"] = MjfReward(out bad); break;
                case "stipend read": r["line"] = MjfStipend(out bad); break;
                case "train read": r["line"] = MjfTrain(out bad); break;
                case "home read": r["line"] = MjfHome(out bad); break;
                case "daycare start": r["line"] = MjfDaycare(); break;
                case "daycare ready":
                {
                    Sim s = sMjfSims[1].CreatedSim;
                    r["line"] = "suspended " + ((Daycare)s.Occupation).IsSuspended() + ", " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name);
                    r["ready"] = !((Daycare)s.Occupation).IsSuspended() && (s.CurrentInteraction == null || s.CurrentInteraction.GetType().Name != "AttendDaycarePenaltyClass");
                    if (((Daycare)s.Occupation).IsSuspended() && s.InteractionQueue.Count == 0) MjfClass(s);   // the trip got lost, as at night: go again
                    break;
                }
                case "daycare read":
                {
                    Daycare job = (Daycare)sMjfSims[1].CreatedSim.Occupation;
                    job.OnMissedAppointment();
                    bad = job.IsSuspended();
                    r["line"] = "after the class one child was missed: suspended again " + bad;
                    break;
                }
                default: throw new McpException("modjobs_force: unknown case or op");
            }
            if (bad.HasValue) r["verdict"] = bad.Value ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }

        static void MjfSim(CASAgeGenderFlags age)
        {
            Household h = Household.ActiveHousehold;
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Worker" + (sMjfSims.Count + 1);
            d.LastName = "Test";
            h.Add(d);
            sMjfSims.Add(d);
            if (d.Instantiate(h.LotHome) == null) throw new McpException("the test Sim got no body");
        }

        static Type MjfType(string n)
        {
            foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies())
                if (x.GetName().Name == "NRaasCareer")
                {
                    Type t = x.GetType(n);
                    if (t == null) throw new McpException("NRaas Careers has no " + n);
                    return t;
                }
            throw new McpException("NRaas Careers is not loaded");
        }

        static FieldInfo MjfField(Type t, string n)
        {
            for (Type u = t; u != null; u = u.BaseType) { FieldInfo f = u.GetField(n, kMjf | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new McpException(t.Name + " has no field " + n);
        }

        static object MjfCall(object o, string n, params object[] args)
        {
            for (Type u = o.GetType(); u != null; u = u.BaseType)
                foreach (MethodInfo m in u.GetMethods(kMjf | BindingFlags.DeclaredOnly))
                    if (m.Name == n && m.GetParameters().Length == args.Length) return m.Invoke(o, args);
            throw new McpException(o.GetType().Name + " has no " + n);
        }

        // gives the Sim the job of an EA table row, run by a class of the mod
        static Career MjfJob(SimDescription d, OccupationNames name, string table, Type cls)
        {
            Career ea = CareerManager.GetStaticCareer(name);
            if (ea == null || ea.Locations.Count == 0) throw new McpException("no " + name + " in this town");
            XmlDbData data = XmlDbData.ReadData("Careers"), events = XmlDbData.ReadData("CareerEvents");
            XmlDbTable ev;
            events.Tables.TryGetValue(table, out ev);
            Career mod = null;
            foreach (XmlDbRow row in data.Tables["CareerList"].Rows)
                if (row.GetString("TableName") == table)
                    mod = (Career)cls.GetConstructor(new Type[] { typeof(XmlDbRow), typeof(XmlDbTable), typeof(XmlDbTable) }).Invoke(new object[] { row, data.Tables[table], ev });
            if (mod == null) throw new McpException("no table " + table);
            mod.Locations.AddRange(ea.Locations);
            CareerLocation at = ea.Locations[0];
            IDictionary all = (IDictionary)typeof(GenericManager<OccupationNames, Occupation, Occupation>).GetField("sDictionary", kMjf).GetValue(null);
            all[(ulong)name] = mod;
            at.Career = mod;
            try
            {
                if (d.CareerManager.Occupation != null) d.CareerManager.Occupation.LeaveJob(false, Career.LeaveJobReason.kJobBecameInvalid);
                d.CareerManager.QuitCareers.Clear();
                MjfTake(d, new AcquireOccupationParameters(at, false, true));
            }
            finally { all[(ulong)name] = ea; at.Career = ea; }
            Career job = (d.ChildOrBelow ? d.CareerManager.School : d.CareerManager.Occupation) as Career;
            if (job == null || !cls.IsInstanceOfType(job)) throw new McpException(d.FirstName + " got " + (job == null ? "no job" : job.GetType().Name));
            return job;
        }

        static void MjfTake(SimDescription d, AcquireOccupationParameters p)
        {
            p.CharacterImportRequest = false;
            p.ForceAutomaticChange = true;
            if (!d.CreatedSim.AcquireOccupation(p)) throw new McpException(d.FirstName + " was refused the job");
        }

        static Career MjfCustom()
        {
            Career job = MjfJob(sMjfSims[0], OccupationNames.Medical, "Medical", MjfType("NRaas.Gameplay.Careers.OmniCareer"));
            foreach (Type t in new Type[] { typeof(Journalism), typeof(ProSports), typeof(Music) })   // what the menus of a restaurant, stadium and theatre create
                job.GetType().GetMethod("GetCareer", kMjf, null, Type.EmptyTypes, null).MakeGenericMethod(t).Invoke(job, null);
            return job;
        }

        static string MjfDemote(out bool? bad)
        {
            Career job = MjfCustom();
            while (job.CurLevel.Level < 3) MjfCall(job, "SetLevel", job.CurLevel.NextLevels[0]);
            MethodInfo worked = typeof(Occupation).GetMethod("ShouldHaveWorkedToday", kMjf);
            for (int i = 0; i < 168 && (SimClock.CurrentDayOfWeek == DaysOfTheWeek.Saturday || SimClock.CurrentDayOfWeek == DaysOfTheWeek.Sunday || !(bool)worked.Invoke(job, null)); i++) SimClock.AddOneHour();
            if (!(bool)worked.Invoke(job, null)) throw new McpException("no work day in a week");
            MjfField(typeof(Career), "mPerformance").SetValue(job, -60f);
            MjfField(typeof(Career), "mDemoteEndOfNextShift").SetValue(job, true);
            MjfField(typeof(Career), "mDemotionImminent").SetValue(job, true);
            MjfField(typeof(Occupation), "mIsAtWork").SetValue(job, true);
            MjfCall(job, "RegularWorkDayEndAlarmHandler");
            MjfField(typeof(Occupation), "mIsAtWork").SetValue(job, false);
            bad = job.CurLevel.Level != 2;
            return "a custom job at level 3 with a performance of -60 ends its day: level " + job.CurLevel.Level + ", performance " + job.Performance.ToString("0");
        }

        static string MjfReward(out bool? bad)
        {
            Career job = MjfCustom();
            CareerLevel with = null;
            foreach (Career c in CareerManager.CareerList)
            {
                if (with != null || (c.Guid != OccupationNames.Medical && c.Guid != OccupationNames.Business && c.Guid != OccupationNames.Culinary && c.Guid != OccupationNames.Journalism)) continue;
                foreach (Dictionary<int, CareerLevel> b in c.CareerLevels.Values)
                    foreach (CareerLevel l in b.Values) if (with == null && l.PromotionRewardData.Length > 0 && !l.PromotionRewardData.Contains(",")) with = l;
            }
            if (with == null) throw new McpException("no level with a reward object");
            Inventory inv = (Inventory)Household.ActiveHousehold.SharedFamilyInventory.Inventory;
            int before = MjfCount(inv);
            MjfCall(job, "GivePromotionRewardObjects", with);
            int got = MjfCount(inv) - before;
            if (got == 0) throw new McpException("no reward object at all for " + with.PromotionRewardData);
            bad = got > 1;
            return "one promotion gave " + got + " x " + with.PromotionRewardData;
        }

        static int MjfCount(Inventory inv) { return inv.FindAll<IGameObject>(false).Count; }

        static string MjfStipend(out bool? bad)
        {
            Career job = MjfCustom();
            object data = MjfCall(job, "GetCurLevelData");
            if (data == null) throw new McpException("the custom job has no level data");
            MjfField(data.GetType(), "mStipend").SetValue(data, 100);
            MjfCall(job, "SetupSeveranceAlarm");
            int at0 = Household.ActiveHousehold.FamilyFunds;
            MjfCall(job, "StipendAlarmCallback");
            int during = Household.ActiveHousehold.FamilyFunds - at0;
            MjfTake(sMjfSims[0], new AcquireOccupationParameters(CareerManager.GetStaticCareer(OccupationNames.Business).Locations[0], false, true));
            at0 = Household.ActiveHousehold.FamilyFunds;
            MjfCall(job, "StipendAlarmCallback");
            int after = Household.ActiveHousehold.FamilyFunds - at0;
            if (during != 100) throw new McpException("the stipend in the job was " + during);
            bad = after != 0;
            return "stipend in the job " + during + ", after the Sim took another job " + after;
        }

        static string MjfTrain(out bool? bad)
        {
            SimDescription d = sMjfSims[1];
            if (d.CareerManager.Occupation != null) d.CareerManager.Occupation.LeaveJob(false, Career.LeaveJobReason.kJobBecameInvalid);
            MjfTake(d, new AcquireOccupationParameters(OccupationNames.Painter, false, true));
            SkillBasedCareer job = d.CareerManager.Occupation as SkillBasedCareer;
            if (job == null) throw new McpException("no self-employed Sim");
            if (d.SkillManager.GetElement(SkillNames.MartialArts) == null) d.SkillManager.AddAutomaticSkill(SkillNames.MartialArts);
            Sim pupil = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s.Household != null && !s.Household.IsSpecialHousehold && !s.Household.IsActive && s.SimDescription.TeenOrAbove && s.IsHuman && s.FamilyFunds > 1000) { pupil = s; break; }
            if (pupil == null) throw new McpException("no Sim to train");
            Type t = MjfType("NRaas.CareerSpace.SelfEmployment.MartialArtist");
            object st = job.GetOccupationStaticDataForSkillBasedCareer();   // the mod's martial arts job is a row like this one with another skill
            FieldInfo skill = MjfField(st.GetType(), "CorrespondingSkillName");
            object old = skill.GetValue(st);
            skill.SetValue(st, SkillNames.MartialArts);
            try
            {
                ((IDictionary)MjfField(t, "sAccrued").GetValue(null)).Clear();
                MjfCollect collect = (MjfCollect)Delegate.CreateDelegate(typeof(MjfCollect), t.GetMethod("CollectAccrued", kMjf));   // bind-ok: static method, called at once
                t.GetMethod("AddAccrued", kMjf).Invoke(null, new object[] { d.CreatedSim, pupil, 200f });
                int mine = d.CreatedSim.FamilyFunds, his = pupil.FamilyFunds;
                collect(d.CreatedSim, pupil);
                int got = d.CreatedSim.FamilyFunds - mine, paid = his - pupil.FamilyFunds;
                collect(d.CreatedSim, pupil);
                int twice = d.CreatedSim.FamilyFunds - mine - got;
                if (got != paid || twice != 0) throw new McpException("wrong account: got " + got + ", paid " + paid + ", second time " + twice);
                bad = got != 200;
                return "for training worth 200 the trainer got " + got + ", the pupil's household paid " + paid + ", a second collection moved " + twice;
            }
            finally { skill.SetValue(st, old); }
        }

        static string MjfHome(out bool? bad)
        {
            SimDescription d = sMjfSims[2];
            Career job = d.CareerManager.School;
            Type cls = MjfType("NRaas.Gameplay.Careers.HomeSchooling");
            if (job == null || !cls.IsInstanceOfType(job)) job = MjfJob(d, OccupationNames.SchoolElementary, "SchoolElementary", cls);
            School school = (School)job;
            if (school.OwnersHomework == null)
            {
                school.OwnersHomework = GlobalFunctions.CreateObjectOutOfWorld("Homework") as Homework;
                school.OwnersHomework.OwningSimDescription = d;
                d.CreatedSim.Inventory.TryToAdd(school.OwnersHomework);
            }
            Homework done = school.OwnersHomework;
            done.PercentComplete = 100f;
            MjfField(typeof(Career), "mPerformance").SetValue(job, 10f);
            FieldInfo last = MjfField(job.GetType(), "mLastHomeworkDay");
            last.SetValue(job, Convert.ChangeType(SimClock.ElapsedCalendarDays() - 2, last.FieldType));
            MjfCall(job, "OnHomeworkCheck");
            float p = job.Performance;
            bool fresh = school.OwnersHomework != done;
            SimClock.AddOneHour();   // schooldayonce (docs/2324) leaves out a second end of the same school day within minutes
            FieldInfo daysA = MjfField(typeof(School), "mConsecutiveDaysWithA");   // the same day for a pupil with an A
            school.OwnersHomework.PercentComplete = 100f;
            MjfField(typeof(Career), "mPerformance").SetValue(job, 100f);
            daysA.SetValue(job, 0);
            last.SetValue(job, Convert.ChangeType(SimClock.ElapsedCalendarDays() - 1, last.FieldType));
            MjfCall(job, "OnHomeworkCheck");
            int days = (int)daysA.GetValue(job);
            bad = p < 10f || !fresh || days != 1;
            return "finished homework in the morning: performance 10 -> " + p.ToString("0.#") + ", new homework: " + fresh + ", days with an A from one day: " + days;
        }

        static string MjfDaycare()
        {
            SimDescription d = sMjfSims[1];
            if (!(d.CareerManager.Occupation is Daycare))
            {
                if (d.CareerManager.Occupation != null) d.CareerManager.Occupation.LeaveJob(false, Career.LeaveJobReason.kJobBecameInvalid);
                MjfTake(d, new AcquireOccupationParameters(OccupationNames.Daycare, false, true));
            }
            Daycare job = (Daycare)d.CareerManager.Occupation;
            List<int> missed = (List<int>)MjfField(typeof(Daycare), "mMissedAppointmentsRecordsHistory").GetValue(job);
            missed.Clear();
            missed.Add(0);
            job.ResetSuspensionStatus();   // the half before this one ends with a suspension
            int n = 0;
            while (!job.IsSuspended() && n < 20) { job.OnMissedAppointment(); n++; }
            if (n == 0) throw new McpException("the daycare was suspended before the test");
            d.CreatedSim.InteractionQueue.CancelAllInteractions();
            return n + " missed children suspended the daycare; the Sim goes to the penalty class: " + MjfClass(d.CreatedSim);
        }

        static bool MjfClass(Sim s)
        {
            CityHall hall = null;
            foreach (CityHall c in Sims3.Gameplay.Queries.GetObjects<CityHall>()) { hall = c; break; }
            if (hall == null) throw new McpException("no city hall");
            Type cls = typeof(CityHall).GetNestedType("AttendDaycarePenaltyClass", kMjf);
            InteractionDefinition def = (InteractionDefinition)cls.GetField("Singleton", kMjf).GetValue(null);
            return s.InteractionQueue.AddNext(def.CreateInstance(hall, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }
    }
}
