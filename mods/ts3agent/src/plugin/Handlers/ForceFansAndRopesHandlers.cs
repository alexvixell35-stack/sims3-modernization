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
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Agent
{
    // Forced repros for docs/10900 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two NPCs who are strangers: the first one counts as a Sim of the player. Undo takes everything back.
    public static partial class Handlers
    {
        static void RegisterForceFansAndRopes()
        {
            Dispatcher.Register("fanwaits_force", delegate (Args a) { return FfrRun(a, 0); });
            Dispatcher.Register("fanagain_force", delegate (Args a) { return FfrRun(a, 1); });
            Dispatcher.Register("ropesgroup_force", delegate (Args a) { return FfrRun(a, 2); });
        }

        static readonly string[] kFfrSwitch = { "fanwaits", "fanagain", "ropesgroup" };
        static readonly int[] kFfrWould = { 96000, 96003, 96006 };
        const BindingFlags kFfrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfrBase;
        static bool sFfrSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FfrPick(params Sim[] not)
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
        static T FfrObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFfrMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFfrMade = new List<GameObject>();
        delegate void FfrVoidFn();
        static object FfrGet(object o, Type t, string f) { return t.GetField(f, kFfrAll).GetValue(o); }
        static void FfrSet(object o, Type t, string f, object v) { t.GetField(f, kFfrAll).SetValue(o, v); }
        static Delegate FfrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFfrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FfrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFfrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFfrSims = new Sim[2];
        static Celebrity sFfrCeleb;
        static GroupingSituation sFfrGroup;
        static int sFfrLevel = -1;
        static Vector3 sFfrBack;
        static bool sFfrBug;
        static string sFfrWhat;
        delegate bool FfrPushFn(Sim actor, InteractionDefinition what, InteractionPriorityLevel level);
        delegate void FfrNearFn(Sim actor, ReactionBroadcaster broadcaster);

        // [0] counts as a Sim of the player; [1], a stranger from another household, stands beside him.
        static void FfrPair()
        {
            sFfrSims[0] = FfrPick();
            sFfrBack = Vector3.Invalid;
            List<Sim> no = new List<Sim>();
            no.Add(sFfrSims[0]);
            while (sFfrSims[1] == null)
            {
                Sim s = FfrPick(no.ToArray());  // throws when there is none left
                no.Add(s);
                Relationship rel = Relationship.Get(s, sFfrSims[0], false);
                if (s.Household != sFfrSims[0].Household && (rel == null || !rel.AreFriendsOrRomantic()) && !s.HasTrait(TraitNames.Shy)) sFfrSims[1] = s;
            }
            sFfrBack = sFfrSims[1].Position;
            Vector3 p = sFfrSims[0].Position;
            p.x += 2f;
            sFfrSims[1].SetPosition(p);
            FfrMod().GetField("sOrdTest", kFfrAll).SetValue(null, sFfrSims[0]);
        }

        static InteractionInstance FfrOrder(Sim s)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == s.LotCurrent) continue;
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(VisitCommunityLot.Singleton, l), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
                InteractionInstance i = VisitCommunityLot.Singleton.CreateInstanceFromParameters(ref p);
                if (s.InteractionQueue.Add(i)) return i;
            }
            throw new McpException("no order could be given");
        }

        static bool FfrAsks(Sim fan, Sim star)
        {
            foreach (InteractionInstance i in fan.InteractionQueue.InteractionList) if (!i.Cancelled && i.Target == star && i is Sims3.Gameplay.CelebritySystem.AskForAutograph) return true;
            return false;
        }

        static Type FfrMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        static object FfrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfrUndo(); sFfrSet = true; FfrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFfrSet; FfrUndo(); return r; }
            if (!sFfrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 96008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfrBase = (int[])c.Clone(); FfrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFfrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfrWould[part];
            int would = c[ws] - sFfrBase[ws], fixd = c[ws + 1] - sFfrBase[ws + 1], err = c[ws + 2] - sFfrBase[ws + 2];
            bool bug;
            string detail = FfrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfrSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFfrSwitch[part];
            switch (sw)
            {
                case "fanwaits":
                {
                    FfrPair();
                    Sim star = sFfrSims[0];
                    sFfrLevel = (int)star.CelebrityManager.Level;
                    star.CelebrityManager.ForceSetLevel(5);
                    sFfrCeleb = new Celebrity(star);
                    break;
                }
                case "fanagain":
                {
                    FfrPair();
                    sFfrCeleb = new Celebrity(sFfrSims[0]);
                    break;
                }
                case "ropesgroup":
                {
                    FfrPair();
                    sFfrGroup = new GroupingSituation(sFfrSims[0], sFfrSims[1], false);
                    if (sFfrSims[1].GetSituationOfType<GroupingSituation>() == null) throw new McpException("ropesgroup_force: no group");
                    break;
                }
            }
        }

        static void FfrTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFfrSwitch[part];
            switch (sw)
            {
                case "fanwaits":
                {
                    Sim star = sFfrSims[0], fan = sFfrSims[1];
                    InteractionInstance order = FfrOrder(star);
                    FfrPushFn push = (FfrPushFn)FfrFn(typeof(FfrPushFn), sFfrCeleb, typeof(Celebrity), "PushReactionToCelebrityInteraction");
                    if (!push(fan, Sims3.Gameplay.CelebritySystem.AskForAutograph.SingletonForBroadcaster, InteractionPriorityLevel.High)) throw new McpException("fanwaits_force: EA refuses this fan (a shy one?)");
                    bool now = FfrAsks(fan, star);
                    sFfrBug = now;
                    sFfrWhat = "the star has an order, the fan sets off for the autograph " + now;
                    if (!now)
                    {
                        star.InteractionQueue.CancelInteraction(order, false);
                        FfrMod().GetMethod("FanTick", kFfrAll).Invoke(null, null);  // what the alarm does every minute
                        bool then = FfrAsks(fan, star);
                        sFfrWhat += ", after the order " + then;
                        if (!then) sFfrBug = true;
                    }
                    break;
                }
                case "fanagain":
                {
                    Sim fan = sFfrSims[1];
                    List<Sim> list = (List<Sim>)FfrGet(sFfrCeleb, typeof(Celebrity), "mWaitingToReact");
                    list.Add(fan);  // left there by an earlier try that did not come to anything
                    ((FfrNearFn)FfrFn(typeof(FfrNearFn), sFfrCeleb, typeof(Celebrity), "OnEntered"))(fan, null);
                    bool reacts = false;
                    foreach (InteractionInstance i in fan.InteractionQueue.InteractionList) if (i is ReactionInteraction || i.Target == sFfrSims[0]) reacts = true;
                    sFfrBug = list.Contains(fan) && !reacts;
                    sFfrWhat = "a Sim on the list from an earlier time comes near again, he is stuck on it " + sFfrBug;
                    break;
                }
                case "ropesgroup":
                {
                    Sim player = sFfrSims[0], friend = sFfrSims[1];
                    friend.InteractionQueue.CancelAllInteractions();
                    SocialInteractionA ask = new SocialInteractionA.Definition("Bouncer Ask To Get In", null, null, false).CreateInstance(player, friend, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
                    SocialCallback.BouncerAskToGetInFailure(friend, player, null, null, ask);  // the bouncer says no to the friend
                    bool leaves = friend.InteractionQueue.Count > 0;
                    sFfrBug = leaves;
                    sFfrWhat = "the friend of the player is refused at the ropes and goes home " + leaves;
                    break;
                }
            }
        }

        static string FfrRead(int part, out bool bug)
        {
            bug = sFfrBug;
            return sFfrWhat;
        }

        static void FfrUndo()
        {
            FfrMod().GetField("sOrdTest", kFfrAll).SetValue(null, null);
            if (sFfrGroup != null) sFfrGroup.DisbandGroupingSituation();
            if (sFfrCeleb != null) sFfrCeleb.Dispose();
            if (sFfrSims[0] != null && !sFfrSims[0].HasBeenDestroyed && sFfrLevel >= 0) sFfrSims[0].CelebrityManager.ForceSetLevel((uint)sFfrLevel);
            foreach (Sim s in sFfrSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            if (sFfrSims[1] != null && !sFfrSims[1].HasBeenDestroyed && sFfrBack != Vector3.Invalid) sFfrSims[1].SetPosition(sFfrBack);
            sFfrSims[0] = null; sFfrSims[1] = null; sFfrCeleb = null; sFfrGroup = null; sFfrLevel = -1; sFfrWhat = null; sFfrBug = false;
            sFfrSet = false; sFfrBase = null;
        }
    }
}
