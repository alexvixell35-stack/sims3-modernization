using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // Forced repros for docs/9703 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs; those without a job take one, and undo ends it.
    public static partial class Handlers
    {
        static void RegisterForceJobBits()
        {
            Dispatcher.Register("errandtowork_force", delegate (Args a) { return FjtRun(a, 0); });
            Dispatcher.Register("meetingunlockall_force", delegate (Args a) { return FjtRun(a, 1); });
            Dispatcher.Register("fakesickfired_force", delegate (Args a) { return FjtRun(a, 2); });
            Dispatcher.Register("jobpayevent_force", delegate (Args a) { return FjtRun(a, 3); });
            Dispatcher.Register("casesolvedtext_force", delegate (Args a) { return FjtRun(a, 4); });
            Dispatcher.Register("investwhy_force", delegate (Args a) { return FjtRun(a, 5); });
            Dispatcher.Register("doorlinecancel_force", delegate (Args a) { return FjtRun(a, 6); });
            Dispatcher.Register("drugstextsim_force", delegate (Args a) { return FjtRun(a, 7); });
            Dispatcher.Register("donatetext_force", delegate (Args a) { return FjtRun(a, 8); });
            Dispatcher.Register("careeruiskip_force", delegate (Args a) { return FjtRun(a, 9); });
        }

        static readonly string[] kFjtSwitch = { "errandtowork", "meetingunlockall", "fakesickfired", "jobpayevent", "casesolvedtext", "investwhy", "doorlinecancel", "drugstextsim", "donatetext", "careeruiskip" };
        static readonly int[] kFjtWould = { 84080, 84083, 84086, 84089, 84092, 84095, 84098, 84101, 84104, 84107 };
        const BindingFlags kFjtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFjtBase;
        static bool sFjtSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FjtPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FjtObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFjtMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFjtMade = new List<GameObject>();
        delegate void FjtVoidFn();
        static FieldInfo FjtField(Type t, string f)
        {
            FieldInfo i = t.GetField(f, kFjtAll);
            if (i == null) throw new McpException("EA's class " + t.Name + " has no field " + f);
            return i;
        }
        static object FjtGet(object o, Type t, string f) { return FjtField(t, f).GetValue(o); }
        static void FjtSet(object o, Type t, string f, object v) { FjtField(t, f).SetValue(o, v); }
        // By the parameters of the delegate: InteractionDefinition has two methods named Test.
        static Delegate FjtFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] types = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) types[i] = p[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kFjtAll, null, types, null);
            if (f == null) throw new McpException("EA's class " + t.Name + " has no method " + m + " with these parameters");
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        static InteractionInstance FjtMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFjtAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle adult NPC with an ordinary career and a workplace, off duty; no trait that picks a tone. His actions are cancelled.
        static Sim FjtWorker(bool atHome)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.Service != null || s.SimDescription.AssignedRole != null || s.IsSleeping || s.LotHome == null
                    || s.TraitManager.HasElement(Sims3.Gameplay.ActorSystems.TraitNames.Workaholic) || s.TraitManager.HasElement(Sims3.Gameplay.ActorSystems.TraitNames.Schmoozer)) continue;
                Sims3.Gameplay.Careers.Career c = s.OccupationAsCareer;
                if (c == null || c is Sims3.Gameplay.Careers.School || c.CareerLoc == null || c.CareerLoc.Owner == null || c.CurLevel == null || c.IsAtWork || atHome && s.LotCurrent != s.LotHome) continue;
                s.InteractionQueue.CancelAllInteractions();
                return s;
            }
            throw new McpException("no idle NPC with an ordinary job");
        }
        // Idle adult NPCs without a job who take an ordinary career for the test; undo ends the jobs.
        static readonly List<Sim> sFjtTook = new List<Sim>();
        static Sim FjtTake(Sims3.Gameplay.Careers.OccupationNames career, bool inHousehold)
        {
            Sims3.Gameplay.Careers.Career k = Sims3.Gameplay.Careers.CareerManager.GetStaticCareer(career);
            if (k == null || k.Locations.Count == 0) throw new McpException("this town has no workplace for " + career);
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.Service != null || s.SimDescription.AssignedRole != null || s.Occupation != null || s.CareerManager == null || s.CareerManager.School != null || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.Household == null || s.Household.IsActive || inHousehold && s.LotHome == null || sFjtTook.Contains(s)) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(k.Locations[0], false, false)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
                sFjtTook.Add(s);
                return s;
            }
            throw new McpException("no idle NPC without a job on a lot");
        }

        static void FjtLeave()
        {
            foreach (Sim s in sFjtTook) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); if (s.Occupation != null) s.Occupation.LeaveJob(false, Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug); }
            sFjtTook.Clear();
        }
        // Counts an event of one Sim while the test runs.
        static Sims3.Gameplay.EventSystem.EventListener sFjtEar;
        static int sFjtHeard;
        static void FjtHear(Sims3.Gameplay.EventSystem.EventTypeId id, Sim who)
        {
            sFjtHeard = 0;
            sFjtEar = Sims3.Gameplay.EventSystem.EventTracker.AddListener(id, delegate (Sims3.Gameplay.EventSystem.Event e) { if (e.Actor == who) sFjtHeard++; return Sims3.Gameplay.EventSystem.ListenerAction.Keep; });
        }

        static void FjtDeaf()
        {
            if (sFjtEar != null) Sims3.Gameplay.EventSystem.EventTracker.RemoveListener(sFjtEar);
            sFjtEar = null; sFjtHeard = 0;
        }
        delegate void FjtLevelFn(CareerLevel l);
        delegate bool FjtTestFn(Sim a, RabbitHole h, bool auto, ref GreyedOutTooltipCallback tip);
        static Sim sFjtPoor;
        static RabbitHole sFjtHole;
        static Skill sFjtLogic;
        static float[] sFjtWeights;
        static int sFjtFunds = -1, sFjtLevel;
        static bool sFjtBug;
        static string sFjtWhat;

        static object FjtRun(Args a, int part)
        {
            RequireLive();
            string sw = kFjtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FjtUndo(); sFjtSet = true; FjtSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFjtSet; FjtUndo(); return r; }
            if (!sFjtSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 84109) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFjtBase = (int[])c.Clone(); FjtTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFjtBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFjtWould[part];
            int would = c[ws] - sFjtBase[ws], fixd = c[ws + 1] - sFjtBase[ws + 1], err = c[ws + 2] - sFjtBase[ws + 2];
            bool bug;
            string detail = FjtRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FjtSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFjtSwitch[part];
            switch (sw)
            {
                case "meetingunlockall":
                {
                    Sim a = FjtTake(OccupationNames.Business, false), b = FjtTake(OccupationNames.Business, false);
                    break;
                }
                case "fakesickfired":
                {
                    FjtHear(EventTypeId.kCareerFired, FjtTake(OccupationNames.Business, false));
                    break;
                }
                case "jobpayevent":
                {
                    FjtHear(EventTypeId.kGotPaid, FjtTake(OccupationNames.Business, true));
                    break;
                }
                case "casesolvedtext":
                {
                    Sim s = FjtTake(OccupationNames.LawEnforcement, false);
                    s.SkillManager.AddElement(SkillNames.Logic);
                    sFjtLogic = s.SkillManager.GetElement(SkillNames.Logic);
                    if (sFjtLogic == null) throw new McpException("casesolvedtext_force: the test Sim cannot learn Logic");
                    sFjtLevel = sFjtLogic.SkillLevel;
                    sFjtLogic.SkillLevel = 10;  // EA then always solves the case
                    break;
                }
                case "investwhy":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || s.IsSelectable || !s.IsHuman || s.LotHome == null || s.Household == null || s.SimDescription.IsGhost || s.Household.RealEstateManager == null || !s.Household.RealEstateManager.HasBeenFixedupInHomeworld) continue;
                        foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                            if (h.RabbitHoleTuning != null && h.RabbitHoleTuning.kCanInvestHere && h.RabbitHoleTuning.kInvestCost > 0 && s.Household.RealEstateManager.FindProperty(h) == null) { sFjtHole = h; break; }
                        if (sFjtHole != null) { sFjtPoor = s; break; }
                    }
                    if (sFjtPoor == null) throw new McpException("investwhy_force: no building in town takes partners");
                    sFjtFunds = sFjtPoor.FamilyFunds;
                    sFjtPoor.Household.SetFamilyFunds(0);
                    break;
                }
                case "drugstextsim":
                {
                    Sim s = FjtTake(OccupationNames.Medical, false);
                    sFjtPoor = FjtPick(s);
                    if (!(s.Occupation is Medical)) throw new McpException("drugstextsim_force: the doctor is not of the ordinary career");
                    sFjtWeights = (float[])FjtGet(null, typeof(Medical), "kWeightOfExperimentalEffects");
                    FjtSet(null, typeof(Medical), "kWeightOfExperimentalEffects", new float[] { 0f, 0f, 0f, 0f, 0f, 1f, 0f });  // the test Sim passes out
                    break;
                }
                case "careeruiskip":
                {
                    Sim s = FjtWorker(false);
                    sFjtPoor = s;
                    if (FjtGet(s.CareerManager, typeof(CareerManager), "CareerPerformanceChanged") != null) throw new McpException("careeruiskip_force: a panel looks at this NPC");
                    break;
                }
            }
        }

        static void FjtTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFjtSwitch[part];
            switch (sw)
            {
                case "errandtowork":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "meetingunlockall":
                {
                    CareerLevel top = null;
                    foreach (Dictionary<int, CareerLevel> branch in ((Career)sFjtTook[0].Occupation).CareerLevels.Values)
                        foreach (CareerLevel l in branch.Values) if (l.PromotionRewardData == "UnlockMeetingsOnAllRabbitHoles") top = l;
                    if (top == null) throw new McpException("meetingunlockall_force: no level unlocks the meetings");
                    foreach (Sim s in sFjtTook) ((FjtLevelFn)FjtFn(typeof(FjtLevelFn), s.Occupation, typeof(Business), "GivePromotionRewardObjects"))(top);
                    int got = 0;
                    foreach (Career c in CareerManager.CareerList) foreach (CareerLocation l in c.Locations) if (l.Owner != null) foreach (InteractionObjectPair p in l.Owner.Interactions)
                    {
                        Business.HoldMeetingInAtRabbitHole.Definition d = p.InteractionDefinition as Business.HoldMeetingInAtRabbitHole.Definition;
                        if (d != null && d.Actor == sFjtTook[1]) got++;
                    }
                    sFjtBug = got == 0;
                    sFjtWhat = "the second one at the top gets no meetings " + sFjtBug;
                    break;
                }
                case "fakesickfired":
                {
                    sFjtTook[0].Occupation.LeaveJob(Career.LeaveJobReason.kFired);  // caught in a building with a faked sick day
                    sFjtBug = sFjtHeard == 0;
                    sFjtWhat = "being fired counts as quitting " + sFjtBug;
                    break;
                }
                case "jobpayevent":
                {
                    Sim s = sFjtTook[0];
                    int before = s.FamilyFunds;
                    for (int n = 0; n < 60 && s.FamilyFunds == before; n++) ((Career)s.Occupation).CheckForHolidayBonus();  // EA rolls for it
                    if (s.FamilyFunds == before) throw new McpException("jobpayevent_force: no bonus in 60 tries");
                    s.Household.SetFamilyFunds(before);
                    sFjtBug = sFjtHeard == 0;
                    sFjtWhat = "the bonus does not count as earned " + sFjtBug;
                    break;
                }
                case "casesolvedtext":
                {
                    Sim s = sFjtTook[0];
                    Career c = (Career)s.Occupation;
                    int[] k = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    int would = k[84092];
                    bool both = ModOn(kFjtPraise) == true;  // false too when that fix is not in the build
                    if (both) FjtWinPlain(c, s); else FjtWin(c, s);
                    sFjtBug = k[84092] > would;  // the text itself cannot be read back
                    sFjtWhat = "a solved case says it was lost " + sFjtBug + "; buildcase in this build and on " + both;
                    if (!both) break;
                    // the same with buildcase on: the game's own praise must reach the player, and this fix must not count
                    int w = k[84092], f = k[84093];
                    FieldInfo other = sShortcutOn.DeclaringType.GetField("sJbtCaseOther", kFjtAll);
                    other.SetValue(null, null);
                    FjtWin(c, s);
                    bool kept = !string.IsNullOrEmpty((string)other.GetValue(null)) && k[84092] == w && k[84093] == f;
                    sFjtWhat += ", its praise is left alone " + kept;
                    if (!kept) sFjtBug = ModOn("casesolvedtext") == true;  // the wrong way round for the arm: NOBUG
                    break;
                }
                case "investwhy":
                {
                    GreyedOutTooltipCallback tip = null;
                    bool may = ((FjtTestFn)FjtFn(typeof(FjtTestFn), RabbitHole.InvestInRabbithole.InvestSingleton, typeof(RabbitHole.InvestInRabbithole.Definition), "Test"))(sFjtPoor, sFjtHole, false, ref tip);
                    if (may) throw new McpException("investwhy_force: a Sim without money could become a partner");
                    sFjtBug = tip == null;
                    sFjtWhat = "the option is just missing " + sFjtBug;
                    break;
                }
                case "doorlinecancel":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "drugstextsim":
                {
                    ((Medical)sFjtTook[0].Occupation).ChooseAndDoRandomExperimentalDrugResult(sFjtTook[0], sFjtPoor);
                    BuffInstance b = sFjtPoor.BuffManager.GetElement(BuffNames.KnockedOut);
                    if (b == null) throw new McpException("drugstextsim_force: the patient did not pass out");
                    sFjtBug = b.mDescription != "Gameplay/Excel/buffs/BuffList:KnockedOutByExperiment";
                    sFjtWhat = "the moodlet has the ordinary text " + sFjtBug;
                    break;
                }
                case "donatetext":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "careeruiskip":
                {
                    int[] k = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    int would = k[84107];
                    sFjtPoor.CareerManager.UpdatePerformanceUI(sFjtPoor.Occupation);
                    sFjtBug = k[84107] > would;
                    sFjtWhat = "metrics worked out for nobody " + sFjtBug;
                    break;
                }
            }
        }

        const string kFjtPraise = "buildcase";  // SixMore.cs (docs/12603), a fix of another branch: shows the game's praise for a solved case

        // The last minute of an independent case that is solved (full logic skill).
        static void FjtWin(Career c, Sim s)
        {
            CareerTone tone = new LawEnforcement.BuildCaseTone.Definition("Ts3AgentCase").CreateTone(c);
            InteractionInstance work = WorkInRabbitHole.Singleton.CreateInstance(c.CareerLoc.Owner, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            c.ResetPerformance();  // at full performance a solved case cannot be told from a lost one
            tone.OnTimePassed(work, 0f, 1f);
            if (c.Performance <= 0f) throw new McpException("casesolvedtext_force: the case was not solved");
        }

        // The same with buildcase off for this one call, so that EA's own code runs and shows its text.
        static void FjtWinPlain(Career c, Sim s)
        {
            AppDomain d = AppDomain.CurrentDomain;
            Dictionary<string, bool> sw = d.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (sw == null) { sw = new Dictionary<string, bool>(); d.SetData("ts3fixes.switches", sw); }
            bool was, had = sw.TryGetValue(kFjtPraise, out was);
            sw[kFjtPraise] = false;
            Util.SwitchesChanged();
            try { FjtWin(c, s); }
            finally
            {
                if (had) sw[kFjtPraise] = was; else sw.Remove(kFjtPraise);
                Util.SwitchesChanged();
            }
        }

        static string FjtRead(int part, out bool bug)
        {
            bug = sFjtBug;
            return sFjtWhat;
        }

        static void FjtUndo()
        {
            try
            {
                FjtDeaf();
                if (sFjtWeights != null) FjtSet(null, typeof(Medical), "kWeightOfExperimentalEffects", sFjtWeights);
                if (sFjtLogic != null) sFjtLogic.SkillLevel = sFjtLevel;
                if (sFjtFunds >= 0 && sFjtPoor != null) sFjtPoor.Household.SetFamilyFunds(sFjtFunds);
                if (sFjtWeights != null && sFjtPoor != null) sFjtPoor.BuffManager.RemoveElement(BuffNames.KnockedOut);
                foreach (Sim s in sFjtTook)
                    if (s != null && s.Occupation is Business)
                        foreach (Career c in CareerManager.CareerList) foreach (CareerLocation l in c.Locations) if (l.Owner != null) l.Owner.RemoveHoldMeetingInAtRabbitHoleInteractionForSim(s);
                FjtLeave();
            }
            finally  // one restore that fails must not stop the setup of every later repro (r22-rerun1c)
            {
                sFjtPoor = null; sFjtHole = null; sFjtLogic = null; sFjtWeights = null; sFjtFunds = -1; sFjtWhat = null; sFjtBug = false;
                sFjtSet = false; sFjtBase = null;
            }
        }
    }
}
