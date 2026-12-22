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
            Dispatcher.Register("djsocialgain_force", delegate (Args a) { return FgnRun(a, 0); });
            Dispatcher.Register("airguitargain_force", delegate (Args a) { return FgnRun(a, 1); });
            Dispatcher.Register("tabletworkgain_force", delegate (Args a) { return FgnRun(a, 2); });
            Dispatcher.Register("socialgainstop_force", delegate (Args a) { return FgnRun(a, 3); });
        }

        static readonly string[] kFgnSwitch = { "djsocialgain", "airguitargain", "tabletworkgain", "socialgainstop" };
        static readonly int[] kFgnWould = { 89000, 89003, 89006, 89009 };
        const BindingFlags kFgnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgnBase;
        static bool sFgnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgnPick(params Sim[] not)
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
        static T FgnObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFgnMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFgnMade = new List<GameObject>();
        delegate void FgnVoidFn();
        static object FgnGet(object o, Type t, string f) { return t.GetField(f, kFgnAll).GetValue(o); }
        static void FgnSet(object o, Type t, string f, object v) { t.GetField(f, kFgnAll).SetValue(o, v); }
        static Delegate FgnFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgnAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FgnMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgnAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FgnCb(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);
        // One of EA's callbacks, called the way the game does (a delegate made at the call, so the hook is met).
        static void FgnCall(string name, Sim a, Sim b, string social, InteractionInstance i)
        {
            MethodInfo m = typeof(SocialCallback).GetMethod(name, kFgnAll);
            if (m == null) throw new McpException("SocialCallback." + name + " not found");
            ((FgnCb)Delegate.CreateDelegate(typeof(FgnCb), m))(a, b, social, null, i);  // bind-ok: static
        }

        static SocialInteractionA FgnSocial(string key, Sim a, Sim b)
        {
            SocialInteractionA s = new SocialInteractionA.Definition(key, new string[0], null, false).CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (s == null) throw new McpException("no such social: " + key);
            return s;
        }
        static readonly Sim[] sFgnSims = new Sim[2];
        static SkillNames sFgnSkill;
        static readonly bool[] sFgnHad = new bool[2];
        static Tablet sFgnTablet;
        static Homework sFgnWork;
        static bool sFgnBug;
        static string sFgnWhat;

        // The skill of the test: noted when a Sim had it before, else it is taken away again.
        static void FgnTake(Sim s, SkillNames skill)
        {
            sFgnSkill = skill;
            for (int n = 0; n < 2; n++) sFgnHad[n] = sFgnSims[n] != null && sFgnSims[n].SkillManager.GetElement(skill) != null;
            if (sFgnHad[0] && s.SkillManager.GetElement(skill).SkillGainRate > 0f) throw new McpException("this Sim has a gain running already");
        }

        static void FgnEnd(string what)
        {
            float rate = sFgnSims[0].SkillManager.GetElement(sFgnSkill).SkillGainRate;
            sFgnBug = rate > 0f;
            sFgnWhat = what + ", the skill still rises by itself " + sFgnBug;
        }

        static object FgnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgnUndo(); sFgnSet = true; FgnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgnSet; FgnUndo(); return r; }
            if (!sFgnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 89011) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgnBase = (int[])c.Clone(); FgnTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFgnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgnWould[part];
            int would = c[ws] - sFgnBase[ws], fixd = c[ws + 1] - sFgnBase[ws + 1], err = c[ws + 2] - sFgnBase[ws + 2];
            bool bug;
            string detail = FgnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgnSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgnSwitch[part];
            switch (sw)
            {
                case "djsocialgain":
                {
                    sFgnSims[0] = FgnPick(); sFgnSims[1] = FgnPick(sFgnSims);
                    FgnTake(sFgnSims[0], SkillNames.DJTurntable);
                    break;
                }
                case "airguitargain":
                {
                    sFgnSims[0] = FgnPick();
                    FgnTake(sFgnSims[0], SkillNames.AirGuitar);
                    break;
                }
                case "tabletworkgain":
                {
                    sFgnSims[0] = FgnPick();
                    FgnTake(sFgnSims[0], SkillNames.Homework);
                    GameObject b = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Store.Objects.Tablet", null) as GameObject;  // any model will do
                    if (b != null) sFgnMade.Add(b);
                    sFgnTablet = b as Tablet;
                    if (sFgnTablet == null) throw new McpException("no tablet");
                    sFgnWork = GlobalFunctions.CreateObjectOutOfWorld("Homework") as Homework;
                    if (sFgnWork == null) throw new McpException("no homework");
                    sFgnMade.Add(sFgnWork);
                    break;
                }
                case "socialgainstop":
                {
                    sFgnSims[0] = FgnPick(); sFgnSims[1] = FgnPick(sFgnSims);
                    FgnTake(sFgnSims[0], SkillNames.Future);
                    break;
                }
            }
        }

        static void FgnTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgnSwitch[part];
            switch (sw)
            {
                case "djsocialgain":
                {
                    Sim a = sFgnSims[0];
                    FgnCall("OnTalkAboutDJSkillAccept", a, sFgnSims[1], "Talk About DJ Skill", null);
                    FgnEnd("one talk about DJ skills is over");
                    break;
                }
                case "airguitargain":
                {
                    Sim a = sFgnSims[0];
                    Type t = typeof(Sim).GetNestedType("PlayAirGuitar", kFgnAll);
                    InteractionInstance song = FgnMake(t, a, a);
                    a.SkillManager.StartGainAndAddSkillIfNeeded(SkillNames.AirGuitar, 5f);  // as the song does
                    FgnSet(song, t, "mAirGuitar", a.SkillManager.GetElement(SkillNames.AirGuitar));
                    ((FgnVoidFn)FgnFn(typeof(FgnVoidFn), song, t, "StopPlaying"))();
                    FgnEnd("a song on the air guitar is over");
                    break;
                }
                case "tabletworkgain":
                {
                    Sim a = sFgnSims[0];
                    InteractionInstance work = FgnMake(typeof(Tablet.DoHomeworkOnTablet), sFgnTablet, a);
                    FgnSet(work, typeof(Tablet.DoHomeworkOnTablet), "mHomework", sFgnWork);
                    a.SkillManager.StartGainAndAddSkillIfNeeded(SkillNames.Homework, 5f);  // as the homework does
                    work.Cleanup();
                    FgnEnd("homework on a tablet is over");
                    break;
                }
                case "socialgainstop":
                {
                    Sim a = sFgnSims[0], b = sFgnSims[1];
                    SocialInteractionA s = FgnSocial("Chat", a, b);
                    FgnCall("OnGetToKnowSpriteFriendlyStart", a, b, "Holo Disc Sprite Get To Know", s);
                    s.Cleanup();  // broken off: EA's callback for the end does not run
                    FgnEnd("a talk about a sprite was broken off");
                    break;
                }
            }
        }

        static string FgnRead(int part, out bool bug)
        {
            bug = sFgnBug;
            return sFgnWhat;
        }

        static void FgnUndo()
        {
            for (int n = 0; n < 2; n++)
            {
                Sim s = sFgnSims[n];
                if (s == null || s.HasBeenDestroyed || s.SkillManager.GetElement(sFgnSkill) == null) continue;
                s.SkillManager.StopSkillGain(sFgnSkill);
                if (!sFgnHad[n]) s.SkillManager.RemoveElement(sFgnSkill);
            }
            foreach (GameObject g in sFgnMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFgnMade.Clear();
            sFgnTablet = null; sFgnWork = null;
            sFgnSims[0] = null; sFgnSims[1] = null;
            sFgnWhat = null; sFgnBug = false;
            sFgnSet = false; sFgnBase = null;
        }
    }
}
