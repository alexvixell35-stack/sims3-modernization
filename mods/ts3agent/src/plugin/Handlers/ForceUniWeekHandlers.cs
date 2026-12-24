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
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Academics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/10601 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The students are NPCs who get the job of a student for the test; undo gives back what they had.
    public static partial class Handlers
    {
        static void RegisterForceUniWeek()
        {
            Dispatcher.Register("groupstudyseats_force", delegate (Args a) { return FgwRun(a, 0); });
            Dispatcher.Register("studytonekeep_force", delegate (Args a) { return FgwRun(a, 1); });
            Dispatcher.Register("traitkeepneeds_force", delegate (Args a) { return FgwRun(a, 2); });
            Dispatcher.Register("gradefreezekeep_force", delegate (Args a) { return FgwRun(a, 3); });
            Dispatcher.Register("bookgnome_force", delegate (Args a) { return FgwRun(a, 4); });
            Dispatcher.Register("gradestudy_force", delegate (Args a) { return FgwRun(a, 5); });
        }

        static readonly string[] kFgwSwitch = { "groupstudyseats", "studytonekeep", "traitkeepneeds", "gradefreezekeep", "bookgnome", "gradestudy" };
        static readonly int[] kFgwWould = { 93033, 93036, 93045, 93048, 93051, 93054 };
        const BindingFlags kFgwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgwBase;
        static bool sFgwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgwPick(params Sim[] not)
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
        static T FgwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFgwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFgwMade = new List<GameObject>();
        delegate void FgwVoidFn();
        static object FgwGet(object o, Type t, string f) { return t.GetField(f, kFgwAll).GetValue(o); }
        static void FgwSet(object o, Type t, string f, object v) { t.GetField(f, kFgwAll).SetValue(o, v); }
        static Delegate FgwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FgwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFgwSims = new Sim[2];
        static AcademicTextBook sFgwBook;
        static List<Trait> sFgwTraits;
        static object sFgwJob;
        static bool sFgwHasJob;
        static GameObject sFgwTable;
        static Vector3 sFgwTableWas;
        static bool sFgwBug;
        static string sFgwWhat;
        delegate bool FgwSeatsFn(List<Sim> sims);

        static void FgwTo(Sim s, Vector3 at) { GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(at), false); }

        // The NPC counts as a student for the test; undo gives back his job.
        static void FgwStudent(Sim s)
        {
            AcademicCareer c = (AcademicCareer)Activator.CreateInstance(typeof(AcademicCareer), true);
            c.OwnerDescription = s.SimDescription;
            FgwSet(c, typeof(AcademicCareer), "mHasTermStarted", true);
            sFgwJob = FgwGet(s.CareerManager, typeof(CareerManager), "mJob");
            sFgwHasJob = true;
            FgwSet(s.CareerManager, typeof(CareerManager), "mJob", c);
            s.Motives.CreateMotive(CommodityKind.AcademicPerformance);
        }

        static void FgwBook(Sim s)
        {
            sFgwBook = AcademicTextBook.CreateOutOfWorld(AcademicDegreeNames.Business, s.SimDescription);
            if (sFgwBook == null || !s.Inventory.TryToAdd(sFgwBook)) throw new McpException("no textbook (University Life missing?)");
            sFgwMade.Add(sFgwBook);
        }

        // A session with the book is about to begin.
        static InteractionInstance FgwSession()
        {
            InteractionInstance i = new AcademicTextBook.StudyFromBook.Definition(true).CreateInstance(sFgwBook, sFgwSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            i.ConfigureInteraction();
            return i;
        }

        // The bought table, moved to a lot without one; undo puts it back.
        static void FgwTableUp()
        {
            foreach (GameObject t in Sims3.Gameplay.Queries.GetObjects<GameObject>(Household.ActiveHousehold.LotHome)) if (t is ITableDining && t.InWorld && !t.InUse) sFgwTable = t;  // the newest one
            if (sFgwTable == null) throw new McpException("no dining table on the home lot (the repro's buy_object step buys one)");
            sFgwTableWas = sFgwTable.Position;
            Lot to = null;
            foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && l.GetObjects<ITableDining>().Length == 0) { to = l; break; }
            if (to == null) throw new McpException("no community lot without a dining table");
            sFgwTable.SetPosition(to.GetCenterPosition());
            if (sFgwTable.LotCurrent != to) throw new McpException("the table did not move to the community lot");
        }

        // From here on ts3fixes treats this NPC as a Sim of the player (null ends it).
        static void FgwTest(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField("sUwkTest", kFgwAll) : null;
                if (f == null) continue;
                f.SetValue(null, s);
                ((System.Collections.IDictionary)t.GetField("sUwkStudied", kFgwAll).GetValue(null)).Clear();
                ((System.Collections.IDictionary)t.GetField("sUwkTone", kFgwAll).GetValue(null)).Clear();
                return;
            }
        }

        // Why the fix would leave this student alone now (its own question UwkShould, then the parts of it); null: it would act.
        static string FgwNotNow(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod("UwkShould", kFgwAll) : null;
                if (m == null) continue;
                if ((bool)m.Invoke(null, new object[] { s })) return null;
                AcademicCareer c = s.OccupationAsAcademicCareer;
                return "student " + (c != null) + ", term " + (c != null && c.HasTermStarted) + ", grade " + (c == null ? "none" : c.GetGradeAsLetter().ToString()) + ", at home " + (s.LotCurrent == s.LotHome)
                    + ", free will " + AutonomyRestrictions.IsAnyAutonomyEnabled(s) + ", asleep " + s.IsSleeping + ", talking " + (s.Conversation != null) + ", a need is low " + s.Motives.StressInteractionTest()
                    + ", bad mood " + s.MoodManager.IsInStrongNegativeMood + ", hours until he gets up " + s.HoursUntilWakeupTime;
            }
            return "ts3fixes has no UwkShould";
        }

        static object FgwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgwUndo(); sFgwSet = true; FgwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgwSet; FgwUndo(); return r; }
            if (!sFgwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 93056) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgwBase = (int[])c.Clone(); FgwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFgwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgwWould[part];
            int would = c[ws] - sFgwBase[ws], fixd = c[ws + 1] - sFgwBase[ws + 1], err = c[ws + 2] - sFgwBase[ws + 2];
            bool bug;
            string detail = FgwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgwSwitch[part];
            switch (sw)
            {
                case "groupstudyseats":
                {
                    sFgwSims[0] = FgwPick();
                    sFgwSims[1] = FgwPick(sFgwSims[0]);
                    FgwTableUp();
                    FgwTo(sFgwSims[0], sFgwTable.Position);
                    FgwTo(sFgwSims[1], sFgwTable.Position);
                    if (sFgwSims[0].LotCurrent != sFgwTable.LotCurrent) throw new McpException("groupstudyseats_force: the group is not on the lot of the table");
                    break;
                }
                case "studytonekeep":
                {
                    sFgwSims[0] = FgwPick();
                    FgwStudent(sFgwSims[0]);
                    FgwBook(sFgwSims[0]);
                    FgwTest(sFgwSims[0]);
                    break;
                }
                case "traitkeepneeds":
                {
                    sFgwSims[0] = FgwPick();
                    sFgwTraits = new List<Trait>(sFgwSims[0].TraitManager.List);
                    break;
                }
                case "gradefreezekeep":
                {
                    sFgwSims[0] = FgwPick();
                    FgwStudent(sFgwSims[0]);
                    break;
                }
                case "bookgnome":
                {
                    sFgwSims[0] = FgwPick();
                    FgwStudent(sFgwSims[0]);
                    FgwBook(sFgwSims[0]);
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld("magicGnomeGraduate", ProductVersion.EP9) as GameObject;
                    if (g == null) throw new McpException("no graduation gnome (University Life missing?)");
                    sFgwMade.Add(g);
                    // not TryToAdd: that one throws things out of the pocket of a Sim nobody plays and still says yes
                    if (!sFgwSims[0].Inventory.TryToAddTemporary(g) || !sFgwSims[0].Inventory.ContainsType(typeof(IGraduationGnome), 1)) throw new McpException("the graduation gnome is not in the pocket");
                    break;
                }
                case "gradestudy":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s.InWorld && s.IsHuman && !s.IsSelectable && s.LotCurrent != null && s.LotCurrent == s.LotHome && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null
                            && !s.IsSleeping && s.Conversation == null && s.Parent == null && !s.HasTrait(TraitNames.CouchPotato) && !s.HasTrait(TraitNames.Rebellious) && !s.HasTrait(TraitNames.Slob)
                            && AutonomyRestrictions.IsAnyAutonomyEnabled(s) && !s.MoodManager.IsInStrongNegativeMood && Party.GetIsGuestOrHostAtAParty(s) == null && s.GetSituationOfType<GroupingSituation>() == null) { sFgwSims[0] = s; break; }
                    if (sFgwSims[0] == null) throw new McpException("gradestudy_force: no NPC at home");
                    FgwStudent(sFgwSims[0]);
                    FgwBook(sFgwSims[0]);
                    FgwTest(sFgwSims[0]);
                    sFgwSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
            }
        }

        static void FgwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgwSwitch[part];
            switch (sw)
            {
                case "groupstudyseats":
                {
                    List<Sim> group = new List<Sim>(new Sim[] { sFgwSims[0], sFgwSims[1] });
                    InteractionInstance i = FgwMake(typeof(StudyWithGroup), sFgwSims[1], sFgwSims[0]);
                    bool said = ((FgwSeatsFn)FgwFn(typeof(FgwSeatsFn), i, typeof(StudyWithGroup), "SitAndStudyAtTables"))(group);
                    int busy = 0;
                    foreach (Sim s in group) if (s.InteractionQueue.HasInteractionOfType(StudyWith.Singleton)) busy++;
                    sFgwBug = said && busy < group.Count;  // "done", but not everybody studies; false: EA lets them study where they stand
                    sFgwWhat = "nobody of the group studies " + sFgwBug;
                    foreach (Sim s in group) s.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "studytonekeep":
                {
                    InteractionInstance one = FgwSession();
                    Tone hard = null;
                    foreach (Tone t in (List<Tone>)FgwGet(one, typeof(InteractionInstance), "mAvailableTones")) if (((AcademicStudyTone)t).GetToneKeyName() == "StudyHard") hard = t;
                    one.CurrentITone = hard;  // as the click in the queue panel does
                    InteractionInstance two = FgwSession();
                    AcademicStudyTone now = two.CurrentTone as AcademicStudyTone;
                    sFgwBug = now == null || now.GetToneKeyName() != "StudyHard";
                    sFgwWhat = "the next session begins with another tone " + sFgwBug;
                    break;
                }
                case "traitkeepneeds":
                {
                    Sim s = sFgwSims[0];
                    s.Motives.SetValue(CommodityKind.Hunger, -60f);
                    s.TraitManager.RandomizeTraitsDuringGameplay(1);
                    float now = s.Motives.GetValue(CommodityKind.Hunger);
                    r["hunger"] = now;
                    sFgwBug = now > -50f;
                    sFgwWhat = "after the change of traits the hungry Sim is full " + sFgwBug;
                    break;
                }
                case "gradefreezekeep":
                {
                    Sim s = sFgwSims[0];
                    s.Motives.FreezeDecay(CommodityKind.AcademicPerformance, false);  // as after the last exam
                    s.Autonomy.RecreateAllMotives();
                    Motive g = s.Motives.GetMotive(CommodityKind.AcademicPerformance);
                    if (g == null) throw new McpException("gradefreezekeep_force: no grade after the needs were made new");
                    sFgwBug = (bool)FgwGet(g, typeof(Motive), "mInstanceHasDecay");
                    sFgwWhat = "the grade falls again " + sFgwBug;
                    break;
                }
                case "bookgnome":
                {
                    if (!sFgwSims[0].Inventory.ContainsType(typeof(IGraduationGnome), 1)) throw new McpException("bookgnome_force: the gnome is gone from the pocket");
                    AcademicStudyTone t = (AcademicStudyTone)((List<Tone>)FgwGet(FgwSession(), typeof(InteractionInstance), "mAvailableTones"))[0];
                    // EA's method, as computer and phone ask it: 3, or 0.25 with gradgnomestudy (docs/12352)
                    float plain = (float)FgwGet(null, typeof(AcademicTextBook.StudyFromBook), "kAcademicPerformanceGainMultiplierForNormalStudying"), more = GraduationGnome.GetGraduationGnomeStudyMultiplier(sFgwSims[0]), now = t.GetToneMotiveMultiplier();
                    if (more <= 0f || Math.Abs(now - plain) > 0.01f && Math.Abs(now - plain - more) > 0.01f) throw new McpException("bookgnome_force: setup: normal study counts " + now + ", without a gnome " + plain + ", the gnome is worth " + more);
                    r["normal"] = now;
                    r["gnome"] = more;
                    sFgwBug = Math.Abs(now - plain) <= 0.01f;
                    sFgwWhat = "normal study counts " + now + ", the gnome is worth " + more + ", the gnome does not help with the book " + sFgwBug;
                    break;
                }
                case "gradestudy":
                {
                    Sim s = sFgwSims[0];
                    if (s.InteractionQueue.Count > 0) s.InteractionQueue.OnReset();
                    foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social }) s.Motives.SetValue(k, 90f);
                    s.Motives.SetValue(CommodityKind.AcademicPerformance, -90f);
                    foreach (BuffNames b in new BuffNames[] { BuffNames.Tired, BuffNames.Exhausted, BuffNames.StudyFatigue }) s.BuffManager.RemoveElement(b);
                    string not = FgwNotNow(s);
                    if (not != null) throw new McpException("gradestudy_force: not a moment to study: " + not);
                    s.InteractionQueue.Add(new Sim.ClothesSpin.Definition(Sim.ClothesChangeReason.Force, OutfitCategories.Everyday).CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
                    if (s.InteractionQueue.GetHeadInteraction() == null || s.InteractionQueue.Count != 1) throw new McpException("gradestudy_force: the action that ends is not alone in the queue: " + s.InteractionQueue.Count);
                    // EA's tuning allows "study with" in the university town only, where every student is; here the test's town counts for the call
                    InteractionInstance ask = StudyWith.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    InteractionTuning tuning = ask.InteractionObjectPair.Tuning;
                    if (tuning == null) throw new McpException("gradestudy_force: setup: no tuning for StudyWith");
                    WorldRestrictionType was = tuning.Availability.WorldRestrictionType;
                    try
                    {
                        tuning.Availability.WorldRestrictionType = WorldRestrictionType.None;
                        InteractionInstanceParameters p = ask.GetInteractionParameters();
                        GreyedOutTooltipCallback why = null;
                        InteractionTestResult can = ask.InteractionDefinition.Test(ref p, ref why);
                        if (can != InteractionTestResult.Pass) throw new McpException("gradestudy_force: setup: EA refuses \"study with\" for this student: " + can);
                        s.InteractionQueue.DeQueue(true);  // an action of his is over
                    }
                    finally { tuning.Availability.WorldRestrictionType = was; }
                    sFgwBug = !s.InteractionQueue.HasInteractionOfType(StudyWith.Singleton);
                    sFgwWhat = "he does not think of his studies " + sFgwBug;
                    s.InteractionQueue.CancelAllInteractions();
                    break;
                }
            }
        }

        static string FgwRead(int part, out bool bug)
        {
            bug = sFgwBug;
            return sFgwWhat;
        }

        static void FgwUndo()
        {
            FgwTest(null);
            Sim s = sFgwSims[0];
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                if (sFgwTraits != null)
                {
                    foreach (Trait t in new List<Trait>(s.TraitManager.List)) if (!sFgwTraits.Contains(t)) s.TraitManager.RemoveElement(t.Guid);
                    foreach (Trait t in sFgwTraits) if (!s.TraitManager.HasElement(t.Guid)) s.TraitManager.AddElement(t.Guid);
                }
                if (sFgwHasJob)
                {
                    FgwSet(s.CareerManager, typeof(CareerManager), "mJob", sFgwJob);
                    s.Motives.RemoveMotive(CommodityKind.AcademicPerformance);
                }
            }
            if (sFgwSims[1] != null && !sFgwSims[1].HasBeenDestroyed) sFgwSims[1].InteractionQueue.CancelAllInteractions();
            if (sFgwTable != null && !sFgwTable.HasBeenDestroyed) sFgwTable.SetPosition(sFgwTableWas);
            foreach (GameObject g in sFgwMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFgwMade.Clear();
            sFgwSims[0] = sFgwSims[1] = null; sFgwBook = null; sFgwTraits = null; sFgwJob = null; sFgwHasJob = false; sFgwTable = null; sFgwWhat = null; sFgwBug = false;
            sFgwSet = false; sFgwBase = null;
        }
    }
}
