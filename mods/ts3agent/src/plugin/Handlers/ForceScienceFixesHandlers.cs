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
            Dispatcher.Register("helpercolor_force", delegate (Args a) { return FscRun(a, 0); });
            Dispatcher.Register("boardpresent_force", delegate (Args a) { return FscRun(a, 1); });
            Dispatcher.Register("studyitemback_force", delegate (Args a) { return FscRun(a, 2); });
            Dispatcher.Register("melderphone_force", delegate (Args a) { return FscRun(a, 3); });
            Dispatcher.Register("testsubjectgone_force", delegate (Args a) { return FscRun(a, 4); });
            Dispatcher.Register("samplestation_force", delegate (Args a) { return FscRun(a, 5); });
            Dispatcher.Register("samplenobody_force", delegate (Args a) { return FscRun(a, 6); });
            Dispatcher.Register("studytestfast_force", delegate (Args a) { return FscRun(a, 7); });
        }

        static readonly string[] kFscSwitch = { "helpercolor", "boardpresent", "studyitemback", "melderphone", "testsubjectgone", "samplestation", "samplenobody", "studytestfast" };
        static readonly int[] kFscWould = { 72060, 72063, 72066, 72069, 72072, 72075, 72078, 72081 };
        const BindingFlags kFscAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFscBase;
        static bool sFscSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FscPick(params Sim[] not)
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
        static T FscObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFscMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFscMade = new List<GameObject>();
        delegate void FscVoidFn();
        static object FscGet(object o, Type t, string f) { return t.GetField(f, kFscAll).GetValue(o); }
        static void FscSet(object o, Type t, string f, object v) { t.GetField(f, kFscAll).SetValue(o, v); }
        static Delegate FscFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFscAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FscMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFscAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFscSims = new Sim[2];
        static GameObject sFscObject;
        static bool sFscBug;
        static string sFscWhat;
        delegate void FscLoopFn(StateMachineClient smc, InteractionInstance.LoopData ld);
        delegate bool FscBoolFn();
        delegate bool FscTestFn(Sim a, Whiteboard target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static MethodInfo FscFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFscAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static void FscBoard()
        {
            sFscObject = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Academic.Whiteboard", null) as GameObject;  // any model will do
            if (sFscObject == null) throw new McpException("no whiteboard");
            sFscMade.Add(sFscObject);
        }

        // A research station next to the NPC (any model will do).
        static void FscStation()
        {
            GameObject s = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.DefaultResearchStation", null) as GameObject;
            if (s == null) throw new McpException("no research station");
            sFscMade.Add(s);
            s.SetPosition(sFscSims[0].Position + new Vector3(1f + sFscMade.Count, 0f, 0f)); s.AddToWorld();
        }

        static ScientificSample FscSample(ScientificSample.SampleSubject what)
        {
            ScientificSample s = GlobalFunctions.CreateObjectOutOfWorld("accessoryScienceSample", ProductVersion.EP9, null, new ScientificSample.ScientificSampleInitParameters(what)) as ScientificSample;
            if (s == null) throw new McpException("no sample (University Life missing?)");
            sFscMade.Add(s);
            return s;
        }

        static object FscRun(Args a, int part)
        {
            RequireLive();
            string sw = kFscSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FscUndo(); sFscSet = true; FscSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFscSet; FscUndo(); return r; }
            if (!sFscSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 72083) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFscBase = (int[])c.Clone(); FscTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFscBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFscWould[part];
            int would = c[ws] - sFscBase[ws], fixd = c[ws + 1] - sFscBase[ws + 1], err = c[ws + 2] - sFscBase[ws + 2];
            bool bug;
            string detail = FscRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FscSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFscSwitch[part];
            switch (sw)
            {
                case "helpercolor":
                {
                    sFscSims[0] = FscPick();
                    GroupScienceStation st = GlobalFunctions.CreateObjectOutOfWorld("groupScience_jig", ProductVersion.EP9) as GroupScienceStation;
                    if (st == null) throw new McpException("helpercolor_force: no group science project (University Life missing?)");
                    sFscMade.Add(st);
                    ((IGroupScienceStation)st).ForceAssemblyIfNeeded();
                    if (st.MindMelderModulePiece == null) throw new McpException("helpercolor_force: the project is not assembled");
                    sFscObject = st;
                    break;
                }
                case "boardpresent":
                {
                    FscBoard();
                    break;
                }
                case "studyitemback":
                {
                    sFscSims[0] = FscPick();
                    break;
                }
                case "melderphone":
                {
                    sFscSims[0] = FscPick();
                    FscBoard();
                    break;
                }
                case "testsubjectgone":
                {
                    sFscSims[0] = FscPick(); sFscSims[1] = FscPick(sFscSims);
                    BrainEnhancingMachine m = GlobalFunctions.CreateObjectOutOfWorld("BrainEnhancingMachineCollege", ProductVersion.EP9) as BrainEnhancingMachine;
                    if (m == null) throw new McpException("no brain machine (University Life missing?)");
                    sFscMade.Add(m); sFscObject = m;
                    break;
                }
                case "samplestation":
                {
                    sFscSims[0] = FscPick();
                    FscStation(); FscStation();
                    break;
                }
                case "samplenobody":
                {
                    sFscSims[0] = FscPick();
                    FscStation();
                    break;
                }
                case "studytestfast":
                {
                    sFscSims[0] = FscPick();
                    FscBoard();
                    break;
                }
            }
        }

        static void FscTrigger(int part, Dictionary<string, object> r)
        {
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            string sw = kFscSwitch[part];
            switch (sw)
            {
                case "helpercolor":
                {
                    GroupScienceStation st = (GroupScienceStation)sFscObject;
                    InteractionInstance i = FscMake(typeof(MindMelderModule.InterfaceWithMelderModule), st.MindMelderModulePiece, sFscSims[0]);  // not autonomous, as EA pushes a helper
                    ((GroupScienceProjectPiece.ICallForHelpable)i).ChargeColorOverride = GroupScienceStation.ChargeColors.Red;  // a Sim at the red piece called
                    object ld = new InteractionInstance.LoopData();
                    typeof(InteractionInstance.LoopData).GetField("mDeltaTime", kFscAll).SetValue(ld, 10f);
                    ((FscLoopFn)FscFn(typeof(FscLoopFn), i, typeof(MindMelderModule.InterfaceWithMelderModule), "LoopDel"))(null, (InteractionInstance.LoopData)ld);
                    float red = (float)FscGet(st, typeof(GroupScienceStation), "mRedCharge"), yellow = (float)FscGet(st, typeof(GroupScienceStation), "mYellowCharge");
                    sFscBug = red <= 0f || yellow > 0f || i.Autonomous;
                    sFscWhat = "a helper called from the red piece charged red " + red + ", yellow " + yellow;
                    break;
                }
                case "boardpresent":
                {
                    Whiteboard w = (Whiteboard)sFscObject;
                    w.PresentationInProgress = true;  // the presenter was reset
                    sFscBug = w.IsActuallyInUse();
                    sFscWhat = "a board nobody uses says it is in use " + sFscBug;
                    break;
                }
                case "studyitemback":
                {
                    AnatomySkeleton a = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.Science.AnatomySkeleton", null) as AnatomySkeleton;  // any model will do
                    if (a == null) throw new McpException("no skeleton");
                    sFscMade.Add(a);
                    a.SetPosition(sFscSims[0].Position); a.AddToWorld();
                    FscSet(a, typeof(AnatomySkeleton), "mRunFromInventory", true);
                    InteractionInstance i = FscMake(typeof(AnatomySkeleton).GetNestedType("BoneUp", kFscAll), a, sFscSims[0]);
                    FieldInfo state = typeof(InteractionInstance).GetField("mInteractionState", kFscAll);
                    state.SetValue(i, Enum.Parse(state.FieldType, "StandardEntry"));  // reset in the middle of the work
                    i.Cleanup();
                    sFscBug = !a.InInventory;
                    sFscWhat = "after a reset the skeleton from the pocket stands on the lot " + sFscBug;
                    if (a.InInventory) sFscSims[0].Inventory.RemoveByForce(a);
                    break;
                }
                case "melderphone":
                {
                    GameObject p = GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9) as GameObject;
                    if (p == null) throw new McpException("no smartphone (University Life missing?)");
                    sFscMade.Add(p);
                    p.SetPosition(sFscSims[0].Position); p.AddToWorld(); p.AddToUseList(sFscSims[0]);
                    InteractionInstance i = FscMake(typeof(MindMelderModule.InterfaceWithMelderModule), sFscObject, sFscSims[0]);
                    FscSet(i, typeof(MindMelderModule.InterfaceWithMelderModule), "mSmartPhoneVFX", VisualEffect.Create("ep11smartPhoneInteraction_main"));  // the worker is reset
                    i.Cleanup();
                    sFscBug = !p.HasBeenDestroyed;
                    sFscWhat = "after a reset the phone of the worker is left in the world " + sFscBug;
                    break;
                }
                case "testsubjectgone":
                {
                    BrainEnhancingMachine m = (BrainEnhancingMachine)sFscObject;
                    m.mTestSubject = sFscSims[1].SimDescription.SimDescriptionId;  // the subject's order has been cancelled
                    sFscSims[1].SynchronizationLevel = Sim.SyncLevel.NotStarted;
                    sFscSims[0].ClearExitReasons();
                    InteractionInstance i = FscMake(typeof(BrainEnhancingMachine.ObserveGeniusIQ), m, sFscSims[0]);
                    FscFixes("SciCheckSubject").Invoke(null, new object[] { i });
                    sFscBug = !sFscSims[0].HasExitReason(ExitReason.CanceledByScript);
                    sFscSims[0].ClearExitReasons();
                    sFscWhat = "the researcher waits on for a subject who has left " + sFscBug;
                    break;
                }
                case "samplestation":
                {
                    IResearchStation[] all = Sims3.Gameplay.Queries.GetObjects<IResearchStation>(sFscSims[0].LotCurrent);
                    FscSet(all[0].Repairable, typeof(RepairableComponent), "mBroken", true);
                    for (int n = 1; n < all.Length; n++) FscSet(all[n].Repairable, typeof(RepairableComponent), "mBroken", false);
                    InteractionInstance i = FscMake(typeof(ScientificSample.ResearchSample), FscSample(new ScientificSample.FishSampleSubject(FishType.Goldfish)), sFscSims[0]);
                    sFscSims[0].AddExitReason(ExitReason.CanceledByScript);  // the walk ends at once
                    ((FscBoolFn)FscFn(typeof(FscBoolFn), i, typeof(ScientificSample.ResearchSample), "RunFromInventory"))();
                    sFscSims[0].ClearExitReasons();
                    IResearchStation got = (IResearchStation)FscGet(i, typeof(ScientificSample.ResearchSample), "mResearchStation");
                    sFscBug = got == null || got.Repairable.Broken;
                    sFscWhat = "of " + all.Length + " stations, one broken, the Sim goes to the broken one " + sFscBug;
                    break;
                }
                case "samplenobody":
                {
                    ScientificSample.DnaSampleSubject dna = new ScientificSample.DnaSampleSubject(sFscSims[0].SimDescription);
                    FscSet(dna, typeof(ScientificSample.DnaSampleSubject), "mSubject", 12345ul);  // that Sim no longer exists
                    InteractionInstance i = FscMake(typeof(ScientificSample.CloneFromSample), FscSample(dna), sFscSims[0]);
                    FscSet(i, typeof(ScientificSample.CloneFromSample), "mResearchStation", sFscMade[0]);
                    sFscSims[0].AddExitReason(ExitReason.CanceledByScript);  // the walk ends at once
                    ((FscBoolFn)FscFn(typeof(FscBoolFn), i, typeof(ScientificSample.CloneFromSample), "RunFromInventory"))();
                    sFscBug = !sFscSims[0].HasExitReason(ExitReason.FailedToStart);
                    sFscSims[0].ClearExitReasons();
                    sFscWhat = "cloning a Sim who no longer exists begins " + sFscBug;
                    break;
                }
                case "studytestfast":
                {
                    Type t = typeof(Whiteboard.GivePresentation).GetNestedType("Definition", kFscAll);
                    object d = Activator.CreateInstance(t, true);
                    GreyedOutTooltipCallback tip = null;
                    int before = c[72082];
                    bool may = ((FscTestFn)FscFn(typeof(FscTestFn), d, t, "Test"))(sFscSims[0], (Whiteboard)sFscObject, true, ref tip);
                    sFscBug = c[72082] == before;
                    sFscWhat = "autonomy test of an empty whiteboard says " + may + ", the lists of all Sims on the lot were built first " + sFscBug;
                    break;
                }
            }
        }

        static string FscRead(int part, out bool bug)
        {
            bug = sFscBug;
            return sFscWhat;
        }

        static void FscUndo()
        {
            foreach (Sim s in sFscSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (GameObject g in sFscMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFscMade.Clear();
            sFscSims[0] = null; sFscSims[1] = null; sFscObject = null; sFscWhat = null; sFscBug = false;
            sFscSet = false; sFscBase = null;
        }
    }
}
