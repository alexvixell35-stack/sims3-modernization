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
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/8303 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, the objects are made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceQueuedCleanup()
        {
            Dispatcher.Register("cprqueued_force", delegate (Args a) { return FqcRun(a, 0); });
            Dispatcher.Register("competitionqueued_force", delegate (Args a) { return FqcRun(a, 1); });
            Dispatcher.Register("hottubqueued_force", delegate (Args a) { return FqcRun(a, 2); });
            Dispatcher.Register("turnqueued_force", delegate (Args a) { return FqcRun(a, 3); });
        }

        static readonly string[] kFqcSwitch = { "cprqueued", "competitionqueued", "hottubqueued", "turnqueued" };
        static readonly int[] kFqcWould = { 70090, 70093, 70096, 70099 };
        const BindingFlags kFqcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFqcBase;
        static bool sFqcSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FqcPick(params Sim[] not)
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
        static T FqcObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFqcMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFqcMade = new List<GameObject>();
        delegate void FqcVoidFn();
        static object FqcGet(object o, Type t, string f) { return t.GetField(f, kFqcAll).GetValue(o); }
        static void FqcSet(object o, Type t, string f, object v) { t.GetField(f, kFqcAll).SetValue(o, v); }
        static Delegate FqcFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFqcAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FqcMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFqcAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFqcSims = new Sim[2];
        static readonly List<string> sFqcLeft = new List<string>();
        static bool sFqcBug;
        static ObjectGuid sFqcTask;
        static OutfitCategories sFqcWore;
        static int sFqcWoreIndex;
        static string sFqcWhat;

        // Sim 1 is at work on the object, the order of Sim 0 for the same work is cancelled while it waits. Is the mark of Sim 1 gone?
        static void FqcCase(string cls, string kind, string mark)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, cls, null) as GameObject;  // any model will do
            if (o == null) throw new McpException("no " + cls + " (pack missing?)");
            sFqcMade.Add(o);
            Type t = o.GetType(), k = null;
            for (; k == null && t != null; t = t.BaseType) { k = t.GetNestedType(kind, kFqcAll); if (k != null) break; }
            FieldInfo f = t.GetField(mark, kFqcAll), state = typeof(InteractionInstance).GetField("mInteractionState", kFqcAll), active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kFqcAll);
            InteractionInstance busy = FqcMake(k, o, sFqcSims[1]), waits = FqcMake(k, o, sFqcSims[0]);
            System.Collections.IList line = (System.Collections.IList)typeof(InteractionQueue).GetField("mInteractionList", kFqcAll).GetValue(sFqcSims[1].InteractionQueue);
            object was = active.GetValue(sFqcSims[1].InteractionQueue);
            state.SetValue(busy, Enum.ToObject(state.FieldType, 1));  // StandardEntry
            line.Insert(0, busy);
            active.SetValue(sFqcSims[1].InteractionQueue, true);
            try
            {
                ObjectSound sound = f.FieldType == typeof(ObjectSound) ? new ObjectSound(o.ObjectId, "spod_track_crickets_lp") : null;  // as the sleep pod starts it
                if (sound != null) sound.StartLoop();
                f.SetValue(o, f.FieldType == typeof(bool) ? (object)true : sound != null ? (object)sound : sFqcSims[1]);
                waits.Cleanup();
                object now = f.GetValue(o);
                if (now == null || now is bool && !(bool)now) sFqcLeft.Add(kind);
            }
            finally
            {
                line.Remove(busy);
                ObjectSound left = f.GetValue(o) as ObjectSound;
                if (left != null) { left.Stop(); left.Dispose(); }
                active.SetValue(sFqcSims[1].InteractionQueue, was);
                f.SetValue(o, f.FieldType == typeof(bool) ? (object)false : null);
            }
        }

        static object FqcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFqcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FqcUndo(); sFqcSet = true; FqcSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFqcSet; FqcUndo(); return r; }
            if (!sFqcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 70101) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFqcBase = (int[])c.Clone(); FqcTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFqcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFqcWould[part];
            int would = c[ws] - sFqcBase[ws], fixd = c[ws + 1] - sFqcBase[ws + 1], err = c[ws + 2] - sFqcBase[ws + 2];
            bool bug;
            string detail = FqcRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FqcSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFqcSwitch[part];
            switch (sw)
            {
                case "cprqueued":
                {
                    // a Sim with work clothes: EA would first have to make some for the others
                    List<Sim> not = new List<Sim>();
                    Sim s = FqcPick();
                    for (int k = 0; k < 40 && s.SimDescription.GetOutfitCount(OutfitCategories.Career) == 0; k++) { not.Add(s); s = FqcPick(not.ToArray()); }
                    if (s.SimDescription.GetOutfitCount(OutfitCategories.Career) == 0) throw new McpException("cprqueued_force: no NPC with work clothes among the first 40");
                    sFqcSims[0] = s; sFqcSims[1] = FqcPick(sFqcSims);
                    sFqcWore = s.CurrentOutfitCategory; sFqcWoreIndex = s.CurrentOutfitIndex;
                    s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                    break;
                }
                case "competitionqueued":
                {
                    sFqcSims[0] = FqcPick(); sFqcSims[1] = FqcPick(sFqcSims);
                    break;
                }
                case "hottubqueued":
                {
                    sFqcSims[0] = FqcPick(); sFqcSims[1] = FqcPick(sFqcSims);
                    break;
                }
                case "turnqueued":
                {
                    sFqcSims[0] = FqcPick(); sFqcSims[1] = FqcPick(sFqcSims);
                    break;
                }
            }
        }

        static void FqcTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFqcSwitch[part];
            switch (sw)
            {
                case "cprqueued":
                {
                    InteractionInstance i = Lifeguard.GiveCPR.Singleton.CreateInstance(sFqcSims[1], sFqcSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    Sim a = sFqcSims[0];
                    sFqcWhat = "the cleanup has not ended";
                    sFqcTask = Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        i.Cleanup();  // the order is cancelled while it waits in the queue
                        sFqcBug = a.CurrentOutfitCategory != OutfitCategories.Everyday;
                        sFqcWhat = "after the cancel the Sim wears " + a.CurrentOutfitCategory;
                    }));
                    break;
                }
                case "competitionqueued":
                {
                    foreach (string kind in new string[] { "EnterEquestrianCompetition" })
                    {
                        FqcCase("Sims3.Gameplay.Objects.RabbitHoles.EquestrianCenter", kind, "mSimInEquestrianCompetition");
                    }
                    sFqcWhat = sFqcLeft.Count == 0 ? "the Sim at work keeps the object" : "taken from the Sim at work by a cancelled order: " + string.Join(", ", sFqcLeft.ToArray());
                    sFqcBug = sFqcLeft.Count > 0;
                    break;
                }
                case "hottubqueued":
                {
                    foreach (string kind in new string[] { "RepairHotTub", "UpgradePreventBreakage", "UpgradeImproveJets", "Tinker" })
                    {
                        FqcCase("Sims3.Gameplay.Objects.Plumbing.HotTub4Seated", kind, "mIsBeingWorkedOn");
                    }
                    sFqcWhat = sFqcLeft.Count == 0 ? "the Sim at work keeps the object" : "taken from the Sim at work by a cancelled order: " + string.Join(", ", sFqcLeft.ToArray());
                    sFqcBug = sFqcLeft.Count > 0;
                    break;
                }
                case "turnqueued":
                {
                    FqcCase("Sims3.Gameplay.Objects.Entertainment.ElectroDanceSphere", "Spin", "mCurrentRider");
                    foreach (string kind in new string[] { "BoneUp", "TestSkeletal" })
                    {
                        FqcCase("Sims3.Gameplay.Objects.HobbiesSkills.Science.AnatomySkeleton", kind, "mRunFromInventory");
                    }
                    foreach (string kind in new string[] { "SuperSleepTM", "SuperNapTM" })
                    {
                        FqcCase("Sims3.Store.Objects.SleepPodFuture,Sims3StoreObjects", kind, "mSleepwaveSoundHandle");
                    }
                    sFqcWhat = sFqcLeft.Count == 0 ? "the Sim at work keeps the object" : "taken from the Sim at work by a cancelled order: " + string.Join(", ", sFqcLeft.ToArray());
                    sFqcBug = sFqcLeft.Count > 0;
                    break;
                }
            }
        }

        static string FqcRead(int part, out bool bug)
        {
            Sim.SwitchOutfitHelper h = part == 0 && sFqcSims[0] != null ? sFqcSims[0].ActiveSwitchOutfitHelper : null;
            if (h != null && !sFqcBug)
            {
                // EA waits for the clothes and the spin: that the change has begun is enough
                OutfitCategories to = (OutfitCategories)FqcGet(h, typeof(Sim.SwitchOutfitHelper), "mCategory");
                if (h.WillChange && to == OutfitCategories.Career) { bug = true; return "after the cancel the Sim is changing into " + to; }
            }
            bug = sFqcBug;
            return sFqcWhat;
        }

        static void FqcUndo()
        {
            if (sFqcTask != ObjectGuid.InvalidObjectGuid)
            {
                Simulator.DestroyObject(sFqcTask);  // it may still wait for the clothes
                sFqcTask = ObjectGuid.InvalidObjectGuid;
                Sim s = sFqcSims[0];
                if (s != null && !s.HasBeenDestroyed)
                {
                    if (s.ActiveSwitchOutfitHelper != null) { s.ActiveSwitchOutfitHelper.Dispose(); s.SetObjectToReset(); }
                    s.SwitchToOutfitWithoutSpin(sFqcWore, sFqcWoreIndex);
                }
            }
            foreach (GameObject g in sFqcMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFqcMade.Clear();
            sFqcLeft.Clear();
            sFqcSims[0] = null; sFqcSims[1] = null; sFqcWhat = null; sFqcBug = false;
            sFqcSet = false; sFqcBase = null;
        }
    }
}
