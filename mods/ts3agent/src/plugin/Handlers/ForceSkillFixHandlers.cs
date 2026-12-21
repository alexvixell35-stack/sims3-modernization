using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced cases for the skill fixes (docs/2039, ts3fixes SkillFix.cs). Each step works on NPC Sims in the world (never the
    // active household), so the base switch decides (the hh twin is flipped with it by the repro).
    //   logiclevelinit_force   {op: "setup"}   a fresh NPC without Logic gets Peg Box level 3 (EA's AddElement, field level),
    //                          {op: "trigger"} EA's SkillManager.AddElement(Logic): LogicSkill.InitSkill takes the Peg Box level,
    //                                          EA's one SkillLeveledUp runs at level 3, never at 1;
    //                          {op: "read"}    BROKEN = the school-tutor rate is not EA's level-1 base rate (level-1 steps skipped).
    //   scoutgardenboost_force {op: "setup"}   a fresh NPC without Gardening: Child Gardening level 4, Scouting level 1,
    //                          {op: "trigger"} EA's AddElement(Gardening): InitSkill boosts from Child Gardening, then from Scouting;
    //                          {op: "read"}    BROKEN = Gardening at the Scouting level below Child Gardening's.
    //   recipeteach_force      {op: "setup"}   two NPCs: a learner with Cooking at level 10 (few recipes known) and a teacher with
    //                                          the Cooking skill (added if missing),
    //                          {op: "trigger"} EA's SocialCallback.GetAvailableRecipesForSimToLearn(learner, teacher);
    //                          {op: "read"}    BROKEN = the list holds recipes the teacher does not know.
    //   rockbandtravel_force   {op: "setup"}   two unattached clones of EA's RockBand skill for one NPC (home and trip), the trip
    //                                          one with a gig table,
    //                          {op: "trigger"} EA's Skill.MergeTravelData(trip) on the home skill (RockBand has no override);
    //                          {op: "read"}    BROKEN = the home skill has no gig table after the merge.
    //   every step: {op: "undo"} removes the skills setup added and puts changed levels back. "read" returns "line" =
    //   "<sw> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" and the counter deltas of the trigger.
    // Residue left on the NPCs by EA's own level-up code (skill-gain modifiers of their other skills) is not undone.
    public static partial class Handlers
    {
        static void RegisterForceSkillFix()
        {
            Dispatcher.Register("logiclevelinit_force", ForceLogicLevelInit);
            Dispatcher.Register("scoutgardenboost_force", ForceScoutGardenBoost);
            Dispatcher.Register("recipeteach_force", ForceRecipeTeach);
            Dispatcher.Register("rockbandtravel_force", ForceRockBandTravel);
        }

        const BindingFlags kSkfInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kSkfStat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // one skill change setup made, for undo: the skill was added (remove it) or its level was changed (put it back)
        class SkfTouch { public SimDescription D; public SkillNames S; public bool Added; public int Level; }
        static readonly List<SkfTouch> sSkfTouched = new List<SkfTouch>();
        static readonly List<SimDescription> sSkfUsed = new List<SimDescription>();

        class SkfArm { public SimDescription A, B; public int[] Base, After; public Skill Home, Trip; public object Stats; public List<string> List; }
        static readonly Dictionary<string, SkfArm> sSkfArms = new Dictionary<string, SkfArm>();

        static int[] SkfCounters(int last)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= last) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // an NPC human Sim in the world, not in the active household; noSkill: one without that skill; fresh: not used by an earlier arm
        static SimDescription SkfPickNpc(string sw, SkillNames noSkill, bool fresh, SimDescription not, bool childUp)
        {
            SimDescription spare = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null) continue;
                SimDescription sd = s.SimDescription;
                if (!sd.IsHuman || sd.SkillManager == null || sd == not) continue;
                if (sd.Household != null && sd.Household == Household.ActiveHousehold) continue;
                if (childUp && !sd.ChildOrAbove) continue;
                if (fresh && sSkfUsed.Contains(sd)) continue;
                if (noSkill != SkillNames.None && sd.SkillManager.GetElement(noSkill) != null) { if (spare == null) spare = sd; continue; }
                return sd;
            }
            if (spare != null && noSkill == SkillNames.Cooking) return spare;  // recipeteach can use a cook (the verdict says NOBUG if it knows every recipe)
            throw new McpException(sw + "_force: no NPC Sim in the world " + (noSkill != SkillNames.None ? "without " + noSkill : "") + (fresh ? " that an earlier arm did not use" : ""));
        }

        // the skill at a level: added with EA's AddElement when missing (undo removes it), else its level is changed (undo puts it back)
        static Skill SkfGive(string sw, SimDescription d, SkillNames n, int level)
        {
            Skill k = d.SkillManager.GetElement(n);
            SkfTouch t = new SkfTouch();
            t.D = d; t.S = n;
            if (k == null)
            {
                if (SkillManager.GetStaticSkill(n) == null) throw new McpException(sw + "_force: skill " + n + " is not in this game (its pack is not installed)");
                k = d.SkillManager.AddElement(n);
                if (k == null) throw new McpException(sw + "_force: the game refused skill " + n + " for " + d.FullName);
                t.Added = true;
            }
            else t.Level = k.SkillLevel;
            sSkfTouched.Add(t);
            if (level >= 0)
            {
                k.SkillLevel = Math.Min(level, k.MaxSkillLevel);
                if (k.SkillLevel > 0) k.SkillPoints = k.PointsForNextLevel[k.SkillLevel - 1];
            }
            return k;
        }

        static Dictionary<string, object> SkfUndo()
        {
            int n = 0;
            for (int i = sSkfTouched.Count - 1; i >= 0; i--)
            {
                SkfTouch t = sSkfTouched[i];
                try
                {
                    if (t.D == null || t.D.SkillManager == null) continue;
                    if (t.Added) t.D.SkillManager.RemoveElement(t.S);
                    else { Skill k = t.D.SkillManager.GetElement(t.S); if (k != null) k.SkillLevel = t.Level; }
                    n++;
                }
                catch (Exception) { }
            }
            sSkfTouched.Clear();
            sSkfArms.Clear();
            Dictionary<string, object> u = Util.Obj(); u["undone"] = n; return u;
        }

        static SkfArm SkfArmOf(string sw, string op)
        {
            SkfArm a;
            if (!sSkfArms.TryGetValue(sw, out a) || a == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "read" && a.After == null) throw new McpException(sw + "_force: run op trigger before read");
            return a;
        }

        // verdict and counter deltas; from: would slot (fixed from+1, fixed hh from+2 unless noHh, errors last)
        static Dictionary<string, object> SkfRead(string sw, SkfArm a, int from, bool noHh, bool bug, bool fixedOutcome, string facts)
        {
            int[] c = a.After, b = a.Base;
            int errSlot = from + (noHh ? 2 : 3);
            int would = c[from] - b[from], fix = c[from + 1] - b[from + 1] + (noHh ? 0 : c[from + 2] - b[from + 2]), err = c[errSlot] - b[errSlot];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : bug && would > 0 && fix == 0 ? "BROKEN" : fixedOutcome && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + facts + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r["would_" + from] = would; r["fixed_" + (from + 1)] = fix; r["errors_" + errSlot] = err;
            return r;
        }

        static object ForceLogicLevelInit(Args args)
        {
            RequireLive();
            const string sw = "logiclevelinit";
            const int from = 22964;
            string op = args.Str("op", "read");
            if (op == "undo") return SkfUndo();
            if (op == "setup")
            {
                SkfArm a = new SkfArm();
                a.A = SkfPickNpc(sw, SkillNames.Logic, true, null, true);
                sSkfUsed.Add(a.A);
                SkfGive(sw, a.A, SkillNames.PegBox, 3);
                a.Base = (int[])SkfCounters(from + 3).Clone();
                sSkfArms[sw] = a;
                Dictionary<string, object> r = Util.Obj(); r["sim"] = a.A.FullName; r["pegbox"] = a.A.SkillManager.GetSkillLevel(SkillNames.PegBox); return r;
            }
            SkfArm m = SkfArmOf(sw, op);
            if (op == "trigger")
            {
                m.Base = (int[])SkfCounters(from + 3).Clone();
                m.Home = m.A.SkillManager.AddElement(SkillNames.Logic);
                if (m.Home == null) throw new McpException(sw + "_force: the game refused Logic for " + m.A.FullName);
                sSkfTouched.Add(new SkfTouch { D = m.A, S = SkillNames.Logic, Added = true });
                m.After = (int[])SkfCounters(from + 3).Clone();
                Dictionary<string, object> t = Util.Obj(); t["logic_level"] = m.Home.SkillLevel; return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            FieldInfo rate = typeof(LogicSkill).GetField("mCurSchoolPerformanceRate", kSkfInst), baseRate = typeof(LogicSkill).GetField("kBaseSchoolPerformancePointsPerHour", kSkfStat);
            if (rate == null || baseRate == null) throw new McpException(sw + "_force: LogicSkill school rate fields not found");
            float have = Convert.ToSingle(rate.GetValue(m.Home)), want = Convert.ToSingle(baseRate.GetValue(null));
            int level = m.Home.SkillLevel;
            bool ran = Math.Abs(have - want) < 0.0001f;
            string facts = m.A.FullName + ": Logic added at level " + level + " (Peg Box " + m.A.SkillManager.GetSkillLevel(SkillNames.PegBox) + "), school-tutor rate " + have + " (level-1 base " + want + "), level-1 steps " + (ran ? "run" : "skipped");
            return SkfRead(sw, m, from, false, level > 1 && !ran, level > 1 && ran, facts);
        }

        static object ForceScoutGardenBoost(Args args)
        {
            RequireLive();
            const string sw = "scoutgardenboost";
            const int from = 22968;
            string op = args.Str("op", "read");
            if (op == "undo") return SkfUndo();
            if (op == "setup")
            {
                SkfArm a = new SkfArm();
                a.A = SkfPickNpc(sw, SkillNames.Gardening, true, null, true);
                sSkfUsed.Add(a.A);
                SkfGive(sw, a.A, SkillNames.ChildGardening, 4);
                SkfGive(sw, a.A, SkillNames.Scouting, 1);
                a.Base = (int[])SkfCounters(from + 3).Clone();
                sSkfArms[sw] = a;
                Dictionary<string, object> r = Util.Obj(); r["sim"] = a.A.FullName;
                r["child_gardening"] = a.A.SkillManager.GetSkillLevel(SkillNames.ChildGardening); r["scouting"] = a.A.SkillManager.GetSkillLevel(SkillNames.Scouting);
                return r;
            }
            SkfArm m = SkfArmOf(sw, op);
            if (op == "trigger")
            {
                m.Base = (int[])SkfCounters(from + 3).Clone();
                m.Home = m.A.SkillManager.AddElement(SkillNames.Gardening);
                if (m.Home == null) throw new McpException(sw + "_force: the game refused Gardening for " + m.A.FullName);
                sSkfTouched.Add(new SkfTouch { D = m.A, S = SkillNames.Gardening, Added = true });
                m.After = (int[])SkfCounters(from + 3).Clone();
                Dictionary<string, object> t = Util.Obj(); t["gardening_level"] = m.Home.SkillLevel; return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            int cg = m.A.SkillManager.GetSkillLevel(SkillNames.ChildGardening), sc = m.A.SkillManager.GetSkillLevel(SkillNames.Scouting), g = m.Home.SkillLevel;
            string facts = m.A.FullName + ": Gardening added at level " + g + " (Child Gardening " + cg + ", Scouting " + sc + ")";
            return SkfRead(sw, m, from, false, cg > sc && g == sc, cg > sc && g == cg, facts);
        }

        static object ForceRecipeTeach(Args args)
        {
            RequireLive();
            const string sw = "recipeteach";
            const int from = 22972;
            string op = args.Str("op", "read");
            if (op == "undo") return SkfUndo();
            if (op == "setup")
            {
                SkfArm a;
                if (!sSkfArms.TryGetValue(sw, out a) || a == null)  // the call is read-only: the second arm keeps the same pair
                {
                    a = new SkfArm();
                    a.A = SkfPickNpc(sw, SkillNames.Cooking, false, null, true);
                    a.B = SkfPickNpc(sw, SkillNames.Cooking, false, a.A, true);
                    SkfGive(sw, a.A, SkillNames.Cooking, 10);
                    SkfGive(sw, a.B, SkillNames.Cooking, -1);
                    sSkfArms[sw] = a;
                }
                a.After = null;
                a.Base = (int[])SkfCounters(from + 3).Clone();
                Dictionary<string, object> r = Util.Obj(); r["learner"] = a.A.FullName; r["teacher"] = a.B.FullName; return r;
            }
            SkfArm m = SkfArmOf(sw, op);
            if (op == "trigger")
            {
                if (m.A.CreatedSim == null || m.B.CreatedSim == null) throw new McpException(sw + "_force: learner or teacher is not instantiated");
                m.Base = (int[])SkfCounters(from + 3).Clone();
                m.List = SocialCallback.GetAvailableRecipesForSimToLearn(m.A.CreatedSim, m.B.CreatedSim);
                m.After = (int[])SkfCounters(from + 3).Clone();
                Dictionary<string, object> t = Util.Obj(); t["listed"] = m.List == null ? -1 : m.List.Count; return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            Cooking tc = m.B.SkillManager.GetElement(SkillNames.Cooking) as Cooking;
            int listed = m.List == null ? 0 : m.List.Count, unknown = 0;
            if (m.List != null && tc != null && tc.KnownRecipes != null) foreach (string s in m.List) if (!tc.KnownRecipes.Contains(s)) unknown++;
            string facts = "learner " + m.A.FullName + ", teacher " + m.B.FullName + " (knows " + (tc == null || tc.KnownRecipes == null ? 0 : tc.KnownRecipes.Count)
                + " recipes): EA's list " + listed + " recipes, " + unknown + " the teacher does not know";
            return SkfRead(sw, m, from, false, unknown > 0, unknown == 0, facts);
        }

        static object ForceRockBandTravel(Args args)
        {
            RequireLive();
            const string sw = "rockbandtravel";
            const int from = 22980;
            string op = args.Str("op", "read");
            if (op == "undo") return SkfUndo();
            FieldInfo stats = typeof(RockBand).GetField("mBandGigsStats", kSkfInst);
            if (stats == null) throw new McpException(sw + "_force: RockBand.mBandGigsStats not found");
            if (op == "setup")
            {
                Skill st = SkillManager.GetStaticSkill(SkillNames.RockBand);
                if (st == null) throw new McpException(sw + "_force: the RockBand skill is not in this game (Showtime not installed)");
                SkfArm a = new SkfArm();
                a.A = SkfPickNpc(sw, SkillNames.None, false, null, true);
                a.Home = st.Clone(a.A);
                a.Trip = st.Clone(a.A);
                stats.SetValue(a.Home, null);
                a.Stats = Activator.CreateInstance(stats.FieldType);
                stats.SetValue(a.Trip, a.Stats);
                a.Base = (int[])SkfCounters(from + 3).Clone();
                sSkfArms[sw] = a;
                Dictionary<string, object> r = Util.Obj(); r["sim"] = a.A.FullName; return r;
            }
            SkfArm m = SkfArmOf(sw, op);
            if (op == "trigger")
            {
                m.Base = (int[])SkfCounters(from + 3).Clone();
                m.Home.MergeTravelData(m.Trip);
                m.After = (int[])SkfCounters(from + 3).Clone();
                return Util.Obj();
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            bool taken = object.ReferenceEquals(stats.GetValue(m.Home), m.Stats);
            string facts = m.A.FullName + ": home RockBand skill merged with the trip one (gig table set): gig table " + (taken ? "taken" : "dropped");
            return SkfRead(sw, m, from, false, !taken, taken, facts);
        }
    }
}
