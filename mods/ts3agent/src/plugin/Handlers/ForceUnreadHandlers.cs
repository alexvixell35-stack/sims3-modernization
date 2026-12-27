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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/7600 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   martialfightskill_force: 40 fights of a level 10 martial artist against a beginner, winner drawn by EA; BROKEN = he loses some of them.
    //   firegasleak_force:       EA's spread chance on a lot where no stove leaks gas; BROKEN = above the tuned chance.
    //   childtoyscore_force:     the room score of a toy box for an adult, before and after he gets the Childish trait; BROKEN = the same.
    // undo removes the objects and the trait; skills given to the NPCs for the test stay (the save is not kept).
    public static partial class Handlers
    {
        static void RegisterForceUnread()
        {
            Dispatcher.Register("martialfightskill_force", delegate (Args a) { return WutRun(a, 0); });
            Dispatcher.Register("firegasleak_force", delegate (Args a) { return WutRun(a, 1); });
            Dispatcher.Register("childtoyscore_force", delegate (Args a) { return WutRun(a, 2); });
        }

        static readonly string[] kWutSwitch = { "martialfightskill", "firegasleak", "childtoyscore" };
        static readonly int[] kWutWould = { 65000, 65003, 65006 };
        const BindingFlags kWutAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWutBase;
        static bool sWutSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WutPick(params Sim[] not)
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
        static T WutObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWutMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWutMade = new List<GameObject>();
        delegate void WutVoidFn();
        static object WutGet(object o, Type t, string f) { return t.GetField(f, kWutAll).GetValue(o); }
        static void WutSet(object o, Type t, string f, object v) { t.GetField(f, kWutAll).SetValue(o, v); }
        static Delegate WutFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWutAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WutMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWutAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate float WutSpreadFn(bool obj, Lot lot);
        static Sim sWutSim, sWutB;
        static bool sWutBug, sWutChildish;
        static readonly List<TraitNames> sWutTaken = new List<TraitNames>();
        static string sWutWhat;

        static void WutSkill(Sim s, int level)
        {
            Skill m = s.SkillManager.AddElement(SkillNames.MartialArts);
            for (int i = 0; i < 10 && m.SkillLevel < level; i++) m.ForceSkillLevelUp(level);
        }

        static bool WutPlain(Sim s)
        {
            Athletic a = s.SkillManager.GetSkill<Athletic>(SkillNames.Athletic);
            return !s.HasTrait(TraitNames.Loser) && !s.HasTrait(TraitNames.Brave) && !s.HasTrait(TraitNames.Evil) && !s.HasTrait(TraitNames.MeanSpirited) && (a == null || !a.IsBodyBuilder());
        }

        // two plain NPCs, the first at least as athletic as the second
        static void WutPair()
        {
            List<Sim> no = new List<Sim>();
            for (int i = 0; i < 60; i++)
            {
                Sim s = WutPick(no.ToArray());
                no.Add(s);
                if (!WutPlain(s)) continue;
                if (sWutSim == null) { sWutSim = s; continue; }
                sWutB = s;
                if (s.SkillManager.GetSkillLevel(SkillNames.Athletic) > sWutSim.SkillManager.GetSkillLevel(SkillNames.Athletic)) { sWutB = sWutSim; sWutSim = s; }
                return;
            }
            throw new McpException("no two plain NPCs");
        }

        static object WutRun(Args a, int part)
        {
            RequireLive();
            string sw = kWutSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WutUndo(); sWutSet = true; WutSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWutSet; WutUndo(); return r; }
            if (!sWutSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 65008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWutBase = (int[])c.Clone(); WutTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWutBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWutWould[part];
            int would = c[ws] - sWutBase[ws], fixd = c[ws + 1] - sWutBase[ws + 1], err = c[ws + 2] - sWutBase[ws + 2];
            bool bug;
            string detail = WutRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WutSetup(int part, Dictionary<string, object> r)
        {
            if (part == 0) WutPair();
            else if (part == 2)
            {
                List<Sim> no = new List<Sim>();
                for (sWutSim = WutPick(); sWutSim.HasTrait(TraitNames.Childish); sWutSim = WutPick(no.ToArray())) no.Add(sWutSim);
            }
            else sWutSim = WutPick();
            r["sim"] = sWutSim.FullName;
        }

        static void WutTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sWutSim;
            if (part == 0)
            {
                WutSkill(s, 10);
                WutSkill(sWutB, 1);
                if (sWutB.SkillManager.GetSkillLevel(SkillNames.MartialArts) > 3) throw new McpException("martialfightskill_force: the second NPC is no beginner");
                int lost = 0;
                for (int n = 0; n < 40; n++)
                {
                    SocialInteractionA i = (SocialInteractionA)new SocialInteractionA.Definition("Fight!", null, null, false).CreateInstance(sWutB, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    SocialCallback.DecideWinnerOfFightGeneral(s, sWutB, "Fight!", null, i, false);
                    if (i.SocialBroadcaster != null) { i.SocialBroadcaster.Dispose(); i.SocialBroadcaster = null; }
                    if (!i.ActorWinsFight) lost++;
                }
                sWutBug = lost > 0;
                sWutWhat = "40 fights of a level 10 martial artist against a beginner: lost " + lost;
            }
            else if (part == 1)
            {
                Lot lot = s.LotCurrent;
                foreach (IStove st in lot.GetObjects<IStove>()) if (st.HasGasLeak) throw new McpException("firegasleak_force: a stove on this lot leaks");
                WutSpreadFn f = (WutSpreadFn)Delegate.CreateDelegate(typeof(WutSpreadFn), typeof(EmergencyFireObject).GetMethod("SpreadChance", kWutAll));  // bind-ok: EA's static method
                float got = f(true, lot), tuned = (float)typeof(EmergencyFireObject).GetField("kObjectSpreadChance", kWutAll).GetValue(null);
                sWutBug = got > tuned + 0.01f;
                sWutWhat = "spread chance without a gas leak " + got.ToString("0.0") + ", tuned " + tuned.ToString("0.0");
            }
            else
            {
                ToyBox t = WutObj<ToyBox>("toyboxGen", "ToyboxChest", "ToyboxContemporary");
                float adult = t.GetEnvironmentScore(s);
                sWutChildish = s.TraitManager.AddElement(TraitNames.Childish);
                foreach (Trait x in new List<Trait>(s.TraitManager.List))  // full, or a trait that excludes it: visible ones leave until it fits
                {
                    if (sWutChildish) break;
                    if (!x.IsVisible || x.IsReward) continue;
                    s.TraitManager.RemoveElement(x.Guid);
                    sWutTaken.Add(x.Guid);
                    sWutChildish = s.TraitManager.AddElement(TraitNames.Childish);
                }
                if (!s.TraitManager.HasElement(TraitNames.Childish)) throw new McpException("childtoyscore_force: the NPC did not get the Childish trait");
                float childish = t.GetEnvironmentScore(s);
                sWutBug = adult == childish;
                sWutWhat = "room score of a toy box for an adult " + adult.ToString("0.0") + ", for the same Sim with Childish " + childish.ToString("0.0");
            }
        }

        static string WutRead(int part, out bool bug)
        {
            bug = sWutBug;
            return sWutWhat;
        }

        static void WutUndo()
        {
            if (sWutChildish && sWutSim != null && !sWutSim.HasBeenDestroyed) sWutSim.TraitManager.RemoveElement(TraitNames.Childish);
            if (sWutSim != null && !sWutSim.HasBeenDestroyed) foreach (TraitNames t in sWutTaken) sWutSim.TraitManager.AddElement(t);
            sWutTaken.Clear();
            foreach (GameObject g in sWutMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWutMade.Clear();
            sWutSim = null; sWutB = null; sWutBug = false; sWutChildish = false; sWutWhat = null;
            sWutSet = false; sWutBase = null;
        }
    }
}
