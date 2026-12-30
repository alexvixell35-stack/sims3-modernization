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
using Sims3.Gameplay.Services;

namespace Ts3Agent
{
    // Forced repros for docs/10202 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // NPCs only. The travel records, schools and traits that a step changes are put back by undo.
    public static partial class Handlers
    {
        static void RegisterForceSocialTies()
        {
            Dispatcher.Register("romanceingroup_force", delegate (Args a) { return FctcrqRun(a, 0); });
            Dispatcher.Register("burglarfreecop_force", delegate (Args a) { return FctcrqRun(a, 1); });
            Dispatcher.Register("divorcewitness_force", delegate (Args a) { return FctcrqRun(a, 2); });
            Dispatcher.Register("askbreakupabroad_force", delegate (Args a) { return FctcrqRun(a, 3); });
            Dispatcher.Register("dramaticpartner_force", delegate (Args a) { return FctcrqRun(a, 4); });
            Dispatcher.Register("almamaternone_force", delegate (Args a) { return FctcrqRun(a, 5); });
        }

        static readonly string[] kFctcrqSwitch = { "romanceingroup", "burglarfreecop", "divorcewitness", "askbreakupabroad", "dramaticpartner", "almamaternone" };
        static readonly int[] kFctcrqWould = { 89060, 89063, 89066, 89069, 89072, 89075 };
        const BindingFlags kFctcrqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFctcrqBase;
        static bool sFctcrqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FctcrqPick(params Sim[] not) { return FctcrqPickIf(false, not); }
        static Sim FctcrqPickIf(bool single, params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && (!single || s.Partner == null))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FctcrqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFctcrqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFctcrqMade = new List<GameObject>();
        delegate void FctcrqVoidFn();
        static object FctcrqGet(object o, Type t, string f) { return t.GetField(f, kFctcrqAll).GetValue(o); }
        static void FctcrqSet(object o, Type t, string f, object v) { t.GetField(f, kFctcrqAll).SetValue(o, v); }
        static Delegate FctcrqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFctcrqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FctcrqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFctcrqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FctcrqCb(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);
        // One of EA's callbacks, called the way the game does (a delegate made at the call, so the hook is met).
        static void FctcrqCall(string name, Sim a, Sim b, string social, InteractionInstance i)
        {
            MethodInfo m = typeof(SocialCallback).GetMethod(name, kFctcrqAll);
            if (m == null) throw new McpException("SocialCallback." + name + " not found");
            ((FctcrqCb)Delegate.CreateDelegate(typeof(FctcrqCb), m))(a, b, social, null, i);  // bind-ok: static
        }

        static SocialInteractionA FctcrqSocial(string key, Sim a, Sim b)
        {
            SocialInteractionA s = new SocialInteractionA.Definition(key, new string[0], null, false).CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (s == null) throw new McpException("no such social: " + key);
            return s;
        }
        delegate void FctcrqListFn(List<Sim> l);
        static readonly Sim[] sFctcrqSims = new Sim[3];
        static readonly Vector3[] sFctcrqBack = new Vector3[3];
        static readonly bool[] sFctcrqMoved = new bool[3];
        static readonly string[] sFctcrqSchool = new string[2];
        static readonly List<MiniSimDescription> sFctcrqOld = new List<MiniSimDescription>();
        static readonly List<ulong> sFctcrqMate = new List<ulong>();
        static Dictionary<ulong, MiniSimDescription> sFctcrqMinis;
        static bool sFctcrqBug;
        static string sFctcrqWhat;

        // Beside the first Sim; undo puts him back.
        static void FctcrqNear(Sim s, float metres)
        {
            int n = Array.IndexOf(sFctcrqSims, s);
            sFctcrqBack[n] = s.Position; sFctcrqMoved[n] = true;
            Vector3 p = sFctcrqSims[0].Position;
            p.x += metres;
            s.SetPosition(p);
        }

