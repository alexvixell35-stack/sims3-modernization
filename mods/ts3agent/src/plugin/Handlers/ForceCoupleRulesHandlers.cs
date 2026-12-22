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
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/10001 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs from different families; undo takes the traits, the moodlets and the relationships back.
    public static partial class Handlers
    {
        static void RegisterForceCoupleRules()
        {
            Dispatcher.Register("lonerspouse_force", delegate (Args a) { return FcrRun(a, 0); });
            Dispatcher.Register("spousetopic_force", delegate (Args a) { return FcrRun(a, 1); });
            Dispatcher.Register("couplesarefriends_force", delegate (Args a) { return FcrRun(a, 2); });
            Dispatcher.Register("betrayedchase_force", delegate (Args a) { return FcrRun(a, 3); });
            Dispatcher.Register("jealouswalls_force", delegate (Args a) { return FcrRun(a, 4); });
        }

        static readonly string[] kFcrSwitch = { "lonerspouse", "spousetopic", "couplesarefriends", "betrayedchase", "jealouswalls" };
        static readonly int[] kFcrWould = { 87060, 87063, 87066, 87069, 87072 };
        const BindingFlags kFcrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcrBase;
        static bool sFcrSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcrPick(params Sim[] not)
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
        static T FcrObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcrMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcrMade = new List<GameObject>();
        delegate void FcrVoidFn();
        static object FcrGet(object o, Type t, string f) { return t.GetField(f, kFcrAll).GetValue(o); }
        static void FcrSet(object o, Type t, string f, object v) { t.GetField(f, kFcrAll).SetValue(o, v); }
        static Delegate FcrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFcrSims = new Sim[4];
        static readonly List<KeyValuePair<Sim, TraitNames>> sFcrTraits = new List<KeyValuePair<Sim, TraitNames>>();
        static bool sFcrBug;
        static string sFcrWhat;

        // Two or three NPCs from different families who are not related, without traits that change the test.
        static void FcrPeople(int n)
        {
            List<Sim> no = new List<Sim>();
            for (int i = 0; i < n; )
            {
                Sim s = FcrPick(no.ToArray());
                no.Add(s);
                bool bad = s.TraitManager.HasAnyElement(TraitNames.Insane, TraitNames.NeverDull, TraitNames.Charismatic, TraitNames.GoodSenseOfHumor, TraitNames.StoneHearted, TraitNames.NoJealousy, TraitNames.SocialButterfly);
                bad |= s.TraitManager.HasAnyElement(TraitNames.Loner, TraitNames.Shy, TraitNames.MeanSpirited, TraitNames.Loser, TraitNames.HotHeaded, TraitNames.Neurotic);
                bad |= s.Conversation != null || s.BuffManager.HasAnyElement(BuffNames.Betrayed, BuffNames.CheeryCherry);
                for (int j = 0; j < i; j++) bad |= sFcrSims[j].Household == s.Household || sFcrSims[j].Genealogy.IsBloodRelated(s.Genealogy);
                if (!bad) sFcrSims[i++] = s;
            }
        }

        static void FcrTrait(Sim s, TraitNames t)
        {
            if (s.TraitManager.HasElement(t)) return;
            s.TraitManager.AddElement(t);
            if (!s.TraitManager.HasElement(t)) throw new McpException("the trait " + t + " was refused");
            sFcrTraits.Add(new KeyValuePair<Sim, TraitNames>(s, t));
        }

        static void FcrState(Sim a, Sim b, LongTermRelationshipTypes t)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.ForceChangeState(t);
            if (r.LTR.CurrentLTR != t) throw new McpException("the relationship did not become " + t);
        }

        static void FcrBack()
        {
            foreach (KeyValuePair<Sim, TraitNames> t in sFcrTraits) if (t.Key != null && !t.Key.HasBeenDestroyed) t.Key.TraitManager.RemoveElement(t.Value);
            sFcrTraits.Clear();
            for (int i = 0; i < 4; i++)
            {
                Sim s = sFcrSims[i];
                if (s == null || s.HasBeenDestroyed) continue;
                if (s.Conversation != null) s.SocialComponent.LeaveConversation();
                s.InteractionQueue.CancelAllInteractions();
                for (int j = 0; j < i; j++) if (sFcrSims[j] != null && !sFcrSims[j].HasBeenDestroyed && Relationship.Get(s, sFcrSims[j], false) != null) Relationship.Get(s, sFcrSims[j], false).LTR.ForceChangeState(LongTermRelationshipTypes.Stranger);
            }
            for (int i = 0; i < 4; i++) sFcrSims[i] = null;
            sFcrWhat = null; sFcrBug = false;
        }

        // The social as a click in the pie menu makes it.
        static InteractionInstance FcrSocial(string key, Sim a, Sim b)
        {
            InteractionDefinition d = new SocialInteractionA.Definition(key, new string[0], null, false);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, b), a, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
            return d.CreateInstanceFromParameters(ref p);
        }

        static void FcrBeside(Sim s, Sim at)
        {
            Vector3 v = at.Position, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref v, ref to)) throw new McpException("no room there");
            s.SetPosition(v); s.SetForward(to);
        }

        static object FcrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcrUndo(); sFcrSet = true; FcrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcrSet; FcrUndo(); return r; }
            if (!sFcrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 87074) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcrBase = (int[])c.Clone(); FcrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcrWould[part];
            int would = c[ws] - sFcrBase[ws], fixd = c[ws + 1] - sFcrBase[ws + 1], err = c[ws + 2] - sFcrBase[ws + 2];
            bool bug;
            string detail = FcrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcrSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcrSwitch[part];
            switch (sw)
            {
                case "lonerspouse":
                {
                    FcrPeople(3);
                    FcrTrait(sFcrSims[0], TraitNames.Loner);
                    FcrState(sFcrSims[0], sFcrSims[1], LongTermRelationshipTypes.Spouse);
                    FcrState(sFcrSims[0], sFcrSims[2], LongTermRelationshipTypes.Acquaintance);
                    break;
                }
                case "spousetopic":
                {
                    FcrPeople(3);
                    FcrState(sFcrSims[0], sFcrSims[1], LongTermRelationshipTypes.Spouse);
                    FcrState(sFcrSims[0], sFcrSims[2], LongTermRelationshipTypes.Enemy);
                    FcrState(sFcrSims[1], sFcrSims[2], LongTermRelationshipTypes.ExSpouse);  // what a death makes of a marriage
                    sFcrSims[1].BuffManager.AddElement(BuffNames.HeartBroken, Origin.FromWitnessingDeath);
                    BuffHeartBroken.BuffInstanceHeartBroken h = sFcrSims[1].BuffManager.GetElement(BuffNames.HeartBroken) as BuffHeartBroken.BuffInstanceHeartBroken;
                    if (h == null) throw new McpException("spousetopic_force: no moodlet for the widow");
                    h.MissedSim = sFcrSims[2].SimDescription;
                    break;
                }
                case "couplesarefriends":
                {
                    FcrPeople(2);
                    FcrState(sFcrSims[0], sFcrSims[1], LongTermRelationshipTypes.Spouse);
                    break;
                }
                case "betrayedchase":
                {
                    FcrPeople(2);
                    FcrState(sFcrSims[0], sFcrSims[1], LongTermRelationshipTypes.Partner);
                    break;
                }
                case "jealouswalls":
                {
                    FcrPeople(3);
                    Sim inside = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutside && s.RabbitHoleCurrent == null) { inside = s; break; }
                    if (inside == null) throw new McpException("jealouswalls_force: nobody is indoors");
                    FcrBeside(sFcrSims[1], inside); FcrBeside(sFcrSims[2], inside);
                    sFcrSims[0].SetPosition(inside.LotCurrent.EntryPoint());
                    FcrState(sFcrSims[0], sFcrSims[1], LongTermRelationshipTypes.Partner);
                    FcrState(sFcrSims[1], sFcrSims[2], LongTermRelationshipTypes.Friend);
                    if (!sFcrSims[1].InteractionQueue.Add(FcrSocial("Chat", sFcrSims[1], sFcrSims[2]))) throw new McpException("jealouswalls_force: the social was refused");
                    break;
                }
            }
        }

        static void FcrTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcrSwitch[part];
            foreach (Sim s in sFcrSims) if (s != null && s.BuffManager.HasElement(BuffNames.Betrayed)) s.BuffManager.RemoveElement(BuffNames.Betrayed);
            switch (sw)
            {
                case "lonerspouse":
                {
                    GreyedOutTooltipCallback why = null;
                    InteractionTestResult own = SocialInteractionA.Definition.CanSocializeWith(null, sFcrSims[0], sFcrSims[1], true, ref why, false, false, false);
                    InteractionTestResult other = SocialInteractionA.Definition.CanSocializeWith(null, sFcrSims[0], sFcrSims[2], true, ref why, false, false, false);
                    sFcrBug = own == InteractionTestResult.Social_LonersMustBeFriends;
                    sFcrWhat = "a Loner may not talk to the own spouse by himself " + sFcrBug + ", a stranger is still refused " + (other == InteractionTestResult.Social_LonersMustBeFriends);
                    r["spouse"] = own.ToString(); r["stranger"] = other.ToString();
                    break;
                }
                case "spousetopic":
                {
                    GreyedOutTooltipCallback why = null;
                    bool spouse = SocialTest.TargetHatesTopic(sFcrSims[2], sFcrSims[0], new ActiveTopic("Funeral", sFcrSims[1].SimDescription, sFcrSims[2].SimDescription), false, ref why);
                    bool widow = SocialTest.TargetHatesTopic(sFcrSims[0], sFcrSims[1], new ActiveTopic("Funeral", sFcrSims[2].SimDescription, sFcrSims[0].SimDescription), false, ref why);
                    bool enemy = SocialTest.TargetHatesTopic(sFcrSims[1], sFcrSims[0], new ActiveTopic("Funeral", sFcrSims[2].SimDescription, sFcrSims[1].SimDescription), false, ref why);
                    sFcrBug = spouse || widow;
                    sFcrWhat = "praise of the own spouse counts as a topic he hates " + spouse + ", of the dead husband " + widow + ", of an enemy " + enemy;
                    break;
                }
                case "couplesarefriends":
                {
                    LongTermRelationship l = Relationship.Get(sFcrSims[0], sFcrSims[1], true).LTR;
                    l.SetLiking(50f); l.UpdateLiking(10f);
                    float plain = l.Liking - 50f;
                    FcrTrait(sFcrSims[0], TraitNames.Shy);
                    l.SetLiking(50f); l.UpdateLiking(10f);
                    float shy = l.Liking - 50f;
                    sFcrBug = shy < plain - 0.01f;
                    sFcrWhat = "a Shy Sim gets closer to the own spouse more slowly " + sFcrBug + " (" + shy.ToString("F1") + " instead of " + plain.ToString("F1") + ")";
                    break;
                }
                case "betrayedchase":
                {
                    Sim victim = sFcrSims[0], naughty = sFcrSims[1];
                    BuffBetrayed.AddBuff(victim, naughty.SimDescription, LongTermRelationshipTypes.Partner, Origin.FromRomanticBetrayal);
                    float first = victim.SocialComponent.ShortTermDesireToSocializeWith(naughty);
                    if (first <= 0f) throw new McpException("betrayedchase_force: the first betrayal did not count");
                    BuffBetrayed.AddBuff(victim, naughty.SimDescription, LongTermRelationshipTypes.Partner, Origin.FromRomanticBetrayal);  // the second one: the couple is over
                    float now = victim.SocialComponent.ShortTermDesireToSocializeWith(naughty);
                    sFcrBug = now > 0f;
                    sFcrWhat = "after the break-up he still wants to follow the ex " + sFcrBug + " (wish " + first.ToString("F0") + ", then " + now.ToString("F0") + "), the moodlet stays " + victim.BuffManager.HasElement(BuffNames.Betrayed);
                    break;
                }
                case "jealouswalls":
                {
                    Sim o = sFcrSims[0], who = sFcrSims[1];
                    if (who.CurrentInteraction == null) throw new McpException("jealouswalls_force: the social is not running yet");
                    if (o.RoomId == who.RoomId || o.CanSeeObject(who)) throw new McpException("jealouswalls_force: the partner can see it from there");
                    ReactionBroadcaster rb = new ReactionBroadcaster(who, Conversation.ReactToSocialParams, SocialComponent.ReactToJealousEventHigh);
                    try
                    {
                        InteractionInstance a = null;
                        SocialComponent.ReactToJealousEventHigh(o, rb);
                        bool wall = o.InteractionQueue.HasInteractionOfSocialActionKey("Accuse of Cheating", ref a);
                        o.InteractionQueue.CancelAllInteractions();
                        FcrBeside(o, who);
                        SocialComponent.ReactToJealousEventHigh(o, rb);
                        bool room = o.InteractionQueue.HasInteractionOfSocialActionKey("Accuse of Cheating", ref a);
                        sFcrBug = wall;
                        sFcrWhat = "the partner is jealous through a wall " + wall + ", in the same room " + room;
                        if (!room) sFcrBug = true;
                    }
                    finally { rb.Dispose(); }
                    break;
                }
            }
        }

        static string FcrRead(int part, out bool bug)
        {
            bug = sFcrBug;
            return sFcrWhat;
        }

        static void FcrUndo()
        {
            foreach (Sim s in sFcrSims) if (s != null && !s.HasBeenDestroyed) s.BuffManager.RemoveElement(BuffNames.HeartBroken);
            foreach (Sim s in sFcrSims) if (s != null && !s.HasBeenDestroyed && s.BuffManager.HasElement(BuffNames.Betrayed)) { s.BuffManager.RemoveElement(BuffNames.Betrayed); foreach (Sim x in sFcrSims) s.SocialComponent.RemoveShortTermDesireToSocializeWith(x != null ? x : s); }
            FcrBack();
            sFcrSet = false; sFcrBase = null;
        }
    }
}
