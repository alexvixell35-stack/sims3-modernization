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
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/11301 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Three NPCs; the action only counts as the running one for the moment of the call. undo gives back partner and liking.
    public static partial class Handlers
    {
        static void RegisterForceRefusedCuddle()
        {
            Dispatcher.Register("cuddlecheatorder_force", delegate (Args a) { return FrcRun(a, 0); });
            Dispatcher.Register("makeoutwish_force", delegate (Args a) { return FrcRun(a, 1); });
        }

        static readonly string[] kFrcSwitch = { "cuddlecheatorder", "makeoutwish" };
        static readonly int[] kFrcWould = { 100010, 100013 };
        const BindingFlags kFrcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrcBase;
        static bool sFrcSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FrcPick(params Sim[] not)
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
        static T FrcObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFrcMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFrcMade = new List<GameObject>();
        delegate void FrcVoidFn();
        static object FrcGet(object o, Type t, string f) { return t.GetField(f, kFrcAll).GetValue(o); }
        static void FrcSet(object o, Type t, string f, object v) { t.GetField(f, kFrcAll).SetValue(o, v); }
        static Delegate FrcFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFrcAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FrcMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFrcAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static readonly Sim[] sFrcSims = new Sim[3];
        static SimDescription sFrcHad;
        static bool sFrcPartner, sFrcBeen;
        static float sFrcLiking;
        static bool sFrcBug;
        static string sFrcWhat;
        static int sFrcReports;
        delegate bool FrcAskFn(string social);
        delegate FeedbackResult FrcWishFn(Event e, ActiveDreamNode node);

        static ListenerAction FrcHeard(Event e)
        {
            DisgracefulActionEvent d = e as DisgracefulActionEvent;
            if (d != null && d.DisgracefulActionType == DisgracefulActionType.Cheating) sFrcReports++;
            return ListenerAction.Keep;
        }

        // Until the matching FrcOut this action counts as the running one of the Sim (nothing is played).
        static void FrcIn(Sim s, InteractionInstance i)
        {
            ((List<InteractionInstance>)FrcGet(s.InteractionQueue, typeof(InteractionQueue), "mInteractionList")).Insert(0, i);
            FrcSet(s.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
            if (s.CurrentInteraction != i) throw new McpException("the action is not the running one");
        }

        static void FrcOut(Sim s, InteractionInstance i, bool active)
        {
            ((List<InteractionInstance>)FrcGet(s.InteractionQueue, typeof(InteractionQueue), "mInteractionList")).Remove(i);
            FrcSet(s.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", active);
        }

        // The answer to the social: a method of a generic base class, found from the class of the action.
        static bool FrcAsk(InteractionInstance i, string social)
        {
            for (Type t = i.GetType(); t != null; t = t.BaseType)
            {
                MethodInfo m = t.GetMethod("StartSocial", kFrcAll | BindingFlags.DeclaredOnly, null, new Type[] { typeof(string) }, null);
                if (m != null) return ((FrcAskFn)Delegate.CreateDelegate(typeof(FrcAskFn), i, m))(social);  // bind-ok: not hooked
            }
            throw new McpException("StartSocial not found");
        }

        static void FrcTwo()
        {
            sFrcSims[0] = FrcPick();
            sFrcSims[1] = FrcPick(sFrcSims[0]);
            sFrcSims[2] = FrcPick(sFrcSims[0], sFrcSims[1]);
        }

        static object FrcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FrcUndo(); sFrcSet = true; FrcSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFrcSet; FrcUndo(); return r; }
            if (!sFrcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 100015) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFrcBase = (int[])c.Clone(); FrcTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFrcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFrcWould[part];
            int would = c[ws] - sFrcBase[ws], fixd = c[ws + 1] - sFrcBase[ws + 1], err = c[ws + 2] - sFrcBase[ws + 2];
            bool bug;
            string detail = FrcRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FrcSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFrcSwitch[part];
            switch (sw)
            {
                case "cuddlecheatorder":
                {
                    FrcTwo();
                    Relationship l = Relationship.Get(sFrcSims[0], sFrcSims[1], true);
                    sFrcLiking = l.LTR.Liking;
                    l.LTR.UpdateLiking(-100f - sFrcLiking);
                    sFrcHad = sFrcSims[1].SimDescription.Partner;
                    sFrcBeen = (Relationship.Get(sFrcSims[1], sFrcSims[2], true).LTR.LTRInteractionBits & LongTermRelationship.InteractionBits.HaveBeenPartners) != 0;
                    sFrcPartner = true;
                    break;
                }
                case "makeoutwish":
                {
                    FrcTwo();
                    break;
                }
            }
        }

        static void FrcTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFrcSwitch[part];
            switch (sw)
            {
                case "cuddlecheatorder":
                {
                    Sim a = sFrcSims[0], b = sFrcSims[1];
                    b.SimDescription.Partner = sFrcSims[2].SimDescription;  // the Sim who is asked is with somebody else; set here because the game can part the two between two steps
                    if (b.SimDescription.Partner != sFrcSims[2].SimDescription) throw new McpException("cuddlecheatorder_force: no partner set");
                    InteractionInstance i = StartBedCuddleA.Singleton.CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    bool active = a.CurrentInteraction != null, yes;
                    sFrcReports = 0;
                    EventListener ear = EventTracker.AddListener(EventTypeId.kSimCommittedDisgracefulAction, FrcHeard, b);
                    FrcIn(a, i);
                    try
                    {
                        SocialComponent.SendCheatingEvents(a, b, true);  // as StartBedCuddleA.Run does, before the question
                        yes = FrcAsk(i, "Cuddle");
                    }
                    finally { FrcOut(a, i, active); EventTracker.RemoveListener(ear); }
                    if (yes) throw new McpException("cuddlecheatorder_force: the Sim said yes in spite of liking -100");
                    sFrcBug = sFrcReports > 0;
                    sFrcWhat = "the Sim who is asked said no " + !yes + ", reports of cheating about her " + sFrcReports;
                    break;
                }
                case "makeoutwish":
                {
                    Sim a = sFrcSims[0], b = sFrcSims[1];
                    InteractionInstance i = CuddleSeatedMakeOut.Singleton.CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    FieldInfo no = null;
                    for (Type t = i.GetType(); t != null && no == null; t = t.BaseType) no = t.GetField("Rejected", kFrcAll | BindingFlags.DeclaredOnly);
                    no.SetValue(i, true);
                    if (!i.IsRejected) throw new McpException("makeoutwish_force: the action is not refused");
                    ActiveDreamNode wish = (ActiveDreamNode)Activator.CreateInstance(typeof(ActiveDreamNode), true);
                    object node = Activator.CreateInstance(typeof(DreamNodeInstance), true);
                    FrcSet(node, typeof(DreamNodeInstanceBase), "mPrimitiveId", 170953675u);  // "Make Out in Hot Tub with $Sim" in the shipped wish table
                    if (((DreamNodeInstance)node).Primitive == null) throw new McpException("makeoutwish_force: the wish is not in the game's table");
                    wish.SetupNodeInstance((DreamNodeInstance)node);
                    FrcSet(wish, typeof(ActiveNodeBase), "mOwner", a);
                    FrcSet(wish, typeof(ActiveNodeBase), "mNodeSubject", ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Sim, b.SimDescription));
                    object was = FrcGet(a, typeof(Sim), "mPosture");
                    bool active = a.CurrentInteraction != null;
                    FeedbackResult f;
                    FrcIn(a, i);
                    try
                    {
                        FrcSet(a, typeof(Sim), "mPosture", Activator.CreateInstance(typeof(HotTubPosture), true));  // the wish looks for this posture; put back in the same moment
                        FrcWishFn ask = (FrcWishFn)Delegate.CreateDelegate(typeof(FrcWishFn), typeof(DreamsAndPromisesDelegateFunctions).GetMethod("HotTubSocialFeedbackFunction", kFrcAll));  // bind-ok: static
                        f = ask(new Event(EventTypeId.kMadeOut, a, b), wish);
                    }
                    finally { FrcSet(a, typeof(Sim), "mPosture", was); FrcOut(a, i, active); }
                    sFrcBug = f != null && f.Result;
                    sFrcWhat = "making out in the hot tub was refused True, the wish is fulfilled " + sFrcBug;
                    break;
                }
            }
        }

        static string FrcRead(int part, out bool bug)
        {
            bug = sFrcBug;
            return sFrcWhat;
        }

        static void FrcUndo()
        {
            if (sFrcPartner)
            {
                sFrcSims[1].SimDescription.Partner = sFrcHad;
                if (!sFrcBeen) Relationship.Get(sFrcSims[1], sFrcSims[2], true).LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.HaveBeenPartners);  // EA notes it when a partner is set
                Relationship l = Relationship.Get(sFrcSims[0], sFrcSims[1], true);
                l.LTR.UpdateLiking(sFrcLiking - l.LTR.Liking);
                foreach (Sim s in new Sim[] { sFrcSims[0], sFrcSims[1] }) if (s != null && !s.HasBeenDestroyed && s.Conversation != null) s.SocialComponent.LeaveConversation();
            }
            sFrcSims[0] = sFrcSims[1] = sFrcSims[2] = null; sFrcHad = null; sFrcPartner = false; sFrcWhat = null; sFrcBug = false;
            sFrcSet = false; sFrcBase = null;
        }
    }
}
