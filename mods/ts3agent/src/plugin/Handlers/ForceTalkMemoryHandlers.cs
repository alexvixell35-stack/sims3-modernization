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
            Dispatcher.Register("traitlearned_force", delegate (Args a) { return FtmRun(a, 0); });
            Dispatcher.Register("orderedmoodends_force", delegate (Args a) { return FtmRun(a, 1); });
            Dispatcher.Register("wornjokes_force", delegate (Args a) { return FtmRun(a, 2); });
            Dispatcher.Register("friendicon_force", delegate (Args a) { return FtmRun(a, 3); });
            Dispatcher.Register("daylecture_force", delegate (Args a) { return FtmRun(a, 4); });
            Dispatcher.Register("badtalkreact_force", delegate (Args a) { return FtmRun(a, 5); });
            Dispatcher.Register("childleavestalk_force", delegate (Args a) { return FtmRun(a, 6); });
        }

        static readonly string[] kFtmSwitch = { "traitlearned", "orderedmoodends", "wornjokes", "friendicon", "daylecture", "badtalkreact", "childleavestalk" };
        static readonly int[] kFtmWould = { 87120, 87123, 87126, 87129, 87132, 87135, 87138 };
        const BindingFlags kFtmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtmBase;
        static bool sFtmSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtmPick(params Sim[] not)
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
        static T FtmObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFtmMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFtmMade = new List<GameObject>();
        delegate void FtmVoidFn();
        static object FtmGet(object o, Type t, string f) { return t.GetField(f, kFtmAll).GetValue(o); }
        static void FtmSet(object o, Type t, string f, object v) { t.GetField(f, kFtmAll).SetValue(o, v); }
        static Delegate FtmFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFtmAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FtmMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtmAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFtmSims = new Sim[4];
        static readonly List<KeyValuePair<Sim, TraitNames>> sFtmTraits = new List<KeyValuePair<Sim, TraitNames>>();
        static bool sFtmBug;
        static string sFtmWhat;

        // Two or three NPCs from different families who are not related, without traits that change the test.
        static void FtmPeople(int n)
        {
            List<Sim> no = new List<Sim>();
            for (int i = 0; i < n; )
            {
                Sim s = FtmPick(no.ToArray());
                no.Add(s);
                bool bad = s.TraitManager.HasAnyElement(TraitNames.Insane, TraitNames.NeverDull, TraitNames.Charismatic, TraitNames.GoodSenseOfHumor, TraitNames.StoneHearted, TraitNames.NoJealousy, TraitNames.SocialButterfly);
                bad |= s.TraitManager.HasAnyElement(TraitNames.Loner, TraitNames.Shy, TraitNames.MeanSpirited, TraitNames.Loser, TraitNames.HotHeaded, TraitNames.Neurotic);
                bad |= s.Conversation != null || s.BuffManager.HasAnyElement(BuffNames.Betrayed, BuffNames.CheeryCherry);
                for (int j = 0; j < i; j++) bad |= sFtmSims[j].Household == s.Household || sFtmSims[j].Genealogy.IsBloodRelated(s.Genealogy);
                if (!bad) sFtmSims[i++] = s;
            }
        }

        static void FtmTrait(Sim s, TraitNames t)
        {
            if (s.TraitManager.HasElement(t)) return;
            s.TraitManager.AddElement(t);
            if (!s.TraitManager.HasElement(t)) throw new McpException("the trait " + t + " was refused");
            sFtmTraits.Add(new KeyValuePair<Sim, TraitNames>(s, t));
        }

        static void FtmState(Sim a, Sim b, LongTermRelationshipTypes t)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.ForceChangeState(t);
            if (r.LTR.CurrentLTR != t) throw new McpException("the relationship did not become " + t);
        }

        static void FtmBack()
        {
            foreach (KeyValuePair<Sim, TraitNames> t in sFtmTraits) if (t.Key != null && !t.Key.HasBeenDestroyed) t.Key.TraitManager.RemoveElement(t.Value);
            sFtmTraits.Clear();
            for (int i = 0; i < 4; i++)
            {
                Sim s = sFtmSims[i];
                if (s == null || s.HasBeenDestroyed) continue;
                if (s.Conversation != null) s.SocialComponent.LeaveConversation();
                s.InteractionQueue.CancelAllInteractions();
                for (int j = 0; j < i; j++) if (sFtmSims[j] != null && !sFtmSims[j].HasBeenDestroyed && Relationship.Get(s, sFtmSims[j], false) != null) Relationship.Get(s, sFtmSims[j], false).LTR.ForceChangeState(LongTermRelationshipTypes.Stranger);
            }
            for (int i = 0; i < 4; i++) sFtmSims[i] = null;
            sFtmWhat = null; sFtmBug = false;
        }

        // The social as a click in the pie menu makes it.
        static InteractionInstance FtmSocial(string key, Sim a, Sim b)
        {
            InteractionDefinition d = new SocialInteractionA.Definition(key, new string[0], null, false);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, b), a, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
            return d.CreateInstanceFromParameters(ref p);
        }

        static void FtmBeside(Sim s, Sim at)
        {
            Vector3 v = at.Position, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref v, ref to)) throw new McpException("no room there");
            s.SetPosition(v); s.SetForward(to);
        }
        static Sim sFtmKid;
        static void FtmTalk(Sim a, Sim b) { if (!a.SocialComponent.JoinConversationWith(b)) throw new McpException("the two do not talk"); }

        static object FtmRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtmUndo(); sFtmSet = true; FtmSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtmSet; FtmUndo(); return r; }
            if (!sFtmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 87140) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtmBase = (int[])c.Clone(); FtmTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtmWould[part];
            int would = c[ws] - sFtmBase[ws], fixd = c[ws + 1] - sFtmBase[ws + 1], err = c[ws + 2] - sFtmBase[ws + 2];
            bool bug;
            string detail = FtmRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtmSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtmSwitch[part];
            switch (sw)
            {
                case "traitlearned":
                {
                    FtmPeople(2);
                    FtmTrait(sFtmSims[0], TraitNames.MeanSpirited);
                    break;
                }
                case "orderedmoodends":
                {
                    FtmPeople(2);
                    FtmBeside(sFtmSims[1], sFtmSims[0]);
                    break;
                }
                case "wornjokes":
                {
                    FtmPeople(2);
                    FtmState(sFtmSims[0], sFtmSims[1], LongTermRelationshipTypes.Friend);
                    break;
                }
                case "friendicon":
                {
                    FtmPeople(2);
                    FtmBeside(sFtmSims[1], sFtmSims[0]);
                    FtmState(sFtmSims[0], sFtmSims[1], LongTermRelationshipTypes.DistantFriend);
                    Relationship.Get(sFtmSims[0], sFtmSims[1], true).LTR.SetLiking(39.9f);  // Friend starts at 40
                    break;
                }
                case "daylecture":
                {
                    FtmPeople(1);
                    if (sFtmSims[0].LotHome == null) throw new McpException("daylecture_force: the NPC has no home");
                    sFtmSims[0].BuffManager.RemoveElement(BuffNames.CaughtAfterCurfew);
                    break;
                }
                case "badtalkreact":
                {
                    FtmPeople(2);
                    FtmTrait(sFtmSims[0], TraitNames.HotHeaded);
                    FtmBeside(sFtmSims[1], sFtmSims[0]);
                    break;
                }
                case "childleavestalk":
                {
                    FtmPeople(1);
                    FtmTrait(sFtmSims[0], TraitNames.FamilyOriented);
                    SimDescription kid = Genetics.MakeSim(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (kid == null) throw new McpException("childleavestalk_force: the game made no child");
                    kid.FirstName = "Test"; kid.LastName = sFtmSims[0].LastName;
                    Household.NpcHousehold.Add(kid);
                    sFtmKid = kid.Instantiate(sFtmSims[0].Position);
                    FtmBeside(sFtmKid, sFtmSims[0]);
                    break;
                }
            }
        }

        static void FtmTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtmSwitch[part];
            switch (sw)
            {
                case "traitlearned":
                {
                    SimDescription mean = sFtmSims[0].SimDescription, victim = sFtmSims[1].SimDescription;
                    Relationship rel = Relationship.Get(sFtmSims[0], sFtmSims[1], true);
                    InformationLearnedAboutSim aboutVictim = rel.InformationAbout(victim), aboutMean = rel.InformationAbout(mean);
                    if (aboutMean.KnowsTrait(TraitNames.MeanSpirited)) throw new McpException("traitlearned_force: the two know each other too well");
                    aboutVictim.LearnTrait(TraitNames.MeanSpirited, victim, mean);  // EA's call after an insult
                    bool wrong = aboutVictim.KnowsTrait(TraitNames.MeanSpirited), right = aboutMean.KnowsTrait(TraitNames.MeanSpirited);
                    sFtmBug = wrong || !right;
                    sFtmWhat = "the insulted Sim is noted as Mean-Spirited " + wrong + ", the one who insults is " + right;
                    FieldInfo known = typeof(InformationLearnedAboutSim).GetField("TraitsKnown", kFtmAll);
                    ((List<TraitNames>)known.GetValue(aboutVictim)).Remove(TraitNames.MeanSpirited);
                    ((List<TraitNames>)known.GetValue(aboutMean)).Remove(TraitNames.MeanSpirited);
                    break;
                }
                case "orderedmoodends":
                {
                    Sim a = sFtmSims[0], b = sFtmSims[1];
                    FtmTalk(a, b);
                    a.SocialComponent.SetPlayerIntendedSocialCommodity(b, CommodityTypes.Insulting);  // the player ordered an insult
                    b.SocialComponent.LeaveConversation();
                    int kept = ((System.Collections.ICollection)typeof(SocialComponent).GetField("mPlayerIntendedSocialCommodityTypes", kFtmAll).GetValue(a.SocialComponent)).Count;
                    a.SocialComponent.ClearPlayerIntendedSocialCommodity();
                    sFtmBug = kept > 0;
                    sFtmWhat = "the talk is over and he still wants to insult the other one " + sFtmBug;
                    break;
                }
                case "wornjokes":
                {
                    Sim a = sFtmSims[0], b = sFtmSims[1];
                    Relationship rel = Relationship.Get(a, b, true);
                    FtmSet(a.SocialComponent, typeof(SocialComponent), "mDesiredSocialCommodityType", CommodityTypes.Friendly);
                    a.SocialComponent.ClearActionMemory();
                    float fresh = a.SocialComponent.SocialScore(b, rel, "Tell Joke", null);
                    for (int i = 0; i < 20 && a.SocialComponent.GetNumChancesLeft("Tell Joke") > 0; i++) a.SocialComponent.RegisterActionPerformed("Tell Joke");
                    float worn = a.SocialComponent.SocialScore(b, rel, "Tell Joke", null);
                    FtmSet(a.SocialComponent, typeof(SocialComponent), "mDesiredSocialCommodityType", CommodityTypes.Undefined);
                    a.SocialComponent.ClearActionMemory();
                    if (fresh <= 0f) throw new McpException("wornjokes_force: he would not tell a joke at all");
                    sFtmBug = worn >= fresh;
                    sFtmWhat = "a joke that has worn out is as good as a new one " + sFtmBug + " (" + worn.ToString("F2") + " and " + fresh.ToString("F2") + ")";
                    break;
                }
                case "friendicon":
                {
                    Sim a = sFtmSims[0];
                    if (!a.InteractionQueue.Add(FtmSocial("Chat", a, sFtmSims[1]))) throw new McpException("friendicon_force: the social was refused");
                    break;
                }
                case "daylecture":
                {
                    Sim s = sFtmSims[0];
                    SocialCallback.OnTeenLectured(s, s, "Lecture Teen", null, null);  // it is 10 in the morning
                    sFtmBug = s.BuffManager.HasElement(BuffNames.CaughtAfterCurfew);
                    sFtmWhat = "a lecture at 10 in the morning gives the curfew moodlet " + sFtmBug + ", he is sent home " + (s.InteractionQueue.Count > 0);
                    s.BuffManager.RemoveElement(BuffNames.CaughtAfterCurfew);
                    break;
                }
                case "badtalkreact":
                {
                    Sim a = sFtmSims[0], b = sFtmSims[1];
                    FtmTalk(a, b);
                    a.EnterSocializingPosture(b);
                    Relationship.Get(a, b, true).STC.Update(b, a, CommodityTypes.Insulting, 100f);
                    if (!Relationship.Get(a, b, true).STC.InNegativeContext) throw new McpException("badtalkreact_force: they do not quarrel");
                    a.InteractionQueue.CancelAllInteractions();
                    a.SocialComponent.LeaveConversation();
                    sFtmBug = !a.InteractionQueue.HasInteractionOfType(ReactionInteraction.Singleton);
                    sFtmWhat = "a hot-headed Sim walks away from a quarrel without a word " + sFtmBug;
                    break;
                }
                case "childleavestalk":
                {
                    Sim a = sFtmSims[0];
                    if (!a.Motives.HasMotive(CommodityKind.TraitFamilyOriented)) throw new McpException("childleavestalk_force: the parent has no such need");
                    FtmTalk(a, sFtmKid);
                    a.Motives.SetValue(CommodityKind.TraitFamilyOriented, -50f);
                    sFtmKid.SocialComponent.LeaveConversation();
                    float v = a.Motives.GetValue(CommodityKind.TraitFamilyOriented);
                    sFtmBug = v < 0f;
                    sFtmWhat = "the talk with the child did the parent no good " + sFtmBug + " (need at " + v.ToString("F0") + ")";
                    break;
                }
            }
        }

        static string FtmRead(int part, out bool bug)
        {
            if (part == 3)
            {
                Sim s = sFtmSims[0];
                LongTermRelationshipTypes now = Relationship.GetLongTermRelationship(s, sFtmSims[1]);
                if (now != LongTermRelationshipTypes.Friend) throw new McpException("friendicon_force: the talk is not over, or they did not become friends (" + now + ")");
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                sFtmBug = c[87130] == sFtmBase[87130];
                sFtmWhat = "two Sims became friends and nothing was shown " + sFtmBug;
            }
            bug = sFtmBug;
            return sFtmWhat;
        }

        static void FtmUndo()
        {
            if (sFtmKid != null && !sFtmKid.HasBeenDestroyed)
            {
                SimDescription d = sFtmKid.SimDescription;
                if (sFtmKid.Conversation != null) sFtmKid.SocialComponent.LeaveConversation();
                sFtmKid.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFtmKid = null;
            FtmBack();
            sFtmSet = false; sFtmBase = null;
        }
    }
}
