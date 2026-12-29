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
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/10504 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims are NPCs, who have no map tags, just like the Sims of a household that is not played any more.
    public static partial class Handlers
    {
        static void RegisterForceMapTags()
        {
            Dispatcher.Register("hunttagnull_force", delegate (Args a) { return FmtRun(a, 0); });
            Dispatcher.Register("maptagtypegone_force", delegate (Args a) { return FmtRun(a, 1); });
            Dispatcher.Register("drilltravelback_force", delegate (Args a) { return FmtRun(a, 2); });
            Dispatcher.Register("preytagnull_force", delegate (Args a) { return FmtRun(a, 3); });
        }

        static readonly string[] kFmtSwitch = { "hunttagnull", "maptagtypegone", "drilltravelback", "preytagnull" };
        static readonly int[] kFmtWould = { 92120, 92123, 92126, 92129 };
        const BindingFlags kFmtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmtBase;
        static bool sFmtSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FmtPick(params Sim[] not)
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
        static T FmtObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFmtMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFmtMade = new List<GameObject>();
        delegate void FmtVoidFn();
        static object FmtGet(object o, Type t, string f) { return t.GetField(f, kFmtAll).GetValue(o); }
        static void FmtSet(object o, Type t, string f, object v) { t.GetField(f, kFmtAll).SetValue(o, v); }
        static Delegate FmtFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFmtAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FmtMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFmtAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static bool sFmtBug;
        static string sFmtWhat;
        static Sim sFmtSim;
        static DrillHole sFmtHole;

        static object FmtRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmtUndo(); sFmtSet = true; FmtSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmtSet; FmtUndo(); return r; }
            if (!sFmtSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 92131) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmtBase = (int[])c.Clone(); FmtTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmtBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmtWould[part];
            int would = c[ws] - sFmtBase[ws], fixd = c[ws + 1] - sFmtBase[ws + 1], err = c[ws + 2] - sFmtBase[ws + 2];
            bool bug;
            string detail = FmtRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmtSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmtSwitch[part];
            switch (sw)
            {
                case "hunttagnull":
                {
                    sFmtSim = FmtPick();
                    if (sFmtSim.MapTagManager != null) throw new McpException("an NPC with map tags");
                    break;
                }
                case "drilltravelback":
                {
                    sFmtSim = FmtPick();
                    sFmtHole = GlobalFunctions.CreateObjectOutOfWorld("minerHole", ProductVersion.EP2) as DrillHole;
                    if (sFmtHole != null) sFmtMade.Add(sFmtHole); else sFmtHole = FmtObj<DrillHole>("DrillHole");
                    break;
                }
                case "preytagnull":
                {
                    sFmtSim = FmtPick();
                    break;
                }
            }
        }

        static void FmtTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmtSwitch[part];
            switch (sw)
            {
                case "hunttagnull":
                {
                    object skill = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(CatHuntingSkill));  // as saved with the alarm
                    FmtSet(skill, typeof(Skill), "mSkillOwner", sFmtSim.SimDescription);
                    try { ((FmtVoidFn)FmtFn(typeof(FmtVoidFn), skill, typeof(CatHuntingSkill), "RemoveMapTagsAlarmCallback"))(); }
                    catch (NullReferenceException) { sFmtBug = true; }
                    sFmtWhat = "the alarm that takes the hunting tags away ends in a script error for a pet that is not played " + sFmtBug;
                    break;
                }
                case "maptagtypegone":
                {
                    Sim me = Sim.ActiveActor;
                    if (me == null || me.MapTagManager == null) throw new McpException("no played Sim");
                    sFmtSim = FmtPick();
                    MapTag tag = new VampirePreyMapTag(sFmtSim, me, MapTagType.SimFest);
                    MapTag old = me.MapTagManager.GetTag(sFmtSim);  // the Sim has a tag of another type already: EA would keep that one
                    if (old != null) me.MapTagManager.RemoveTag(old);
                    if (me.MapTagManager.AddTag(tag) != tag) throw new McpException("maptagtypegone_force: the tag was not taken");
                    int gone = 0;
                    MapTagChangedDelegate count = delegate (IMapTag t) { if (t == tag) gone++; };
                    MapTagsModel.Singleton.MapTagRemoved += count;
                    try { me.MapTagManager.RemoveMapTagsOfType(MapTagType.SimFest); }  // the fest is over
                    finally { MapTagsModel.Singleton.MapTagRemoved -= count; }
                    sFmtBug = gone == 0;
                    sFmtWhat = "the tag of an event that is over stays on the map " + sFmtBug;
                    if (sFmtBug) MapTagsModel.Singleton.FireMapTagRemoved(tag);
                    break;
                }
                case "drilltravelback":
                {
                    Type t = typeof(DrillHole).GetNestedType("Travel", kFmtAll);
                    InteractionInstance i = FmtMake(t, sFmtHole, sFmtSim);
                    FmtSet(i, t, "mTargetHole", sFmtHole);
                    sFmtHole.AddToUseList(sFmtSim);
                    sFmtSim.SetHiddenFlags(HiddenFlags.Model);  // on the way, underground
                    try { i.Cleanup(); }
                    catch (NullReferenceException) { }
                    sFmtBug = sFmtHole.IsActorUsingMe(sFmtSim) || sFmtSim.GetHiddenFlags() != HiddenFlags.Nothing;
                    sFmtWhat = "the traveller stays invisible and the hole in use " + sFmtBug;
                    break;
                }
                case "preytagnull":
                {
                    OccultVampire v = new OccultVampire();
                    FmtSet(v, typeof(OccultVampire), "mOwningSim", sFmtSim);
                    FmtSet(v, typeof(OccultVampire), "mPreyMapTag", new VampirePreyMapTag(FmtPick(sFmtSim), sFmtSim, MapTagType.VampirePrey));
                    FmtSet(v, typeof(OccultVampire), "mHuntedSimDescription", sFmtSim.SimDescription);
                    try { ((FmtVoidFn)FmtFn(typeof(FmtVoidFn), v, typeof(OccultVampire), "ClearHuntedSim"))(); }  // as at sunrise
                    catch (NullReferenceException) { }
                    sFmtBug = v.HuntedSimDescription != null;
                    sFmtWhat = "a vampire who is not played any more never gives up the hunt " + sFmtBug;
                    break;
                }
            }
        }

        static string FmtRead(int part, out bool bug)
        {
            bug = sFmtBug;
            return sFmtWhat;
        }

        static void FmtUndo()
        {
            if (sFmtHole != null && sFmtSim != null) { sFmtHole.RemoveFromUseList(sFmtSim); sFmtSim.SetHiddenFlags(HiddenFlags.Nothing); }
            foreach (GameObject g in sFmtMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFmtMade.Clear();
            sFmtSim = null; sFmtHole = null; sFmtWhat = null; sFmtBug = false;
            sFmtSet = false; sFmtBase = null;
        }
    }
}
