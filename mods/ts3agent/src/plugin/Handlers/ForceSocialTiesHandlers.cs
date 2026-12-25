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
            Dispatcher.Register("romanceingroup_force", delegate (Args a) { return FctRun(a, 0); });
            Dispatcher.Register("burglarfreecop_force", delegate (Args a) { return FctRun(a, 1); });
            Dispatcher.Register("divorcewitness_force", delegate (Args a) { return FctRun(a, 2); });
            Dispatcher.Register("askbreakupabroad_force", delegate (Args a) { return FctRun(a, 3); });
            Dispatcher.Register("dramaticpartner_force", delegate (Args a) { return FctRun(a, 4); });
            Dispatcher.Register("almamaternone_force", delegate (Args a) { return FctRun(a, 5); });
        }

        static readonly string[] kFctSwitch = { "romanceingroup", "burglarfreecop", "divorcewitness", "askbreakupabroad", "dramaticpartner", "almamaternone" };
        static readonly int[] kFctWould = { 89060, 89063, 89066, 89069, 89072, 89075 };
        const BindingFlags kFctAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFctBase;
        static bool sFctSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FctPick(params Sim[] not) { return FctPickIf(false, not); }
        static Sim FctPickIf(bool single, params Sim[] not)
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
        static T FctObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFctMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFctMade = new List<GameObject>();
        delegate void FctVoidFn();
        static object FctGet(object o, Type t, string f) { return t.GetField(f, kFctAll).GetValue(o); }
        static void FctSet(object o, Type t, string f, object v) { t.GetField(f, kFctAll).SetValue(o, v); }
        static Delegate FctFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFctAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FctMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFctAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FctCb(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);
        // One of EA's callbacks, called the way the game does (a delegate made at the call, so the hook is met).
        static void FctCall(string name, Sim a, Sim b, string social, InteractionInstance i)
        {
            MethodInfo m = typeof(SocialCallback).GetMethod(name, kFctAll);
            if (m == null) throw new McpException("SocialCallback." + name + " not found");
            ((FctCb)Delegate.CreateDelegate(typeof(FctCb), m))(a, b, social, null, i);  // bind-ok: static
        }

        static SocialInteractionA FctSocial(string key, Sim a, Sim b)
        {
            SocialInteractionA s = new SocialInteractionA.Definition(key, new string[0], null, false).CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (s == null) throw new McpException("no such social: " + key);
            return s;
        }
        delegate void FctListFn(List<Sim> l);
        static readonly Sim[] sFctSims = new Sim[3];
        static readonly Vector3[] sFctBack = new Vector3[3];
        static readonly bool[] sFctMoved = new bool[3];
        static readonly string[] sFctSchool = new string[2];
        static readonly List<MiniSimDescription> sFctOld = new List<MiniSimDescription>();
        static readonly List<ulong> sFctMate = new List<ulong>();
        static Dictionary<ulong, MiniSimDescription> sFctMinis;
        static bool sFctBug;
        static string sFctWhat;

        // Beside the first Sim; undo puts him back.
        static void FctNear(Sim s, float metres)
        {
            int n = Array.IndexOf(sFctSims, s);
            sFctBack[n] = s.Position; sFctMoved[n] = true;
            Vector3 p = sFctSims[0].Position;
            p.x += metres;
            s.SetPosition(p);
        }

        static object FctRun(Args a, int part)
        {
            RequireLive();
            string sw = kFctSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FctUndo(); sFctSet = true; FctSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFctSet; FctUndo(); return r; }
            if (!sFctSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 89077) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFctBase = (int[])c.Clone(); FctTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFctBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFctWould[part];
            int would = c[ws] - sFctBase[ws], fixd = c[ws + 1] - sFctBase[ws + 1], err = c[ws + 2] - sFctBase[ws + 2];
            bool bug;
            string detail = FctRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FctSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFctSwitch[part];
            switch (sw)
            {
                case "romanceingroup":
                {
                    sFctSims[0] = FctPick(); sFctSims[1] = FctPick(sFctSims);

                    sFctSims[2] = FctPick(sFctSims);
                    FctNear(sFctSims[1], 1.5f); FctNear(sFctSims[2], -1.5f);
                    break;
                }
                case "burglarfreecop":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s.InWorld && s.IsHuman && !s.IsSelectable && s.LotHome != null && s.SimDescription.YoungAdultOrAbove && s.Service == null) { sFctSims[0] = s; break; }
                    if (sFctSims[0] == null) throw new McpException("no adult NPC with a home");
                    sFctSims[1] = FctPick(sFctSims);
                    sFctSims[2] = FctPick(sFctSims);
                    if (Police.Instance == null) throw new McpException("no police in this world");
                    break;
                }
                case "divorcewitness":
                {
                    sFctSims[0] = FctPick(); sFctSims[1] = FctPick(sFctSims);
                    FctNear(sFctSims[1], 2f);
                    break;
                }
                case "askbreakupabroad":
                {
                    sFctSims[1] = FctPickIf(true, sFctSims);  // nobody in town may be his partner, else EA takes its other branch
                    sFctSims[0] = FctPick(sFctSims);
                    sFctSims[2] = FctPick(sFctSims);
                    sFctMinis = (Dictionary<ulong, MiniSimDescription>)typeof(MiniSimDescription).GetField("sMiniSims", kFctAll).GetValue(null);
                    if (sFctMinis == null) { sFctMinis = new Dictionary<ulong, MiniSimDescription>(); typeof(MiniSimDescription).GetField("sMiniSims", kFctAll).SetValue(null, sFctMinis); }
                    foreach (Sim s in sFctSims)
                    {
                        MiniSimDescription d;
                        sFctMinis.TryGetValue(s.SimDescription.SimDescriptionId, out d);
                        sFctOld.Add(d);
                        sFctMate.Add(d != null ? d.PartnerSimDescriptionId : 0uL);
                    }
                    MiniSimDescription.AddMiniSim(sFctSims[1].SimDescription);
                    MiniSimDescription.AddMiniSim(sFctSims[2].SimDescription);
                    sFctMinis.Remove(sFctSims[0].SimDescription.SimDescriptionId);
                    break;
                }
                case "dramaticpartner":
                {
                    sFctSims[0] = FctPick(); sFctSims[1] = FctPick(sFctSims);
                    break;
                }
                case "almamaternone":
                {
                    sFctSims[0] = FctPick(); sFctSims[1] = FctPick(sFctSims);

                    for (int n = 0; n < 2; n++) { sFctSchool[n] = sFctSims[n].SimDescription.AlmaMaterName; sFctSims[n].SimDescription.AlmaMaterName = ""; }
                    break;
                }
            }
        }

        static void FctTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFctSwitch[part];
            switch (sw)
            {
                case "romanceingroup":
                {
                    Sim a = sFctSims[0], b = sFctSims[1], c = sFctSims[2];
                    a.SocialComponent.StartSocializingWith(c);  // the bystander joins first and is asked first
                    b.SocialComponent.SetConversation(a.Conversation);
                    a.Conversation.AddSim(b);
                    a.BuffManager.AddElement(BuffNames.ImminentRomance, Origin.FromSpell);
                    BuffInstance charm = a.BuffManager.GetElement(BuffNames.ImminentRomance);
                    if (charm == null) throw new McpException("no love charm (the pack is not installed)");
                    charm.SetTargetSim(a.SimDescription);
                    SocialRule rule = a.Conversation.UpdateOnSelectingInteraction(a, b, false, "First Kiss", null, null, new Dictionary<Sim, SocialRule>());
                    bool yes = rule != null && rule.RHS != null && rule.RHS.STEffectCommodity == CommodityTypes.Amorous;
                    sFctBug = !yes;
                    sFctWhat = "a charmed Sim kisses somebody in a talk of three, the kiss is accepted " + yes;
                    break;
                }
                case "burglarfreecop":
                {
                    Sim a = sFctSims[0], burglar = sFctSims[1], cop = sFctSims[2];
                    Dictionary<ulong, List<Sim>> lots = (Dictionary<ulong, List<Sim>>)FctGet(Police.Instance, typeof(Service), "mSimsAssignedToLots");
                    List<Sim> was;
                    bool had = lots.TryGetValue(a.LotHome.LotId, out was);
                    List<Sim> now = new List<Sim>();
                    now.Add(cop);
                    lots[a.LotHome.LotId] = now;  // he stands for the officer who came to this house
                    try { FctCall("OnSetBurglarFree", a, burglar, "Set Burglar Free", null); }
                    finally { if (had) lots[a.LotHome.LotId] = was; else lots.Remove(a.LotHome.LotId); }
                    bool third = false;
                    ShortTermContext con = Relationship.GetSTC(a, cop);
                    if (con == null) throw new McpException("the Sim and the officer have no relationship");
                    foreach (Dictionary<SimDescription, float> d in ((Dictionary<CommodityTypes, Dictionary<SimDescription, float>>)FctGet(con, typeof(ShortTermContext), "mAsymmetricStcProgress")).Values) third |= d.ContainsKey(burglar.SimDescription);
                    sFctBug = third;
                    sFctWhat = "a burglar was set free, he is part of what the Sim and the officer think of each other " + third;
                    break;
                }
                case "divorcewitness":
                {
                    MethodInfo m = typeof(SocialCallback).GetMethod("ReactToDivorce", kFctAll);
                    if (m == null) throw new McpException("SocialCallback.ReactToDivorce not found");
                    List<Sim> one = new List<Sim>();
                    one.Add(sFctSims[0]);  // the other spouse is not in town
                    bool stopped = false;
                    try { ((FctListFn)Delegate.CreateDelegate(typeof(FctListFn), m))(one); }  // bind-ok: static
                    catch (ArgumentException) { stopped = true; }
                    sFctBug = stopped;
                    sFctWhat = "a divorce with one spouse in town and somebody beside him, it stops with an error " + stopped;
                    break;
                }
                case "askbreakupabroad":
                {
                    MiniSimDescription own = MiniSimDescription.Find(sFctSims[1].SimDescription.SimDescriptionId), partner = MiniSimDescription.Find(sFctSims[2].SimDescription.SimDescriptionId);
                    if (own == null || partner == null) throw new McpException("no travel records");
                    own.PartnerSimDescriptionId = sFctSims[2].SimDescription.SimDescriptionId;
                    partner.PartnerSimDescriptionId = sFctSims[1].SimDescription.SimDescriptionId;
                    bool stopped = false;
                    try { FctCall("BreakUpRequestSucceded", sFctSims[0], sFctSims[1], "Ask to Break up With", null); }
                    catch (NullReferenceException) { stopped = true; }
                    sFctBug = stopped || own.PartnerId != 0uL;
                    sFctWhat = "asked to leave a partner in another world, they are apart " + !sFctBug;
                    break;
                }
                case "dramaticpartner":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    // SIMULATED: he has the trait for this one call. AddElement refuses it without a word when his trait slots are full.
                    int seen = c[89072], was = c[89073];
                    TraitManager t = sFctSims[1].TraitManager;
                    System.Collections.IDictionary values = FctGet(t, typeof(TraitManager), "mValues") as System.Collections.IDictionary;
                    Trait data = TraitManager.GetTraitFromDictionary(TraitNames.Dramatic);
                    if (values == null || data == null) throw new McpException("the list of traits or the trait was not found");
                    bool own = t.HasElement(TraitNames.Dramatic);
                    if (!own) values.Add((ulong)TraitNames.Dramatic, data);
                    try
                    {
                        if (!sFctSims[1].HasTrait(TraitNames.Dramatic)) throw new McpException("the trait was not added");
                        FctCall("OnKiss", sFctSims[0], sFctSims[1], "First Kiss", FctSocial("First Kiss", sFctSims[0], sFctSims[1]));
                    }
                    finally { if (!own) values.Remove((ulong)TraitNames.Dramatic); }
                    sFctSims[0].InteractionQueue.CancelAllInteractions(); sFctSims[1].InteractionQueue.CancelAllInteractions();
                    if (c[89072] == seen && c[89073] == was) throw new McpException("EA's crying of joy never came to the hook");
                    sFctBug = c[89073] == was;
                    sFctWhat = "the first kiss of a dramatic Sim, he cries of joy at himself " + sFctBug;
                    break;
                }
                case "almamaternone":
                {
                    Relationship t = Relationship.Get(sFctSims[0], sFctSims[1], true);
                    float was = t.LTR.Liking;
                    FctCall("LearnTargetAlmaMater", sFctSims[0], sFctSims[1], "Ask about Alma Mater", null);
                    sFctBug = t.LTR.Liking > was;
                    t.LTR.SetLiking(was);
                    sFctWhat = "two Sims without a school talk about it, they get the bonus for the same school " + sFctBug;
                    break;
                }
            }
        }

        static string FctRead(int part, out bool bug)
        {
            bug = sFctBug;
            return sFctWhat;
        }

        static void FctUndo()
        {
            for (int n = 0; n < 3; n++)
            {
                Sim s = sFctSims[n];
                if (s == null || s.HasBeenDestroyed) continue;
                if (s.Conversation != null) s.SocialComponent.LeaveConversation();
                s.BuffManager.RemoveElement(BuffNames.ImminentRomance);
                if (sFctMoved[n]) { s.InteractionQueue.CancelAllInteractions(); s.SetPosition(sFctBack[n]); }
                if (n < 2 && sFctSchool[n] != null) s.SimDescription.AlmaMaterName = sFctSchool[n];
                if (n < sFctOld.Count) { if (sFctOld[n] != null) sFctMinis[s.SimDescription.SimDescriptionId] = sFctOld[n]; else sFctMinis.Remove(s.SimDescription.SimDescriptionId); }
            }
            for (int n = 0; n < sFctOld.Count; n++) if (sFctOld[n] != null) sFctOld[n].PartnerSimDescriptionId = sFctMate[n];
            sFctOld.Clear(); sFctMate.Clear(); sFctMinis = null;
            for (int n = 0; n < 3; n++) { sFctSims[n] = null; sFctMoved[n] = false; }
            sFctSchool[0] = null; sFctSchool[1] = null;
            sFctWhat = null; sFctBug = false;
            sFctSet = false; sFctBase = null;
        }
    }
}
