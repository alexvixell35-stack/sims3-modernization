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
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/8304 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, the objects are made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceBeachFixes()
        {
            Dispatcher.Register("lifeguardteencount_force", delegate (Args a) { return FbeRun(a, 0); });
            Dispatcher.Register("slidequeueempty_force", delegate (Args a) { return FbeRun(a, 1); });
            Dispatcher.Register("firewalkshoes_force", delegate (Args a) { return FbeRun(a, 2); });
        }

        static readonly string[] kFbeSwitch = { "lifeguardteencount", "slidequeueempty", "firewalkshoes" };
        static readonly int[] kFbeWould = { 70120, 70123, 70126 };
        const BindingFlags kFbeAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbeBase;
        static bool sFbeSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FbePick(params Sim[] not)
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
        static T FbeObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFbeMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFbeMade = new List<GameObject>();
        delegate void FbeVoidFn();
        static object FbeGet(object o, Type t, string f) { return t.GetField(f, kFbeAll).GetValue(o); }
        static void FbeSet(object o, Type t, string f, object v) { t.GetField(f, kFbeAll).SetValue(o, v); }
        static Delegate FbeFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFbeAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FbeMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFbeAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFbeSims = new Sim[2];
        static bool sFbeBug;
        static string sFbeWhat;
        delegate Sim FbeSimFn();
        delegate bool FbeBoolFn();

        static object FbeRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbeSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbeUndo(); sFbeSet = true; FbeSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFbeSet; FbeUndo(); return r; }
            if (!sFbeSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 70128) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbeBase = (int[])c.Clone(); FbeTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbeBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbeWould[part];
            int would = c[ws] - sFbeBase[ws], fixd = c[ws + 1] - sFbeBase[ws + 1], err = c[ws + 2] - sFbeBase[ws + 2];
            bool bug;
            string detail = FbeRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbeSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFbeSwitch[part];
            switch (sw)
            {
                case "lifeguardteencount":
                {
                    sFbeSims[0] = FbePick(); sFbeSims[1] = FbePick(sFbeSims);
                    break;
                }
                case "firewalkshoes":
                {
                    sFbeSims[0] = FbePick();
                    break;
                }
            }
        }

        static void FbeTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFbeSwitch[part];
            switch (sw)
            {
                case "lifeguardteencount":
                {
                    Type lt = typeof(Lifeguard), st = lt.GetNestedType("BeachSurvey", kFbeAll);
                    Lifeguard job = (Lifeguard)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(lt);  // stands for the career of the second NPC
                    FieldInfo mine = typeof(Sims3.Gameplay.Careers.CareerManager).GetField("mJob", kFbeAll);
                    Sim hurt = sFbeSims[0]; object cm = sFbeSims[1].SimDescription.CareerManager, had = mine.GetValue(cm);
                    Lifeguard.FakeInjury i = (Lifeguard.FakeInjury)Lifeguard.FakeInjury.Singleton.CreateInstance(hurt, hurt, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    i.mIsFake = false;  // as for a teen
                    i.mSurveyJob = (Lifeguard.BeachSurvey)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(st);
                    i.mLifeguardID = sFbeSims[1].SimDescription.SimDescriptionId;
                    FbeSet(i, typeof(Lifeguard.FakeInjury), "mWasRescued", true);  // first aid was given
                    FbeBoolFn run = (FbeBoolFn)FbeFn(typeof(FbeBoolFn), i, typeof(Lifeguard.FakeInjury), "Run");
                    sFbeWhat = "the injury has not ended";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try
                        {
                            mine.SetValue(cm, job);
                            hurt.AddExitReason(ExitReason.UserCanceled);  // no walk to the jig, the end of the action is what counts
                            try { run(); } catch (NullReferenceException) { }
                            int n = (int)FbeGet(job, lt, "mNumRescues");
                            sFbeBug = n == 0;
                            sFbeWhat = "rescues counted for an injured teen " + n;
                        }
                        finally { mine.SetValue(cm, had); hurt.ClearExitReasons(); i.Cleanup(); }
                    }));
                    break;
                }
                case "slidequeueempty":
                {
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Environment.SlippySlideGeneric", null) as GameObject;  // any model will do
                    if (g == null) throw new McpException("slidequeueempty_force: no SlippySlideGeneric (pack missing?)");
                    sFbeMade.Add(g);
                    sFbeWhat = "the line of the slide was read";
                    try
                    {
                        Sim first = ((FbeSimFn)FbeFn(typeof(FbeSimFn), g, typeof(SlippySlide), "SliderQueuePeek"))();
                        sFbeWhat = "an empty line at the slide gives nobody " + (first == null);
                    }
                    catch (InvalidOperationException) { sFbeBug = true; sFbeWhat = "an empty line at the slide ends in a script error"; }
                    break;
                }
                case "firewalkshoes":
                {
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Miscellaneous.FirewalkPit", null) as GameObject;  // any model will do
                    if (g == null) throw new McpException("firewalkshoes_force: no FirewalkPit (pack missing?)");
                    sFbeMade.Add(g);
                    Type t = typeof(FirewalkPit).GetNestedType("Firewalk", kFbeAll);
                    InteractionInstance i = FbeMake(t, g, sFbeSims[0]);
                    FieldInfo state = typeof(InteractionInstance).GetField("mInteractionState", kFbeAll);
                    state.SetValue(i, Enum.ToObject(state.FieldType, 1));  // the walk has begun
                    SimDescription d = sFbeSims[0].SimDescription;
                    string name = (string)FbeGet(null, t, "kSpecialOutfitName");
                    int at = d.AddSpecialOutfit(sFbeSims[0].CurrentOutfit, name);
                    sFbeSims[0].SwitchToOutfitWithoutSpin(OutfitCategories.Special, at);
                    if (!sFbeSims[0].IsWearingSpecialOutfit(name)) throw new McpException("firewalkshoes_force: the barefoot outfit was not put on");
                    i.Cleanup();  // the walk is cut off
                    sFbeBug = sFbeSims[0].IsWearingSpecialOutfit(name);
                    sFbeWhat = "after a walk that was cut off the Sim stays in the barefoot outfit " + sFbeBug;
                    if (sFbeBug) { sFbeSims[0].SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0); d.RemoveSpecialOutfit(name); }
                    break;
                }
            }
        }

        static string FbeRead(int part, out bool bug)
        {
            bug = sFbeBug;
            return sFbeWhat;
        }

        static void FbeUndo()
        {
            foreach (GameObject g in sFbeMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFbeMade.Clear();
            sFbeSims[0] = null; sFbeSims[1] = null; sFbeWhat = null; sFbeBug = false;
            sFbeSet = false; sFbeBase = null;
        }
    }
}
