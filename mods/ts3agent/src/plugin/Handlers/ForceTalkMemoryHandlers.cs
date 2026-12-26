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
    // Forced repros for docs/10002 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs (one child is made for the test); undo takes traits and relationships back.
    public static partial class Handlers
    {
        static void RegisterForceTalkMemory()
        {
            Dispatcher.Register("traitlearned_force", delegate (Args a) { return FtmqRun(a, 0); });
            Dispatcher.Register("orderedmoodends_force", delegate (Args a) { return FtmqRun(a, 1); });
            Dispatcher.Register("wornjokes_force", delegate (Args a) { return FtmqRun(a, 2); });
            Dispatcher.Register("friendicon_force", delegate (Args a) { return FtmqRun(a, 3); });
            Dispatcher.Register("daylecture_force", delegate (Args a) { return FtmqRun(a, 4); });
            Dispatcher.Register("badtalkreact_force", delegate (Args a) { return FtmqRun(a, 5); });
            Dispatcher.Register("childleavestalk_force", delegate (Args a) { return FtmqRun(a, 6); });
        }

        static readonly string[] kFtmqSwitch = { "traitlearned", "orderedmoodends", "wornjokes", "friendicon", "daylecture", "badtalkreact", "childleavestalk" };
        static readonly int[] kFtmqWould = { 87120, 87123, 87126, 87129, 87132, 87135, 87138 };
        const BindingFlags kFtmqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtmqBase;
        static bool sFtmqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtmqPick(params Sim[] not)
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
        static T FtmqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFtmqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFtmqMade = new List<GameObject>();
        delegate void FtmqVoidFn();
        static object FtmqGet(object o, Type t, string f) { return t.GetField(f, kFtmqAll).GetValue(o); }
        static void FtmqSet(object o, Type t, string f, object v) { t.GetField(f, kFtmqAll).SetValue(o, v); }
        static Delegate FtmqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFtmqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FtmqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtmqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFtmqSims = new Sim[4];
        static readonly List<KeyValuePair<Sim, TraitNames>> sFtmqTraits = new List<KeyValuePair<Sim, TraitNames>>();
        static readonly List<KeyValuePair<Sim, TraitNames>> sFtmqMoved = new List<KeyValuePair<Sim, TraitNames>>();  // taken out to make room, back in the undo
        static bool sFtmqBug;
        static string sFtmqWhat;

        // Two or three NPCs from different families who are not related, without traits that change the test.
        // gets: the trait the first one is given by the test; nobody whose own traits exclude it.
        static void FtmqPeople(int n) { FtmqPeople(n, TraitNames.Unknown); }
        static void FtmqPeople(int n, TraitNames gets)
        {
            List<Sim> no = new List<Sim>();
            for (int i = 0; i < n; )
            {
                Sim s = FtmqPick(no.ToArray());
                no.Add(s);
                bool bad = s.TraitManager.HasAnyElement(TraitNames.Insane, TraitNames.NeverDull, TraitNames.Charismatic, TraitNames.GoodSenseOfHumor, TraitNames.StoneHearted, TraitNames.NoJealousy, TraitNames.SocialButterfly);
                bad |= s.TraitManager.HasAnyElement(TraitNames.Loner, TraitNames.Shy, TraitNames.MeanSpirited, TraitNames.Loser, TraitNames.HotHeaded, TraitNames.Neurotic);
                bad |= s.Conversation != null || s.BuffManager.HasAnyElement(BuffNames.Betrayed, BuffNames.CheeryCherry);
                Trait against;
                bad |= i == 0 && gets != TraitNames.Unknown && s.TraitManager.IsConflictingTrait(gets, out against);
                for (int j = 0; j < i; j++) bad |= sFtmqSims[j].Household == s.Household || sFtmqSims[j].Genealogy.IsBloodRelated(s.Genealogy);
                if (!bad) sFtmqSims[i++] = s;
            }
        }

        static void FtmqTrait(Sim s, TraitNames t)
        {
            if (s.TraitManager.HasElement(t)) return;
            if (s.TraitManager.TraitsMaxed())  // every town Sim has all his traits: one of them waits until the undo
                foreach (Trait x in new List<Trait>(s.TraitManager.List))
                {
                    if (!x.IsVisible || x.IsReward || x.AddListenerFunction != null || s.TraitManager.IsAcademicTrait(x.Guid)) continue;
                    s.TraitManager.RemoveElement(x.Guid);
                    sFtmqMoved.Add(new KeyValuePair<Sim, TraitNames>(s, x.Guid));
                    if (!s.TraitManager.TraitsMaxed()) break;
                }
            s.TraitManager.AddElement(t);
            if (!s.TraitManager.HasElement(t)) throw new McpException("the trait " + t + " was refused");
            sFtmqTraits.Add(new KeyValuePair<Sim, TraitNames>(s, t));
        }

        static void FtmqState(Sim a, Sim b, LongTermRelationshipTypes t)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.ForceChangeState(t);
            if (r.LTR.CurrentLTR != t) throw new McpException("the relationship did not become " + t);
        }

        static void FtmqBack()
        {
            foreach (KeyValuePair<Sim, TraitNames> t in sFtmqTraits) if (t.Key != null && !t.Key.HasBeenDestroyed) t.Key.TraitManager.RemoveElement(t.Value);
            sFtmqTraits.Clear();
            foreach (KeyValuePair<Sim, TraitNames> t in sFtmqMoved) if (t.Key != null && !t.Key.HasBeenDestroyed) t.Key.TraitManager.AddElement(t.Value);
            sFtmqMoved.Clear();
            for (int i = 0; i < 4; i++)
            {
                Sim s = sFtmqSims[i];
                if (s == null || s.HasBeenDestroyed) continue;
                if (s.Conversation != null) s.SocialComponent.LeaveConversation();
                s.InteractionQueue.CancelAllInteractions();
                for (int j = 0; j < i; j++) if (sFtmqSims[j] != null && !sFtmqSims[j].HasBeenDestroyed && Relationship.Get(s, sFtmqSims[j], false) != null) Relationship.Get(s, sFtmqSims[j], false).LTR.ForceChangeState(LongTermRelationshipTypes.Stranger);
            }
            for (int i = 0; i < 4; i++) sFtmqSims[i] = null;
            sFtmqWhat = null; sFtmqBug = false;
        }

        // The social as a click in the pie menu makes it.
        static InteractionInstance FtmqSocial(string key, Sim a, Sim b)
        {
            InteractionDefinition d = new SocialInteractionA.Definition(key, new string[0], null, false);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, b), a, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
            return d.CreateInstanceFromParameters(ref p);
        }

        static void FtmqBeside(Sim s, Sim at)
        {
            Vector3 v = at.Position, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref v, ref to)) throw new McpException("no room there");
            s.SetPosition(v); s.SetForward(to);
        }
        static Sim sFtmqKid;
        static void FtmqTalk(Sim a, Sim b) { if (!a.SocialComponent.JoinConversationWith(b)) throw new McpException("the two do not talk"); }

        static object FtmqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtmqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtmqUndo(); sFtmqSet = true; FtmqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtmqSet; FtmqUndo(); return r; }
            if (!sFtmqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 87140) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtmqBase = (int[])c.Clone(); FtmqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtmqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtmqWould[part];
            int would = c[ws] - sFtmqBase[ws], fixd = c[ws + 1] - sFtmqBase[ws + 1], err = c[ws + 2] - sFtmqBase[ws + 2];
            bool bug;
            string detail = FtmqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtmqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtmqSwitch[part];
            switch (sw)
            {
                case "traitlearned":
                {
                    FtmqPeople(2, TraitNames.MeanSpirited);
                    FtmqTrait(sFtmqSims[0], TraitNames.MeanSpirited);
                    break;
                }
                case "orderedmoodends":
                {
                    FtmqPeople(2);
                    FtmqBeside(sFtmqSims[1], sFtmqSims[0]);
                    break;
                }
                case "wornjokes":
                {
                    FtmqPeople(2);
                    FtmqState(sFtmqSims[0], sFtmqSims[1], LongTermRelationshipTypes.Friend);
                    break;
                }
                case "friendicon":
                {
                    FtmqPeople(2);
                    FtmqBeside(sFtmqSims[1], sFtmqSims[0]);
                    FtmqState(sFtmqSims[0], sFtmqSims[1], LongTermRelationshipTypes.DistantFriend);
                    Relationship.Get(sFtmqSims[0], sFtmqSims[1], true).LTR.SetLiking(39.9f);  // Friend starts at 40
                    break;
                }
                case "daylecture":
                {
                    FtmqPeople(1);
                    if (sFtmqSims[0].LotHome == null) throw new McpException("daylecture_force: the NPC has no home");
                    sFtmqSims[0].BuffManager.RemoveElement(BuffNames.CaughtAfterCurfew);
                    break;
                }
                case "badtalkreact":
                {
                    FtmqPeople(2, TraitNames.HotHeaded);
                    FtmqTrait(sFtmqSims[0], TraitNames.HotHeaded);
                    FtmqBeside(sFtmqSims[1], sFtmqSims[0]);
                    break;
                }
                case "childleavestalk":
                {
                    FtmqPeople(1, TraitNames.FamilyOriented);
                    FtmqTrait(sFtmqSims[0], TraitNames.FamilyOriented);
                    SimDescription kid = Genetics.MakeSim(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (kid == null) throw new McpException("childleavestalk_force: the game made no child");
                    kid.FirstName = "Test"; kid.LastName = sFtmqSims[0].LastName;
                    Household.NpcHousehold.Add(kid);
                    sFtmqKid = kid.Instantiate(sFtmqSims[0].Position);
                    FtmqBeside(sFtmqKid, sFtmqSims[0]);
                    break;
                }
            }
        }

        static void FtmqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtmqSwitch[part];
            switch (sw)
            {
                case "traitlearned":
                {
                    SimDescription mean = sFtmqSims[0].SimDescription, victim = sFtmqSims[1].SimDescription;
                    Relationship rel = Relationship.Get(sFtmqSims[0], sFtmqSims[1], true);
                    InformationLearnedAboutSim aboutVictim = rel.InformationAbout(victim), aboutMean = rel.InformationAbout(mean);
                    if (aboutMean.KnowsTrait(TraitNames.MeanSpirited)) throw new McpException("traitlearned_force: the two know each other too well");
                    aboutVictim.LearnTrait(TraitNames.MeanSpirited, victim, mean);  // EA's call after an insult
                    bool wrong = aboutVictim.KnowsTrait(TraitNames.MeanSpirited), right = aboutMean.KnowsTrait(TraitNames.MeanSpirited);
                    sFtmqBug = wrong || !right;
                    sFtmqWhat = "the insulted Sim is noted as Mean-Spirited " + wrong + ", the one who insults is " + right;
                    FieldInfo known = typeof(InformationLearnedAboutSim).GetField("TraitsKnown", kFtmqAll);
                    ((List<TraitNames>)known.GetValue(aboutVictim)).Remove(TraitNames.MeanSpirited);
                    ((List<TraitNames>)known.GetValue(aboutMean)).Remove(TraitNames.MeanSpirited);
                    break;
                }
                case "orderedmoodends":
                {
                    Sim a = sFtmqSims[0], b = sFtmqSims[1];
                    FtmqTalk(a, b);
                    a.SocialComponent.SetPlayerIntendedSocialCommodity(b, CommodityTypes.Insulting);  // the player ordered an insult
                    b.SocialComponent.LeaveConversation();
                    int kept = ((System.Collections.ICollection)typeof(SocialComponent).GetField("mPlayerIntendedSocialCommodityTypes", kFtmqAll).GetValue(a.SocialComponent)).Count;
                    a.SocialComponent.ClearPlayerIntendedSocialCommodity();
                    sFtmqBug = kept > 0;
                    sFtmqWhat = "the talk is over and he still wants to insult the other one " + sFtmqBug;
                    break;
                }
                case "wornjokes":
                {
                    Sim a = sFtmqSims[0], b = sFtmqSims[1];
                    Relationship rel = Relationship.Get(a, b, true);
                    FtmqSet(a.SocialComponent, typeof(SocialComponent), "mDesiredSocialCommodityType", CommodityTypes.Friendly);
                    a.SocialComponent.ClearActionMemory();
                    float fresh = a.SocialComponent.SocialScore(b, rel, "Tell Joke", null);
                    for (int i = 0; i < 20 && a.SocialComponent.GetNumChancesLeft("Tell Joke") > 0; i++) a.SocialComponent.RegisterActionPerformed("Tell Joke");
                    float worn = a.SocialComponent.SocialScore(b, rel, "Tell Joke", null);
                    FtmqSet(a.SocialComponent, typeof(SocialComponent), "mDesiredSocialCommodityType", CommodityTypes.Undefined);
                    a.SocialComponent.ClearActionMemory();
                    if (fresh <= 0f) throw new McpException("wornjokes_force: he would not tell a joke at all");
                    sFtmqBug = worn >= fresh;
                    sFtmqWhat = "a joke that has worn out is as good as a new one " + sFtmqBug + " (" + worn.ToString("F2") + " and " + fresh.ToString("F2") + ")";
                    break;
                }
                case "friendicon":
                {
                    Sim a = sFtmqSims[0];
                    if (!a.InteractionQueue.Add(FtmqSocial("Chat", a, sFtmqSims[1]))) throw new McpException("friendicon_force: the social was refused");
                    break;
                }
                case "daylecture":
                {
                    Sim s = sFtmqSims[0];
                    SocialCallback.OnTeenLectured(s, s, "Lecture Teen", null, null);  // it is 10 in the morning
                    sFtmqBug = s.BuffManager.HasElement(BuffNames.CaughtAfterCurfew);
                    sFtmqWhat = "a lecture at 10 in the morning gives the curfew moodlet " + sFtmqBug + ", he is sent home " + (s.InteractionQueue.Count > 0);
                    s.BuffManager.RemoveElement(BuffNames.CaughtAfterCurfew);
                    break;
                }
                case "badtalkreact":
                {
                    Sim a = sFtmqSims[0], b = sFtmqSims[1];
                    FtmqTalk(a, b);
                    a.EnterSocializingPosture(b);
                    Relationship.Get(a, b, true).STC.Update(b, a, CommodityTypes.Insulting, 100f);
                    if (!Relationship.Get(a, b, true).STC.InNegativeContext) throw new McpException("badtalkreact_force: they do not quarrel");
                    a.InteractionQueue.CancelAllInteractions();
                    a.SocialComponent.LeaveConversation();
                    sFtmqBug = !a.InteractionQueue.HasInteractionOfType(ReactionInteraction.Singleton);
                    sFtmqWhat = "a hot-headed Sim walks away from a quarrel without a word " + sFtmqBug;
                    // a second quarrel with a more important order waiting: no reaction, and no error counted
                    if (ModOn("badtalkreact") != true) break;
                    a.InteractionQueue.CancelAllInteractions();
                    FtmqTalk(a, b);
                    a.EnterSocializingPosture(b);
                    Relationship.Get(a, b, true).STC.Update(b, a, CommodityTypes.Insulting, 100f);  // the end of the first talk took the quarrel away
                    if (!Relationship.Get(a, b, true).STC.InNegativeContext) throw new McpException("badtalkreact_force: they do not quarrel again");
                    a.InteractionQueue.CancelAllInteractions();
                    a.InteractionQueue.Add(GoInsideLot.Singleton.CreateInstance(a.LotHome ?? a.LotCurrent, a, new InteractionPriority(InteractionPriorityLevel.High), true, true));
                    int waits = a.InteractionQueue.Count;
                    if (waits == 0) throw new McpException("badtalkreact_force: the important order was refused");
                    a.SocialComponent.LeaveConversation();
                    sFtmqWhat += "; with an important order waiting (" + waits + ") he reacts " + a.InteractionQueue.HasInteractionOfType(ReactionInteraction.Singleton);
                    break;
                }
                case "childleavestalk":
                {
                    Sim a = sFtmqSims[0];
                    if (!a.Motives.HasMotive(CommodityKind.TraitFamilyOriented)) throw new McpException("childleavestalk_force: the parent has no such need");
                    FtmqTalk(a, sFtmqKid);
                    a.Motives.SetValue(CommodityKind.TraitFamilyOriented, -50f);
                    sFtmqKid.SocialComponent.LeaveConversation();
                    float v = a.Motives.GetValue(CommodityKind.TraitFamilyOriented);
                    sFtmqBug = v < 0f;
                    sFtmqWhat = "the talk with the child did the parent no good " + sFtmqBug + " (need at " + v.ToString("F0") + ")";
                    break;
                }
            }
        }

        static string FtmqRead(int part, out bool bug)
        {
            if (part == 3)
            {
                Sim s = sFtmqSims[0];
                LongTermRelationshipTypes now = Relationship.GetLongTermRelationship(s, sFtmqSims[1]);
                if (now != LongTermRelationshipTypes.Friend) throw new McpException("friendicon_force: the talk is not over, or they did not become friends (" + now + ")");
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                sFtmqBug = c[87130] == sFtmqBase[87130];
                sFtmqWhat = "two Sims became friends and nothing was shown " + sFtmqBug;
            }
            bug = sFtmqBug;
            return sFtmqWhat;
        }

        static void FtmqUndo()
        {
            if (sFtmqKid != null && !sFtmqKid.HasBeenDestroyed)
            {
                SimDescription d = sFtmqKid.SimDescription;
                if (sFtmqKid.Conversation != null) sFtmqKid.SocialComponent.LeaveConversation();
                sFtmqKid.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFtmqKid = null;
            FtmqBack();
            sFtmqSet = false; sFtmqBase = null;
        }
    }
}
