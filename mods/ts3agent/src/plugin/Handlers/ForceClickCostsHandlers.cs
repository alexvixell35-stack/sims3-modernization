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
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12228 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test objects are made for the test and destroyed again; the active Sim's job is put back.
    public static partial class Handlers
    {
        static void RegisterForceClickCosts()
        {
            Dispatcher.Register("nearstation_force", delegate (Args a) { return FckRun(a, 0); });
            Dispatcher.Register("phonerefusenote_force", delegate (Args a) { return FckRun(a, 1); });
            Dispatcher.Register("freegamenote_force", delegate (Args a) { return FckRun(a, 2); });
            Dispatcher.Register("swipetell_force", delegate (Args a) { return FckRun(a, 3); });
        }

        static readonly ResourceKey kFckStation = new ResourceKey(0x000000000098DB1FUL, 0x02DC343F, 0x88000000);  // EA's research station (object key in University Life's package)
        static readonly string[] kFckSwitch = { "nearstation", "phonerefusenote", "freegamenote", "swipetell" };
        static readonly int[] kFckWould = { 114400, 114403, 114406, 114409 };
        const BindingFlags kFckAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFckBase;
        static bool sFckSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FckPick(params Sim[] not)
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

        delegate bool FckPre();
        delegate InteractionDefinition FckDirect(SimDescription who, bool group, bool opportunity, bool household);
        delegate void FckDo();
        delegate Phone.Call.ConversationBehavior FckOutcome(string p, float a, float b, float c, float d, float hit, bool show, IMiniSimDescription who, bool showFail);
        static readonly List<GameObject> sFckMade = new List<GameObject>();
        static Sim sFckSim, sFckOther;
        static GameObject sFckBusy;
        static Stadium sFckStadium;
        static Occupation sFckJob;
        static bool sFckBug, sFckNote, sFckJobSet;
        static string sFckWhat;
        static void FckSet(object o, Type t, string f, object v)
        {
            FieldInfo i = null;
            for (; t != null && i == null; t = t.BaseType) i = t.GetField(f, kFckAll | BindingFlags.DeclaredOnly);
            if (i == null) throw new McpException("field not found: " + f);
            i.SetValue(o, v);
        }
        static Delegate FckFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFckAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FckMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFckAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Phone.Call FckMakeCall(Sim a, Sim other)
        {
            Type over = typeof(Phone).GetNestedType("CallInviteOver", kFckAll);
            FckDirect direct = (FckDirect)Delegate.CreateDelegate(typeof(FckDirect), over.GetMethod("CreateDirectCall", kFckAll | BindingFlags.DeclaredOnly, null, new Type[] { typeof(SimDescription), typeof(bool), typeof(bool), typeof(bool) }, null));  // bind-ok: static
            Phone.Call c = direct(other.SimDescription, false, false, false).CreateInstance(a.Inventory.Find<Phone>(), a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Phone.Call;
            if (c == null) throw new McpException("the test call could not be made");
            return c;
        }

        delegate void FckEnd(TraitFunctions.SwipeSomething i);
        // The step of the fix that follows EA's Run (the walk itself is left out).
        static void FckSwipeEnd(TraitFunctions.SwipeSomething i)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) ((FckEnd)Delegate.CreateDelegate(typeof(FckEnd), t.GetMethod("ClkSwipeEnd")))(i);  // bind-ok: our own static method
            }
        }

        // A level of the career that counts won and lost games.
        static CareerLevel FckWinLevel(ProSports job)
        {
            foreach (Dictionary<int, CareerLevel> branch in job.CareerLevels.Values)
                foreach (CareerLevel l in branch.Values)
                {
                    FckSet(job, typeof(Career), "mCurLevel", l);
                    if (job.HasWinLossRecordMetric()) return l;
                }
            throw new McpException("no level with a win and loss record");
        }

        // EA's boxes are off while this runs, so that none of them stops the test; the fix is told to go on all the same.
        static void FckQuiet(FckDo what)
        {
            Type t = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) if (t == null) t = asm.GetType("Ts3Fixes.Fixes", false);
            FieldInfo test = t == null ? null : t.GetField("ClkTestRun"), note = t == null ? null : t.GetField("ClkNote");
            if (test == null || note == null) throw new McpException("Fixes.ClkTestRun not found (older ts3fixes package)");
            bool was = ModalDialog.EnableModalDialogs;
            note.SetValue(null, null);
            test.SetValue(null, true);
            ModalDialog.EnableModalDialogs = false;
            try { what(); }
            finally { ModalDialog.EnableModalDialogs = was; test.SetValue(null, false); }
            sFckNote = note.GetValue(null) != null;
        }

        static object FckRun(Args a, int part)
        {
            RequireLive();
            string sw = kFckSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FckUndo(); sFckSet = true; FckSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFckSet; FckUndo(); return r; }
            if (!sFckSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114411) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFckBase = (int[])c.Clone(); FckTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFckBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFckWould[part];
            int would = c[ws] - sFckBase[ws], fixd = c[ws + 1] - sFckBase[ws + 1], err = c[ws + 2] - sFckBase[ws + 2];
            bool bug;
            string detail = FckRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FckSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFckSwitch[part];
            switch (sw)
            {
                case "nearstation":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null || a.LotCurrent == null || a.LotCurrent.IsWorldLot || a.InteractionQueue == null) throw new McpException("the active Sim is not on a lot");
                    sFckSim = a;
                    for (int n = 0; n < 2; n++)
                    {
                        ScienceResearchStation s = GlobalFunctions.CreateObjectOutOfWorld(kFckStation) as ScienceResearchStation;
                        if (s == null) throw new McpException("setup: no research station came about; University Life installed: " + GameUtils.IsInstalled(ProductVersion.EP9));
                        sFckMade.Add(s);
                        Vector3 pos, fwd;
                        World.FindGoodLocationParams fp = new World.FindGoodLocationParams(a.Position);
                        if (!GlobalFunctions.FindGoodLocation(s, fp, out pos, out fwd)) throw new McpException("no place for the test stations: move the active Sim to an open spot");
                        s.SetPosition(pos);
                        s.SetForward(fwd);
                        s.AddToWorld();
                    }
                    TstgHold(a, true);  // no order and no free will of his own until undo: EA's test before the start looks only at the head of his queue
                    r["stations"] = Sims3.Gameplay.Queries.GetObjects<IResearchStation>(a.LotCurrent).Length;
                    break;
                }
                case "phonerefusenote":
                {
                    sFckSim = Sim.ActiveActor;
                    if (sFckSim == null || sFckSim.Inventory == null || sFckSim.Inventory.Find<Phone>() == null) throw new McpException("no active Sim with a phone");
                    sFckOther = FckPick(sFckSim);
                    break;
                }
                case "freegamenote":
                {
                    sFckSim = Sim.ActiveActor;
                    if (sFckSim == null) throw new McpException("no active Sim");
                    Stadium[] st = Sims3.Gameplay.Queries.GetObjects<Stadium>();
                    if (st.Length == 0) throw new McpException("no stadium in this town");
                    sFckStadium = st[0];
                    break;
                }
                case "swipetell":
                {
                    sFckSim = Sim.ActiveActor;
                    if (sFckSim == null || sFckSim.LotCurrent == null || sFckSim.LotCurrent.IsWorldLot) throw new McpException("the active Sim is not on a lot");
                    foreach (Sim s in sFckSim.LotCurrent.GetSims()) if (s != sFckSim && s.RabbitHoleCurrent == null) sFckOther = s;
                    if (sFckOther == null) throw new McpException("nobody else is on this lot: send the active Sim to a lot with people");
                    break;
                }
            }
        }

        static void FckTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFckSwitch[part];
            switch (sw)
            {
                case "nearstation":
                {
                    IResearchStation[] all = Sims3.Gameplay.Queries.GetObjects<IResearchStation>(sFckSim.LotCurrent);
                    if (all.Length < 2) throw new McpException("only " + all.Length + " research station on the lot");
                    sFckBusy = all[0] as GameObject;
                    sFckBusy.AddToUseList(sFckSim);
                    // The order asks for a Science level; undo puts the old one back.
                    SkillManager sm = sFckSim.SkillManager;
                    sFckSkillNew = sm.GetElement(SkillNames.Science) == null;
                    if (sFckSkillNew) sm.AddElement(SkillNames.Science);
                    sFckSkill = sm.GetElement(SkillNames.Science);
                    if (sFckSkill == null) throw new McpException("setup: the active Sim cannot learn Science");
                    sFckLevel = sFckSkill.SkillLevel;
                    if (sFckLevel < Herb.HerbalMedicineExperiment.MinScienceSkillLevel) sFckSkill.SkillLevel = Herb.HerbalMedicineExperiment.MinScienceSkillLevel;
                    Herb h = null;
                    foreach (IngredientData d in IngredientData.IngredientDataList)
                    {
                        Ingredient g = Ingredient.Create(d);
                        h = g as Herb;
                        if (h != null && !h.IsSeed && !ScienceSkill.IngredientIsTooLarge(h)) break;  // EA's own test refuses a seed and a plant too large for the station
                        h = null;
                        if (g != null) g.Destroy();
                    }
                    if (h == null) throw new McpException("setup: no herb could be made that EA allows at the station");
                    sFckMade.Add(h);
                    if (!sFckSim.Inventory.TryToAdd(h)) throw new McpException("the herb does not fit into the bag");
                    sFckSim.InteractionQueue.CancelAllInteractions();
                    IResearchStation got = FckAsk(h);
                    bool free = got != null && !got.InUse && !got.Repairable.Broken;
                    // Second case: the first one is broken, every other one is in use by somebody else.
                    sFckBusy.RemoveFromUseList(sFckSim);
                    sFckOther = FckPick(sFckSim);
                    int good = 0;
                    foreach (IResearchStation o in all)
                    {
                        if (o == all[0]) continue;
                        GameObject g = (GameObject)o;
                        if (!g.IsActorUsingMe(sFckOther)) { g.AddToUseList(sFckOther); sFckTaken.Add(g); }
                        if (!o.Repairable.Broken) good++;
                    }
                    if (good == 0) throw new McpException("setup: no second station that works");
                    if (!all[0].Repairable.Broken)
                    {
                        sFckBreaks = typeof(RepairableComponent).GetField("mNumberOfBreaks", kFckAll).GetValue(all[0].Repairable);
                        sFckBroken = all[0].Repairable;
                        sFckBroken.BreakObject(null, false);
                    }
                    if (!all[0].Repairable.Broken) throw new McpException("setup: the first station did not break");
                    IResearchStation got2 = FckAsk(h);
                    bool works = got2 != null && got2.InUse && !got2.Repairable.Broken;
                    sFckBug = !free || !works;
                    sFckWhat = "an experiment from the bag, first station taken, another one free: own station chosen " + (got != null) + ", it is free and works " + free
                        + "; first station broken, " + good + " good one(s) all busy: own station chosen " + (got2 != null) + ", it is busy and works " + works;
                    break;
                }
                case "phonerefusenote":
                {
                    Phone.Call c = FckMakeCall(sFckSim, sFckOther);
                    MethodInfo m = null;
                    foreach (MethodInfo x in typeof(Phone.Call).GetMethods(kFckAll)) if (x.Name == "DetermineCallOutcome" && x.GetParameters().Length == 9) m = x;
                    FckOutcome ask = (FckOutcome)Delegate.CreateDelegate(typeof(FckOutcome), c, m);  // bind-ok: EA's concrete method
                    Phone.Call.ConversationBehavior b = Phone.Call.ConversationBehavior.Chat;
                    FckQuiet(delegate { b = ask("InviteOver", 0f, 100f, 0f, 0f, 0f, true, sFckOther.SimDescription, true); });
                    if (b == Phone.Call.ConversationBehavior.Chat) throw new McpException("the test Sim did not refuse (partner of the active Sim, or the active Sim calls on his own)");
                    sFckBug = !sFckNote;
                    sFckWhat = "a Sim refuses an invitation: shown as a notice in the corner " + sFckNote;
                    break;
                }
                case "freegamenote":
                {
                    // The job is there only for this step, so that nothing of the game runs with it. EA's method also answers true when the
                    // Sim pays, so the fee is looked at too.
                    CareerManager cm = sFckSim.CareerManager;
                    ProSports job = CareerManager.GetStaticOccupation(OccupationNames.ProfessionalSports).Clone() as ProSports;
                    if (job == null) throw new McpException("setup: no sports career");
                    FckSet(job, typeof(Career), "mCurLevel", FckWinLevel(job));
                    InteractionInstance i = FckMake(typeof(Stadium.AttendGame), sFckStadium, sFckSim);
                    FckPre pre = (FckPre)FckFn(typeof(FckPre), i, typeof(Stadium.AttendGame), "InRabbitholePreLoop");
                    bool ok = false, counts = false;
                    int had = sFckSim.FamilyFunds, paid = 0;
                    sFckJob = cm.Occupation;
                    sFckJobSet = true;
                    FckSet(cm, typeof(CareerManager), "mJob", job);
                    try
                    {
                        ProSports now = sFckSim.Occupation as ProSports;
                        counts = now != null && now.HasWinLossRecordMetric() && sFckSim.Household != null && sFckSim.Household.Sims.Contains(sFckSim);
                        if (counts) FckQuiet(delegate { ok = pre(); });
                    }
                    finally
                    {
                        FckSet(cm, typeof(CareerManager), "mJob", sFckJob);
                        sFckJobSet = false;
                        paid = had - sFckSim.FamilyFunds;
                        if (paid != 0) sFckSim.ModifyFunds(paid);
                    }
                    if (!counts) throw new McpException("setup: the test Sim does not count as a sports player");
                    if (!ok || paid != 0) throw new McpException("setup: no free entry (let in " + ok + ", paid " + paid + ")");
                    sFckBug = !sFckNote;
                    sFckWhat = "a sports player enters the stadium for free: shown as a notice in the corner " + sFckNote;
                    break;
                }
                case "swipetell":
                {
                    TraitFunctions.SwipeSomething i = new TraitFunctions.SwipeSomething();
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(typeof(TraitFunctions.SwipeSomething).GetNestedType("Definition", kFckAll));
                    InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(d, Terrain.Singleton), sFckSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    i.Init(ref ip);
                    FckSet(i, typeof(TraitFunctions.SwipeSomething), "Destination", sFckOther.Position);
                    sFckSim.ClearExitReasons();
                    FckQuiet(delegate { FckSwipeEnd(i); });
                    sFckBug = !sFckNote;
                    sFckWhat = "a swipe ends because somebody is in the room: reason shown " + sFckNote;
                    break;
                }
            }
        }

        // The experiment is ordered from the bag and tested once by EA; which station did it get? null: EA takes the first one.
        static IResearchStation FckAsk(Herb h)
        {
            InteractionInstance i = FckMake(typeof(Herb.HerbalMedicineExperiment), h, sFckSim);
            if (!sFckSim.InteractionQueue.Add(i))
            {
                InteractionInstanceParameters p = i.GetInteractionParameters();
                GreyedOutTooltipCallback tip = null;
                string why = i.InteractionDefinition.Test(ref p, ref tip).ToString();
                throw new McpException("setup: the test order was not accepted (EA's test: " + why + (tip == null ? "" : ", " + tip()) + "; Science " + (sFckSkill == null ? -1 : sFckSkill.SkillLevel) + ", herb " + h.IngredientKey + ", orders " + sFckSim.InteractionQueue.Count + ")");
            }
            if (sFckSim.InteractionQueue.GetHeadInteraction() != i) throw new McpException("the test order is not the next one: the Sim still does " + sFckSim.InteractionQueue.GetHeadInteraction().GetType().Name);
            i.Test();
            IResearchStation got = ((Herb.HerbalMedicineExperiment)i).ResearchStation;
            sFckSim.InteractionQueue.CancelAllInteractions();
            return got;
        }

        static string FckRead(int part, out bool bug)
        {
            bug = sFckBug;
            return sFckWhat;
        }

        static Skill sFckSkill;  // Science for nearstation
        static bool sFckSkillNew;
        static int sFckLevel;
        static readonly List<GameObject> sFckTaken = new List<GameObject>();  // stations put in use for the second case
        static RepairableComponent sFckBroken;
        static object sFckBreaks;

        static void FckUndo()
        {
            TstgBack();
            if (sFckBusy != null && sFckSim != null && sFckBusy.IsActorUsingMe(sFckSim)) sFckBusy.RemoveFromUseList(sFckSim);
            foreach (GameObject g in sFckTaken) if (g != null && !g.HasBeenDestroyed && sFckOther != null) g.RemoveFromUseList(sFckOther);
            sFckTaken.Clear();
            if (sFckBroken != null)
            {
                if (sFckBroken.Broken) sFckBroken.ForceRepaired(null);
                typeof(RepairableComponent).GetField("mNumberOfBreaks", kFckAll).SetValue(sFckBroken, sFckBreaks);
            }
            sFckBroken = null; sFckBreaks = null;
            if (sFckJobSet && sFckSim != null) FckSet(sFckSim.CareerManager, typeof(CareerManager), "mJob", sFckJob);
            if (sFckSkill != null)
            {
                sFckSkill.SkillLevel = sFckLevel;
                if (sFckSkillNew) sFckSim.SkillManager.RemoveElement(SkillNames.Science);
            }
            sFckSkill = null; sFckSkillNew = false; sFckLevel = 0;
            foreach (GameObject g in sFckMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFckMade.Clear();
            sFckSim = null; sFckOther = null; sFckBusy = null; sFckStadium = null; sFckJob = null; sFckJobSet = false; sFckWhat = null; sFckBug = false; sFckNote = false;
            sFckSet = false; sFckBase = null;
        }
    }
}
