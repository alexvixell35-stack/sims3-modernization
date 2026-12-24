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
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace.CustomContent;

namespace Ts3Agent
{
    // Forced repros for docs/8200 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Pieces are new, out of the world, and destroyed at the end; the station is bought on a community lot by the repro.
    public static partial class Handlers
    {
        static void RegisterForceSculpture()
        {
            Dispatcher.Register("sculptopppay_force", delegate (Args a) { return FscRun(a, 0); });
            Dispatcher.Register("sculptfinishedkeep_force", delegate (Args a) { return FscRun(a, 1); });
            Dispatcher.Register("icemeltkeep_force", delegate (Args a) { return FscRun(a, 2); });
            Dispatcher.Register("sculptstuckdone_force", delegate (Args a) { return FscRun(a, 3); });
            Dispatcher.Register("sculptclockreset_force", delegate (Args a) { return FscRun(a, 4); });
            Dispatcher.Register("npcsculptsell_force", delegate (Args a) { return FscRun(a, 5); });
        }

        static readonly string[] kFscSwitch = { "sculptopppay", "sculptfinishedkeep", "icemeltkeep", "sculptstuckdone", "sculptclockreset", "npcsculptsell" };
        static readonly int[] kFscWould = { 69000, 69003, 69006, 69009, 69012, 69015 };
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
        static Sim sFscSim;
        static SculptingStation sFscStation;
        static GameObject sFscA, sFscB;
        static bool sFscBug, sFscSkill;
        static string sFscWhat;
        delegate float FscFloatFn();
        delegate string FscAddFn(Sim actor, Sim target, SculptingSkill.SkillSculptureData sculpture, SculptureComponent.SculptureMaterial material, SculptingSkill skill);

        // A sculptable object that is not of class Sculpture (a chair, a table...), new and out of the world.
        static GameObject FscNotASculpture()
        {
            foreach (SculptingSkill.SkillSculptureData d in SculptingSkill.AllSculptureData)
            {
                if (d.RewardOnly || d.TraitOnly || (d.MaterialsAllowed & SculptureComponent.SculptureMaterial.Stone) == 0) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(d.MedatorInstanceName, d.ProductVersion, null, null) as GameObject;
                if (g == null) continue;
                // no gnomes: EA makes a gnome of ice into one of stone (SculptureComponent.SetSculptureInfo)
                if (!(g is Sims3.Gameplay.Objects.Decorations.Sculpture) && !(g is IMagicGnome) && g.ItemComp != null) { sFscMade.Add(g); return g; }
                g.Destroy();
            }
            throw new McpException("no sculptable object of another class");
        }

        // Piece A, finished, exported and imported into piece B as a trip does.
        static void FscPair(bool ice)
        {
            sFscA = GlobalFunctions.CreateObjectOutOfWorld("sculptureVaseCeramic") as GameObject;
            if (sFscA == null || sFscA.GetType() == typeof(FailureObject)) { if (sFscA != null) sFscA.Destroy(); sFscA = FscNotASculpture(); }
            sFscMade.Add(sFscA);
            sFscB = FscNotASculpture();
            foreach (GameObject g in new GameObject[] { sFscA, sFscB }) g.AddComponent<SculptureComponent>(new object[0]);
            sFscA.SculptureComponent.SetSculptureInfo(sFscSim, ice ? SculptureComponent.SculptureMaterial.Ice : SculptureComponent.SculptureMaterial.Stone, 100f, SculptingSkill.SculptureQuality.Normal, null);
            sFscA.SculptureComponent.IsFinished = true;
            if (ice)
            {
                // SIMULATED: the alarm of EA's StartMelting set by hand; whether EA sets it depends on the sculptor (Ice Personality)
                SculptureComponent sc = sFscA.SculptureComponent;
                if (sc.Material != SculptureComponent.SculptureMaterial.Ice) throw new McpException("setup: the test piece did not become ice");
                AlarmHandle h = sFscA.AddAlarm(5f, TimeUnit.Hours, (AlarmTimerCallback)FscFn(typeof(AlarmTimerCallback), sc, typeof(SculptureComponent), "AdvanceMeltStage"), "Ice Sculpture Melt Stage", AlarmType.NeverPersisted);
                if (h == AlarmHandle.kInvalidHandle) throw new McpException("setup: EA gave no alarm to the test piece");
                FscSet(sc, typeof(SculptureComponent), "mMeltingAlarm", h);
            }
            System.IO.MemoryStream m = new System.IO.MemoryStream();
            PropertyStreamWriter pw = new PropertyStreamWriter();
            pw.Open(new System.IO.BinaryWriter(m));
            try { sFscA.SculptureComponent.ExportContent(null, null, pw); }
            finally { pw.Close(); }
            PropertyStreamReader pr = new PropertyStreamReader();
            pr.Open(new System.IO.BinaryReader(new System.IO.MemoryStream(m.ToArray())));
            try { sFscB.SculptureComponent.ImportContent(null, null, pr); }
            finally { pr.Close(); }
        }

