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
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/10200 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two NPCs; a skill they did not have is taken away again.
    public static partial class Handlers
    {
        static void RegisterForceSocialGains()
        {
            Dispatcher.Register("djsocialgain_force", delegate (Args a) { return FgnwRun(a, 0); });
            Dispatcher.Register("airguitargain_force", delegate (Args a) { return FgnwRun(a, 1); });
            Dispatcher.Register("tabletworkgain_force", delegate (Args a) { return FgnwRun(a, 2); });
            Dispatcher.Register("socialgainstop_force", delegate (Args a) { return FgnwRun(a, 3); });
        }

        static readonly string[] kFgnwSwitch = { "djsocialgain", "airguitargain", "tabletworkgain", "socialgainstop" };
        static readonly int[] kFgnwWould = { 89000, 89003, 89006, 89009 };
        const BindingFlags kFgnwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgnwBase;
        static bool sFgnwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgnwPick(params Sim[] not)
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
        static T FgnwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFgnwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFgnwMade = new List<GameObject>();
        delegate void FgnwVoidFn();
        static object FgnwGet(object o, Type t, string f) { return t.GetField(f, kFgnwAll).GetValue(o); }
        static void FgnwSet(object o, Type t, string f, object v) { t.GetField(f, kFgnwAll).SetValue(o, v); }
        static Delegate FgnwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgnwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FgnwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgnwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FgnwCb(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);
        // One of EA's callbacks, called the way the game does (a delegate made at the call, so the hook is met).
        static void FgnwCall(string name, Sim a, Sim b, string social, InteractionInstance i)
        {
            MethodInfo m = typeof(SocialCallback).GetMethod(name, kFgnwAll);
            if (m == null) throw new McpException("SocialCallback." + name + " not found");
            ((FgnwCb)Delegate.CreateDelegate(typeof(FgnwCb), m))(a, b, social, null, i);  // bind-ok: static
        }

        static SocialInteractionA FgnwSocial(string key, Sim a, Sim b)
        {
            SocialInteractionA s = new SocialInteractionA.Definition(key, new string[0], null, false).CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (s == null) throw new McpException("no such social: " + key);
            return s;
        }
        static readonly Sim[] sFgnwSims = new Sim[2];
        static SkillNames sFgnwSkill;
        static readonly bool[] sFgnwHad = new bool[2];
        static Tablet sFgnwTablet;
        static Homework sFgnwWork;
        static bool sFgnwBug;
        static string sFgnwWhat;

        // The skill of the test: noted when a Sim had it before, else it is taken away again.
        static void FgnwTake(Sim s, SkillNames skill)
        {
            sFgnwSkill = skill;
            for (int n = 0; n < 2; n++) sFgnwHad[n] = sFgnwSims[n] != null && sFgnwSims[n].SkillManager.GetElement(skill) != null;
            if (sFgnwHad[0] && s.SkillManager.GetElement(skill).SkillGainRate > 0f) throw new McpException("this Sim has a gain running already");
        }

        static void FgnwEnd(string what)
        {
            float rate = sFgnwSims[0].SkillManager.GetElement(sFgnwSkill).SkillGainRate;
            sFgnwBug = rate > 0f;
            sFgnwWhat = what + ", the skill still rises by itself " + sFgnwBug;
        }

        static object FgnwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgnwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgnwUndo(); sFgnwSet = true; FgnwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgnwSet; FgnwUndo(); return r; }
            if (!sFgnwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 89011) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgnwBase = (int[])c.Clone(); FgnwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFgnwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgnwWould[part];
            int would = c[ws] - sFgnwBase[ws], fixd = c[ws + 1] - sFgnwBase[ws + 1], err = c[ws + 2] - sFgnwBase[ws + 2];
            bool bug;
            string detail = FgnwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgnwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgnwSwitch[part];
            switch (sw)
            {
                case "djsocialgain":
                {
                    sFgnwSims[0] = FgnwPick(); sFgnwSims[1] = FgnwPick(sFgnwSims);
                    FgnwTake(sFgnwSims[0], SkillNames.DJTurntable);
                    break;
                }
                case "airguitargain":
                {
                    sFgnwSims[0] = FgnwPick();
                    FgnwTake(sFgnwSims[0], SkillNames.AirGuitar);
                    break;
                }
                case "tabletworkgain":
                {
                    sFgnwSims[0] = FgnwPick();
                    FgnwTake(sFgnwSims[0], SkillNames.Homework);
                    GameObject b = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Store.Objects.Tablet", null) as GameObject;  // any model will do
                    if (b != null) sFgnwMade.Add(b);
                    sFgnwTablet = b as Tablet;
                    if (sFgnwTablet == null) throw new McpException("no tablet");
                    sFgnwWork = GlobalFunctions.CreateObjectOutOfWorld("Homework") as Homework;
                    if (sFgnwWork == null) throw new McpException("no homework");
                    sFgnwMade.Add(sFgnwWork);
                    break;
                }
                case "socialgainstop":
                {
                    sFgnwSims[0] = FgnwPick(); sFgnwSims[1] = FgnwPick(sFgnwSims);
                    FgnwTake(sFgnwSims[0], SkillNames.Future);
                    break;
                }
            }
        }

        static void FgnwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgnwSwitch[part];
            switch (sw)
            {
                case "djsocialgain":
                {
                    Sim a = sFgnwSims[0];
                    FgnwCall("OnTalkAboutDJSkillAccept", a, sFgnwSims[1], "Talk About DJ Skill", null);
                    FgnwEnd("one talk about DJ skills is over");
                    break;
                }
                case "airguitargain":
                {
                    Sim a = sFgnwSims[0];
                    Type t = typeof(Sim).GetNestedType("PlayAirGuitar", kFgnwAll);
                    InteractionInstance song = FgnwMake(t, a, a);
                    a.SkillManager.StartGainAndAddSkillIfNeeded(SkillNames.AirGuitar, 5f);  // as the song does
                    FgnwSet(song, t, "mAirGuitar", a.SkillManager.GetElement(SkillNames.AirGuitar));
                    ((FgnwVoidFn)FgnwFn(typeof(FgnwVoidFn), song, t, "StopPlaying"))();
                    FgnwEnd("a song on the air guitar is over");
                    break;
                }
                case "tabletworkgain":
                {
                    Sim a = sFgnwSims[0];
                    InteractionInstance work = FgnwMake(typeof(Tablet.DoHomeworkOnTablet), sFgnwTablet, a);
                    FgnwSet(work, typeof(Tablet.DoHomeworkOnTablet), "mHomework", sFgnwWork);
                    a.SkillManager.StartGainAndAddSkillIfNeeded(SkillNames.Homework, 5f);  // as the homework does
                    work.Cleanup();
                    FgnwEnd("homework on a tablet is over");
                    break;
                }
                case "socialgainstop":
                {
                    Sim a = sFgnwSims[0], b = sFgnwSims[1];
                    SocialInteractionA s = FgnwSocial("Chat", a, b);
                    FgnwCall("OnGetToKnowSpriteFriendlyStart", a, b, "Holo Disc Sprite Get To Know", s);
                    s.Cleanup();  // broken off: EA's callback for the end does not run
                    FgnwEnd("a talk about a sprite was broken off");
                    break;
                }
            }
        }

        static string FgnwRead(int part, out bool bug)
        {
            bug = sFgnwBug;
            return sFgnwWhat;
        }

        static void FgnwUndo()
        {
            for (int n = 0; n < 2; n++)
            {
                Sim s = sFgnwSims[n];
                if (s == null || s.HasBeenDestroyed || s.SkillManager.GetElement(sFgnwSkill) == null) continue;
                s.SkillManager.StopSkillGain(sFgnwSkill);
                if (!sFgnwHad[n]) s.SkillManager.RemoveElement(sFgnwSkill);
            }
            foreach (GameObject g in sFgnwMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFgnwMade.Clear();
            sFgnwTablet = null; sFgnwWork = null;
            sFgnwSims[0] = null; sFgnwSims[1] = null;
            sFgnwWhat = null; sFgnwBug = false;
            sFgnwSet = false; sFgnwBase = null;
        }
    }
}
