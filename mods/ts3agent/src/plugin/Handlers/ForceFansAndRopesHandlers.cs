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
            Dispatcher.Register("fanwaits_force", delegate (Args a) { return FfrqRun(a, 0); });
            Dispatcher.Register("fanagain_force", delegate (Args a) { return FfrqRun(a, 1); });
            Dispatcher.Register("ropesgroup_force", delegate (Args a) { return FfrqRun(a, 2); });
        }

        static readonly string[] kFfrqSwitch = { "fanwaits", "fanagain", "ropesgroup" };
        static readonly int[] kFfrqWould = { 96000, 96003, 96006 };
        const BindingFlags kFfrqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfrqBase;
        static bool sFfrqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FfrqPick(params Sim[] not)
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
        static T FfrqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFfrqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFfrqMade = new List<GameObject>();
        delegate void FfrqVoidFn();
        static object FfrqGet(object o, Type t, string f) { return t.GetField(f, kFfrqAll).GetValue(o); }
        static void FfrqSet(object o, Type t, string f, object v) { t.GetField(f, kFfrqAll).SetValue(o, v); }
        static Delegate FfrqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFfrqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FfrqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFfrqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFfrqSims = new Sim[2];
        static Celebrity sFfrqCeleb;
        static GroupingSituation sFfrqGroup;
        static int sFfrqLevel = -1;
        static InteractionInstance sFfrqOrder;
        static Relationship sFfrqRel;
        static DateAndTime sFfrqAsked;
        static Vector3 sFfrqBack;
        static bool sFfrqBug;
        static string sFfrqWhat;
        delegate bool FfrqPushFn(Sim actor, InteractionDefinition what, InteractionPriorityLevel level);
        delegate void FfrqNearFn(Sim actor, ReactionBroadcaster broadcaster);

        // [0] counts as a Sim of the player; [1], a stranger from another household, stands beside him.
        static void FfrqPair()
        {
            sFfrqSims[0] = FfrqPick();
            sFfrqBack = Vector3.Invalid;
            List<Sim> no = new List<Sim>();
            no.Add(sFfrqSims[0]);
            while (sFfrqSims[1] == null)
            {
                Sim s = FfrqPick(no.ToArray());  // throws when there is none left
                no.Add(s);
                Relationship rel = Relationship.Get(s, sFfrqSims[0], false);
                if (s.Household != sFfrqSims[0].Household && (rel == null || !rel.AreFriendsOrRomantic()) && !s.HasTrait(TraitNames.Shy)) sFfrqSims[1] = s;
            }
            sFfrqBack = sFfrqSims[1].Position;
            Vector3 p = sFfrqSims[0].Position;
            p.x += 2f;
            sFfrqSims[1].SetPosition(p);
            FfrqMod().GetField("sOrdTest", kFfrqAll).SetValue(null, sFfrqSims[0]);
        }

        static InteractionInstance FfrqOrder(Sim s)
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

        static bool FfrqAsks(Sim fan, Sim star)
        {
            foreach (InteractionInstance i in fan.InteractionQueue.InteractionList) if (!i.Cancelled && i.Target == star && i is Sims3.Gameplay.CelebritySystem.AskForAutograph) return true;
            return false;
        }

        static Type FfrqMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        static object FfrqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfrqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfrqUndo(); sFfrqSet = true; FfrqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFfrqSet; FfrqUndo(); return r; }
            if (!sFfrqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 96008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfrqBase = (int[])c.Clone(); FfrqTrigger(part, r); return r; }
            if (op == "after" && part == 0 && sFfrqBase != null) { FfrqAfter(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo" + (part == 0 ? "|after (when trigger was run)" : ""));
            if (sFfrqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfrqWould[part];
            int would = c[ws] - sFfrqBase[ws], fixd = c[ws + 1] - sFfrqBase[ws + 1], err = c[ws + 2] - sFfrqBase[ws + 2];
            bool bug;
            string detail = FfrqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfrqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFfrqSwitch[part];
            switch (sw)
            {
                case "fanwaits":
                {
                    FfrqPair();
                    Sim star = sFfrqSims[0];
                    sFfrqLevel = (int)star.CelebrityManager.Level;
                    star.CelebrityManager.ForceSetLevel(5);
                    sFfrqCeleb = new Celebrity(star);
                    break;
                }
                case "fanagain":
                {
                    FfrqPair();
                    sFfrqCeleb = new Celebrity(sFfrqSims[0]);
                    break;
                }
                case "ropesgroup":
                {
                    FfrqPair();
                    sFfrqGroup = new GroupingSituation(sFfrqSims[0], sFfrqSims[1], false);
                    if (sFfrqSims[1].GetSituationOfType<GroupingSituation>() == null) throw new McpException("ropesgroup_force: no group");
                    break;
                }
            }
        }

        static void FfrqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFfrqSwitch[part];
            switch (sw)
            {
                case "fanwaits":  // SIMULATED: the fan asks through EA's own method, op after ends the order and does what our alarm does
                {
                    Sim star = sFfrqSims[0], fan = sFfrqSims[1];
                    sFfrqRel = Relationship.Get(fan, star, true);
                    sFfrqAsked = sFfrqRel.WhenLastTriedToAskAutograph;
                    sFfrqRel.WhenLastTriedToAskAutograph = new DateAndTime(0L);  // the arm before may have asked: EA's pause between two tries
                    sFfrqOrder = FfrqOrder(star);
                    FfrqPushFn push = (FfrqPushFn)FfrqFn(typeof(FfrqPushFn), sFfrqCeleb, typeof(Celebrity), "PushReactionToCelebrityInteraction");
                    if (!push(fan, Sims3.Gameplay.CelebritySystem.AskForAutograph.SingletonForBroadcaster, InteractionPriorityLevel.High)) throw new McpException("fanwaits_force: EA refuses this fan");
                    bool now = FfrqAsks(fan, star);
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)FfrqMod().GetField("sFanAlarm", kFfrqAll).GetValue(null));  // the test calls it itself
                    sFfrqBug = true;  // with the switch on, op after has to show that he comes
                    sFfrqWhat = "SIMULATED: the star has an order, the fan sets off for the autograph " + now;
                    if (now) sFfrqOrder = null;  // he did not wait: no second state
                    break;
                }
                case "fanagain":
                {
                    Sim fan = sFfrqSims[1];
                    List<Sim> list = (List<Sim>)FfrqGet(sFfrqCeleb, typeof(Celebrity), "mWaitingToReact");
                    list.Add(fan);  // left there by an earlier try that did not come to anything
                    ((FfrqNearFn)FfrqFn(typeof(FfrqNearFn), sFfrqCeleb, typeof(Celebrity), "OnEntered"))(fan, null);
                    bool reacts = false;
                    foreach (InteractionInstance i in fan.InteractionQueue.InteractionList) if (i is ReactionInteraction || i.Target == sFfrqSims[0]) reacts = true;
                    sFfrqBug = list.Contains(fan) && !reacts;
                    sFfrqWhat = "a Sim on the list from an earlier time comes near again, he is stuck on it " + sFfrqBug;
                    break;
                }
                case "ropesgroup":
                {
                    Sim player = sFfrqSims[0], friend = sFfrqSims[1];
                    friend.InteractionQueue.CancelAllInteractions();
                    SocialInteractionA ask = new SocialInteractionA.Definition("Bouncer Ask To Get In", null, null, false).CreateInstance(player, friend, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
                    SocialCallback.BouncerAskToGetInFailure(friend, player, null, null, ask);  // the bouncer says no to the friend
                    bool leaves = friend.InteractionQueue.Count > 0;
                    sFfrqBug = leaves;
                    sFfrqWhat = "the friend of the player is refused at the ropes and goes home " + leaves;
                    break;
                }
            }
        }

        // The second state of fanwaits: the order of the star has ended.
        static void FfrqAfter()
        {
            Sim star = sFfrqSims[0], fan = sFfrqSims[1];
            if (sFfrqOrder == null) throw new McpException("fanwaits_force: nobody waits");
            star.InteractionQueue.CancelInteraction(sFfrqOrder, false);
            if ((bool)FfrqMod().GetMethod("FanBusy", kFfrqAll).Invoke(null, new object[] { star })) throw new McpException("fanwaits_force: the star still has an order");
            if (((System.Collections.ICollection)FfrqMod().GetField("sFanAsks", kFfrqAll).GetValue(null)).Count == 0) throw new McpException("fanwaits_force: the waiting request is gone");
            object lotWas = FfrqGet(fan, typeof(GameObject), "mLotCurrent");
            Vector3 beside = star.Position;
            beside.x += 1f;
            fan.SetPosition(beside);
            try
            {
                FfrqSet(fan, typeof(GameObject), "mLotCurrent", star.LotCurrent);  // the engine tells the game about the new place only later
                FfrqMod().GetMethod("FanTick", kFfrqAll).Invoke(null, null);  // what the alarm does every minute
            }
            finally { FfrqSet(fan, typeof(GameObject), "mLotCurrent", lotWas); }
            bool then = FfrqAsks(fan, star);
            sFfrqWhat += ", after the order " + then;
            sFfrqBug = !then;
        }

        static string FfrqRead(int part, out bool bug)
        {
            bug = sFfrqBug;
            return sFfrqWhat;
        }

        static void FfrqUndo()
        {
            FfrqMod().GetField("sOrdTest", kFfrqAll).SetValue(null, null);
            if (sFfrqRel != null)
            {
                ((System.Collections.IList)FfrqMod().GetField("sFanAsks", kFfrqAll).GetValue(null)).Clear();
                FfrqMod().GetMethod("FanTick", kFfrqAll).Invoke(null, null);  // nobody waits any more: it drops its alarm
                sFfrqRel.WhenLastTriedToAskAutograph = sFfrqAsked;
            }
            sFfrqRel = null; sFfrqOrder = null;
            if (sFfrqGroup != null) sFfrqGroup.DisbandGroupingSituation();
            if (sFfrqCeleb != null) sFfrqCeleb.Dispose();
            if (sFfrqSims[0] != null && !sFfrqSims[0].HasBeenDestroyed && sFfrqLevel >= 0) sFfrqSims[0].CelebrityManager.ForceSetLevel((uint)sFfrqLevel);
            foreach (Sim s in sFfrqSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            if (sFfrqSims[1] != null && !sFfrqSims[1].HasBeenDestroyed && sFfrqBack != Vector3.Invalid) sFfrqSims[1].SetPosition(sFfrqBack);
            sFfrqSims[0] = null; sFfrqSims[1] = null; sFfrqCeleb = null; sFfrqGroup = null; sFfrqLevel = -1; sFfrqWhat = null; sFfrqBug = false;
            sFfrqSet = false; sFfrqBase = null;
        }
    }
}
