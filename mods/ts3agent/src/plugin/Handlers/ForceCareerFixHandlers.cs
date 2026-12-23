using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of ts3fixes CareerFix.cs (docs/2035). Five steps, each {op: "setup"|"trigger"|"read"|"end"}; "read" returns
    // "line" = "<sw> force (switch off|on): <facts>; would n, fixed n, errors n; verdict: BROKEN|FIXED|NOBUG" and the counter deltas
    // since setup (slots: would / fixed / fixed hh per fix from 22881 in threes; errors per fix from 22900, one each). "end" undoes what the setups made
    // (hired Sims quit, an added buff removed). Every Sim is hired with EA's own join (Sim.AcquireOccupation, no UI).
    //   careerclonefresh_force: two NPC adults with no job (and no quit Business career) hired into Business; read compares their
    //     Business.mMeetingsOnLastNDays with each other and with the static career's (EA's Clone is a MemberwiseClone).
    //   reportsalarmkeep_force: an NPC hired into Journalism, set to a level whose metrics hold MetricStoriesAndReviews with the
    //     daily reports alarm live; trigger = EA's SetLevel to the next such level (EA's UpdateReportsAndReviewsAlarm removes it).
    //   skillstipendload_force: an NPC hired into a self-employed (SkillBasedCareer) job, whose weekly stipend alarm EA arms at
    //     hire; trigger = EA's LeaveJob(kQuit); read: is the alarm still in place (the off arm's leaked alarm is removed then).
    //   xplossbuffs_force: setup {who: "npc"|"household"}: an NPC adult hired into a self-employed job, or a household Sim
    //     with an xp career (hired into a self-employed job if none), given the Jobtastic buff; trigger = EA's UpdateXp with a
    //     loss of a tenth of the level goal, then the same loss with the buff off as a control (verdict = ratio to it, so a
    //     core's own xp factors divide out); the career's xp is put back. A setup with the same `who` reuses its Sim.
    //     The user's game runs simler90's core, whose UpdateXp returns at once for NPCs: there only household arms show it.
    //   overmaxgoal_force: an NPC with a self-employed job (hired); trigger = mOvermaxLevel 0 for one EA GetCurrentLevelGoalXp.
    public static partial class Handlers
    {
        static void RegisterForceCareerFix()
        {
            Dispatcher.Register("careerclonefresh_force", ForceCareerCloneFresh);
            Dispatcher.Register("reportsalarmkeep_force", ForceReportsAlarmKeep);
            Dispatcher.Register("skillstipendload_force", ForceSkillStipendLoad);
            Dispatcher.Register("xplossbuffs_force", ForceXpLossBuffs);
            Dispatcher.Register("overmaxgoal_force", ForceOvermaxGoal);
        }

        const BindingFlags kCfxInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const int kCfxErr0 = 22900;  // errors of the fix whose would slot is 22881 + 3k: 22900 + k
        static readonly List<SimDescription> sCfxHired = new List<SimDescription>();  // quit again by op end
        static readonly Dictionary<string, int[]> sCfxBase = new Dictionary<string, int[]>(), sCfxEnd = new Dictionary<string, int[]>();
        static Sim sCfxBuffSim;  // the Sim xplossbuffs_force gave the Jobtastic buff

        static int[] CfxCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 22905) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo CfxField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kCfxInst);
            if (f == null) throw new McpException("careerfix force: field " + t.Name + "." + name + " not found");
            return f;
        }

        static MethodInfo CfxMethod(Type t, string name, Type[] args)
        {
            MethodInfo m = t.GetMethod(name, kCfxInst, null, args, null);
            if (m == null) throw new McpException("careerfix force: method " + t.Name + "." + name + " not found");
            return m;
        }

        delegate void CfxVoidFn();
        delegate float CfxFloatFn();  // EA's protected GetCurrentLevelGoalXp called like the game calls it, so the swapped hook runs

        static float CfxGoalXp(MethodInfo goalM, XpBasedCareer c)
        {
            return ((CfxFloatFn)Delegate.CreateDelegate(typeof(CfxFloatFn), c, goalM))();  // bind-ok: protected non-virtual method declared on XpBasedCareer; MethodInfo.Invoke on the swapped body throws TargetException
        }

        // An instantiated human YA / adult with no job that is not in `taken`; NPC = not selectable, not in the active household,
        // not a service Sim; else a selectable Sim. `noQuit`: no quit career of that kind (EA would rejoin it instead of a Clone).
        static Sim CfxPick(bool npc, OccupationNames noQuit, List<Sim> taken)
        {
            Household active = Household.ActiveHousehold;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = s == null ? null : s.SimDescription;
                if (d == null || s.HasBeenDestroyed || !s.InWorld || !d.IsHuman || !(d.YoungAdult || d.Adult) || d.Occupation != null || d.CareerManager == null) continue;
                if (taken != null && taken.Contains(s)) continue;
                if (npc && (s.IsSelectable || s.Service != null || s.Household == null || s.Household == active)) continue;
                if (!npc && !s.IsSelectable) continue;
                if (d.CareerManager.QuitCareers != null && d.CareerManager.QuitCareers.ContainsKey(noQuit)) continue;
                return s;
            }
            return null;
        }

        static void CfxHire(Sim s, OccupationNames job, bool needLocation)
        {
            AcquireOccupationParameters p;
            if (needLocation)
            {
                CareerLocation loc = Career.FindClosestCareerLocation(s, job);
                if (loc == null) throw new McpException("careerfix force: no " + job + " workplace in this world");
                p = new AcquireOccupationParameters(loc, false, true);
            }
            else p = new AcquireOccupationParameters(job, false, true);
            p.CharacterImportRequest = false;
            if (!s.AcquireOccupation(p) || s.SimDescription.Occupation == null || s.SimDescription.Occupation.Guid != job)
                throw new McpException("careerfix force: EA's AcquireOccupation refused " + s.FullName + " for " + job);
            sCfxHired.Add(s.SimDescription);
        }

        // A self-employed job of this world's install: Writer when there, else the first SkillBasedCareer static career.
        static OccupationNames CfxSkillJob()
        {
            if (CareerManager.GetStaticOccupation(OccupationNames.Writer) is SkillBasedCareer) return OccupationNames.Writer;
            foreach (OccupationNames n in Enum.GetValues(typeof(OccupationNames)))
                if (CareerManager.GetStaticOccupation(n) is SkillBasedCareer) return n;
            throw new McpException("careerfix force: no self-employed (SkillBasedCareer) job in this install");
        }

        static void CfxSnap(string sw, bool end)
        {
            (end ? sCfxEnd : sCfxBase)[sw] = (int[])CfxCounters().Clone();
        }

        // "would n, fixed n, errors n" deltas between setup and trigger, plus the counter fields of the answer
        static string CfxDeltas(string sw, int would, Dictionary<string, object> r, out int dWould, out int dFixed, out int dErr)
        {
            int[] b, e;
            if (!sCfxBase.TryGetValue(sw, out b) || !sCfxEnd.TryGetValue(sw, out e)) throw new McpException(sw + "_force: run op setup and trigger before read");
            dWould = e[would] - b[would];
            int npc = e[would + 1] - b[would + 1], hh = e[would + 2] - b[would + 2];
            dFixed = npc + hh;
            int errSlot = kCfxErr0 + (would - 22881) / 3;
            dErr = e[errSlot] - b[errSlot];
            r["would_" + would] = dWould; r["fixed_" + (would + 1)] = npc; r["fixed_hh_" + (would + 2)] = hh; r["errors_" + errSlot] = dErr;
            return "would " + dWould + ", fixed " + dFixed + ", errors " + dErr;
        }

        static string CfxVerdict(int err, bool broken, int would, bool fixedOutcome, int fix)
        {
            if (err > 0) return "NOBUG";
            if (broken && would > 0) return "BROKEN";
            if (fixedOutcome && fix > 0) return "FIXED";
            return "NOBUG";
        }

        static string CfxArm(string sw) { bool? on = ModOn(sw); return on == true ? "on" : "off"; }

        // op end: every Sim the setups hired quits again (EA's LeaveJob kQuit, no TNS); the Jobtastic buff given is removed
        static object CfxEnd()
        {
            int quit = 0;
            foreach (SimDescription sd in sCfxHired)
            {
                if (sd == null || sd.Occupation == null) continue;
                sd.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit);
                quit++;
            }
            sCfxHired.Clear();
            bool unbuffed = false;
            if (sCfxBuffSim != null && !sCfxBuffSim.HasBeenDestroyed && sCfxBuffSim.BuffManager != null) { sCfxBuffSim.BuffManager.RemoveElement(BuffNames.Jobtastic); unbuffed = true; }
            sCfxBuffSim = null;
            Dictionary<string, object> r = Util.Obj();
            r["quit"] = quit; r["unbuffed"] = unbuffed;
            return r;
        }

        // ---- careerclonefresh -------------------------------------------------------------------------------------------
        static readonly List<Sim> sCcfPair = new List<Sim>();

        static object ForceCareerCloneFresh(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "end") return CfxEnd();
            FieldInfo f = CfxField(typeof(Business), "mMeetingsOnLastNDays");
            Occupation st = CareerManager.GetStaticOccupation(OccupationNames.Business);
            if (st == null) throw new McpException("careerclonefresh_force: no static Business career");
            if (op == "setup")
            {
                sCcfPair.Clear();
                for (int i = 0; i < 2; i++)
                {
                    Sim s = CfxPick(true, OccupationNames.Business, sCcfPair);
                    if (s == null) throw new McpException("careerclonefresh_force: fewer than two NPC adults with no job (and no quit Business career)");
                    sCcfPair.Add(s);
                }
                CfxSnap("careerclonefresh", false);
                sCfxEnd.Remove("careerclonefresh");
                Dictionary<string, object> r = Util.Obj();
                r["sims"] = sCcfPair[0].FullName + ", " + sCcfPair[1].FullName;
                return r;
            }
            if (sCcfPair.Count != 2) throw new McpException("careerclonefresh_force: run op setup first");
            if (op == "trigger")
            {
                CfxSnap("careerclonefresh", false);
                foreach (Sim s in sCcfPair) CfxHire(s, OccupationNames.Business, true);
                CfxSnap("careerclonefresh", true);
                Dictionary<string, object> t = Util.Obj();
                t["hired"] = 2;
                return t;
            }
            if (op != "read") throw new McpException("careerclonefresh_force: op setup|trigger|read|end");
            Dictionary<string, object> res = Util.Obj();
            int w, fx, err;
            string counts = CfxDeltas("careerclonefresh", 22881, res, out w, out fx, out err);
            Occupation o0 = sCcfPair[0].SimDescription.Occupation, o1 = sCcfPair[1].SimDescription.Occupation;
            if (!(o0 is Business) || !(o1 is Business)) throw new McpException("careerclonefresh_force: a hired NPC no longer has the Business job");
            object a0 = f.GetValue(o0), a1 = f.GetValue(o1), s0 = f.GetValue(st);
            bool pair = a0 != null && ReferenceEquals(a0, a1), st0 = a0 != null && ReferenceEquals(a0, s0), st1 = a1 != null && ReferenceEquals(a1, s0);
            bool own = a0 != null && a1 != null && !pair && !st0 && !st1;
            res["line"] = "careerclonefresh force (switch " + CfxArm("careerclonefresh") + "): Business " + sCcfPair[0].FullName + ", " + sCcfPair[1].FullName
                + ": pair-shared " + (pair ? "yes" : "no") + ", static-shared " + (st0 ? "yes" : "no") + "/" + (st1 ? "yes" : "no")
                + " (mMeetingsOnLastNDays" + (a0 == null || a1 == null ? ", null" : "") + "); " + counts
                + "; verdict: " + CfxVerdict(err, pair && st0 && st1, w, own, fx);
            return res;
        }

        // ---- reportsalarmkeep -------------------------------------------------------------------------------------------
        static Journalism sRakCareer;
        static CareerLevel sRakNext;
        static bool sRakLiveAfter;

        static List<CareerLevel> RakLevels(Journalism j)
        {
            List<CareerLevel> list = new List<CareerLevel>();
            Dictionary<int, CareerLevel> branch;
            if (j.CurLevel == null || j.CareerLevels == null || !j.CareerLevels.TryGetValue(j.CurLevel.BranchName, out branch)) return list;
            foreach (CareerLevel l in branch.Values)
            {
                if (l == null || l.Metrics == null) continue;
                foreach (PerfMetric m in l.Metrics) if (m is Journalism.MetricStoriesAndReviews) { list.Add(l); break; }
            }
            list.Sort(delegate(CareerLevel x, CareerLevel y) { return x.Level.CompareTo(y.Level); });
            return list;
        }

        static object ForceReportsAlarmKeep(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "end") return CfxEnd();
            FieldInfo h = CfxField(typeof(Journalism), "mUpdateReportsandReviewsHandle");
            MethodInfo setLevel = CfxMethod(typeof(Journalism), "SetLevel", new Type[] { typeof(CareerLevel) });
            MethodInfo update = CfxMethod(typeof(Journalism), "UpdateReportsAndReviewsAlarm", Type.EmptyTypes);
            if (op == "setup")
            {
                sRakCareer = null;
                Sim s = CfxPick(true, OccupationNames.Journalism, null);
                if (s == null) throw new McpException("reportsalarmkeep_force: no NPC adult with no job (and no quit Journalism career)");
                CfxHire(s, OccupationNames.Journalism, true);
                Journalism j = s.SimDescription.Occupation as Journalism;
                if (j == null) throw new McpException("reportsalarmkeep_force: the hired NPC has no Journalism career");
                List<CareerLevel> levels = RakLevels(j);
                if (levels.Count == 0) throw new McpException("reportsalarmkeep_force: no Journalism level with the stories-and-reviews metric");
                setLevel.Invoke(j, new object[] { levels[0] });
                if ((AlarmHandle)h.GetValue(j) == AlarmHandle.kInvalidHandle) ((CfxVoidFn)Delegate.CreateDelegate(typeof(CfxVoidFn), j, update))();  // bind-ok: private concrete; hooked (CareerFix), so Invoke would throw. EA's add (CanInterview at this level)
                if ((AlarmHandle)h.GetValue(j) == AlarmHandle.kInvalidHandle) throw new McpException("reportsalarmkeep_force: the reports alarm is not live after setup");
                sRakCareer = j;
                sRakNext = levels.Count > 1 ? levels[1] : levels[0];
                CfxSnap("reportsalarmkeep", false);
                sCfxEnd.Remove("reportsalarmkeep");
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["level"] = levels[0].Level; r["next"] = sRakNext.Level;
                return r;
            }
            if (sRakCareer == null) throw new McpException("reportsalarmkeep_force: run op setup first");
            if (op == "trigger")
            {
                CfxSnap("reportsalarmkeep", false);
                setLevel.Invoke(sRakCareer, new object[] { sRakNext });  // EA's promotion path: SetLevel -> UpdateReportsAndReviewsAlarm
                sRakLiveAfter = (AlarmHandle)h.GetValue(sRakCareer) != AlarmHandle.kInvalidHandle;
                CfxSnap("reportsalarmkeep", true);
                Dictionary<string, object> t = Util.Obj();
                t["live"] = sRakLiveAfter;
                return t;
            }
            if (op != "read") throw new McpException("reportsalarmkeep_force: op setup|trigger|read|end");
            Dictionary<string, object> res = Util.Obj();
            int w, fx, err;
            string counts = CfxDeltas("reportsalarmkeep", 22884, res, out w, out fx, out err);
            res["line"] = "reportsalarmkeep force (switch " + CfxArm("reportsalarmkeep") + "): Journalism " + sRakCareer.OwnerDescription.FullName
                + " SetLevel " + sRakNext.Level + " with the alarm live; reports alarm after " + (sRakLiveAfter ? "live" : "removed") + "; " + counts
                + "; verdict: " + CfxVerdict(err, !sRakLiveAfter, w, sRakLiveAfter, fx);
            return res;
        }

        // ---- skillstipendload -------------------------------------------------------------------------------------------
        static SkillBasedCareer sSslCareer;
        static bool sSslLiveAfter;

        static object ForceSkillStipendLoad(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "end") return CfxEnd();
            FieldInfo h = CfxField(typeof(SkillBasedCareer), "mWeeklyStipendAlarm");
            if (op == "setup")
            {
                sSslCareer = null;
                OccupationNames job = CfxSkillJob();
                Sim s = CfxPick(true, job, null);
                if (s == null) throw new McpException("skillstipendload_force: no NPC adult with no job (and no quit " + job + " career)");
                CfxHire(s, job, false);
                SkillBasedCareer c = s.SimDescription.Occupation as SkillBasedCareer;
                if (c == null) throw new McpException("skillstipendload_force: the hired NPC has no SkillBasedCareer");
                if ((AlarmHandle)h.GetValue(c) == AlarmHandle.kInvalidHandle) throw new McpException("skillstipendload_force: EA armed no stipend alarm at hire");
                sSslCareer = c;
                CfxSnap("skillstipendload", false);
                sCfxEnd.Remove("skillstipendload");
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["job"] = job.ToString();
                return r;
            }
            if (sSslCareer == null) throw new McpException("skillstipendload_force: run op setup first");
            if (op == "trigger")
            {
                CfxSnap("skillstipendload", false);
                sSslCareer.LeaveJob(false, Career.LeaveJobReason.kQuit);
                sCfxHired.Remove(sSslCareer.OwnerDescription);
                sSslLiveAfter = (AlarmHandle)h.GetValue(sSslCareer) != AlarmHandle.kInvalidHandle;
                CfxSnap("skillstipendload", true);
                Dictionary<string, object> t = Util.Obj();
                t["live"] = sSslLiveAfter;
                return t;
            }
            if (op != "read") throw new McpException("skillstipendload_force: op setup|trigger|read|end");
            Dictionary<string, object> res = Util.Obj();
            int w, fx, err;
            string counts = CfxDeltas("skillstipendload", 22887, res, out w, out fx, out err);
            AlarmHandle left = (AlarmHandle)h.GetValue(sSslCareer);
            if (left != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(left); h.SetValue(sSslCareer, AlarmHandle.kInvalidHandle); }  // the test's leak, not kept
            res["line"] = "skillstipendload force (switch " + CfxArm("skillstipendload") + "): " + sSslCareer.OwnerDescription.FullName + " quit " + sSslCareer.Guid
                + "; stipend alarm after LeaveJob " + (sSslLiveAfter ? "live" : "removed") + "; " + counts
                + "; verdict: " + CfxVerdict(err, sSslLiveAfter, w, !sSslLiveAfter, fx);
            return res;
        }

        // ---- xplossbuffs ------------------------------------------------------------------------------------------------
        static XpBasedCareer sXlbCareer;
        static float sXlbLoss, sXlbDelta, sXlbDelta0, sXlbMult;
        static bool sXlbNpc;

        static object ForceXpLossBuffs(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "end") return CfxEnd();
            FieldInfo xpF = CfxField(typeof(XpBasedCareer), "mXp");
            MethodInfo goalM = CfxMethod(typeof(XpBasedCareer), "GetCurrentLevelGoalXp", Type.EmptyTypes);
            FieldInfo multF = typeof(XpBasedCareer).GetField("kJobtasticMultiple", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (multF == null) throw new McpException("xplossbuffs_force: XpBasedCareer.kJobtasticMultiple not found");
            if (op == "setup")
            {
                string who = a.Str("who", "household");
                if (who != "npc" && who != "household") throw new McpException("xplossbuffs_force: who npc|household");
                bool npc = who == "npc";
                Sim s = null;
                if (sXlbCareer != null && sXlbNpc == npc)
                {
                    Sim prev = sXlbCareer.OwnerDescription == null ? null : sXlbCareer.OwnerDescription.CreatedSim;
                    if (prev != null && !prev.HasBeenDestroyed && prev.BuffManager != null && prev.SimDescription.Occupation == sXlbCareer) s = prev;
                }
                sXlbCareer = null;
                if (s == null && npc)
                {
                    OccupationNames job = CfxSkillJob();
                    s = CfxPick(true, job, null);
                    if (s == null) throw new McpException("xplossbuffs_force: no NPC adult with no job (and no quit " + job + " career)");
                    CfxHire(s, job, false);
                }
                if (s == null)
                    foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (x != null && x.IsSelectable && !x.HasBeenDestroyed && x.BuffManager != null && x.SimDescription != null && x.SimDescription.Occupation is XpBasedCareer) { s = x; break; }
                if (s == null)
                {
                    s = CfxPick(false, CfxSkillJob(), null);
                    if (s == null) throw new McpException("xplossbuffs_force: no household Sim with a self-employed job or an adult one with no job");
                    CfxHire(s, CfxSkillJob(), false);
                }
                XpBasedCareer c = s.SimDescription.Occupation as XpBasedCareer;
                if (c == null || s.BuffManager == null) throw new McpException("xplossbuffs_force: no XpBasedCareer on " + s.FullName);
                if (sCfxBuffSim != null && sCfxBuffSim != s)
                {
                    if (!sCfxBuffSim.HasBeenDestroyed && sCfxBuffSim.BuffManager != null) sCfxBuffSim.BuffManager.RemoveElement(BuffNames.Jobtastic);  // the other arm's Sim
                    sCfxBuffSim = null;
                }
                if (!s.BuffManager.HasElement(BuffNames.Jobtastic))
                {
                    if (!s.BuffManager.AddElement(BuffNames.Jobtastic, Origin.None)) throw new McpException("xplossbuffs_force: EA refused the Jobtastic buff on " + s.FullName);
                    sCfxBuffSim = s;
                }
                if (s.BuffManager.HasElement(BuffNames.HerbBasil)) throw new McpException("xplossbuffs_force: " + s.FullName + " has the Basil buff (pick another save state)");
                sXlbMult = (float)multF.GetValue(null);
                if (!(sXlbMult > 1.0001f || sXlbMult < 0.9999f)) throw new McpException("xplossbuffs_force: kJobtasticMultiple is 1, no scaling to show");
                float goal = CfxGoalXp(goalM, c);
                if (!(goal > 0f)) throw new McpException("xplossbuffs_force: no xp goal at this level");
                sXlbLoss = -goal / 10f;
                sXlbCareer = c;
                sXlbNpc = npc;
                CfxSnap("xplossbuffs", false);
                sCfxEnd.Remove("xplossbuffs");
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["who"] = who; r["career"] = c.Guid.ToString(); r["loss"] = sXlbLoss; r["jobtastic"] = sXlbMult;
                return r;
            }
            if (sXlbCareer == null) throw new McpException("xplossbuffs_force: run op setup first");
            if (op == "trigger")
            {
                float saved = (float)xpF.GetValue(sXlbCareer), goal = CfxGoalXp(goalM, sXlbCareer);
                float start = goal / 2f;  // under the goal (no level up) and above the loss times any multiplier (no clamp at 0)
                Sim owner = sXlbCareer.OwnerDescription == null ? null : sXlbCareer.OwnerDescription.CreatedSim;
                if (owner == null || owner.BuffManager == null || !owner.BuffManager.HasElement(BuffNames.Jobtastic)) throw new McpException("xplossbuffs_force: the setup Sim lost Jobtastic; run setup again");
                CfxSnap("xplossbuffs", false);
                try
                {
                    xpF.SetValue(sXlbCareer, start);
                    sXlbCareer.UpdateXp(sXlbLoss);  // EA's public UpdateXp -> the hooked private UpdateXp(float, bool)
                    sXlbDelta = (float)xpF.GetValue(sXlbCareer) - start;
                }
                finally { xpF.SetValue(sXlbCareer, saved); }
                CfxSnap("xplossbuffs", true);
                // control: the same loss without Jobtastic (the fix does not act then), so a core's own extra factors (a
                // modded core may scale career xp, or skip NPCs entirely) divide out of the verdict
                owner.BuffManager.RemoveElement(BuffNames.Jobtastic);
                try
                {
                    xpF.SetValue(sXlbCareer, start);
                    sXlbCareer.UpdateXp(sXlbLoss);
                    sXlbDelta0 = (float)xpF.GetValue(sXlbCareer) - start;
                }
                finally
                {
                    xpF.SetValue(sXlbCareer, saved);
                    if (!owner.BuffManager.HasElement(BuffNames.Jobtastic)) owner.BuffManager.AddElement(BuffNames.Jobtastic, Origin.None);
                }
                Dictionary<string, object> t = Util.Obj();
                t["delta"] = sXlbDelta; t["delta_nobuff"] = sXlbDelta0;
                return t;
            }
            if (op != "read") throw new McpException("xplossbuffs_force: op setup|trigger|read|end");
            Dictionary<string, object> res = Util.Obj();
            int w, fx, err;
            string counts = CfxDeltas("xplossbuffs", 22890, res, out w, out fx, out err);
            // against the no-buff control: EA scales the loss by Jobtastic (BROKEN), the fix does not (FIXED); a control of 0
            // means the core moved no xp for this Sim at all (simler90's core returns early for NPCs): no case
            float tol = Math.Max(0.01f, Math.Abs(sXlbDelta0) * 0.001f);
            bool moved = Math.Abs(sXlbDelta0) > 0.0001f;
            bool scaled = moved && Math.Abs(sXlbDelta - sXlbDelta0 * sXlbMult) < tol, plain = moved && Math.Abs(sXlbDelta - sXlbDelta0) < tol;
            res["line"] = "xplossbuffs force (switch " + CfxArm("xplossbuffs") + "): " + (sXlbNpc ? "NPC " : "household ") + sXlbCareer.OwnerDescription.FullName + " with Jobtastic (x" + sXlbMult.ToString("0.###")
                + "), UpdateXp " + sXlbLoss.ToString("0.###") + "; xp changed by " + sXlbDelta.ToString("0.###") + ", without the buff " + sXlbDelta0.ToString("0.###") + " (" + (!moved ? "no xp moved" : scaled ? "scaled" : plain ? "unscaled" : "other") + "); " + counts
                + "; verdict: " + CfxVerdict(err, scaled, w, plain, fx);
            return res;
        }

        // ---- overmaxgoal ------------------------------------------------------------------------------------------------
        static XpBasedCareer sOmgCareer;
        static float sOmgGoal, sOmgAdd, sOmgMul;

        static object ForceOvermaxGoal(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "end") return CfxEnd();
            FieldInfo omF = CfxField(typeof(XpBasedCareer), "mOvermaxLevel");
            MethodInfo goalM = CfxMethod(typeof(XpBasedCareer), "GetCurrentLevelGoalXp", Type.EmptyTypes);
            if (op == "setup")
            {
                sOmgCareer = null;
                OccupationNames job = CfxSkillJob();
                Sim s = CfxPick(true, job, null);
                if (s == null) throw new McpException("overmaxgoal_force: no NPC adult with no job (and no quit " + job + " career)");
                CfxHire(s, job, false);
                XpBasedCareer c = s.SimDescription.Occupation as XpBasedCareer;
                XpBasedCareerLevelStaticData data = c == null ? null : c.GetCurrentLevelStaticDataForXpBasedCareer();
                if (data == null) throw new McpException("overmaxgoal_force: no level data for the hired NPC's " + job);
                float init = XpBasedCareer.kOvermaxXpRequiredToLevelUpInitialMultiplier;
                sOmgAdd = data.GoalXp + init;
                sOmgMul = data.GoalXp * init;
                if (Math.Abs(sOmgAdd - sOmgMul) < 0.01f) throw new McpException("overmaxgoal_force: EA's and the fixed goal are the same at this level");
                sOmgCareer = c;
                CfxSnap("overmaxgoal", false);
                sCfxEnd.Remove("overmaxgoal");
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["job"] = job.ToString(); r["goalXp"] = data.GoalXp;
                return r;
            }
            if (sOmgCareer == null) throw new McpException("overmaxgoal_force: run op setup first");
            if (op == "trigger")
            {
                int saved = (int)omF.GetValue(sOmgCareer);
                CfxSnap("overmaxgoal", false);
                try
                {
                    omF.SetValue(sOmgCareer, 0);
                    sOmgGoal = CfxGoalXp(goalM, sOmgCareer);
                }
                finally { omF.SetValue(sOmgCareer, saved); }
                CfxSnap("overmaxgoal", true);
                Dictionary<string, object> t = Util.Obj();
                t["goal"] = sOmgGoal;
                return t;
            }
            if (op != "read") throw new McpException("overmaxgoal_force: op setup|trigger|read|end");
            Dictionary<string, object> res = Util.Obj();
            int w, fx, err;
            string counts = CfxDeltas("overmaxgoal", 22893, res, out w, out fx, out err);
            float tol = Math.Max(0.01f, Math.Abs(sOmgMul) * 1e-5f);  // the fix rescales EA's float result (CareerFixCore.OvermaxFixUp)
            bool added = Math.Abs(sOmgGoal - sOmgAdd) < tol, mult = Math.Abs(sOmgGoal - sOmgMul) < tol;
            res["line"] = "overmaxgoal force (switch " + CfxArm("overmaxgoal") + "): " + sOmgCareer.OwnerDescription.FullName + " overmax level 0, goal " + sOmgGoal.ToString("0.##")
                + " (EA's sum " + sOmgAdd.ToString("0.##") + ", product " + sOmgMul.ToString("0.##") + "); " + counts
                + "; verdict: " + CfxVerdict(err, added, w, mult, fx);
            return res;
        }
    }
}
