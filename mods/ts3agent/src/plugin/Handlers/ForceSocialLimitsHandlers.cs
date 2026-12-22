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

namespace Ts3Agent
{
    // Forced repros for docs/10203 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // parentfight only asks a test; cancelnopay ends the loop of a social that never runs.
    public static partial class Handlers
    {
        static void RegisterForceSocialLimits()
        {
            Dispatcher.Register("parentfight_force", delegate (Args a) { return FclRun(a, 0); });
            Dispatcher.Register("cancelnopay_force", delegate (Args a) { return FclRun(a, 1); });
        }

        static readonly string[] kFclSwitch = { "parentfight", "cancelnopay" };
        static readonly int[] kFclWould = { 89090, 89093 };
        const BindingFlags kFclAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFclBase;
        static bool sFclSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FclPick(params Sim[] not)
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
        static T FclObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFclMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFclMade = new List<GameObject>();
        delegate void FclVoidFn();
        static object FclGet(object o, Type t, string f) { return t.GetField(f, kFclAll).GetValue(o); }
        static void FclSet(object o, Type t, string f, object v) { t.GetField(f, kFclAll).SetValue(o, v); }
        static Delegate FclFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFclAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FclMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFclAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FclCb(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);
        // One of EA's callbacks, called the way the game does (a delegate made at the call, so the hook is met).
        static void FclCall(string name, Sim a, Sim b, string social, InteractionInstance i)
        {
            MethodInfo m = typeof(SocialCallback).GetMethod(name, kFclAll);
            if (m == null) throw new McpException("SocialCallback." + name + " not found");
            ((FclCb)Delegate.CreateDelegate(typeof(FclCb), m))(a, b, social, null, i);  // bind-ok: static
        }

        static SocialInteractionA FclSocial(string key, Sim a, Sim b)
        {
            SocialInteractionA s = new SocialInteractionA.Definition(key, new string[0], null, false).CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (s == null) throw new McpException("no such social: " + key);
            return s;
        }
        static readonly Sim[] sFclSims = new Sim[2];
        static bool sFclBug;
        static string sFclWhat;

        static object FclRun(Args a, int part)
        {
            RequireLive();
            string sw = kFclSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FclUndo(); sFclSet = true; FclSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFclSet; FclUndo(); return r; }
            if (!sFclSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 89095) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFclBase = (int[])c.Clone(); FclTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFclBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFclWould[part];
            int would = c[ws] - sFclBase[ws], fixd = c[ws + 1] - sFclBase[ws + 1], err = c[ws + 2] - sFclBase[ws + 2];
            bool bug;
            string detail = FclRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FclSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFclSwitch[part];
            switch (sw)
            {
                case "parentfight":
                {
                    Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
                    foreach (Sim a in all)
                    {
                        if (sFclSims[0] != null || !a.InWorld || !a.IsHuman || a.Genealogy == null) continue;
                        foreach (Sim b in all)
                            if (b.InWorld && b != a && b.IsHuman && b.Genealogy != null && b.Genealogy.IsParentOrStepParent(a.Genealogy)) { sFclSims[0] = a; sFclSims[1] = b; break; }
                    }
                    if (sFclSims[0] == null) throw new McpException("no parent with a child in town");
                    break;
                }
                case "cancelnopay":
                {
                    sFclSims[0] = FclPick(); sFclSims[1] = FclPick(sFclSims);
                    break;
                }
            }
        }

        static void FclTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFclSwitch[part];
            switch (sw)
            {
                case "parentfight":
                {
                    GreyedOutTooltipCallback why = null;
                    bool can = SocialTest.TestDivaSlap(sFclSims[0], sFclSims[1], null, false, ref why);
                    sFclBug = can;
                    sFclWhat = "may a parent slap the own child " + can;
                    break;
                }
                case "cancelnopay":
                {
                    Sim a = sFclSims[0];
                    SocialInteractionA s = FclSocial("Break Up", a, sFclSims[1]);
                    SocialRuleRHS over = SocialRuleRHS.Get("Break Up", CommodityTypes.Insulting);
                    if (over == null) throw new McpException("no such social");
                    FclSet(s, typeof(SocialInteractionA), "mTargetEffect", new SocialRule((SocialRuleLHS)null, over));
                    a.AddExitReason(ExitReason.UserCanceled);  // the player cancels after a loop
                    ((FclVoidFn)FclFn(typeof(FclVoidFn), s, typeof(SocialInteractionA), "PostSocialLoop"))();
                    a.ClearExitReasons();
                    sFclBug = s.TargetEffect.RHS.ProceduralEffectAfterUpdate != null || s.TargetEffect.RHS.InteractionBitsAdded != LongTermRelationship.InteractionBits.None;
                    sFclWhat = "the player cancels a break-up, the couple is over all the same " + sFclBug;
                    break;
                }
            }
        }

        static string FclRead(int part, out bool bug)
        {
            bug = sFclBug;
            return sFclWhat;
        }

        static void FclUndo()
        {
            foreach (GameObject g in sFclMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFclMade.Clear();
            sFclSims[0] = null; sFclSims[1] = null;
            sFclWhat = null; sFclBug = false;
            sFclSet = false; sFclBase = null;
        }
    }
}
