using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/12330: raidback_force, newsstoryagent_force, newsstorykeep_force: ops setup|trigger|read|undo. The test Sims are NPCs,
    // the levels change through EA's own PromoteIfShould and DemoteSim. read prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // careerback_save: ops setup (switches off: raid and both topics gone)|loaded (after the load, switches on)|undo.
    public static partial class Handlers
    {
        static void RegisterForceCareerBack()
        {
            Dispatcher.Register("raidback_force", delegate (Args a) { return FcrbRun(a, 0); });
            Dispatcher.Register("newsstoryagent_force", delegate (Args a) { return FcrbRun(a, 1); });
            Dispatcher.Register("newsstorykeep_force", delegate (Args a) { return FcrbRun(a, 2); });
            Dispatcher.Register("careerback_save", delegate (Args a) { return FcrbSave(a); });
        }

        const BindingFlags kFcrbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kFcrbTopic = "Career Journalism";
        static readonly string[] kFcrbSwitch = { "raidback", "newsstoryagent", "newsstorykeep" };
        static readonly int[] kFcrbWould = { 117221, 117224, 117227 };
        static readonly ulong[] sFcrbIds = new ulong[2];  // SimDescriptionIds: they outlive a load, Sims do not
        static int[] sFcrbBase;
        static string sFcrbText;
        static bool sFcrbBroken, sFcrbGood;

        // An adult human NPC on a lot, without a job and never in this career.
        static Sim FcrbPick(OccupationNames job, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsEP11Bot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null
                    && !s.LotCurrent.IsWorldLot && s.Household != null && s.SocialComponent != null && s.Occupation == null && !s.CareerManager.QuitCareers.ContainsKey(job))
                    return s;
            throw new McpException("no adult NPC without a job on a lot");
        }

        // He gets the job at the level below the given one of that reward (the branch follows from the level).
        static Career FcrbJob(int slot, OccupationNames job, string reward)
        {
            Career known = CareerManager.GetStaticCareer(job);
            if (known == null || known.Locations.Count == 0) throw new McpException("this town has no workplace for " + job);
            CareerLevel goal = null;
            foreach (Dictionary<int, CareerLevel> branch in known.CareerLevels.Values)
                foreach (CareerLevel l in branch.Values) if (l.PromotionRewardData == reward) goal = l;
            if (goal == null || goal.LastLevel == null) throw new McpException("no level with the reward " + reward);
            Sim s = FcrbPick(job, slot == 1 ? FcrbSim(0) : null);
            sFcrbIds[slot] = s.SimDescription.SimDescriptionId;
            AcquireOccupationParameters p = new AcquireOccupationParameters(known.Locations[0], false, false);
            p.CharacterImportRequest = false;
            if (!s.AcquireOccupation(p) || s.OccupationAsCareer == null || s.OccupationAsCareer.Guid != job) throw new McpException("the test Sim did not get the job " + job);
            Career c = s.OccupationAsCareer;
            FcrbSet(c, goal.LastLevel);
            return c;
        }

        static void FcrbSet(Career c, CareerLevel l) { typeof(Career).GetMethod("SetLevel", kFcrbAll, null, new Type[] { typeof(CareerLevel) }, null).Invoke(c, new object[] { l }); }

        static Sim FcrbSim(int slot)
        {
            SimDescription d = sFcrbIds[slot] == 0 ? null : SimDescription.Find(sFcrbIds[slot]);
            if (d == null || d.CreatedSim == null) throw new McpException("the test Sim is not in the world (no verdict)");
            return d.CreatedSim;
        }

        static void FcrbUp(Career c)
        {
            int from = c.CurLevel.Level;
            c.ShouldPromote = true;
            if (!c.PromoteIfShould() || c.CurLevel.Level != from + 1) throw new McpException("no promotion from level " + from);
        }

        static void FcrbDown(Career c)
        {
            int from = c.CurLevel.Level;
            c.DemoteSim();
            if (c.CurLevel == null || c.CurLevel.Level != from - 1) throw new McpException("no demotion from level " + from);
        }

        // What a chat does first: topics that fail their test are thrown out. Then: is the topic there, and does it offer a social?
        static bool FcrbTopic(Sim s)
        {
            object topics = typeof(SocialComponent).GetField("mActiveTopics", kFcrbAll).GetValue(s.SocialComponent);
            typeof(SimActiveTopics).GetMethod("RemoveInvalidTopics", kFcrbAll, null, Type.EmptyTypes, null).Invoke(topics, null);
            return ActiveTopic.HasTopic(s, kFcrbTopic);
        }

        // Newer topics fill EA's list of 8.
        static void FcrbPush(Sim s)
        {
            int n = 0;
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (o != null && o != s && o.SimDescription != null && n < 9) { ActiveTopic.AddToSim(s, "Complain About Work", o.SimDescription); n++; }
            if (n < 9) throw new McpException("too few Sims for the topics");
            ActiveTopic.RemoveTopicFromSim(s, kFcrbTopic);  // the same end state if the list had room left
            if (ActiveTopic.HasTopic(s, kFcrbTopic)) throw new McpException("the topic was not pushed out");
        }

        static int FcrbCars(Sim s) { int n = 0; foreach (CarPoliceOwnable c in s.Inventory.FindAll<CarPoliceOwnable>(false)) n++; return n; }
        static int FcrbItems(Sim s)
        {
            int n = s.Inventory.AmountIn<GameObject>();
            if (s.Household.SharedFamilyInventory != null) n += s.Household.SharedFamilyInventory.Inventory.AmountIn<GameObject>();
            return n;
        }

        static object FcrbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcrbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FcrbUndo(); return r; }
            if (op == "setup")
            {
                FcrbUndo();
                Career c = part == 2 ? FcrbJob(0, OccupationNames.Journalism, "UnlockImpressiveStory") : FcrbJob(0, OccupationNames.LawEnforcement, part == 0 ? "RaidCriminals" : "ImpressiveStorySocial");
                r["line"] = "setup: " + c.Guid + " level " + c.CurLevel.Level;
                return r;
            }
            Sim s = FcrbSim(0);
            Career job = s.OccupationAsCareer;
            if (job == null) throw new McpException(sw + "_force: run op setup first");
            int[] now = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (now == null || now.Length <= 117229) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFcrbBase = (int[])now.Clone();
                int at = kFcrbWould[part];
                if (part == 0)
                {
                    LawEnforcement law = (LawEnforcement)job;
                    FcrbUp(job);
                    bool first = law.CanRaidCriminalWarehouses;
                    int early = now[at] + now[at + 1] - sFcrbBase[at] - sFcrbBase[at + 1];  // the first promotion is EA's alone
                    FcrbDown(job);
                    bool low = law.CanRaidCriminalWarehouses;
                    int items = FcrbItems(s), funds = s.Household.FamilyFunds;
                    FcrbUp(job);
                    bool again = law.CanRaidCriminalWarehouses;
                    int items2 = FcrbItems(s), funds2 = s.Household.FamilyFunds;
                    // a level with a gift, below the highest level ever reached: no second car
                    CareerLevel l = job.CurLevel;
                    while (l != null && l.PromotionRewardData != "UnlockPoliceCar") l = l.LastLevel;
                    if (l == null) throw new McpException("no level with the police car in this branch");
                    FcrbSet(job, l.LastLevel);
                    int cars = FcrbCars(s);
                    FcrbUp(job);
                    int cars2 = FcrbCars(s);
                    bool gifts = items == items2 && funds == funds2 && cars == cars2;
                    sFcrbText = "first promotion: raid " + first + ", ours " + early + "; after the demotion " + low + "; promoted again " + again + "; objects " + items + " > " + items2 + ", money " + funds + " > " + funds2 + ", police cars " + cars + " > " + cars2;
                    sFcrbBroken = first && early == 0 && !low && !again && gifts;
                    sFcrbGood = first && early == 0 && !low && again && gifts;
                }
                else if (part == 1)
                {
                    bool below = FcrbTopic(s);
                    FcrbUp(job);
                    bool given = ActiveTopic.HasTopic(s, kFcrbTopic), eight = FcrbTopic(s);
                    FcrbUp(job);
                    bool nine = FcrbTopic(s);
                    FcrbUp(job);
                    bool ten = FcrbTopic(s);
                    FcrbDown(job); FcrbDown(job); FcrbDown(job);
                    bool down = FcrbTopic(s);
                    sFcrbText = "topic below the level " + below + "; given " + given + ", at the first chat " + eight + ", next level " + nine + ", last level " + ten + "; demoted below " + down;
                    sFcrbBroken = !below && given && !eight && !nine && !ten && !down;
                    sFcrbGood = !below && given && eight && nine && ten && !down;
                }
                else
                {
                    FcrbUp(job);
                    bool first = FcrbTopic(s);
                    int early = now[at] + now[at + 1] - sFcrbBase[at] - sFcrbBase[at + 1];
                    FcrbDown(job);
                    bool low = FcrbTopic(s);
                    FcrbUp(job);
                    bool again = FcrbTopic(s);
                    FcrbPush(s);
                    job.OnStartup();  // what a load calls
                    bool back = FcrbTopic(s);
                    sFcrbText = "first promotion: topic " + first + ", ours " + early + "; after the demotion " + low + "; promoted again " + again + "; pushed out, then loaded " + back;
                    sFcrbBroken = first && early == 0 && !low && !again && !back;
                    sFcrbGood = first && early == 0 && !low && again && back;
                }
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcrbBase == null || sFcrbText == null) throw new McpException(sw + "_force: run op trigger first");
            int w = kFcrbWould[part], would = now[w] - sFcrbBase[w], fixd = now[w + 1] - sFcrbBase[w + 1], err = now[w + 2] - sFcrbBase[w + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFcrbBroken ? "BROKEN" : fixd > 0 && would == 0 && sFcrbGood ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFcrbText + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // An agent without raid and topic and an anchor without the topic, as an old save has them.
        static object FcrbSave(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "loaded");
            if (op == "undo") { FcrbUndo(); return r; }
            if (op == "setup")
            {
                FcrbUndo();
                Career law = FcrbJob(0, OccupationNames.LawEnforcement, "RaidCriminals"), press = FcrbJob(1, OccupationNames.Journalism, "UnlockImpressiveStory");
                FcrbUp(law); FcrbDown(law); FcrbUp(law);
                FcrbUp(press); FcrbTopic(FcrbSim(1)); FcrbPush(FcrbSim(1));
            }
            else if (op != "loaded") throw new McpException("careerback_save: op setup|loaded|undo");
            LawEnforcement job = FcrbSim(0).OccupationAsCareer as LawEnforcement;
            Career other = FcrbSim(1).OccupationAsCareer;
            if (job == null || other == null) throw new McpException("a test Sim has no job (no verdict)");
            bool raid = job.CanRaidCriminalWarehouses, one = FcrbTopic(FcrbSim(0)), two = FcrbTopic(FcrbSim(1));
            string at = "agent level " + job.CurLevel.Level + " raid " + raid + " topic " + one + ", anchor level " + other.CurLevel.Level + " topic " + two;
            r["line"] = op == "setup" ? "careerback before the save: " + at + "; verdict: " + (!raid && !one && !two ? "BROKEN" : "NOBUG")
                : "careerback after the load: " + at + "; verdict: " + (raid && one && two ? "KEPT" : "LOST");
            return r;
        }

        static void FcrbUndo()
        {
            for (int k = 0; k < 2; k++)
            {
                SimDescription d = sFcrbIds[k] == 0 ? null : SimDescription.Find(sFcrbIds[k]);
                sFcrbIds[k] = 0;
                if (d == null || d.CareerManager == null) continue;
                Occupation o = d.CareerManager.Occupation;
                if (o == null) continue;
                OccupationNames job = o.Guid;
                o.LeaveJob(false, Career.LeaveJobReason.kDebug);
                d.CareerManager.QuitCareers.Remove(job);  // he never had it
            }
            sFcrbBase = null; sFcrbText = null; sFcrbBroken = sFcrbGood = false;
        }
    }
}
