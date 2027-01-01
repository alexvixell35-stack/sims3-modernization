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
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Agent
{
    // Forced repros for docs/8402 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sim is an NPC, statue and storm are made for the test, the record gets its holder back. Nothing of the player's
    // household is touched.
    public static partial class Handlers
    {
        static void RegisterForceTimeTravelFixes()
        {
            Dispatcher.Register("portalimmuneeach_force", delegate (Args a) { return FttRun(a, 0); });
            Dispatcher.Register("embracingdone_force", delegate (Args a) { return FttRun(a, 1); });
            Dispatcher.Register("statueproxyload_force", delegate (Args a) { return FttRun(a, 2); });
            Dispatcher.Register("statueholdergone_force", delegate (Args a) { return FttRun(a, 3); });
            Dispatcher.Register("stormjigleak_force", delegate (Args a) { return FttRun(a, 4); });
        }

        static readonly string[] kFttSwitch = { "portalimmuneeach", "embracingdone", "statueproxyload", "statueholdergone", "stormjigleak" };
        static readonly int[] kFttWould = { 71060, 71063, 71066, 71069, 71072 };
        const BindingFlags kFttAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFttBase;
        static bool sFttSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FttPick(params Sim[] not)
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
        static T FttObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFttMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFttMade = new List<GameObject>();
        delegate void FttVoidFn();
        static object FttGet(object o, Type t, string f) { return t.GetField(f, kFttAll).GetValue(o); }
        static void FttSet(object o, Type t, string f, object v) { t.GetField(f, kFttAll).SetValue(o, v); }
        static Delegate FttFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFttAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FttMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFttAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFttSim;
        static bool sFttTrait, sFttBug;
        static string sFttWhat;
        static TimeStatue sFttStatue;
        static MeteorShower sFttStorm;
        static TimeStatueRecordData sFttRecord;
        static ulong sFttId;
        static readonly List<BuffNames> sFttBuffs = new List<BuffNames>();  // moodlets the test gave
        static readonly List<SocialJigOnePerson> sFttJigs = new List<SocialJigOnePerson>();  // jigs that came with the bolts
        static bool sFttBolts;

        // A jig of a social that runs meanwhile has its Sims; the one of a bolt belongs to nobody.
        static MethodInfo FttFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFttAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static object FttRun(Args a, int part)
        {
            RequireLive();
            string sw = kFttSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FttUndo(); sFttSet = true; FttSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFttSet; FttUndo(); return r; }
            if (op == "arrival" && part == 1) { FttUndo(); r["line"] = FttArrival(); return r; }
            if (!sFttSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 71074) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFttBase = (int[])c.Clone(); FttTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFttBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFttWould[part];
            int would = c[ws] - sFttBase[ws], fixd = c[ws + 1] - sFttBase[ws + 1], err = c[ws + 2] - sFttBase[ws + 2];
            bool bug;
            string detail = FttRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // An NPC at the level where the moodlet ends gets it as the arrival gives it, in a future set to Dystopia for this call. Does the
        // rest of EA's start happen (the lifetime wish's event, the visited future noted), and is the Sim as before afterwards?
        static string FttArrival()
        {
            const string head = "embracingdone arrival";
            if (CauseEffectService.GetInstance() == null) throw new McpException(head + ": setup: no future (Into the Future is missing)");
            PropertyInfo p = typeof(CauseEffectService).GetProperty("PersistableData", kFttAll);
            object data = p != null ? p.GetValue(null, null) : null;
            FieldInfo now = data != null ? data.GetType().GetField("CurrentCauseEffectWorldState", kFttAll) : null, seen = data != null ? data.GetType().GetField("ExperiencedCauseEffectWorldStates", kFttAll) : null;
            if (now == null || seen == null) throw new McpException(head + ": setup: EA's record of the futures not found");
            object wasNow = now.GetValue(data), wasSeen = seen.GetValue(data);
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 71074) throw new McpException(head + ": setup: ts3fixes counters missing or too short");
            Sims3.Gameplay.EventSystem.EventListener ear = null;
            int events = 0;
            sFttSim = FttPick();
            Sim s = sFttSim;
            try
            {
                if (s.HasTrait(TraitNames.FutureSim)) throw new McpException(head + ": setup: the NPC is a Sim of the future");
                FutureSkill k = s.SkillManager.AddElement(SkillNames.Future) as FutureSkill;
                while (k.SkillLevel < FutureSkill.kEmbracingBuffRemoval && k.SkillLevel < k.MaxSkillLevel) k.ForceSkillLevelUp(k.SkillLevel + 1);
                s.BuffManager.RemoveElement(BuffNames.EmbracingTheFuture);
                now.SetValue(data, CauseEffectWorldState.kDystopiaState); seen.SetValue(data, 0u);
                ear = Sims3.Gameplay.EventSystem.EventTracker.AddListener(Sims3.Gameplay.EventSystem.EventTypeId.kMadeMostLifetime,
                    delegate (Sims3.Gameplay.EventSystem.Event e) { events++; return Sims3.Gameplay.EventSystem.ListenerAction.Keep; }, s);
                float bonus = s.SkillManager.GetSkillGainModifier(SkillNames.Future);
                int would = c[71063], done = c[71064], err = c[71065];
                s.BuffManager.AddElement(BuffNames.EmbracingTheFuture, Origin.FromTimeTravelFuture);
                would = c[71063] - would; done = c[71064] - done; err = c[71065] - err;
                bool has = s.BuffManager.HasElement(BuffNames.EmbracingTheFuture), noted = CauseEffectService.IsDystopiaWorldExperienced, same = s.SkillManager.GetSkillGainModifier(SkillNames.Future) == bonus;
                bool there = k.SkillLevel >= FutureSkill.kEmbracingBuffRemoval && would + done == 1;
                return head + " (switch " + (ModOn("embracingdone") == true ? "on" : "off") + "): skill level " + k.SkillLevel + ", has the moodlet " + has + ", lifetime wish events " + events + ", future noted as visited " + noted
                    + ", skill bonus as before " + same + "; would " + would + ", fixed " + done + ", errors " + err + "; verdict: " + (!there || err > 0 ? "NOCASE" : !has && events == 1 && noted && same ? "FIXED" : "BROKEN");
            }
            finally
            {
                now.SetValue(data, wasNow); seen.SetValue(data, wasSeen);
                if (ear != null) Sims3.Gameplay.EventSystem.EventTracker.RemoveListener(ear);
                FttUndo();
            }
        }

        static void FttSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFttSwitch[part];
            switch (sw)
            {
                case "portalimmuneeach":
                {
                    sFttSim = FttPick();
                    break;
                }
                case "embracingdone":
                {
                    sFttSim = FttPick();
                    break;
                }
                case "statueproxyload":
                {
                    sFttStatue = GlobalFunctions.CreateObjectOutOfWorld("genericHelper", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Decorations.TimeStatue", null) as TimeStatue;
                    if (sFttStatue == null) throw new McpException("statueproxyload_force: no time statue could be made");
                    sFttMade.Add(sFttStatue);
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld("HumanStatueBuff") as GameObject;  // the figure, as a load brings it back: without its menu
                    sFttMade.Add(g);
                    FttSet(sFttStatue, typeof(TimeStatue), "mStatue", g.ObjectId);
                    sFttStatue.SetPosition(Vector3.OutOfWorld); sFttStatue.AddToWorld();
                    break;
                }
                case "statueholdergone":
                {
                    sFttRecord = CauseEffectService.GetTimeStatueData(TimeStatueType.Entertainer);
                    sFttId = (ulong)FttGet(sFttRecord, typeof(TimeStatueRecordData), "mRecordHolderId");
                    FttSet(sFttRecord, typeof(TimeStatueRecordData), "mRecordHolderId", 0xFDF0000000000009UL);  // a holder nobody can find any more
                    break;
                }
                case "stormjigleak":
                {
                    sFttStorm = GlobalFunctions.CreateObject("genericHelper", new Vector3(12f, 0f, 12f), 0, Vector3.UnitX, "Sims3.Gameplay.Objects.Miscellaneous.MeteorShower", null) as MeteorShower;
                    if (sFttStorm == null) throw new McpException("stormjigleak_force: no meteor storm could be made");
                    sFttMade.Add(sFttStorm);
                    break;
                }
            }
        }

        static void FttTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFttSwitch[part];
            switch (sw)
            {
                case "portalimmuneeach":
                {
                    Sim s = sFttSim;
                    sFttTrait = !s.HasTrait(TraitNames.PortalImmunity);
                    if (sFttTrait && !s.TraitManager.AddHiddenElement(TraitNames.PortalImmunity)) s.TraitManager.AddElement(TraitNames.PortalImmunity);
                    if (!s.HasTrait(TraitNames.PortalImmunity)) throw new McpException("portalimmuneeach_force: the reward trait did not stick (Into the Future missing?)");
                    // what the arrival gives each companion; TimeParadoxSickness.ShouldAdd takes only the active Sim, so another one of EA's lists
                    string tried = "";
                    foreach (string f in new string[] { "kSicknessBuffs", "kSicknessBuffsDumpsterLand", "kSicknessBuffsRainbowLand" })
                        foreach (BuffNames b in (BuffNames[])FttGet(null, typeof(TimePortal), f))
                        {
                            if (sFttBug || b == BuffNames.TimeParadoxSickness || s.BuffManager.HasElement(b)) continue;
                            s.BuffManager.AddElement(b, Origin.FromTimePortal);
                            sFttBug = s.BuffManager.HasElement(b);
                            if (sFttBug) sFttBuffs.Add(b);
                            tried += " " + b;
                        }
                    sFttWhat = "a companion with Portal Immunity is sick after the arrival " + sFttBug + " (tried" + tried + ")";
                    break;
                }
                case "embracingdone":
                {
                    Sim s = sFttSim;
                    FutureSkill k = s.SkillManager.AddElement(SkillNames.Future) as FutureSkill;
                    while (k.SkillLevel < FutureSkill.kEmbracingBuffRemoval && k.SkillLevel < k.MaxSkillLevel) k.ForceSkillLevelUp(k.SkillLevel + 1);
                    s.BuffManager.RemoveElement(BuffNames.EmbracingTheFuture);
                    s.BuffManager.AddElement(BuffNames.EmbracingTheFuture, Origin.FromTimeTravelFuture);  // what the arrival gives up to and including this level
                    sFttBug = s.BuffManager.HasElement(BuffNames.EmbracingTheFuture);
                    sFttWhat = "a Sim at skill level " + k.SkillLevel + " (the moodlet ends at " + FutureSkill.kEmbracingBuffRemoval + ") is new to the future again " + sFttBug;
                    break;
                }
                case "statueproxyload":
                {
                    GameObject g = sFttMade[1];
                    FttFixes("TtfStatues").Invoke(null, null);  // the look a minute after a load
                    int n = 0;
                    foreach (InteractionObjectPair p in g.Interactions) if (p != null && p.InteractionDefinition != null && p.InteractionDefinition.GetType().FullName.Contains("StatueInteractionProxy")) n++;
                    sFttBug = n == 0;
                    sFttWhat = "menu entries of EA's kind on the figure after the load " + n;
                    break;
                }
                case "statueholdergone":
                {
                    string text = null, error = "none";
                    try { text = sFttRecord.GetStatueInscription(); }
                    catch (NullReferenceException) { error = "null reference"; }
                    sFttBug = text == null;
                    sFttWhat = "the text for the tooltip: error " + error + ", text made " + (text != null);
                    break;
                }
                case "stormjigleak":
                {
                    MeteorShower m = sFttStorm;
                    FieldInfo last = FttFixes("ShortcutOn").DeclaringType.GetField("sTtfJig", kFttAll);  // no query of the game lists these objects
                    sFttWhat = "the bolts have not finished";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 3; n++)
                        {
                            m.MeteorShowerLightningCallback();
                            m.StopBroadcasterAndAlarm();
                            SocialJigOnePerson j = last.GetValue(null) as SocialJigOnePerson;
                            if (j != null && !sFttJigs.Contains(j)) sFttJigs.Add(j);
                        }
                        sFttWhat = "objects made " + sFttJigs.Count;
                        sFttBolts = true;
                    }));
                    break;
                }
            }
        }

        static string FttRead(int part, out bool bug)
        {
            if (sFttBolts)
            {
                int left = 0;
                string at = "";
                foreach (SocialJigOnePerson j in sFttJigs) if (!j.HasBeenDestroyed) { left++; at += " " + j.Position; }
                bug = left > 0;
                return "after 3 lightning bolts: invisible objects left " + left + at + "; " + sFttWhat;
            }
            bug = sFttBug;
            return sFttWhat;
        }

        static void FttUndo()
        {
            if (sFttSim != null && !sFttSim.HasBeenDestroyed)
            {
                foreach (BuffNames b in sFttBuffs) sFttSim.BuffManager.RemoveElement(b);
                sFttSim.BuffManager.RemoveElement(BuffNames.EmbracingTheFuture);
                if (sFttTrait) sFttSim.TraitManager.RemoveElement(TraitNames.PortalImmunity);
            }
            if (sFttRecord != null)
            {
                ulong made = (ulong)FttGet(sFttRecord, typeof(TimeStatueRecordData), "mRecordHolderId");
                SimDescription d = made != sFttId ? SimDescription.Find(made) : null;
                FttSet(sFttRecord, typeof(TimeStatueRecordData), "mRecordHolderId", sFttId);
                if (d != null && d.Household == Household.NpcHousehold) { d.Household.Remove(d); d.Dispose(); }  // the holder made for the test
            }
            if (sFttStorm != null) sFttStorm.StopBroadcasterAndAlarm();
            if (sFttStatue != null) FttSet(sFttStatue, typeof(TimeStatue), "mStatue", ObjectGuid.InvalidObjectGuid);
            foreach (GameObject g in sFttMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            foreach (SocialJigOnePerson j in sFttJigs) if (!j.HasBeenDestroyed) j.Destroy();
            sFttMade.Clear(); sFttJigs.Clear(); sFttBuffs.Clear(); sFttBolts = false;
            sFttSim = null; sFttTrait = false; sFttRecord = null; sFttStorm = null; sFttStatue = null; sFttWhat = null; sFttBug = false;
            sFttSet = false; sFttBase = null;
        }
    }
}
