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
using Sims3.Gameplay.Careers;

namespace Ts3Agent
{
    // Forced repros for docs/8802 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceAmbObjects()
        {
            Dispatcher.Register("junkempty_force", delegate (Args a) { return FaoRun(a, 0); });
            Dispatcher.Register("junkmessage_force", delegate (Args a) { return FaoRun(a, 1); });
            Dispatcher.Register("clotheshome_force", delegate (Args a) { return FaoRun(a, 2); });
            Dispatcher.Register("tattoopay_force", delegate (Args a) { return FaoRun(a, 3); });
            Dispatcher.Register("housecallload_force", delegate (Args a) { return FaoRun(a, 4); });
            Dispatcher.Register("consignlist_force", delegate (Args a) { return FaoRun(a, 5); });
            Dispatcher.Register("stylistweights_force", delegate (Args a) { return FaoRun(a, 6); });
        }

        static readonly string[] kFaoSwitch = { "junkempty", "junkmessage", "clotheshome", "tattoopay", "housecallload", "consignlist", "stylistweights" };
        static readonly int[] kFaoWould = { 75060, 75063, 75066, 75069, 75072, 75075, 75078 };
        const BindingFlags kFaoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFaoBase;
        static bool sFaoSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FaoPick(params Sim[] not)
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
        static T FaoObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFaoMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFaoMade = new List<GameObject>();
        delegate void FaoVoidFn();
        static object FaoGet(object o, Type t, string f) { return t.GetField(f, kFaoAll).GetValue(o); }
        static void FaoSet(object o, Type t, string f, object v) { t.GetField(f, kFaoAll).SetValue(o, v); }
        static Delegate FaoFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFaoAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FaoMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFaoAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // Runs a public static method of ts3fixes (the pass that a world load starts).
        static void FaoOurs(string method)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(method, BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("ts3fixes has no " + method);
        }
        delegate void FaoEventFn(StateMachineClient smc, IEvent evt);
        static readonly Sim[] sFaoSims = new Sim[2];
        static Sims3.Gameplay.Objects.Environment.JunkPile sFaoPile;
        static Sims3.Gameplay.Objects.Appliances.Clothesline sFaoLine;
        static Lot sFaoLot;
        static int sFaoScrap;
        static bool sFaoBug;
        static string sFaoWhat;

