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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Academic;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;

namespace Ts3Agent
{
    // Forced repros for docs/8502 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, all objects are made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceScienceFixes()
        {
            Dispatcher.Register("helpercolor_force", delegate (Args a) { return FscqRun(a, 0); });
            Dispatcher.Register("boardpresent_force", delegate (Args a) { return FscqRun(a, 1); });
            Dispatcher.Register("studyitemback_force", delegate (Args a) { return FscqRun(a, 2); });
            Dispatcher.Register("melderphone_force", delegate (Args a) { return FscqRun(a, 3); });
            Dispatcher.Register("testsubjectgone_force", delegate (Args a) { return FscqRun(a, 4); });
            Dispatcher.Register("samplenobody_force", delegate (Args a) { return FscqRun(a, 5); });
            Dispatcher.Register("studytestfast_force", delegate (Args a) { return FscqRun(a, 6); });
        }

        static readonly string[] kFscqSwitch = { "helpercolor", "boardpresent", "studyitemback", "melderphone", "testsubjectgone", "samplenobody", "studytestfast" };
        static readonly int[] kFscqWould = { 72060, 72063, 72066, 72069, 72072, 72078, 72081 };
        const BindingFlags kFscqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFscqBase;
        static bool sFscqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FscqPick(params Sim[] not)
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
        static T FscqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFscqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFscqMade = new List<GameObject>();
        delegate void FscqVoidFn();
        static object FscqGet(object o, Type t, string f) { return t.GetField(f, kFscqAll).GetValue(o); }
        static void FscqSet(object o, Type t, string f, object v) { t.GetField(f, kFscqAll).SetValue(o, v); }
        // By the parameters of the delegate: a Definition has a second, inherited Test with other ones, and calling that one ends the game.
        static Delegate FscqFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] want = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) want[i] = p[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kFscqAll | BindingFlags.DeclaredOnly, null, want, null);
            if (f == null) f = t.GetMethod(m, kFscqAll, null, want, null);
            if (f == null) throw new McpException("setup: method not found: " + t.FullName + "." + m);
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        static InteractionInstance FscqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFscqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFscqSims = new Sim[2];
        static GameObject sFscqObject;
        static bool sFscqBug;
        static string sFscqWhat;
        delegate void FscqLoopFn(StateMachineClient smc, InteractionInstance.LoopData ld);
        delegate bool FscqBoolFn();
        delegate bool FscqTestFn(Sim a, Whiteboard target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static MethodInfo FscqFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFscqAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static void FscqBoard()
        {
            sFscqObject = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Academic.Whiteboard", null) as GameObject;  // any model will do
            if (sFscqObject == null) throw new McpException("no whiteboard");
            sFscqMade.Add(sFscqObject);
        }

        // A research station next to the NPC (any model will do).
        static void FscqStation()
        {
            GameObject s = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.DefaultResearchStation", null) as GameObject;
            if (s == null) throw new McpException("no research station");
            sFscqMade.Add(s);
            s.SetPosition(sFscqSims[0].Position + new Vector3(1f + sFscqMade.Count, 0f, 0f)); s.AddToWorld();
        }

        static ScientificSample FscqSample(ScientificSample.SampleSubject what)
        {
            ScientificSample s = GlobalFunctions.CreateObjectOutOfWorld("accessoryScienceSample", ProductVersion.EP9, null, new ScientificSample.ScientificSampleInitParameters(what)) as ScientificSample;
            if (s == null) throw new McpException("no sample (University Life missing?)");
            sFscqMade.Add(s);
            return s;
        }

        static object FscqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFscqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FscqUndo(); sFscqSet = true; FscqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFscqSet; FscqUndo(); return r; }
            if (!sFscqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 72083) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFscqBase = (int[])c.Clone(); FscqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFscqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFscqWould[part];
            int would = c[ws] - sFscqBase[ws], fixd = c[ws + 1] - sFscqBase[ws + 1], err = c[ws + 2] - sFscqBase[ws + 2];
            bool bug;
            string detail = FscqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FscqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFscqSwitch[part];
            switch (sw)
            {
                case "helpercolor":
                {
                    sFscqSims[0] = FscqPick();
                    GroupScienceStation st = GlobalFunctions.CreateObjectOutOfWorld("groupScience_jig", ProductVersion.EP9) as GroupScienceStation;
                    if (st == null) throw new McpException("helpercolor_force: no group science project (University Life missing?)");
                    sFscqMade.Add(st);
                    ((IGroupScienceStation)st).ForceAssemblyIfNeeded();
                    if (st.MindMelderModulePiece == null) throw new McpException("helpercolor_force: the project is not assembled");
                    sFscqObject = st;
                    break;
                }
                case "boardpresent":
                {
                    FscqBoard();
                    break;
                }
                case "studyitemback":
                {
                    sFscqSims[0] = FscqPick();
                    break;
                }
                case "melderphone":
                {
                    sFscqSims[0] = FscqPick();
                    GroupScienceStation st = GlobalFunctions.CreateObjectOutOfWorld("groupScience_jig", ProductVersion.EP9) as GroupScienceStation;
                    if (st == null) throw new McpException("setup: no group science project (University Life missing?)");
                    sFscqMade.Add(st);
                    ((IGroupScienceStation)st).ForceAssemblyIfNeeded();
                    sFscqObject = st.MindMelderModulePiece as GameObject;  // EA's Cleanup needs the real module as its target
                    if (sFscqObject == null) throw new McpException("setup: the project is not assembled");
                    // made here and not in the trigger: the game's search lists a new object only in a later step
                    GameObject p = GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9) as GameObject;
                    if (p == null) throw new McpException("setup: no smartphone (University Life missing?)");
                    sFscqMade.Add(p);
                    p.SetPosition(sFscqSims[0].Position); p.AddToWorld();
                    break;
                }
                case "testsubjectgone":
                {
                    sFscqSims[0] = FscqPick(); sFscqSims[1] = FscqPick(sFscqSims);
                    BrainEnhancingMachine m = GlobalFunctions.CreateObjectOutOfWorld("BrainEnhancingMachineCollege", ProductVersion.EP9) as BrainEnhancingMachine;
                    if (m == null) throw new McpException("no brain machine (University Life missing?)");
                    sFscqMade.Add(m); sFscqObject = m;
                    break;
                }
                case "samplenobody":
                {
                    sFscqSims[0] = FscqPick();
                    FscqStation();
                    break;
                }
                case "studytestfast":
                {
                    sFscqSims[0] = FscqPick();
                    FscqBoard();
                    break;
                }
            }
        }

        static void FscqTrigger(int part, Dictionary<string, object> r)
        {
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            string sw = kFscqSwitch[part];
            switch (sw)
            {
                case "helpercolor":
                {
                    GroupScienceStation st = (GroupScienceStation)sFscqObject;
                    InteractionInstance i = FscqMake(typeof(MindMelderModule.InterfaceWithMelderModule), st.MindMelderModulePiece, sFscqSims[0]);  // not autonomous, as EA pushes a helper
                    ((GroupScienceProjectPiece.ICallForHelpable)i).ChargeColorOverride = GroupScienceStation.ChargeColors.Red;  // a Sim at the red piece called
                    object ld = new InteractionInstance.LoopData();
                    typeof(InteractionInstance.LoopData).GetField("mDeltaTime", kFscqAll).SetValue(ld, 10f);
                    ((FscqLoopFn)FscqFn(typeof(FscqLoopFn), i, typeof(MindMelderModule.InterfaceWithMelderModule), "LoopDel"))(null, (InteractionInstance.LoopData)ld);
                    float red = (float)FscqGet(st, typeof(GroupScienceStation), "mRedCharge"), yellow = (float)FscqGet(st, typeof(GroupScienceStation), "mYellowCharge");
                    sFscqBug = red <= 0f || yellow > 0f || i.Autonomous;
                    sFscqWhat = "a helper called from the red piece charged red " + red + ", yellow " + yellow;
                    break;
                }
                case "boardpresent":
                {
                    Whiteboard w = (Whiteboard)sFscqObject;
                    w.PresentationInProgress = true;  // the presenter was reset
                    sFscqBug = w.IsActuallyInUse();
                    sFscqWhat = "a board nobody uses says it is in use " + sFscqBug;
                    break;
                }
                case "studyitemback":
                {
                    AnatomySkeleton a = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.Science.AnatomySkeleton", null) as AnatomySkeleton;  // any model will do
                    if (a == null) throw new McpException("no skeleton");
                    sFscqMade.Add(a);
                    a.SetPosition(sFscqSims[0].Position); a.AddToWorld();
                    FscqSet(a, typeof(AnatomySkeleton), "mRunFromInventory", true);
                    InteractionInstance i = FscqMake(typeof(AnatomySkeleton).GetNestedType("BoneUp", kFscqAll), a, sFscqSims[0]);
                    FieldInfo state = typeof(InteractionInstance).GetField("mInteractionState", kFscqAll);
                    state.SetValue(i, Enum.Parse(state.FieldType, "StandardEntry"));  // reset in the middle of the work
                    i.Cleanup();
                    sFscqBug = !a.InInventory;
                    sFscqWhat = "after a reset the skeleton from the pocket stands on the lot " + sFscqBug;
                    if (a.InInventory) sFscqSims[0].Inventory.RemoveByForce(a);
                    break;
                }
                case "melderphone":
                {
                    GameObject p = sFscqMade[sFscqMade.Count - 1] as GameObject;
                    if (p == null || p.HasBeenDestroyed) throw new McpException("setup: the phone is gone");
                    p.AddToUseList(sFscqSims[0]);
                    InteractionInstance i = FscqMake(typeof(MindMelderModule.InterfaceWithMelderModule), sFscqObject, sFscqSims[0]);
                    FscqSet(i, typeof(MindMelderModule.InterfaceWithMelderModule), "mSmartPhoneVFX", VisualEffect.Create("ep11smartPhoneInteraction_main"));  // the worker is reset
                    i.Cleanup();
                    sFscqBug = !p.HasBeenDestroyed;
                    sFscqWhat = "after a reset the phone of the worker is left in the world " + sFscqBug;
                    break;
                }
                case "testsubjectgone":
                {
                    BrainEnhancingMachine m = (BrainEnhancingMachine)sFscqObject;
                    m.mTestSubject = sFscqSims[1].SimDescription.SimDescriptionId;  // the subject's order has been cancelled
                    sFscqSims[1].SynchronizationLevel = Sim.SyncLevel.NotStarted;
                    sFscqSims[0].ClearExitReasons();
                    InteractionInstance i = FscqMake(typeof(BrainEnhancingMachine.ObserveGeniusIQ), m, sFscqSims[0]);
                    FscqFixes("SciCheckSubject").Invoke(null, new object[] { i });
                    sFscqBug = !sFscqSims[0].HasExitReason(ExitReason.CanceledByScript);
                    sFscqSims[0].ClearExitReasons();
                    sFscqWhat = "the researcher waits on for a subject who has left " + sFscqBug;
                    break;
                }
                case "samplenobody":
                {
                    ScientificSample.DnaSampleSubject dna = new ScientificSample.DnaSampleSubject(sFscqSims[0].SimDescription);
                    FscqSet(dna, typeof(ScientificSample.DnaSampleSubject), "mSubject", 12345ul);  // that Sim no longer exists
                    InteractionInstance i = FscqMake(typeof(ScientificSample.CloneFromSample), FscqSample(dna), sFscqSims[0]);
                    FscqSet(i, typeof(ScientificSample.CloneFromSample), "mResearchStation", sFscqMade[0]);
                    sFscqSims[0].AddExitReason(ExitReason.CanceledByScript);  // the walk ends at once
                    ((FscqBoolFn)FscqFn(typeof(FscqBoolFn), i, typeof(ScientificSample.CloneFromSample), "RunFromInventory"))();
                    sFscqBug = !sFscqSims[0].HasExitReason(ExitReason.FailedToStart);
                    sFscqSims[0].ClearExitReasons();
                    sFscqWhat = "cloning a Sim who no longer exists begins " + sFscqBug;
                    break;
                }
                case "studytestfast":
                {
                    Type t = typeof(Whiteboard.GivePresentation).GetNestedType("Definition", kFscqAll);
                    object d = Activator.CreateInstance(t, true);
                    GreyedOutTooltipCallback tip = null;
                    int before = c[72082];
                    bool may = ((FscqTestFn)FscqFn(typeof(FscqTestFn), d, t, "Test"))(sFscqSims[0], (Whiteboard)sFscqObject, true, ref tip);
                    sFscqBug = c[72082] == before;
                    sFscqWhat = "autonomy test of an empty whiteboard says " + may + ", the lists of all Sims on the lot were built first " + sFscqBug;
                    break;
                }
            }
        }

        static string FscqRead(int part, out bool bug)
        {
            if (kFscqSwitch[part] == "melderphone" && sFscqWhat != null)
            {
                // asked here and not in the trigger: the game marks a destroyed object as gone only in a later step
                sFscqBug = !sFscqMade[sFscqMade.Count - 1].HasBeenDestroyed;
                sFscqWhat = "after a reset the phone of the worker is left in the world " + sFscqBug;
            }
            bug = sFscqBug;
            return sFscqWhat;
        }

        static void FscqUndo()
        {
            foreach (Sim s in sFscqSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (GameObject g in sFscqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFscqMade.Clear();
            sFscqSims[0] = null; sFscqSims[1] = null; sFscqObject = null; sFscqWhat = null; sFscqBug = false;
            sFscqSet = false; sFscqBase = null;
        }
    }
}
