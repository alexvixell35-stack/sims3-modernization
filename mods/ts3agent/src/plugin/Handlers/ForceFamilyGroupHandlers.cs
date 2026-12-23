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
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12172 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are made for the test and removed again.
    public static partial class Handlers
    {
        static void RegisterForceFamilyGroup()
        {
            Dispatcher.Register("groupkidsalong_force", delegate (Args a) { return FfgRun(a, 0); });
            Dispatcher.Register("lonerfamily_force", delegate (Args a) { return FfgRun(a, 1); });
            Dispatcher.Register("rockwithone_force", delegate (Args a) { return FfgRun(a, 2); });
            Dispatcher.Register("homeworkall_force", delegate (Args a) { return FfgRun(a, 3); });
        }

        static readonly string[] kFfgSwitch = { "groupkidsalong", "lonerfamily", "rockwithone", "homeworkall" };
        static readonly int[] kFfgWould = { 113100, 113103, 113106, 113109 };
        const BindingFlags kFfgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfgBase;
        static bool sFfgSet;
        delegate void FfgVoid();
        static readonly List<SimDescription> sFfgMade = new List<SimDescription>();
        static readonly List<Household> sFfgHomes = new List<Household>();
        static Sim sFfgA, sFfgB, sFfgC;
        static int sFfgRows;
        static bool sFfgBug;
        static bool sFfgSecond, sFfgThird;  // homeworkall: seen with the order since trigger
        static string sFfgWhat;

        static Delegate FfgFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFfgAll)); }  // bind-ok: EA's concrete method
        static object FfgGet(object o, Type t, string f) { return t.GetField(f, kFfgAll).GetValue(o); }
        static void FfgSet(object o, Type t, string f, object v) { t.GetField(f, kFfgAll).SetValue(o, v); }
        static InteractionDefinition FfgDef(Type outer, string name) { return (InteractionDefinition)Activator.CreateInstance(outer.GetNestedType(name, kFfgAll)); }

        // The active Sim: an adult outside any group, whose household leads none.
        static Sim FfgMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || !me.IsHuman || !me.SimDescription.TeenOrAbove || me.LotCurrent == null || me.LotCurrent.IsWorldLot) throw new McpException("the active Sim must be a teen or older, on a lot");
            if (me.IsInGroupingSituation() || GroupingSituation.DoesGroupingSituationExistForFamily(me)) throw new McpException("the household is in a group already");
            return me;
        }

        static Household FfgHome() { Household h = Household.Create(); sFfgHomes.Add(h); return h; }

        // A test Sim beside the active one; undo removes him.
        static Sim FfgMake(CASAgeGenderFlags age, Household h, Sim near, int n)
        {
            SimDescription d = Sims3.Gameplay.CAS.Genetics.MakeSim(age, n % 2 == 0 ? CASAgeGenderFlags.Female : CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim was made");
            d.FirstName = "Test" + n; d.LastName = "Group";
            sFfgMade.Add(d);
            h.Add(d);
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(near.Position);
            f.RequiredRoomID = near.RoomId;
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(near, f, out pos, out fwd)) pos = near.Position;
            Sim s = d.Instantiate(pos);
            if (s == null) throw new McpException("the test Sim did not come into the world");
            return s;
        }

        // An order may be over again before the answer is read, so it is remembered.
        static void FfgLook()
        {
            if (FfgTold(sFfgB)) sFfgSecond = true;
            if (FfgTold(sFfgC)) sFfgThird = true;
        }

        static string FfgWhere(Homework hw)
        {
            if (hw == null) return "there is none";
            return "destroyed " + hw.HasBeenDestroyed + ", in a pocket " + hw.InInventory + ", in use by " + hw.UseCount;
        }

        static bool FfgTold(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.Target == s.School.OwnersHomework && !i.Autonomous) return true;
            return false;
        }

        static object FfgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfgUndo(); sFfgSet = true; FfgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFfgSet; FfgUndo(); return r; }
            if (!sFfgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113111) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfgBase = (int[])c.Clone(); FfgTrigger(part, r); return r; }
            if (op == "told" && sw == "homeworkall")
            {
                if (sFfgBase == null) throw new McpException(sw + "_force: run op trigger before told");
                FfgLook();
                r["second"] = sFfgSecond; r["third"] = sFfgThird;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|told|read|undo");
            if (sFfgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfgWould[part];
            int would = c[ws] - sFfgBase[ws], fixd = c[ws + 1] - sFfgBase[ws + 1], err = c[ws + 2] - sFfgBase[ws + 2];
            bool bug;
            string detail = FfgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFfgSwitch[part];
            switch (sw)
            {
                case "groupkidsalong":
                {
                    Sim me = FfgMe();
                    sFfgA = FfgMake(CASAgeGenderFlags.YoungAdult, me.Household, me, 1);
                    sFfgB = FfgMake(CASAgeGenderFlags.Child, me.Household, me, 2);
                    break;
                }
                case "lonerfamily":
                {
                    Sim me = FfgMe();
                    sFfgA = FfgMake(CASAgeGenderFlags.YoungAdult, me.Household, me, 1);
                    sFfgA.TraitManager.RemoveAllElements();
                    if (!sFfgA.TraitManager.AddElement(TraitNames.Loner)) throw new McpException("the test adult did not take the Loner trait");
                    Household h = FfgHome();
                    for (int i = 2; i < 5; i++) FfgMake(CASAgeGenderFlags.YoungAdult, h, me, i);
                    break;
                }
                case "rockwithone":
                {
                    Sim me = FfgMe();
                    Household h = FfgHome();
                    sFfgA = FfgMake(CASAgeGenderFlags.Toddler, h, me, 1);
                    sFfgB = FfgMake(CASAgeGenderFlags.Toddler, FfgHome(), me, 2);
                    Relationship.Get(me, sFfgA, true).LTR.SetLiking(100f);
                    break;
                }
                case "homeworkall":
                {
                    Sim me = FfgMe();
                    Household h = FfgHome();
                    sFfgA = FfgMake(CASAgeGenderFlags.Child, h, me, 1);
                    sFfgB = FfgMake(CASAgeGenderFlags.Child, h, me, 2);
                    sFfgC = FfgMake(CASAgeGenderFlags.Child, h, me, 3);
                    foreach (Sim s in new Sim[] { sFfgA, sFfgB, sFfgC })
                    {
                        // Else a pupil may take his homework out on his own accord before the order, and that is no order of the first one.
                        s.Autonomy.IncrementAutonomyDisabled();
                        if (s.School == null) s.SimDescription.AssignSchool();
                        if (s.School == null) throw new McpException("the test pupil has no school (no school in this town)");
                        s.School.AddHomeworkToStudent(false);
                        if (s.School.OwnersHomework == null) throw new McpException("no homework was made");
                        if (!s.Inventory.Contains(s.School.OwnersHomework)) s.Inventory.TryToAddTemporary(s.School.OwnersHomework);
                        if (!s.Inventory.Contains(s.School.OwnersHomework)) throw new McpException("the homework does not go into the pupil's pocket: " + FfgWhere(s.School.OwnersHomework));
                        s.School.OwnersHomework.PercentComplete = 0f;
                    }
                    break;
                }
            }
        }

        static void FfgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFfgSwitch[part];
            switch (sw)
            {
                case "groupkidsalong":
                {
                    Sim me = FfgMe();
                    if (sFfgA.LotCurrent != me.LotCurrent) throw new McpException("the test adult is not on the lot of the active Sim");
                    if (!GroupingSituation.CanStartGroupingSituation(me, sFfgA)) throw new McpException("EA refuses a group of the active Sim and the test adult");
                    GroupingSituation.StartGroupingSitatuationWithFollowers(me, new List<Sim>(new Sim[] { sFfgA, sFfgB }));
                    bool grouped = me.IsInGroupingSituation();
                    bool child = grouped && me.GetSituationOfType<GroupingSituation>().IsSimInGroup(sFfgB);
                    int next = Terrain.GoHereWith.GetFollowersFromSelectedObjects(me, new List<object>(new object[] { sFfgA, sFfgB })).Count;
                    sFfgBug = grouped && !child && next == 1;
                    sFfgWhat = "an outing with an adult and a child has arrived: group " + grouped + ", child in it " + child + "; the next order for both takes " + next;
                    break;
                }
                case "lonerfamily":
                {
                    Sim me = FfgMe();
                    foreach (SimDescription d in sFfgMade)
                    {
                        if (d.CreatedSim != sFfgA && d.CreatedSim.TraitManager.HasElement(TraitNames.Loner)) d.CreatedSim.TraitManager.RemoveElement(TraitNames.Loner);
                        d.CreatedSim.Motives.MaxEverything();
                        GroupingSituation.StartGroupingSituation(me, d.CreatedSim, false);
                    }
                    GroupingSituation g = me.GetSituationOfType<GroupingSituation>();
                    if (g == null || g.Count != 5 || !g.IsSimInGroup(sFfgA)) throw new McpException("the group of five did not come about: " + (g == null ? 0 : g.Count));
                    ((FfgVoid)FfgFn(typeof(FfgVoid), g, typeof(GroupingSituation), "ValidateGroupCallback"))();
                    bool stays = sFfgA.GetSituationOfType<GroupingSituation>() == g;
                    sFfgBug = !stays;
                    sFfgWhat = "a Loner of the household in a group of 5 (limit " + GroupingSituation.kNumSimBeforeLonerQuits + "), one check of the group later: still with his family " + stays;
                    break;
                }
                case "rockwithone":
                {
                    Sim me = FfgMe();
                    InteractionDefinition def = FfgDef(typeof(RockingChair).GetNestedType("RockWith", kFfgAll), "Definition");
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, me), me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    int free = 0, all = 0;
                    foreach (Sim s in RockingChair.GetToddlersAndBabiesOnLot(me.LotCurrent)) { all++; if (PickUpChild.Definition.CanPickUpBabyOrToddlerObjectInteraction(s, ref p)) free++; }
                    if (free != 1 || all < 2) throw new McpException("the test needs one free little one of two or more: " + free + " of " + all);
                    List<ObjectPicker.TabInfo> tabs; List<ObjectPicker.HeaderInfo> heads; int rows;
                    def.PopulatePieMenuPicker(ref p, out tabs, out heads, out rows);
                    Sim child = FfgGet(def, def.GetType(), "mChild") as Sim;
                    sFfgBug = tabs == null && child == null;
                    sFfgWhat = all + " little ones on the lot, 1 of them free: list to choose from " + (tabs != null) + ", the order knows whom to rock " + (child != null);
                    break;
                }
                case "homeworkall":
                {
                    Homework hw = sFfgA.School.OwnersHomework;
                    if (!sFfgA.Inventory.Contains(hw)) throw new McpException("the first pupil does not carry the homework any more: " + FfgWhere(hw));
                    sFfgSecond = false; sFfgThird = false;
                    foreach (Sim s in new Sim[] { sFfgA, sFfgB, sFfgC }) s.InteractionQueue.CancelAllInteractions();
                    InteractionDefinition def = FfgDef(typeof(Homework.GetHomeworkForDoWith), "DefinitionDoHomeworkWith");
                    FieldInfo work = typeof(Homework).GetNestedType("DoHomeworkWith", kFfgAll).GetField("Singleton", kFfgAll);
                    FfgSet(def, def.GetType(), "IntDef", work.GetValue(null));
                    InteractionPriority high = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, hw), sFfgA, high, false, true);
                    List<ObjectPicker.TabInfo> tabs; List<ObjectPicker.HeaderInfo> heads;
                    def.PopulatePieMenuPicker(ref p, out tabs, out heads, out sFfgRows);
                    if (tabs == null || tabs[0].RowInfo.Count < 2) throw new McpException("fewer than two pupils in the list");
                    List<object> ticked = new List<object>(new object[] { sFfgB, sFfgC });
                    if (sFfgRows > 0 && sFfgRows < 2) ticked.RemoveAt(1);  // the menu lets the player tick this many
                    InteractionInstance i = def.CreateInstance(hw, sFfgA, high, false, true);
                    i.SelectedObjects = ticked;
                    if (!sFfgA.InteractionQueue.AddNext(i)) throw new McpException("the first pupil did not take the order");
                    break;
                }
            }
        }

        static string FfgRead(int part, out bool bug)
        {
            if (kFfgSwitch[part] == "homeworkall")
            {
                FfgLook();
                bool second = sFfgSecond, third = sFfgThird;
                if (!second) throw new McpException("EA's own order for the second pupil did not come: read too early, or the first one found no place to work");
                sFfgBug = !third;
                sFfgWhat = "three pupils at home, the first asks the others: may tick " + sFfgRows + ", second one told " + second + ", third one told " + third;
            }
            bug = sFfgBug;
            return sFfgWhat;
        }

        static void FfgUndo()
        {
            Sim me = Sim.ActiveActor;
            GroupingSituation g = me == null ? null : me.GetSituationOfType<GroupingSituation>();
            if (g != null && sFfgSet) g.Exit();
            foreach (SimDescription d in sFfgMade)
            {
                Sim s = d.CreatedSim;
                if (s != null && !s.HasBeenDestroyed) s.Destroy();
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose();
            }
            sFfgMade.Clear();
            foreach (Household h in sFfgHomes) h.Destroy();
            sFfgHomes.Clear();
            sFfgA = null; sFfgB = null; sFfgC = null; sFfgRows = 0; sFfgWhat = null; sFfgBug = false; sFfgSecond = false; sFfgThird = false;
            sFfgSet = false; sFfgBase = null;
        }
    }
}
