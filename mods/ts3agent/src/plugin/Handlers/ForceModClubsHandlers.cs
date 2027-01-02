using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // modclubs_force (docs/2324, ts3fixes ModClubs.cs). For a scratch save with NRaas Careers. {"case": "own"|"order"|"day", "op": ...}
    //   setup = two children and a teen join the household. own: join = both children join Ballet; offer = EA's check after school for both; read = who was offered the audition.
    //   order: join = the teen joins a club of the mod, then the music club, two days before the birthday; offer; read = was the recital offered.
    //   day: start = the teen has an A and goes to school; ready = the school day is over; read = how many days with an A were counted.
    public static partial class Handlers
    {
        static void RegisterForceModClubs() { Dispatcher.Register("modclubs_force", ModClubsForce); }

        static readonly List<SimDescription> sMcfPupils = new List<SimDescription>();
        static bool sMcfDone;
        static string sMcfError;
        const BindingFlags kMcf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        static object ModClubsForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            string c = a.Str("case");
            switch (c + " " + a.Str("op"))
            {
                case "all setup":
                    for (int i = 0; i < 3; i++) McfPupil(i < 2 ? CASAgeGenderFlags.Child : CASAgeGenderFlags.Teen);
                    r["line"] = "two children and a teen live in the household";
                    break;
                case "own fresh":   // the game does not offer the audition twice to the same child
                    for (int i = 0; i < 2; i++) { McfPupil(CASAgeGenderFlags.Child); sMcfPupils[i] = sMcfPupils[sMcfPupils.Count - 1]; sMcfPupils.RemoveAt(sMcfPupils.Count - 1); }
                    r["line"] = "two more children live in the household, " + Household.ActiveHousehold.Sims.Count + " Sims";
                    break;
                case "all ready":
                {
                    bool ready = true;
                    foreach (SimDescription d in sMcfPupils) ready = ready && d.CreatedSim != null && d.CreatedSim.School != null && d.CreatedSim.OpportunityManager != null;
                    r["ready"] = ready;
                    break;
                }
                case "own join":
                    for (int i = 0; i < 2; i++)
                    {
                        McfClean(sMcfPupils[i]);
                        McfSkill(sMcfPupils[i], SkillNames.Ballet, 2);
                        McfAge(sMcfPupils[i], 0.2f);
                        McfJoin(sMcfPupils[i], AfterschoolActivityType.Ballet);
                    }
                    r["line"] = "both children joined Ballet; one club object for both: " + (McfClubs(0)[0] == McfClubs(1)[0]);
                    break;
                case "order join":
                {
                    SimDescription d = sMcfPupils[2];
                    McfClean(d);
                    AfterschoolActivityType mod = McfModClub(d);
                    McfJoin(d, mod);
                    McfJoin(d, AfterschoolActivityType.MusicClub);
                    foreach (AfterschoolActivity x in d.CreatedSim.School.AfterschoolActivities) McfSkill(d, x.ActivitySkillNameList[0], 1);
                    McfAge(d, -2f);
                    string line = "";
                    foreach (AfterschoolActivity x in d.CreatedSim.School.AfterschoolActivities) line += x.CurrentActivityType + " ";
                    r["line"] = "the teen joined " + mod + ", then the music club; clubs: " + line + "; aging on: " + AgingManager.Singleton.Enabled;
                    break;
                }
                case "own offer":
                case "order offer":
                    sMcfDone = false;
                    sMcfError = null;
                    RunAsync("modclubs offer", delegate
                    {
                        try
                        {
                            if (c == "order") AfterschoolActivity.CheckForSpecialEvent(sMcfPupils[2].CreatedSim);
                            else for (int i = 0; i < 2; i++) { AfterschoolActivity.CheckForSpecialEvent(sMcfPupils[i].CreatedSim); Simulator.Sleep(60u); }
                        }
                        catch (Exception x) { sMcfError = x.Message; }
                        sMcfDone = true;
                    });
                    r["line"] = "the check after school runs";
                    break;
                case "own ready":
                case "order ready":
                    r["ready"] = sMcfDone;
                    if (sMcfError != null) throw new McpException(sMcfError);
                    break;
                case "own read":
                {
                    bool one = McfOffered(sMcfPupils[0], OpportunityNames.EP4_Activity_BalletAudition), two = McfOffered(sMcfPupils[1], OpportunityNames.EP4_Activity_BalletAudition);
                    if (!one) throw new McpException("the first child was not offered the audition: no case");
                    bad = !two;
                    r["line"] = "audition offered to the first child: " + one + ", to the second: " + two;
                    break;
                }
                case "order read":
                {
                    bool got = McfOffered(sMcfPupils[2], OpportunityNames.EP4_Activity_TeenRecital);
                    bad = !got;
                    r["line"] = "recital offered to the teen: " + got;
                    break;
                }
                case "day start":
                {
                    SimDescription d = sMcfPupils[2];
                    McfClean(d);
                    McfAge(d, 0.3f);
                    School s = d.CreatedSim.School;
                    typeof(School).GetField("mConsecutiveDaysWithA", kMcf).SetValue(s, 0);
                    typeof(Occupation).GetField("mIsSpecialWorkTime", kMcf).SetValue(s, true);
                    typeof(Career).GetField("mPerformance", kMcf).SetValue(s, 100f);
                    d.CreatedSim.InteractionQueue.CancelAllInteractions();
                    InteractionInstance go = s.CreateWorkInteractionInstance();
                    bool added = d.CreatedSim.InteractionQueue.AddNext(go);
                    r["line"] = "the teen goes to school: " + added + ", " + go.GetType().FullName + ", " + SimClock.CurrentDayOfWeek + " hour " + SimClock.HoursPassedOfDay.ToString("0.0");
                    break;
                }
                case "day ready":
                {
                    School s = sMcfPupils[2].CreatedSim.School;
                    typeof(Career).GetField("mPerformance", kMcf).SetValue(s, 100f);
                    r["ready"] = s.ConsecutiveDaysWithA > 0;
                    r["line"] = "at work " + s.IsAtWork + ", days with an A " + s.ConsecutiveDaysWithA + ", hour " + SimClock.HoursPassedOfDay.ToString("0.0");
                    break;
                }
                case "day read":
                {
                    int n = sMcfPupils[2].CreatedSim.School.ConsecutiveDaysWithA;
                    bad = n > 1;
                    r["line"] = "one school day counts as " + n + " days with an A";
                    break;
                }
                default: throw new McpException("modclubs_force: unknown case or op");
            }
            if (bad.HasValue) r["verdict"] = bad.Value ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }

        static void McfPupil(CASAgeGenderFlags age)
        {
            Household h = Household.ActiveHousehold;
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test pupil");
            d.FirstName = "Pupil" + Household.ActiveHousehold.Sims.Count;
            d.LastName = "Test";
            h.Add(d);
            sMcfPupils.Add(d);
            if (d.Instantiate(h.LotHome) == null) throw new McpException("the test pupil got no body");
            if (d.CareerManager.School == null) d.AssignSchool();
        }

        static List<AfterschoolActivity> McfClubs(int i) { return sMcfPupils[i].CreatedSim.School.AfterschoolActivities; }

        static void McfClean(SimDescription d)
        {
            d.CreatedSim.OpportunityManager.CancelOpportunityByCategory(OpportunityCategory.Special);
            ((IDictionary)typeof(OpportunityHistory).GetField("mUserRejectedOpportunities", kMcf).GetValue(d.OpportunityHistory)).Clear();
            d.CreatedSim.School.ClearAllAfterschoolActivities();
        }

        static void McfSkill(SimDescription d, SkillNames n, int level)
        {
            Skill s = d.SkillManager.GetElement(n);
            if (s == null) { d.SkillManager.AddAutomaticSkill(n); s = d.SkillManager.GetElement(n); }
            if (s == null) throw new McpException("no skill " + n);
            if (s.SkillLevel < level) s.ForceSkillLevelUp(level);
        }

        // share of the age that is over, or, when negative, days left
        static void McfAge(SimDescription d, float x)
        {
            AgingManager m = AgingManager.Singleton;
            float all = m.GetCurrentAgingStageLength(d);
            d.AgingYearsSinceLastAgeTransition = x >= 0f ? all * x : all + x * all / m.AgingYearsToSimDays(all);
        }

        static Type McfType(string n)
        {
            foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies()) if (x.GetName().Name == "NRaasCareer") return x.GetType(n);
            throw new McpException("NRaas Careers is not loaded");
        }

        // the way the mod's own sign-up does it
        static void McfJoin(SimDescription d, AfterschoolActivityType t)
        {
            if (!(bool)McfType("NRaas.CareerSpace.Helpers.AfterschoolActivityEx").GetMethod("AddNewActivity", kMcf).Invoke(null, new object[] { d, t })) throw new McpException(d.FirstName + " could not join " + t);
        }

        static AfterschoolActivityType McfModClub(SimDescription d)
        {
            IDictionary all = (IDictionary)McfType("NRaas.CareerSpace.Booters.AfterschoolActivityBooter").GetProperty("Activities", kMcf).GetValue(null, null);
            foreach (object k in all.Keys)
            {
                AfterschoolActivityType t = (AfterschoolActivityType)k;
                if (Enum.IsDefined(typeof(AfterschoolActivityType), t)) continue;
                object ages = all[k].GetType().GetField("mAges", kMcf).GetValue(all[k]);
                if (((CASAgeGenderFlags)ages & CASAgeGenderFlags.Teen) != 0) return t;
            }
            // the clubs of the mod's school add-on are not installed: enter its chess club as AfterschoolActivityBooter.Perform does
            AfterschoolActivityType chess = (AfterschoolActivityType)ResourceUtils.HashString64("NRaasChessClub");
            object data = Activator.CreateInstance(McfType("NRaas.CareerSpace.Helpers.AfterschoolActivityData"));
            AfterschoolActivity club = new AfterschoolActivity(chess);
            club.ActivitySkillNameList.Add(SkillNames.Chess);
            club.ActivitySkillNameList.Add(SkillNames.Logic);
            club.DaysForActivity = DaysOfTheWeek.Tuesday | DaysOfTheWeek.Thursday;
            data.GetType().GetField("mActivity", kMcf).SetValue(data, club);
            data.GetType().GetField("mAges", kMcf).SetValue(data, CASAgeGenderFlags.Child | CASAgeGenderFlags.Teen);
            data.GetType().GetField("mGenders", kMcf).SetValue(data, CASAgeGenderFlags.Male | CASAgeGenderFlags.Female);
            all.Add(chess, data);
            return chess;
        }

        static bool McfOffered(SimDescription d, OpportunityNames o) { return d.CreatedSim.OpportunityManager.HasOpportunity(o) || d.OpportunityHistory.HasRejectedOpportunity(o); }
    }
}
