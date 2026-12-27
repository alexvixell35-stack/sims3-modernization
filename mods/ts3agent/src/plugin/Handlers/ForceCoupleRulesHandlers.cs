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
            Dispatcher.Register("lonerspouse_force", delegate (Args a) { return FcrqRun(a, 0); });
            Dispatcher.Register("spousetopic_force", delegate (Args a) { return FcrqRun(a, 1); });
            Dispatcher.Register("couplesarefriends_force", delegate (Args a) { return FcrqRun(a, 2); });
            Dispatcher.Register("betrayedchase_force", delegate (Args a) { return FcrqRun(a, 3); });
            Dispatcher.Register("jealouswalls_force", delegate (Args a) { return FcrqRun(a, 4); });
        }

        static readonly string[] kFcrqSwitch = { "lonerspouse", "spousetopic", "couplesarefriends", "betrayedchase", "jealouswalls" };
        static readonly int[] kFcrqWould = { 87060, 87063, 87066, 87069, 87072 };
        const BindingFlags kFcrqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcrqBase;
        static bool sFcrqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcrqPick(params Sim[] not)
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
        static T FcrqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcrqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcrqMade = new List<GameObject>();
        delegate void FcrqVoidFn();
        static object FcrqGet(object o, Type t, string f) { return t.GetField(f, kFcrqAll).GetValue(o); }
        static void FcrqSet(object o, Type t, string f, object v) { t.GetField(f, kFcrqAll).SetValue(o, v); }
        static Delegate FcrqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcrqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcrqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcrqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFcrqSims = new Sim[4];
        static readonly List<KeyValuePair<Sim, TraitNames>> sFcrqTraits = new List<KeyValuePair<Sim, TraitNames>>();
        static readonly List<KeyValuePair<Sim, TraitNames>> sFcrqGone = new List<KeyValuePair<Sim, TraitNames>>();
        static bool sFcrqBug;
        static string sFcrqWhat;
        static Vector3 sFcrqRoomAt; static int sFcrqRoom;  // jealouswalls: a room to stand in

        // Two or three NPCs from different families who are not related, without traits that change the test.
        static void FcrqPeople(int n)
        {
            List<Sim> no = new List<Sim>();
            bool free = true;  // first only Sims without work or school; when too few are about, the others too
            for (int i = 0; i < n; )
            {
                Sim s;
                try { s = FcrqPick(no.ToArray()); }
                catch (McpException)
                {
                    if (!free) throw;
                    free = false;
                    no.Clear();
                    for (int j = 0; j < i; j++) no.Add(sFcrqSims[j]);
                    continue;
                }
                no.Add(s);
                bool bad = s.TraitManager.HasAnyElement(TraitNames.Insane, TraitNames.NeverDull, TraitNames.Charismatic, TraitNames.GoodSenseOfHumor, TraitNames.StoneHearted, TraitNames.NoJealousy, TraitNames.SocialButterfly);
                bad |= s.TraitManager.HasAnyElement(TraitNames.Loner, TraitNames.Shy, TraitNames.MeanSpirited, TraitNames.Loser, TraitNames.HotHeaded, TraitNames.Neurotic);
                bad |= free && (s.Occupation != null || s.SimDescription.CareerManager.School != null);  // work and school call him away in the middle of a test
                bad |= s.Conversation != null || s.BuffManager.HasAnyElement(BuffNames.Betrayed, BuffNames.CheeryCherry);
                for (int j = 0; j < i; j++) bad |= sFcrqSims[j].Household == s.Household || sFcrqSims[j].Genealogy.IsBloodRelated(s.Genealogy);
                if (!bad) sFcrqSims[i++] = s;
            }
        }

        static void FcrqTrait(Sim s, TraitNames t)
        {
            if (s.TraitManager.HasElement(t)) return;
            Trait clash;
            for (int n = 0; n < 6 && s.TraitManager.IsConflictingTrait(t, out clash) && clash != null; n++)  // the game refuses a trait beside its opposite ...
            {
                s.TraitManager.RemoveElement(clash.Guid);
                sFcrqGone.Add(new KeyValuePair<Sim, TraitNames>(s, clash.Guid));
            }
            for (int n = 0; n < 6 && s.TraitManager.TraitsMaxed(); n++)  // ... and when all slots are full; both come back at undo
            {
                Trait out1 = null;
                foreach (Trait o in s.TraitManager.List) if (o != null && o.IsVisible) { out1 = o; break; }
                if (out1 == null) break;
                TraitNames g = out1.Guid; s.TraitManager.RemoveElement(g); sFcrqGone.Add(new KeyValuePair<Sim, TraitNames>(s, g));
            }
            s.TraitManager.AddElement(t);
            if (!s.TraitManager.HasElement(t)) throw new McpException("the trait " + t + " was refused");
            sFcrqTraits.Add(new KeyValuePair<Sim, TraitNames>(s, t));
        }

        static void FcrqState(Sim a, Sim b, LongTermRelationshipTypes t)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.ForceChangeState(t);
            if (r.LTR.CurrentLTR != t) throw new McpException("the relationship did not become " + t);
        }

        static void FcrqBack()
        {
            foreach (KeyValuePair<Sim, TraitNames> t in sFcrqTraits) if (t.Key != null && !t.Key.HasBeenDestroyed) t.Key.TraitManager.RemoveElement(t.Value);
            sFcrqTraits.Clear();
            foreach (KeyValuePair<Sim, TraitNames> t in sFcrqGone) if (t.Key != null && !t.Key.HasBeenDestroyed) t.Key.TraitManager.AddElement(t.Value);
            sFcrqGone.Clear();
            for (int i = 0; i < 4; i++)
            {
                Sim s = sFcrqSims[i];
                if (s == null || s.HasBeenDestroyed) continue;
                if (s.Conversation != null) s.SocialComponent.LeaveConversation();
                s.InteractionQueue.CancelAllInteractions();
                for (int j = 0; j < i; j++) if (sFcrqSims[j] != null && !sFcrqSims[j].HasBeenDestroyed && Relationship.Get(s, sFcrqSims[j], false) != null) Relationship.Get(s, sFcrqSims[j], false).LTR.ForceChangeState(LongTermRelationshipTypes.Stranger);
            }
            for (int i = 0; i < 4; i++) sFcrqSims[i] = null;
            sFcrqWhat = null; sFcrqBug = false;
        }

        // The social as a click in the pie menu makes it.
        static InteractionInstance FcrqSocial(string key, Sim a, Sim b)
        {
            InteractionDefinition d = new SocialInteractionA.Definition(key, new string[0], null, false);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, b), a, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
            return d.CreateInstanceFromParameters(ref p);
        }

        static void FcrqBeside(Sim s, Sim at)
        {
            Vector3 v = at.Position, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref v, ref to)) throw new McpException("no room there");
            s.SetPosition(v); s.SetForward(to);
        }

        static object FcrqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcrqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcrqUndo(); sFcrqSet = true; FcrqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcrqSet; FcrqUndo(); return r; }
            if (!sFcrqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 87074) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcrqBase = (int[])c.Clone(); FcrqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcrqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcrqWould[part];
            int would = c[ws] - sFcrqBase[ws], fixd = c[ws + 1] - sFcrqBase[ws + 1], err = c[ws + 2] - sFcrqBase[ws + 2];
            bool bug;
            string detail = FcrqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcrqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcrqSwitch[part];
            switch (sw)
            {
                case "lonerspouse":
                {
                    FcrqPeople(3);
                    FcrqTrait(sFcrqSims[0], TraitNames.Loner);
                    FcrqState(sFcrqSims[0], sFcrqSims[1], LongTermRelationshipTypes.Spouse);
                    FcrqState(sFcrqSims[0], sFcrqSims[2], LongTermRelationshipTypes.Acquaintance);
                    break;
                }
                case "spousetopic":
                {
                    FcrqPeople(3);
                    FcrqState(sFcrqSims[0], sFcrqSims[1], LongTermRelationshipTypes.Spouse);
                    FcrqState(sFcrqSims[0], sFcrqSims[2], LongTermRelationshipTypes.Enemy);
                    FcrqState(sFcrqSims[1], sFcrqSims[2], LongTermRelationshipTypes.ExSpouse);  // what a death makes of a marriage
                    sFcrqSims[1].BuffManager.AddElement(BuffNames.HeartBroken, Origin.FromWitnessingDeath);
                    BuffHeartBroken.BuffInstanceHeartBroken h = sFcrqSims[1].BuffManager.GetElement(BuffNames.HeartBroken) as BuffHeartBroken.BuffInstanceHeartBroken;
                    if (h == null) throw new McpException("spousetopic_force: no moodlet for the widow");
                    h.MissedSim = sFcrqSims[2].SimDescription;
                    break;
                }
                case "couplesarefriends":
                {
                    FcrqPeople(2);
                    FcrqState(sFcrqSims[0], sFcrqSims[1], LongTermRelationshipTypes.Spouse);
                    break;
                }
                case "betrayedchase":
                {
                    FcrqPeople(2);
                    FcrqState(sFcrqSims[0], sFcrqSims[1], LongTermRelationshipTypes.Partner);
                    break;
                }
                case "jealouswalls":
                {
                    FcrqPeople(3);
                    Sim inside = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutside && s.RabbitHoleCurrent == null) { inside = s; break; }
                    if (inside == null) throw new McpException("jealouswalls_force: nobody is indoors");
                    sFcrqRoomAt = inside.PositionOnFloor; sFcrqRoom = inside.RoomId;
                    for (int i = 1; i < 3; i++)
                    {
                        Vector3 at, to;
                        World.FindGoodLocationParams p = new World.FindGoodLocationParams(inside.PositionOnFloor);
                        p.RequiredRoomID = inside.RoomId;
                        if (!GlobalFunctions.FindGoodLocation(sFcrqSims[i], p, out at, out to)) throw new McpException("jealouswalls_force: no room for two next to " + inside.FullName);
                        sFcrqSims[i].SetPosition(at); sFcrqSims[i].SetForward(to);
                    }
                    foreach (Sim s in sFcrqSims) if (s != null) s.GreetSimOnLot(inside.LotCurrent);  // a guest who is not asked in goes out again
                    sFcrqSims[0].SetPosition(inside.LotCurrent.EntryPoint());
                    FcrqState(sFcrqSims[0], sFcrqSims[1], LongTermRelationshipTypes.Partner);
                    FcrqState(sFcrqSims[1], sFcrqSims[2], LongTermRelationshipTypes.Friend);
                    if (!sFcrqSims[1].InteractionQueue.Add(FcrqSocial("Chat", sFcrqSims[1], sFcrqSims[2]))) throw new McpException("jealouswalls_force: the social was refused, no couple is ready yet");  // asked again: other Sims are chosen
                    break;
                }
            }
        }

        static void FcrqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcrqSwitch[part];
            foreach (Sim s in sFcrqSims)
                if (s != null && (s.HasBeenDestroyed || s.BuffManager == null || s.InteractionQueue == null))
                {
                    FcrqUndo(); sFcrqSet = true; FcrqSetup(part, r);
                    throw new McpException(sw + "_force: a Sim was taken out of the world; others are chosen, not ready yet");
                }
            foreach (Sim s in sFcrqSims) if (s != null && s.BuffManager.HasElement(BuffNames.Betrayed)) s.BuffManager.RemoveElement(BuffNames.Betrayed);
            switch (sw)
            {
                case "lonerspouse":
                {
                    FcrqBack(); FcrqSetup(part, r);  // in the same moment as the question: a townsperson can lose the body between two steps
                    GreyedOutTooltipCallback why = null;
                    InteractionTestResult own = SocialInteractionA.Definition.CanSocializeWith(null, sFcrqSims[0], sFcrqSims[1], true, ref why, false, false, false);
                    InteractionTestResult other = SocialInteractionA.Definition.CanSocializeWith(null, sFcrqSims[0], sFcrqSims[2], true, ref why, false, false, false);
                    sFcrqBug = own == InteractionTestResult.Social_LonersMustBeFriends;
                    sFcrqWhat = "a Loner may not talk to the own spouse by himself " + sFcrqBug + ", a stranger is still refused " + (other == InteractionTestResult.Social_LonersMustBeFriends);
                    r["spouse"] = own.ToString(); r["stranger"] = other.ToString();
                    break;
                }
                case "spousetopic":
                {
                    GreyedOutTooltipCallback why = null;
                    bool spouse = SocialTest.TargetHatesTopic(sFcrqSims[2], sFcrqSims[0], new ActiveTopic("Funeral", sFcrqSims[1].SimDescription, sFcrqSims[2].SimDescription), false, ref why);
                    bool widow = SocialTest.TargetHatesTopic(sFcrqSims[0], sFcrqSims[1], new ActiveTopic("Funeral", sFcrqSims[2].SimDescription, sFcrqSims[0].SimDescription), false, ref why);
                    bool enemy = SocialTest.TargetHatesTopic(sFcrqSims[1], sFcrqSims[0], new ActiveTopic("Funeral", sFcrqSims[2].SimDescription, sFcrqSims[1].SimDescription), false, ref why);
                    sFcrqBug = spouse || widow;
                    sFcrqWhat = "praise of the own spouse counts as a topic he hates " + spouse + ", of the dead husband " + widow + ", of an enemy " + enemy;
                    break;
                }
                case "couplesarefriends":
                {
                    LongTermRelationship l = Relationship.Get(sFcrqSims[0], sFcrqSims[1], true).LTR;
                    l.SetLiking(50f); l.UpdateLiking(10f);
                    float plain = l.Liking - 50f;
                    FcrqTrait(sFcrqSims[0], TraitNames.Shy);
                    l.SetLiking(50f); l.UpdateLiking(10f);
                    float shy = l.Liking - 50f;
                    sFcrqBug = shy < plain - 0.01f;
                    sFcrqWhat = "a Shy Sim gets closer to the own spouse more slowly " + sFcrqBug + " (" + shy.ToString("F1") + " instead of " + plain.ToString("F1") + ")";
                    break;
                }
                case "betrayedchase":
                {
                    Sim victim = sFcrqSims[0], naughty = sFcrqSims[1];
                    BuffBetrayed.AddBuff(victim, naughty.SimDescription, LongTermRelationshipTypes.Partner, Origin.FromRomanticBetrayal);
                    float first = victim.SocialComponent.ShortTermDesireToSocializeWith(naughty);
                    if (first <= 0f) throw new McpException("betrayedchase_force: the first betrayal did not count");
                    BuffBetrayed.AddBuff(victim, naughty.SimDescription, LongTermRelationshipTypes.Partner, Origin.FromRomanticBetrayal);  // the second one: the couple is over
                    float now = victim.SocialComponent.ShortTermDesireToSocializeWith(naughty);
                    sFcrqBug = now > 0f;
                    sFcrqWhat = "after the break-up he still wants to follow the ex " + sFcrqBug + " (wish " + first.ToString("F0") + ", then " + now.ToString("F0") + "), the moodlet stays " + victim.BuffManager.HasElement(BuffNames.Betrayed);
                    break;
                }
                case "jealouswalls":
                {
                    Sim o = sFcrqSims[0], who = sFcrqSims[1];
                    if (who.CurrentInteraction == null || !(who.CurrentInteraction.Target is Sim))
                    {
                        string now = who.CurrentInteraction == null ? "nothing" : who.CurrentInteraction.GetType().Name;
                        if (who.InteractionQueue.Count == 0)  // the last one is over or was dropped: once more
                        {
                            sFcrqSims[2].InteractionQueue.CancelAllInteractions();
                            FcrqBeside(sFcrqSims[2], who);
                            now += ", asked again " + who.InteractionQueue.Add(FcrqSocial("Chat", who, sFcrqSims[2]));
                        }
                        throw new McpException("jealouswalls_force: the social is not running yet: " + now + ", the other does " + (sFcrqSims[2].CurrentInteraction == null ? "nothing" : sFcrqSims[2].CurrentInteraction.GetType().Name));
                    }
                    if (who.IsOutside && o.IsOutside)  // they walked out to talk: he goes in, a wall is between them all the same
                    {
                        Vector3 at, to;
                        World.FindGoodLocationParams p = new World.FindGoodLocationParams(sFcrqRoomAt);
                        p.RequiredRoomID = sFcrqRoom;
                        if (!GlobalFunctions.FindGoodLocation(o, p, out at, out to)) throw new McpException("jealouswalls_force: no room for the partner indoors");
                        o.InteractionQueue.CancelAllInteractions();
                        o.SetPosition(at);
                        throw new McpException("jealouswalls_force: the couple went outside, the partner is not in the room yet");
                    }
                    string step = "turn";
                    ReactionBroadcaster rb = null;
                    try
                    {
                    Vector3 away = o.Position - who.Position;
                    away.y = 0f;
                    o.SetForward(away.Normalize());  // he looks the other way
                    step = "sight";
                    if (o.RoomId == who.RoomId || o.CanSeeObject(who)) throw new McpException("jealouswalls_force: the partner can see it from there: rooms " + o.RoomId + " and " + who.RoomId + ", outside " + who.IsOutside);
                    step = "broadcaster";
                    rb = new ReactionBroadcaster(who, Conversation.ReactToSocialParams, SocialComponent.ReactToJealousEventHigh);
                        InteractionInstance a = null;
                        step = "through the wall";
                        SocialComponent.ReactToJealousEventHigh(o, rb);
                        bool wall = o.InteractionQueue.HasInteractionOfSocialActionKey("Accuse of Cheating", ref a);
                        o.InteractionQueue.CancelAllInteractions();
                        step = "in the same room";
                        Vector3 was = o.Position;
                        FcrqBeside(o, who);
                        Vector3 toward = who.Position - o.Position;
                        toward.y = 0f;
                        o.SetForward(toward.Normalize());
                        SocialComponent.ReactToJealousEventHigh(o, rb);
                        bool room = o.InteractionQueue.HasInteractionOfSocialActionKey("Accuse of Cheating", ref a);
                        sFcrqBug = wall;
                        if (!room)  // EA refused the accusation for another reason, so the answer through the wall says nothing
                        {
                            InteractionInstance t = new SocialInteractionA.Definition("Accuse of Cheating", new string[0], null, false).CreateInstance(who, o, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false);
                            string why = "test " + t.Test() + ", rooms " + o.RoomId + " and " + who.RoomId + ", queue " + o.InteractionQueue.Count + ", betrayed " + o.BuffManager.HasElement(BuffNames.Betrayed) + ", he does " + (who.CurrentInteraction == null ? "nothing" : who.CurrentInteraction.GetType().Name) + ", talks " + (who.Conversation != null);
                            o.SetPosition(was);
                            try { rb.Dispose(); } catch (NullReferenceException) { }
                            throw new McpException("jealouswalls_force: he does not accuse them in the same room yet (" + why + ")");
                        }
                        step = "text";
                        sFcrqWhat = "the partner is jealous through a wall " + wall + ", in the same room " + room + " (they are " + Relationship.Get(o, who, true).LTR.CurrentLTR + ", he " + (who.CurrentInteraction == null ? "does nothing" : "does " + who.CurrentInteraction.GetType().Name) + ")";
                    }
                    catch (NullReferenceException e) { throw new McpException("jealouswalls_force: null " + step + ": " + e.StackTrace); }
                    if (rb != null) { try { rb.Dispose(); } catch (NullReferenceException e) { sFcrqWhat += "; the broadcaster's end threw " + e.StackTrace; } }
                    break;
                }
            }
        }

        static string FcrqRead(int part, out bool bug)
        {
            bug = sFcrqBug;
            return sFcrqWhat;
        }

        static void FcrqUndo()
        {
            foreach (Sim s in sFcrqSims) if (s != null && !s.HasBeenDestroyed) s.BuffManager.RemoveElement(BuffNames.HeartBroken);
            foreach (Sim s in sFcrqSims) if (s != null && !s.HasBeenDestroyed && s.BuffManager.HasElement(BuffNames.Betrayed)) { s.BuffManager.RemoveElement(BuffNames.Betrayed); foreach (Sim x in sFcrqSims) s.SocialComponent.RemoveShortTermDesireToSocializeWith(x != null ? x : s); }
            FcrqBack();
            sFcrqSet = false; sFcrqBase = null;
        }
    }
}
