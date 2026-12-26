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
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Agent
{
    // Forced repros for docs/8606 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs; skills they did not have before are taken away again.
    public static partial class Handlers
    {
        static void RegisterForceShowRest()
        {
            Dispatcher.Register("poolodds_force", delegate (Args a) { return FsrRun(a, 0); });
            Dispatcher.Register("pooljoin_force", delegate (Args a) { return FsrRun(a, 1); });
            Dispatcher.Register("trampolinelevel_force", delegate (Args a) { return FsrRun(a, 2); });
            Dispatcher.Register("pensiontravel_force", delegate (Args a) { return FsrRun(a, 3); });
        }

        static readonly string[] kFsrSwitch = { "poolodds", "pooljoin", "trampolinelevel", "pensiontravel" };
        static readonly int[] kFsrWould = { 73180, 73183, 73186, 73189 };
        const BindingFlags kFsrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsrBase;
        static bool sFsrSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsrPick(params Sim[] not)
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
        static T FsrObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsrMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsrMade = new List<GameObject>();
        delegate void FsrVoidFn();
        static object FsrGet(object o, Type t, string f) { return t.GetField(f, kFsrAll).GetValue(o); }
        static void FsrSet(object o, Type t, string f, object v) { t.GetField(f, kFsrAll).SetValue(o, v); }
        static Delegate FsrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this show career for the test; undo ends it.
        static Sim sFsrHired;
        static Sim FsrPerf(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.OccupationAsPerformanceCareer == null) throw new McpException("the game refused the show career");
            sFsrHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FsrFire()
        {
            Sim s = sFsrHired;
            sFsrHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // The prop of this class that the career gives its performers.
        static T FsrProp<T>(Sims3.Gameplay.Careers.Occupation job) where T : GameObject
        {
            for (int i = 1; i <= job.HighestLevel; i++)
            {
                Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData d = job.GetLevelStaticData(i) as Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData;
                if (d == null || d.Rewards == null) continue;
                foreach (Sims3.Gameplay.Careers.XpBasedCareerReward w in d.Rewards)
                {
                    Type wt = typeof(Sims3.Gameplay.Careers.XpBasedCareerReward);  // its fields are internal
                    string v = (string)FsrGet(w, wt, "Value"), kind = FsrGet(w, wt, "Token").ToString();
                    if (v == null || kind != "Object" && kind != "SimObject") continue;
                    string[] n = v.Split('/');
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n[0], n.Length > 1 ? (ProductVersion)Enum.Parse(typeof(ProductVersion), n[1], true) : ProductVersion.BaseGame) as GameObject;
                    T t = g as T;
                    if (t != null) { sFsrMade.Add(t); return t; }
                    if (g != null) g.Destroy();
                }
            }
            throw new McpException("the career has no prop of class " + typeof(T).Name);
        }
        static readonly Sim[] sFsrSims = new Sim[2];
        static PoolTable sFsrTable;
        static Trampoline sFsrJump;
        static bool sFsrBug;
        static string sFsrWhat;

        static object FsrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsrUndo(); sFsrSet = true; FsrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsrSet; FsrUndo(); return r; }
            if (!sFsrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 73191) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsrBase = (int[])c.Clone(); FsrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsrWould[part];
            int would = c[ws] - sFsrBase[ws], fixd = c[ws + 1] - sFsrBase[ws + 1], err = c[ws + 2] - sFsrBase[ws + 2];
            bool bug;
            string detail = FsrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsrSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsrSwitch[part];
            switch (sw)
            {
                case "poolodds":
                {
                    foreach (PoolTable t in Sims3.Gameplay.Queries.GetObjects<PoolTable>()) if (t.InWorld && !t.InUse && !t.IsTableInUse()) { sFsrTable = t; break; }
                    if (sFsrTable == null) throw new McpException("no free pool table yet (the repro's buy_object step buys one)");
                    sFsrSims[0] = FsrPick(); sFsrSims[1] = FsrPick(sFsrSims);
                    break;
                }
                case "pooljoin":
                {
                    foreach (PoolTable t in Sims3.Gameplay.Queries.GetObjects<PoolTable>()) if (t.InWorld && !t.InUse && !t.IsTableInUse()) { sFsrTable = t; break; }
                    if (sFsrTable == null) throw new McpException("no free pool table yet (the repro's buy_object step buys one)");
                    sFsrSims[0] = FsrPick(); sFsrSims[1] = FsrPick(sFsrSims);
                    break;
                }
                case "trampolinelevel":
                {
                    foreach (Trampoline t in Sims3.Gameplay.Queries.GetObjects<Trampoline>()) if (t.InWorld && !t.InUse) { sFsrJump = t; break; }
                    if (sFsrJump == null) throw new McpException("trampolinelevel_force: no free trampoline (the repro's buy_object step buys one)");
                    sFsrSims[0] = FsrPick();
                    break;
                }
                case "pensiontravel":
                {
                    FsrPerf(OccupationNames.SingerCareer, 1);
                    break;
                }
            }
        }

        static void FsrTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsrSwitch[part];
            switch (sw)
            {
                case "poolodds":
                {
                    Type t = typeof(PoolTable);
                    Sim first = sFsrSims[0], second = sFsrSims[1];
                    if (first.SkillManager.GetSkillLevel(SkillNames.Pool) > 0) { first = sFsrSims[1]; second = sFsrSims[0]; }
                    bool fresh = !second.SkillManager.HasElement(SkillNames.Pool);
                    second.SkillManager.AddElement(SkillNames.Pool);
                    for (int n = 0; n < 5 && second.SkillManager.GetSkillLevel(SkillNames.Pool) < 5; n++) second.SkillManager.GetElement(SkillNames.Pool).ForceSkillLevelUp(second.SkillManager.GetSkillLevel(SkillNames.Pool) + 1);
                    FsrVoidFn begin = (FsrVoidFn)FsrFn(typeof(FsrVoidFn), sFsrTable, t, "BeginGame"), reset = (FsrVoidFn)Delegate.CreateDelegate(typeof(FsrVoidFn), sFsrTable, t.GetMethod("ResetGame", kFsrAll, null, Type.EmptyTypes, null));  // bind-ok: EA's concrete methods
                    int won = 0;
                    for (int n = 0; n < 20; n++)
                    {
                        List<Sim> players = (List<Sim>)FsrGet(sFsrTable, t, "mPlayers");
                        players.Add(first); players.Add(second);  // the beginner came to the table first
                        begin();
                        if (!((PoolTable.GameSequence)FsrGet(sFsrTable, t, "mCurrentGameSequence")).TeamAWins) won++;
                        reset();
                    }
                    if (fresh) second.SkillManager.RemoveElement(SkillNames.Pool);
                    sFsrBug = won == 0;
                    sFsrWhat = "an expert won against the beginner who came first in 20 games " + !sFsrBug;
                    break;
                }
                case "pooljoin":
                {
                    Type t = typeof(PoolTable), p = t.GetNestedType("PlayPool", kFsrAll);
                    FieldInfo state = t.GetField("mCurrentGameState", kFsrAll);
                    ((List<Sim>)FsrGet(sFsrTable, t, "mPlayers")).Add(sFsrSims[0]);
                    state.SetValue(sFsrTable, Enum.Parse(state.FieldType, "Playing"));  // one plays
                    FsrMake(p, sFsrTable, sFsrSims[1]).Cleanup();  // another one wanted to join and is cancelled on the way
                    string now = state.GetValue(sFsrTable).ToString();
                    sFsrBug = now != "Playing";
                    sFsrWhat = "after a Sim gave up joining the game is " + now;
                    ((FsrVoidFn)Delegate.CreateDelegate(typeof(FsrVoidFn), sFsrTable, t.GetMethod("ResetGame", kFsrAll, null, Type.EmptyTypes, null)))();  // bind-ok: EA's concrete method
                    break;
                }
                case "trampolinelevel":
                {
                    Type t = typeof(Trampoline).GetNestedType("Play", kFsrAll);
                    Sim s = sFsrSims[0];
                    bool fresh = !s.SkillManager.HasElement(SkillNames.Trampoline);
                    Skill k = s.SkillManager.AddElement(SkillNames.Trampoline);
                    InteractionInstance i = FsrMake(t, sFsrJump, s);
                    FsrSet(i, t, "TrampolineSkill", k);
                    FieldInfo f = typeof(Skill).GetField("SkillLevelUpEvent", kFsrAll);
                    f.SetValue(k, Delegate.Combine((Delegate)f.GetValue(k), FsrFn(f.FieldType, i, t, "TrampolineSkill_SkillLevelUpEvent")));  // as the start of a turn does
                    i.Cleanup();
                    Delegate all = (Delegate)f.GetValue(k);
                    if (all != null) foreach (Delegate d in all.GetInvocationList()) if (d.Target == (object)i) { sFsrBug = true; f.SetValue(k, Delegate.Remove(all, d)); break; }
                    if (fresh) s.SkillManager.RemoveElement(SkillNames.Trampoline);
                    sFsrWhat = "a turn that is over still listens to the skill " + sFsrBug;
                    break;
                }
                case "pensiontravel":
                {
                    FieldInfo f = typeof(ActiveCareer).GetField("mLifetimeEarningsForPensionCalculation", kFsrAll);
                    Occupation job = sFsrHired.Occupation, back = job.Clone();
                    f.SetValue(job, 5000);
                    f.SetValue(back, 0);
                    System.IO.MemoryStream m = new System.IO.MemoryStream();
                    PropertyStreamWriter pw = new PropertyStreamWriter();
                    pw.Open(new System.IO.BinaryWriter(m));
                    try { job.ExportContent(null, null, pw); }  // EA's export and import, as a trip does
                    finally { pw.Close(); }
                    PropertyStreamReader pr = new PropertyStreamReader();
                    pr.Open(new System.IO.BinaryReader(new System.IO.MemoryStream(m.ToArray())));
                    back.ImportContent(null, null, pr);
                    int got = (int)f.GetValue(back);
                    sFsrBug = got != 5000;
                    sFsrWhat = "earnings for the pension after export and import " + got + " of 5000";
                    break;
                }
            }
        }

        static string FsrRead(int part, out bool bug)
        {
            bug = sFsrBug;
            return sFsrWhat;
        }

        static void FsrUndo()
        {
            FsrFire();
            foreach (GameObject g in sFsrMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFsrMade.Clear();
            sFsrSims[0] = null; sFsrSims[1] = null; sFsrTable = null; sFsrJump = null; sFsrWhat = null; sFsrBug = false;
            sFsrSet = false; sFsrBase = null;
        }
    }
}