        static void FscStation(string sw)
        {
            foreach (SculptingStation s in Sims3.Gameplay.Queries.GetObjects<SculptingStation>())
                if (s.InWorld && !s.InUse && s.GetContainedObject(Slot.ContainmentSlot_0) == null && s.LotCurrent != null && s.LotCurrent.IsCommunityLot) { sFscStation = s; break; }
            if (sFscStation == null) throw new McpException(sw + "_force: no empty sculpting station on a community lot (the repro's buy_object step buys one)");
        }

        // EA's own start of a clay sculpture on the station.
        static void FscStart(bool dummy)
        {
            SculptingSkill k = sFscSim.SkillManager.GetElement(SkillNames.Sculpting) as SculptingSkill;
            if (k == null) { k = sFscSim.SkillManager.AddElement(SkillNames.Sculpting) as SculptingSkill; sFscSkill = true; }
            SculptingSkill.SkillSculptureData d = null;
            foreach (SculptingSkill.SkillSculptureData x in SculptingSkill.AllSculptureData) if (!x.RewardOnly && !x.TraitOnly && (x.MaterialsAllowed & SculptureComponent.SculptureMaterial.Clay) != 0) { d = x; break; }
            ((FscAddFn)FscFn(typeof(FscAddFn), sFscStation, typeof(SculptingStation), "AddSculptureAndMediumToStation"))(sFscSim, null, d, SculptureComponent.SculptureMaterial.Clay, k);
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
            if (c == null || c.Length <= 69017) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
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
            if (sw != "sculptopppay") sFscSim = FscPick();
            switch (sw)
            {
                case "sculptopppay":
                {
                    sFscSim = Sim.ActiveActor;
                    if (sFscSim == null || sFscSim.Household == null) throw new McpException("sculptopppay_force: no active Sim");
                    break;
                }
                case "sculptstuckdone":
                {
                    FscStation(sw);
                    break;
                }
                case "sculptclockreset":
                {
                    FscStation(sw);
                    break;
                }
                case "npcsculptsell":
                {
                    FscStation(sw);
                    if (!sFscStation.LotCurrent.IsCommunityLot) throw new McpException("npcsculptsell_force: the station is not on a community lot");
                    break;
                }
            }
        }