        static object FctcrqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFctcrqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FctcrqUndo(); sFctcrqSet = true; FctcrqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFctcrqSet; FctcrqUndo(); return r; }
            if (!sFctcrqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 89077) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFctcrqBase = (int[])c.Clone(); FctcrqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFctcrqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFctcrqWould[part];
            int would = c[ws] - sFctcrqBase[ws], fixd = c[ws + 1] - sFctcrqBase[ws + 1], err = c[ws + 2] - sFctcrqBase[ws + 2];
            bool bug;
            string detail = FctcrqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FctcrqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFctcrqSwitch[part];
            switch (sw)
            {
                case "romanceingroup":
                {
                    sFctcrqSims[0] = FctcrqPick(); sFctcrqSims[1] = FctcrqPick(sFctcrqSims);

                    sFctcrqSims[2] = FctcrqPick(sFctcrqSims);
                    FctcrqNear(sFctcrqSims[1], 1.5f); FctcrqNear(sFctcrqSims[2], -1.5f);
                    break;
                }
                case "burglarfreecop":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s.InWorld && s.IsHuman && !s.IsSelectable && s.LotHome != null && s.SimDescription.YoungAdultOrAbove && s.Service == null) { sFctcrqSims[0] = s; break; }
                    if (sFctcrqSims[0] == null) throw new McpException("no adult NPC with a home");
                    sFctcrqSims[1] = FctcrqPick(sFctcrqSims);
                    sFctcrqSims[2] = FctcrqPick(sFctcrqSims);
                    if (Police.Instance == null) throw new McpException("no police in this world");
                    break;
                }
                case "divorcewitness":
                {
                    sFctcrqSims[0] = FctcrqPick(); sFctcrqSims[1] = FctcrqPick(sFctcrqSims);
                    FctcrqNear(sFctcrqSims[1], 2f);
                    break;
                }
                case "askbreakupabroad":
                {
                    sFctcrqSims[1] = FctcrqPickIf(true, sFctcrqSims);  // nobody in town may be his partner, else EA takes its other branch
                    sFctcrqSims[0] = FctcrqPick(sFctcrqSims);
                    sFctcrqSims[2] = FctcrqPick(sFctcrqSims);
                    sFctcrqMinis = (Dictionary<ulong, MiniSimDescription>)typeof(MiniSimDescription).GetField("sMiniSims", kFctcrqAll).GetValue(null);
                    if (sFctcrqMinis == null) { sFctcrqMinis = new Dictionary<ulong, MiniSimDescription>(); typeof(MiniSimDescription).GetField("sMiniSims", kFctcrqAll).SetValue(null, sFctcrqMinis); }
                    foreach (Sim s in sFctcrqSims)
                    {
                        MiniSimDescription d;
                        sFctcrqMinis.TryGetValue(s.SimDescription.SimDescriptionId, out d);
                        sFctcrqOld.Add(d);
                        sFctcrqMate.Add(d != null ? d.PartnerSimDescriptionId : 0uL);
                    }
                    MiniSimDescription.AddMiniSim(sFctcrqSims[1].SimDescription);
                    MiniSimDescription.AddMiniSim(sFctcrqSims[2].SimDescription);
                    sFctcrqMinis.Remove(sFctcrqSims[0].SimDescription.SimDescriptionId);
                    break;
                }
                case "dramaticpartner":
                {
                    sFctcrqSims[0] = FctcrqPick(); sFctcrqSims[1] = FctcrqPick(sFctcrqSims);
                    break;
                }
                case "almamaternone":
                {
                    sFctcrqSims[0] = FctcrqPick(); sFctcrqSims[1] = FctcrqPick(sFctcrqSims);

                    for (int n = 0; n < 2; n++) { sFctcrqSchool[n] = sFctcrqSims[n].SimDescription.AlmaMaterName; sFctcrqSims[n].SimDescription.AlmaMaterName = ""; }
                    break;
                }
            }
        }

        static void FctcrqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFctcrqSwitch[part];
            switch (sw)
            {
                case "romanceingroup":
                {
                    Sim a = sFctcrqSims[0], b = sFctcrqSims[1], c = sFctcrqSims[2];
                    a.SocialComponent.StartSocializingWith(c);  // the bystander joins first and is asked first
                    b.SocialComponent.SetConversation(a.Conversation);
                    a.Conversation.AddSim(b);
                    a.BuffManager.AddElement(BuffNames.ImminentRomance, Origin.FromSpell);
                    BuffInstance charm = a.BuffManager.GetElement(BuffNames.ImminentRomance);
                    if (charm == null) throw new McpException("no love charm (the pack is not installed)");
                    charm.SetTargetSim(a.SimDescription);
                    SocialRule rule = a.Conversation.UpdateOnSelectingInteraction(a, b, false, "First Kiss", null, null, new Dictionary<Sim, SocialRule>());
                    bool yes = rule != null && rule.RHS != null && rule.RHS.STEffectCommodity == CommodityTypes.Amorous;
                    sFctcrqBug = !yes;
                    sFctcrqWhat = "a charmed Sim kisses somebody in a talk of three, the kiss is accepted " + yes;
                    break;
                }
                case "burglarfreecop":
                {
                    Sim a = sFctcrqSims[0], burglar = sFctcrqSims[1], cop = sFctcrqSims[2];
                    Dictionary<ulong, List<Sim>> lots = (Dictionary<ulong, List<Sim>>)FctcrqGet(Police.Instance, typeof(Service), "mSimsAssignedToLots");
                    List<Sim> was;
                    bool had = lots.TryGetValue(a.LotHome.LotId, out was);
                    List<Sim> now = new List<Sim>();
                    now.Add(cop);
                    lots[a.LotHome.LotId] = now;  // he stands for the officer who came to this house
                    try { FctcrqCall("OnSetBurglarFree", a, burglar, "Set Burglar Free", null); }
                    finally { if (had) lots[a.LotHome.LotId] = was; else lots.Remove(a.LotHome.LotId); }
                    bool third = false;
                    ShortTermContext con = Relationship.GetSTC(a, cop);
                    if (con == null) throw new McpException("the Sim and the officer have no relationship");
                    foreach (Dictionary<SimDescription, float> d in ((Dictionary<CommodityTypes, Dictionary<SimDescription, float>>)FctcrqGet(con, typeof(ShortTermContext), "mAsymmetricStcProgress")).Values) third |= d.ContainsKey(burglar.SimDescription);
                    sFctcrqBug = third;
                    sFctcrqWhat = "a burglar was set free, he is part of what the Sim and the officer think of each other " + third;
                    break;
                }
                case "divorcewitness":
                {
                    MethodInfo m = typeof(SocialCallback).GetMethod("ReactToDivorce", kFctcrqAll);
                    if (m == null) throw new McpException("SocialCallback.ReactToDivorce not found");
                    List<Sim> one = new List<Sim>();
                    one.Add(sFctcrqSims[0]);  // the other spouse is not in town
                    bool stopped = false;
                    try { ((FctcrqListFn)Delegate.CreateDelegate(typeof(FctcrqListFn), m))(one); }  // bind-ok: static
                    catch (ArgumentException) { stopped = true; }
                    sFctcrqBug = stopped;
                    sFctcrqWhat = "a divorce with one spouse in town and somebody beside him, it stops with an error " + stopped;
                    break;
                }
                case "askbreakupabroad":
                {
                    MiniSimDescription own = MiniSimDescription.Find(sFctcrqSims[1].SimDescription.SimDescriptionId), partner = MiniSimDescription.Find(sFctcrqSims[2].SimDescription.SimDescriptionId);
                    if (own == null || partner == null) throw new McpException("no travel records");
                    own.PartnerSimDescriptionId = sFctcrqSims[2].SimDescription.SimDescriptionId;
                    partner.PartnerSimDescriptionId = sFctcrqSims[1].SimDescription.SimDescriptionId;
                    bool stopped = false;
                    try { FctcrqCall("BreakUpRequestSucceded", sFctcrqSims[0], sFctcrqSims[1], "Ask to Break up With", null); }
                    catch (NullReferenceException) { stopped = true; }
                    sFctcrqBug = stopped || own.PartnerId != 0uL;
                    sFctcrqWhat = "asked to leave a partner in another world, they are apart " + !sFctcrqBug;
                    break;
                }
                case "dramaticpartner":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    // SIMULATED: he has the trait for this one call. AddElement refuses it without a word when his trait slots are full.
                    int seen = c[89072], was = c[89073];
                    TraitManager t = sFctcrqSims[1].TraitManager;
                    System.Collections.IDictionary values = FctcrqGet(t, typeof(TraitManager), "mValues") as System.Collections.IDictionary;
                    Trait data = TraitManager.GetTraitFromDictionary(TraitNames.Dramatic);
                    if (values == null || data == null) throw new McpException("the list of traits or the trait was not found");
                    bool own = t.HasElement(TraitNames.Dramatic);
                    if (!own) values.Add((ulong)TraitNames.Dramatic, data);
                    try
                    {
                        if (!sFctcrqSims[1].HasTrait(TraitNames.Dramatic)) throw new McpException("the trait was not added");
                        FctcrqCall("OnKiss", sFctcrqSims[0], sFctcrqSims[1], "First Kiss", FctcrqSocial("First Kiss", sFctcrqSims[0], sFctcrqSims[1]));
                    }
                    finally { if (!own) values.Remove((ulong)TraitNames.Dramatic); }
                    sFctcrqSims[0].InteractionQueue.CancelAllInteractions(); sFctcrqSims[1].InteractionQueue.CancelAllInteractions();
                    if (c[89072] == seen && c[89073] == was) throw new McpException("EA's crying of joy never came to the hook");
                    sFctcrqBug = c[89073] == was;
                    sFctcrqWhat = "the first kiss of a dramatic Sim, he cries of joy at himself " + sFctcrqBug;
                    break;
                }
                case "almamaternone":
                {
                    Relationship t = Relationship.Get(sFctcrqSims[0], sFctcrqSims[1], true);
                    float was = t.LTR.Liking;
                    FctcrqCall("LearnTargetAlmaMater", sFctcrqSims[0], sFctcrqSims[1], "Ask about Alma Mater", null);
                    sFctcrqBug = t.LTR.Liking > was;
                    t.LTR.SetLiking(was);
                    sFctcrqWhat = "two Sims without a school talk about it, they get the bonus for the same school " + sFctcrqBug;
                    break;
                }
            }
        }

        static string FctcrqRead(int part, out bool bug)
        {
            bug = sFctcrqBug;
            return sFctcrqWhat;
        }

        static void FctcrqUndo()
        {
            for (int n = 0; n < 3; n++)
            {
                Sim s = sFctcrqSims[n];
                if (s == null || s.HasBeenDestroyed) continue;
                if (s.Conversation != null) s.SocialComponent.LeaveConversation();
                s.BuffManager.RemoveElement(BuffNames.ImminentRomance);
                if (sFctcrqMoved[n]) { s.InteractionQueue.CancelAllInteractions(); s.SetPosition(sFctcrqBack[n]); }
                if (n < 2 && sFctcrqSchool[n] != null) s.SimDescription.AlmaMaterName = sFctcrqSchool[n];
                if (n < sFctcrqOld.Count) { if (sFctcrqOld[n] != null) sFctcrqMinis[s.SimDescription.SimDescriptionId] = sFctcrqOld[n]; else sFctcrqMinis.Remove(s.SimDescription.SimDescriptionId); }
            }
            for (int n = 0; n < sFctcrqOld.Count; n++) if (sFctcrqOld[n] != null) sFctcrqOld[n].PartnerSimDescriptionId = sFctcrqMate[n];
            sFctcrqOld.Clear(); sFctcrqMate.Clear(); sFctcrqMinis = null;
            for (int n = 0; n < 3; n++) { sFctcrqSims[n] = null; sFctcrqMoved[n] = false; }
            sFctcrqSchool[0] = null; sFctcrqSchool[1] = null;
            sFctcrqWhat = null; sFctcrqBug = false;
            sFctcrqSet = false; sFctcrqBase = null;
        }
    }
}
