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
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/10000 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs and a dog made for the test; undo sends everybody on their way.
    public static partial class Handlers
    {
        static void RegisterForceTalkOrders()
        {
            Dispatcher.Register("socialorders_force", delegate (Args a) { return FtoRun(a, 0); });
            Dispatcher.Register("petjoinstalk_force", delegate (Args a) { return FtoRun(a, 1); });
            Dispatcher.Register("hugkeepsgroup_force", delegate (Args a) { return FtoRun(a, 2); });
        }

        static readonly string[] kFtoSwitch = { "socialorders", "petjoinstalk", "hugkeepsgroup" };
        static readonly int[] kFtoWould = { 87000, 87003, 87006 };
        const BindingFlags kFtoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtoBase;
        static bool sFtoSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled. Not one inside a rabbit hole (he is "in the world" and on
        // a lot too, but EA refuses every talk with him) and not one at work.
        static Sim FtoPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && !(s.Posture is Sims3.Gameplay.ActorSystems.InRabbitHolePosture)
                    && (s.CareerManager.Occupation == null || !s.CareerManager.Occupation.IsAtWork))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FtoObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFtoMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFtoMade = new List<GameObject>();
        delegate void FtoVoidFn();
        static object FtoGet(object o, Type t, string f) { return t.GetField(f, kFtoAll).GetValue(o); }
        static void FtoSet(object o, Type t, string f, object v) { t.GetField(f, kFtoAll).SetValue(o, v); }
        static Delegate FtoFn(Type d, object o, Type t, string m, params Type[] args) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFtoAll, null, args, null)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FtoMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtoAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate bool FtoPushFn(InteractionDefinition socialToPushToTarget, float socialDist, bool paired);
        static readonly Sim[] sFtoSims = new Sim[4];
        static Sim sFtoDog;
        static SocialInteractionA sFtoHug;
        static AlarmHandle sFtoAlarm = AlarmHandle.kInvalidHandle;
        static int sFtoMinutes, sFtoStayed, sFtoBefore;
        static readonly bool[] sFtoIn = new bool[4];     // in the talk a minute before the end of the hug
        static string sFtoSettled, sFtoWhat;
        static bool sFtoBug;

        static void FtoTest(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField("sTkoTest", kFtoAll) : null;
                if (f != null) { f.SetValue(null, s); return; }
            }
        }

        static readonly List<KeyValuePair<Relationship, float>> sFtoLiked = new List<KeyValuePair<Relationship, float>>();  // as it was, for the undo
        static void FtoMeet(Sim a, Sim b)
        {
            Relationship r = Relationship.Get(a, b, true);
            sFtoLiked.Add(new KeyValuePair<Relationship, float>(r, r.LTR.Liking));
            r.LTR.SetLiking(60f);
        }

        // Neither family nor married to one of the others: EA gives relatives and couples the Family Hug and refuses them the friendly one.
        static Sim FtoFriend(int have)
        {
            List<Sim> not = new List<Sim>();
            for (int i = 0; i < have; i++) not.Add(sFtoSims[i]);
            for (;;)
            {
                Sim s = FtoPick(not.ToArray());  // throws when nobody is left
                bool kin = false;
                for (int i = 0; i < have; i++)
                    kin |= sFtoSims[i].Household == s.Household || Relationship.AreFianceeOrSpouse(sFtoSims[i], s) || sFtoSims[i].Genealogy.IsSufficientlyRelatedToRuleOutRomance(s.Genealogy);
                if (!kin) return s;
                not.Add(s);
            }
        }

        // The answer of EA's own test for an order it did not take.
        static string FtoWhy(InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            string why = i.InteractionDefinition.Test(ref p, ref tip).ToString();
            return " (EA's test: " + why + (tip == null ? "" : ", " + tip()) + ")";
        }

        // The social as a click in the pie menu makes it.
        static SocialInteractionA FtoSocial(string key, Sim a, Sim b) { return FtoSocial(key, a, b, false); }
        static SocialInteractionA FtoSocial(string key, Sim a, Sim b, bool byItself)
        {
            InteractionDefinition d = new SocialInteractionA.Definition(key, new string[0], null, false);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, b), a, new InteractionPriority(byItself ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), AutonomySearchType.None, byItself ? InteractionFlags.Autonomous : InteractionFlags.UserDirected);
            return (SocialInteractionA)d.CreateInstanceFromParameters(ref p);
        }

        // Once a minute: when the hug is over, who is still in the talk? Then somebody says something, and the group has to stand
        // well for it: distances and directions 15 minutes later.
        static void FtoWatch()
        {
            Sim a = sFtoSims[0];
            if (a == null || a.HasBeenDestroyed || sFtoHug == null) { AlarmManager.Global.RemoveAlarm(sFtoAlarm); return; }
            sFtoMinutes++;
            if (sFtoStayed < 0)
            {
                if (a.InteractionQueue.HasInteraction(sFtoHug) || a.InteractionQueue.TransitionInteraction == sFtoHug)
                {
                    for (int i = 2; i < 4; i++) sFtoIn[i] = a.Conversation != null && sFtoSims[i].Conversation == a.Conversation;
                    return;
                }
                sFtoStayed = 0; sFtoBefore = 0;  // who had left before the hug was not sent away by it
                for (int i = 2; i < 4; i++)
                    if (sFtoIn[i]) { sFtoBefore++; if (a.Conversation != null && sFtoSims[i].Conversation == a.Conversation) sFtoStayed++; }
                if (sFtoStayed > 0) a.InteractionQueue.Add(FtoSocial("Chat", a, sFtoSims[2]));
                sFtoMinutes = 0;
                return;
            }
            if (sFtoMinutes != 15) return;
            float near = 99f, far = 0f;
            int look = 0, members = a.Conversation != null ? a.Conversation.NumMembers : 0;
            Vector3 mid = Vector3.Zero;
            for (int i = 0; i < 4; i++) mid += sFtoSims[i].Position * 0.25f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 to = mid - sFtoSims[i].Position;
                if (to.LengthSqr() > 0.01f && to.Normalize() * sFtoSims[i].ForwardVector > 0.5f) look++;
                for (int j = 0; j < i; j++) { float d = (sFtoSims[i].Position - sFtoSims[j].Position).Length(); if (d < near) near = d; if (d > far) far = d; }
            }
            sFtoSettled = ", 15 minutes later " + members + " in the talk, " + near.ToString("F1") + " to " + far.ToString("F1") + " m apart, " + look + " of 4 look to the middle";
        }

        static object FtoRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtoUndo(); sFtoSet = true; FtoSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtoSet; FtoUndo(); return r; }
            if (!sFtoSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 87008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtoBase = (int[])c.Clone(); FtoTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtoBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtoWould[part];
            int would = c[ws] - sFtoBase[ws], fixd = c[ws + 1] - sFtoBase[ws + 1], err = c[ws + 2] - sFtoBase[ws + 2];
            bool bug;
            string detail = FtoRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtoSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtoSwitch[part];
            switch (sw)
            {
                case "socialorders":
                {
                    // side by side in the open and awake: EA refuses a talk with somebody it cannot be had with (asleep, in the pool, not welcome there)
                    for (int i = 0; i < 3; i++)
                    {
                        sFtoSims[i] = FtoFriend(i);
                        TstgHold(sFtoSims[i], true);
                        if (i == 0) TstgPlace(sFtoSims[0], sFtoSims[0].LotCurrent); else TstgBeside(sFtoSims[i], sFtoSims[0], 3f);
                    }
                    FtoMeet(sFtoSims[1], sFtoSims[2]); FtoMeet(sFtoSims[0], sFtoSims[1]);
                    break;
                }
                case "petjoinstalk":
                {
                    sFtoSims[0] = FtoPick(); sFtoSims[1] = FtoPick(sFtoSims[0]);
                    TstgHold(sFtoSims[0], true); TstgPlace(sFtoSims[0], sFtoSims[0].LotCurrent);
                    TstgHold(sFtoSims[1], true); TstgBeside(sFtoSims[1], sFtoSims[0], 3f);
                    FtoMeet(sFtoSims[0], sFtoSims[1]);
                    SimDescription dog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                    if (dog == null) throw new McpException("petjoinstalk_force: no dog (Pets is not installed)");
                    Household.PetHousehold.Add(dog);
                    sFtoDog = dog.Instantiate(sFtoSims[0].Position);
                    TstgHold(sFtoDog, false); TstgBeside(sFtoDog, sFtoSims[0], 4f);  // in the open and welcome: EA refuses a pet the talk otherwise
                    FtoMeet(sFtoSims[0], sFtoDog);
                    break;
                }
                case "hugkeepsgroup":
                {
                    for (int i = 0; i < 4; i++)
                    {
                        sFtoSims[i] = FtoFriend(i);
                        TstgHold(sFtoSims[i], true);  // or one of them goes his own way during the hug
                        if (i == 0) TstgPlace(sFtoSims[0], sFtoSims[0].LotCurrent); else TstgBeside(sFtoSims[i], sFtoSims[0], 3f);
                        for (int j = 0; j < i; j++) FtoMeet(sFtoSims[j], sFtoSims[i]);
                    }
                    break;
                }
            }
        }

        static void FtoTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtoSwitch[part];
            switch (sw)
            {
                case "socialorders":
                {
                    Sim a = sFtoSims[0], b = sFtoSims[1], c = sFtoSims[2];
                    FtoTest(b);  // from here on b counts as a Sim of the player
                    List<InteractionInstance> orders = new List<InteractionInstance>();
                    for (int i = 0; i < 3; i++)
                    {
                        InteractionInstance o = FtoSocial("Chat", b, c);
                        if (!b.InteractionQueue.Add(o)) throw new McpException("setup: the order was refused" + FtoWhy(o));
                        orders.Add(o);
                    }
                    SocialInteractionA social = FtoSocial("Chat", a, b);
                    FtoPushFn push = (FtoPushFn)FtoFn(typeof(FtoPushFn), social, typeof(SocialInteraction), "PushSocialB", typeof(InteractionDefinition), typeof(float), typeof(bool));
                    bool pushed = push(new SocialInteractionB.Definition("Chat", "Chat", false), 1f, false);  // EA's step when a sets off
                    int left = 0, front = 0;
                    foreach (InteractionInstance i in b.InteractionQueue.InteractionList)
                    {
                        if (orders.Contains(i) && !i.Cancelled) left++;
                        if (left == 0 && i is SocialInteractionB) front++;
                    }
                    sFtoBug = left < 3;
                    sFtoWhat = left + " of 3 orders are left, the answer to the other Sim comes first " + (front == 1);
                    if (left == 3 && front != 1) sFtoBug = true;  // kept, but the other Sim would wait for all of them
                    if (ModOn(sw) == true)  // b has an order for a, and a comes by his own choice: a has to give up, or both wait for each other
                    {
                        InteractionInstance mine = FtoSocial("Chat", b, a);
                        if (!b.InteractionQueue.Add(mine)) throw new McpException("setup: the order for the Sim who comes was refused" + FtoWhy(mine));
                        SocialInteractionA own = FtoSocial("Chat", a, b, true);
                        FtoPushFn come = (FtoPushFn)FtoFn(typeof(FtoPushFn), own, typeof(SocialInteraction), "PushSocialB", typeof(InteractionDefinition), typeof(float), typeof(bool));
                        bool gaveUp = !come(new SocialInteractionB.Definition("Chat", "Chat", false), 1f, false), kept = !mine.Cancelled && b.InteractionQueue.HasInteraction(mine);
                        if (own.LinkedInteractionInstance != null) b.InteractionQueue.CancelInteraction(own.LinkedInteractionInstance, false);  // EA's cleanup of a social that did not start
                        if (!gaveUp || !kept) sFtoBug = true;
                        sFtoWhat += ", a Sim who comes by himself gives up " + gaveUp + " for the order to talk to him, which is kept " + kept;
                    }
                    r["pushed"] = pushed;
                    break;
                }
                case "petjoinstalk":
                {
                    Sim a = sFtoSims[0], b = sFtoSims[1];
                    if (!a.SocialComponent.JoinConversationWith(b)) throw new McpException("petjoinstalk_force: the two do not talk");
                    GreyedOutTooltipCallback why = null;
                    InteractionTestResult own = SocialInteractionA.Definition.CanSocializeWith(null, sFtoDog, a, true, ref why, false, false, false);
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int n = c[87003] + c[87004];
                    InteractionTestResult order = SocialInteractionA.Definition.CanSocializeWith(null, sFtoDog, a, false, ref why, false, false, false);  // an order of the player
                    bool ordered = order == InteractionTestResult.Pass && c[87003] + c[87004] == n;
                    float line = (float)typeof(Sim.PetBegForFood).GetField("kHungerLevelUnderWhichPetIsConsideredHungry", kFtoAll).GetValue(null), was = sFtoDog.Motives.GetValue(CommodityKind.Hunger);
                    sFtoDog.Motives.SetValue(CommodityKind.Hunger, line - 5f);
                    InteractionTestResult beg = SocialInteractionA.Definition.CanSocializeWith("Pet Beg For Food", sFtoDog, a, true, ref why, false, false, false);  // hungry: must not wait
                    sFtoDog.Motives.SetValue(CommodityKind.Hunger, was);
                    // Anything but "yes" and the answer of the fix is EA's no for another reason: the setup is wrong and the test says nothing.
                    foreach (InteractionTestResult t in new InteractionTestResult[] { own, order, beg })
                        if (t != InteractionTestResult.Pass && t != InteractionTestResult.Social_AD_PairedInGroup)
                            throw new McpException("petjoinstalk_force setup: EA refuses the social for another reason (by itself " + own + ", order " + order + ", hungry " + beg + ")");
                    bool begs = beg == InteractionTestResult.Pass;
                    if (own == InteractionTestResult.Pass) sFtoDog.SocialComponent.JoinConversationWith(a);  // what EA does when the dog arrives
                    bool torn = b.Conversation == null;
                    sFtoBug = torn || !begs || !ordered;
                    sFtoWhat = "the dog ends the talk of the two people " + torn + ", an order to the dog is still possible " + ordered + ", a hungry dog may still beg " + begs;
                    r["own"] = own.ToString(); r["order"] = order.ToString(); r["beg"] = beg.ToString();
                    a.SocialComponent.LeaveConversation();
                    break;
                }
                case "hugkeepsgroup":
                {
                    Sim a = sFtoSims[0];
                    for (int i = 0; i < 4; i++)  // an order that starts now takes its Sim out of the talk
                        if (sFtoSims[i].InteractionQueue.Count > 0) { sFtoSims[i].InteractionQueue.CancelAllInteractions(); throw new McpException("not ready: one of the four still ends an order"); }
                    for (int i = 1; i < 4; i++) if (!a.SocialComponent.JoinConversationWith(sFtoSims[i])) throw new McpException("hugkeepsgroup_force: no group talk");
                    sFtoHug = FtoSocial("Friendly Hug", a, sFtoSims[1]);
                    a.InteractionQueue.CancelAllInteractions();
                    if (!a.InteractionQueue.Add(sFtoHug)) throw new McpException("hugkeepsgroup_force: the hug was refused" + FtoWhy(sFtoHug));
                    sFtoIn[2] = sFtoIn[3] = true; sFtoMinutes = 0; sFtoStayed = -1; sFtoSettled = "";
                    sFtoAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, FtoWatch, 1f, TimeUnit.Minutes, "Ts3Agent.hugkeepsgroup", AlarmType.NeverPersisted, null);
                    r["members"] = a.Conversation.NumMembers;
                    break;
                }
            }
        }

        static string FtoRead(int part, out bool bug)
        {
            if (part == 2)
            {
                if (sFtoStayed < 0) throw new McpException("hugkeepsgroup_force: the hug is not over yet");
                if (sFtoBefore == 0) throw new McpException("hugkeepsgroup_force: both others had left the talk before the hug, nothing to compare");
                sFtoBug = sFtoStayed < sFtoBefore;
                sFtoWhat = "after the hug " + sFtoStayed + " of " + sFtoBefore + " others are still in the talk" + sFtoSettled;
            }
            bug = sFtoBug;
            return sFtoWhat;
        }

        static void FtoUndo()
        {
            FtoTest(null);
            AlarmManager.Global.RemoveAlarm(sFtoAlarm);
            sFtoAlarm = AlarmHandle.kInvalidHandle; sFtoHug = null;
            if (sFtoDog != null && !sFtoDog.HasBeenDestroyed) { SimDescription d = sFtoDog.SimDescription; sFtoDog.Destroy(); Household.PetHousehold.Remove(d); d.Dispose(); }
            sFtoDog = null;
            for (int i = 0; i < 4; i++)
            {
                Sim s = sFtoSims[i];
                sFtoSims[i] = null;
                if (s == null || s.HasBeenDestroyed) continue;
                if (s.Conversation != null) s.SocialComponent.LeaveConversation();
                s.InteractionQueue.CancelAllInteractions();
            }
            TstgBack();
            for (int k = sFtoLiked.Count - 1; k >= 0; k--) sFtoLiked[k].Key.LTR.SetLiking(sFtoLiked[k].Value);
            sFtoLiked.Clear();
            sFtoWhat = null; sFtoBug = false;
            sFtoSet = false; sFtoBase = null;
        }
    }
}