        static object FaoRun(Args a, int part)
        {
            RequireLive();
            string sw = kFaoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FaoUndo(); sFaoSet = true; FaoSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFaoSet; FaoUndo(); return r; }
            if (!sFaoSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 75080) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFaoBase = (int[])c.Clone(); FaoTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFaoBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFaoWould[part];
            int would = c[ws] - sFaoBase[ws], fixd = c[ws + 1] - sFaoBase[ws + 1], err = c[ws + 2] - sFaoBase[ws + 2];
            bool bug;
            string detail = FaoRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FaoSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFaoSwitch[part];
            switch (sw)
            {
                case "junkempty":
                {
                    sFaoPile = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(Sims3.Gameplay.Objects.Environment.JunkPileSmall).FullName, null) as Sims3.Gameplay.Objects.Environment.JunkPile;
                    if (sFaoPile == null) throw new McpException("junkempty_force: no junk pile can be made");
                    sFaoMade.Add(sFaoPile);
                    sFaoPile.SetPosition(PlumbBob.SelectedActor.Position + new Vector3(4f, 0f, 0f)); sFaoPile.AddToWorld();
                    sFaoScrap = (int)FaoGet(sFaoPile, typeof(Sims3.Gameplay.Objects.Environment.JunkPile), "mScrapAmount");
                    sFaoSims[0] = FaoPick();
                    break;
                }
                case "clotheshome":
                {
                    foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && l.LaundryManager != null) { sFaoLot = l; break; }
                    if (sFaoLot == null) throw new McpException("clotheshome_force: no community lot");
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.IsHuman && !s.IsSelectable && s.LotHome != null && s.LotHome.LaundryManager != null && s.Household != null) { sFaoSims[0] = s; break; }
                    if (sFaoSims[0] == null) throw new McpException("clotheshome_force: no NPC with a home");
                    sFaoLine = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(Sims3.Gameplay.Objects.Appliances.Clothesline).FullName, null) as Sims3.Gameplay.Objects.Appliances.Clothesline;
                    if (sFaoLine == null) throw new McpException("clotheshome_force: no clothesline");
                    if (!sFaoLine.InWorld) { sFaoMade.Add(sFaoLine); sFaoLine.SetPosition(sFaoLot.GetCenterPosition()); sFaoLine.AddToWorld(); }
                    if (!sFaoLine.LotCurrent.IsCommunityLot) throw new McpException("clotheshome_force: the clothesline is not on a community lot");
                    break;
                }
                case "housecallload":
                {
                    sFaoSims[0] = FaoPick();
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (o != sFaoSims[0] && o.IsHuman && !o.IsSelectable && o.InWorld && o.Occupation == null && o.LotCurrent != null && !o.LotCurrent.IsWorldLot && o.SimDescription.YoungAdultOrAbove) { sFaoSims[1] = o; break; }
                    if (sFaoSims[1] == null) throw new McpException("housecallload_force: no NPC without a job");
                    Medical m = new Medical();  // lent for the test
                    m.OwnerDescription = sFaoSims[1].SimDescription;
                    FaoSet(sFaoSims[1].CareerManager, typeof(CareerManager), "mJob", m);
                    JobCreationSpec spec = new JobCreationSpec(m, JobId.HouseCall);
                    spec.mLot = sFaoSims[0].LotCurrent;
                    MedicalJob job = new MedicalJob(spec);
                    List<TaskId> tasks = new List<TaskId>();
                    tasks.Add(TaskId.HouseCall);
                    FaoSet(job, typeof(Job), "mTasks", tasks);
                    FaoSet(job, typeof(Job), "mPendingTasks", new List<TaskId>(tasks));
                    FaoSet(job, typeof(MedicalJob), "mHouseCallSim", sFaoSims[0]);
                    Dictionary<Lot, Job> jobs = new Dictionary<Lot, Job>();
                    jobs[spec.mLot] = job;
                    FaoSet(m, typeof(Occupation), "mJobs", jobs);
                    break;
                }
                case "stylistweights":
                {
                    sFaoSims[0] = FaoPick();
                    sFaoSims[1] = FaoPick(sFaoSims[0]);
                    break;
                }
            }
        }

        static void FaoTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFaoSwitch[part];
            switch (sw)
            {
                case "junkempty":
                {
                    Type t = typeof(Sims3.Gameplay.Objects.Environment.JunkPile).GetNestedType("DigThrough", kFaoAll);
                    sFaoPile.DEBUG_SetScrapAmount(-1);  // two Sims took the last piece, as old saves have it
                    FaoOurs("AobLoadPass");
                    int left = (int)FaoGet(sFaoPile, typeof(Sims3.Gameplay.Objects.Environment.JunkPile), "mScrapAmount");
                    sFaoBug = !sFaoPile.IsEmpty;
                    sFaoWhat = "a pile with " + left + " pieces left can still be dug in " + sFaoBug;
                    break;
                }
                case "junkmessage":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "clotheshome":
                {
                    int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    int before = c[75067];
                    Type t = typeof(Sims3.Gameplay.Objects.Appliances.Clothesline).GetNestedType("GetCleanLaundry", kFaoAll);
                    InteractionInstance i = FaoMake(t, sFaoLine, sFaoSims[0]);
                    ((FaoEventFn)FaoFn(typeof(FaoEventFn), i, t, "OnAnimationEvent"))(null, null);  // the laundry is taken down
                    sFaoBug = c[75067] == before;
                    sFaoWhat = "laundry of a community lot reached the home of the Sim " + !sFaoBug;
                    break;
                }
                case "tattoopay":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "housecallload":
                {
                    FaoOurs("AobLoadPass");  // the exam is not saved with the Sims, so after a load it is not there
                    bool there = false;
                    foreach (InteractionObjectPair p in sFaoSims[0].Interactions) there |= p.InteractionDefinition is Medical.GiveFollowUpExamInteraction.Definition;
                    sFaoBug = !there;
                    sFaoWhat = "after a load the patient has the follow-up exam " + there;
                    break;
                }
                case "consignlist":
                {
                    Type t = typeof(Sims3.Gameplay.Objects.Register.ConsignmentRegister);
                    Dictionary<ObjectGuid, float> d = (Dictionary<ObjectGuid, float>)FaoGet(null, t, "sConsignAttempts");
                    ObjectGuid old = new ObjectGuid(7uL);
                    d[old] = 0f;  // an item that was offered once and is fresh again
                    ((FaoVoidFn)Delegate.CreateDelegate(typeof(FaoVoidFn), t.GetMethod("OnDailyAlarm", kFaoAll)))();  // bind-ok: EA's static method
                    sFaoBug = d.ContainsKey(old);
                    d.Remove(old);
                    sFaoWhat = "an item that is fresh again is still in the saved list " + sFaoBug;
                    break;
                }
                case "stylistweights":
                {
                    FieldInfo f = typeof(Styling).GetField("kCustomerReactionWeightsGoodMakeoverNPC", kFaoAll);
                    float[] w = (float[])f.GetValue(null);
                    float[] was = (float[])w.Clone();
                    Styling.GetCustomerReactionType(sFaoSims[0], sFaoSims[1], Styling.MakeoverOutcome.Success, true, null);  // this one customer must not dislike it
                    sFaoBug = w[2] != was[2];
                    sFaoWhat = "tuned odds of a bad reaction before " + was[2] + ", after one makeover " + w[2];
                    Array.Copy(was, w, was.Length);
                    break;
                }
            }
        }

        static string FaoRead(int part, out bool bug)
        {
            bug = sFaoBug;
            return sFaoWhat;
        }

        static void FaoUndo()
        {
            if (sFaoPile != null && !sFaoPile.HasBeenDestroyed) sFaoPile.DEBUG_SetScrapAmount(sFaoScrap);
            if (sFaoSims[1] != null && sFaoSims[1].Occupation is Medical)
            {
                FaoSet(sFaoSims[1].CareerManager, typeof(CareerManager), "mJob", null);
                sFaoSims[0].RemoveInteractionByType(Medical.GiveFollowUpExamInteraction.Singleton);
                sFaoSims[1].RemoveInteractionByType(Medical.GiveFollowUpExamInteraction.Singleton);
            }
            foreach (GameObject g in sFaoMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFaoMade.Clear();
            sFaoSims[0] = null; sFaoSims[1] = null; sFaoPile = null; sFaoLine = null; sFaoLot = null; sFaoWhat = null; sFaoBug = false;
            sFaoSet = false; sFaoBase = null;
        }
    }
}