        static void FscTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFscSwitch[part];
            switch (sw)
            {
                case "sculptopppay":
                {
                    // EA's opportunity "deliver a stone sculpture", with a stone sculpture that is a chair, table, toilet or the like in the family inventory
                    Opportunity op = ((Dictionary<ulong, Opportunity>)typeof(GenericManager<OpportunityNames, Opportunity, Opportunity>).GetField("sDictionary", kFscAll).GetValue(null))[(ulong)OpportunityNames.EP2_SkillSculpting_StoneSculpture].Clone();
                    op.Actor = sFscSim;
                    Inventory inv = sFscSim.Household.SharedFamilyInventory.Inventory;
                    FscSet(op, typeof(Opportunity), "mDestinationInventory", inv);
                    // EA fills in the number when the opportunity is given to a Sim (the least number of the table); in the table itself it is 0
                    Opportunity.OpportunitySharedData.RequiredItem want = op.SharedData.mRequiredItems[0];
                    int was = want.mTargetInteractionNumberItemsRequired;
                    int need = was > 0 ? was : want.mTargetInteractionNumberItemsRequiredMin;
                    if (need <= 0) throw new McpException("setup: the opportunity asks for no sculpture");
                    if (inv.FindAll<GameObject>(false).Exists(delegate (GameObject g) { return g.SculptureComponent != null; })) throw new McpException("sculptopppay_force: the family inventory holds sculptures; they would be handed in");
                    string kind = null;
                    for (int i = 0; i < need; i++)
                    {
                        GameObject g = FscNotASculpture();
                        g.AddComponent<SculptureComponent>(new object[0]);
                        g.SculptureComponent.SetSculptureInfo(null, SculptureComponent.SculptureMaterial.Stone, 1000f, SculptingSkill.SculptureQuality.Normal, null);
                        g.SculptureComponent.IsFinished = true;
                        if (!inv.TryToAdd(g)) throw new McpException("sculptopppay_force: the family inventory refused the piece");
                        kind = g.GetType().Name;
                    }
                    want.mTargetInteractionNumberItemsRequired = need;
                    List<IGameObject> handed;
                    try { handed = op.RemoveTurnInObjectsFromInventory(); }
                    finally { want.mTargetInteractionNumberItemsRequired = was; }
                    if (handed.Count != need) throw new McpException("setup: EA took " + handed.Count + " of " + need + " test pieces (" + kind + ")");
                    foreach (IGameObject g in handed) g.Destroy();  // as Opportunity.OnCompletion does before it gives the rewards
                    int paid = OpportunitiesVariableRewardFunctions.CalculateSculptureReward(handed);
                    sFscBug = handed.Count == need && paid < 1250 * need;
                    sFscWhat = handed.Count + " stone " + kind + " worth 1000 handed in, paid " + paid;
                    break;
                }
                case "sculptfinishedkeep":
                {
                    FscPair(false);
                    sFscBug = !sFscB.SculptureComponent.IsFinished;
                    sFscWhat = "finished after export and import " + sFscB.SculptureComponent.IsFinished + ", can be viewed " + sFscB.SculptureComponent.IsViewable(Sim.ActiveActor);
                    break;
                }
                case "icemeltkeep":
                {
                    FscPair(true);
                    sFscWhat = "ice sculpture exported and imported";
                    break;
                }
                case "sculptstuckdone":
                {
                    FscStart(false);
                    FieldInfo st = typeof(SculptingStation).GetField("mCurState", kFscAll);
                    st.SetValue(sFscStation, Enum.ToObject(st.FieldType, 4));  // the last stage is over, EA's FinishSculpture has not run
                    sFscStation.SetObjectToReset();
                    sFscWhat = "station reset in the last seconds of a sculpture";
                    break;
                }
                case "sculptclockreset":
                {
                    FscSet(sFscStation, typeof(SculptingStation), "mSculptTimeRemaining", 3f);  // three minutes were left on the scrapped piece
                    FscStart(false);
                    float left = (float)FscGet(sFscStation, typeof(SculptingStation), "mSculptTimeRemaining");
                    float full = ((FscFloatFn)FscFn(typeof(FscFloatFn), sFscStation, typeof(SculptingStation), "TimePerStage"))();
                    sFscBug = left < full - 0.1f;
                    sFscWhat = "first stage of a new sculpture " + left + " of " + full + " minutes";
                    break;
                }
                case "npcsculptsell":
                {
                    FscStart(false);
                    sFscStation.FinishSculpture(sFscSim);
                    bool selling = false;
                    foreach (InteractionInstance i in sFscSim.InteractionQueue.InteractionList) if (i.Target == sFscStation) selling = true;
                    sFscBug = !selling;
                    sFscWhat = "an NPC finished a sculpture on a community station, sells it " + selling;
                    break;
                }
            }
        }

        static string FscRead(int part, out bool bug)
        {
            string sw = kFscSwitch[part];
            if (sw == "icemeltkeep") { sFscBug = (AlarmHandle)FscGet(sFscB.SculptureComponent, typeof(SculptureComponent), "mMeltingAlarm") == AlarmHandle.kInvalidHandle; sFscWhat = "ice sculpture goes on melting after export and import " + !sFscBug; }
            if (sw == "sculptstuckdone") { sFscBug = Convert.ToInt32(FscGet(sFscStation, typeof(SculptingStation), "mCurState")) == 4; sFscWhat = "station still stuck in the last stage after a reset " + sFscBug; }
            bug = sFscBug;
            return sFscWhat;
        }

        static void FscUndo()
        {
            if (sFscStation != null && !sFscStation.HasBeenDestroyed)
            {
                if (sFscSim != null && !sFscSim.HasBeenDestroyed) sFscSim.InteractionQueue.CancelAllInteractions();
                foreach (Slot s in new Slot[] { Slot.ContainmentSlot_0, Slot.ContainmentSlot_1 })
                {
                    IGameObject o = sFscStation.GetContainedObject(s);
                    if (o != null) { o.UnParent(); o.Destroy(); }
                }
                FieldInfo st = typeof(SculptingStation).GetField("mCurState", kFscAll);
                st.SetValue(sFscStation, Enum.ToObject(st.FieldType, -1));
            }
            foreach (GameObject g in sFscMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFscMade.Clear();
            if (sFscSkill && sFscSim != null && sFscSim.SkillManager != null) sFscSim.SkillManager.RemoveElement(SkillNames.Sculpting);
            sFscSim = null; sFscStation = null; sFscA = null; sFscB = null; sFscWhat = null; sFscBug = false; sFscSkill = false;
            sFscSet = false; sFscBase = null;
        }
    }
}
