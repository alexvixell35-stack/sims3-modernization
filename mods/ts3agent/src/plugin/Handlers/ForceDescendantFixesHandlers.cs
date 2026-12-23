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
using Sims3.SimIFace.CAS;
using Info = Sims3.Gameplay.TimeTravel.FutureDescendantService.FutureDescendantHouseholdInfo;

namespace Ts3Agent
{
    // Forced repros for docs/8401 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The families, small records and moves are made for the test and taken back. The lots are empty residential lots. The arrival
    // steps run in this world under EA's own world override (GameUtils.CheatOverrideCurrentWorld), only for the length of the call.
    public static partial class Handlers
    {
        static void RegisterForceDescendantFixes()
        {
            Dispatcher.Register("descwealthkeep_force", delegate (Args a) { return FdfqRun(a, 0); });
            Dispatcher.Register("descalmanacsafe_force", delegate (Args a) { return FdfqRun(a, 1); });
            Dispatcher.Register("descoccultkeep_force", delegate (Args a) { return FdfqRun(a, 2); });
            Dispatcher.Register("descemptyhome_force", delegate (Args a) { return FdfqRun(a, 3); });
            Dispatcher.Register("descleaveoldhome_force", delegate (Args a) { return FdfqRun(a, 4); });
            Dispatcher.Register("deschomebands_force", delegate (Args a) { return FdfqRun(a, 5); });
        }

        static readonly string[] kFdfqSwitch = { "descwealthkeep", "descalmanacsafe", "descoccultkeep", "descemptyhome", "descleaveoldhome", "deschomebands" };
        static readonly int[] kFdfqWould = { 71030, 71033, 71036, 71039, 71042, 71045 };
        const BindingFlags kFdfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFdfqBase;
        static bool sFdfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FdfqPick(params Sim[] not)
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
        static T FdfqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFdfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFdfqMade = new List<GameObject>();
        delegate void FdfqVoidFn();
        static object FdfqGet(object o, Type t, string f) { return t.GetField(f, kFdfqAll).GetValue(o); }
        static void FdfqSet(object o, Type t, string f, object v) { t.GetField(f, kFdfqAll).SetValue(o, v); }
        static Delegate FdfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFdfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FdfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFdfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly string[] kFdfqLots = { "mAvailableUltraPoorLots", "mAvailablePoorLots", "mAvailableMiddleLots", "mAvailableRichLots" };
        static readonly Household[] sFdfqHome = new Household[2];
        static readonly SimDescription[] sFdfqDesc = new SimDescription[2];
        static readonly Lot[] sFdfqLot = new Lot[2];
        static readonly List<ulong> sFdfqMinis = new List<ulong>();
        static Info sFdfqInfo;
        static int[] sFdfqWas;
        static bool sFdfqBug;
        static string sFdfqWhat;
        delegate void FdfqInfoFn(Info i);
        delegate bool FdfqHomeFn(ref Info i);
        delegate void FdfqAct();

        static FutureDescendantService FdfqService()
        {
            FutureDescendantService s = FutureDescendantService.GetInstance();
            if (s == null) throw new McpException("no descendant service (Into the Future is not installed)");
            return s;
        }

        static List<Info> FdfqList(string name)
        {
            object d = typeof(FutureDescendantService).GetField("sPersistableData", kFdfqAll).GetValue(null);
            return (List<Info>)d.GetType().GetField(name, kFdfqAll).GetValue(d);
        }

        // Runs a step with EA's own world override set to Oasis Landing: the arrival code, on this world's lots.
        static void FdfqInFuture(FdfqAct a)
        {
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            GameUtils.CheatOverrideCurrentWorld = WorldName.FutureWorld;
            try { a(); }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
        }

        // A test household of one adult; the first one gets an entry as descendants.
        static void FdfqFamily(int n)
        {
            sFdfqHome[n] = Household.Create();
            sFdfqDesc[n] = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult);
            sFdfqHome[n].Add(sFdfqDesc[n]);
            sFdfqHome[n].Name = sFdfqDesc[n].LastName;
            if (n != 0) return;
            sFdfqInfo = new Info();
            sFdfqInfo.mHouseholdId = sFdfqHome[0].HouseholdId;
            sFdfqInfo.mHouseholdMembers.Add(sFdfqDesc[0].SimDescriptionId);
        }

        // Two residential lots without a household.
        static void FdfqLots()
        {
            int n = 0;
            foreach (Lot l in LotManager.AllLots)
                if (n < 2 && l != null && l.IsResidentialLot && !l.IsWorldLot && l.Household == null && !l.IsApartmentLot && !l.IsHouseboatLot()) sFdfqLot[n++] = l;
            if (n < 2) throw new McpException("no two empty residential lots");
        }

        static void FdfqClasses(List<Lot> homes)
        {
            for (int i = 0; i < 4; i++) FdfqSet(FdfqService(), typeof(FutureDescendantService), kFdfqLots[i], i == 0 ? homes : new List<Lot>());
        }

        static object FdfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FdfqUndo(); sFdfqSet = true; FdfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFdfqSet; FdfqUndo(); return r; }
            if (!sFdfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 71047) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFdfqBase = (int[])c.Clone(); FdfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFdfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFdfqWould[part];
            int would = c[ws] - sFdfqBase[ws], fixd = c[ws + 1] - sFdfqBase[ws + 1], err = c[ws + 2] - sFdfqBase[ws + 2];
            bool bug;
            string detail = FdfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FdfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFdfqSwitch[part];
            switch (sw)
            {
                case "descwealthkeep":
                {
                    FdfqService().GetTimeAlmanacDescendantHouseholdData();  // makes the entries for the active household, as the almanac does
                    foreach (Info i in FdfqList("ActiveDescendantHouseholdsInfo")) if (i.HasAncestorFromHousehold(Household.ActiveHousehold)) { sFdfqInfo = i; break; }
                    if (sFdfqInfo == null) throw new McpException("descwealthkeep_force: the active household has no descendants entry");
                    sFdfqWas = new int[] { sFdfqInfo.mPreviousHouseholdWealthScore, sFdfqInfo.mCurrentHouseholdWealthScore };
                    break;
                }
                case "descalmanacsafe":
                {
                    Sim s = FdfqPick();
                    sFdfqInfo = new Info();  // the descendants of a relative who is not in the active household, as after a trip without him
                    sFdfqInfo.AddProgenitorSim(s.SimDescription.SimDescriptionId);
                    sFdfqInfo.AddAncestorSim(s.SimDescription.SimDescriptionId);
                    FdfqList("ActiveDescendantHouseholdsInfo").Add(sFdfqInfo);
                    break;
                }
                case "descoccultkeep":
                {
                    FdfqFamily(0);
                    System.Collections.IDictionary minis = (System.Collections.IDictionary)typeof(MiniSimDescription).GetField("sMiniSims", kFdfqAll).GetValue(null);
                    FieldInfo flags = typeof(MiniSimDescription).GetField("mStatusFlags", kFdfqAll);
                    for (ulong n = 1; n <= 4; n++)
                    {
                        MiniSimDescription m = (MiniSimDescription)Activator.CreateInstance(typeof(MiniSimDescription), true);  // a vampire who stayed at home
                        ulong id = 0xFDF0000000000000UL + n;
                        FdfqSet(m, typeof(MiniSimDescription), "mSimDescriptionId", id);
                        FdfqSet(m, typeof(MiniSimDescription), "mHomeWorld", GameUtils.GetCurrentWorld());
                        flags.SetValue(m, Enum.ToObject(flags.FieldType, 0x200u));
                        minis[id] = m;
                        sFdfqMinis.Add(id);
                        sFdfqInfo.AddProgenitorSim(id);
                    }
                    break;
                }
                case "descemptyhome":
                {
                    FdfqFamily(0); FdfqFamily(1);
                    FdfqLots();
                    sFdfqLot[0].MoveIn(sFdfqHome[1]);  // the residents
                    List<Lot> homes = new List<Lot>();
                    for (int n = 0; n < 99; n++) homes.Add(sFdfqLot[0]);  // the occupied home, almost certain to be drawn
                    homes.Add(sFdfqLot[1]);
                    FdfqClasses(homes);
                    sFdfqInfo.mCurrentHouseholdWealthScore = 0;
                    break;
                }
                case "descleaveoldhome":
                {
                    FdfqFamily(0);
                    FdfqLots();
                    FdfqList("ActiveDescendantHouseholdsInfo").Add(sFdfqInfo);
                    sFdfqLot[0].MoveIn(sFdfqHome[0]);
                    sFdfqLot[1].MoveIn(sFdfqHome[0]);  // the move as EA's UpdateHouseholdHomeLot makes it
                    break;
                }
            }
        }

        static void FdfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFdfqSwitch[part];
            switch (sw)
            {
                case "descwealthkeep":
                {
                    sFdfqInfo.mPreviousHouseholdWealthScore = 1000; sFdfqInfo.mCurrentHouseholdWealthScore = 1000;  // the last trip found them poor
                    FdfqService().GetTimeAlmanacDescendantHouseholdData();  // one look at the almanac
                    FdfqService().BuildDescendantHouseholdSpecs();  // the next trip begins
                    sFdfqBug = sFdfqInfo.mPreviousHouseholdWealthScore != 1000;
                    sFdfqWhat = "after a look at the almanac the trip compares the new worth " + sFdfqInfo.mCurrentHouseholdWealthScore + " with " + sFdfqInfo.mPreviousHouseholdWealthScore + " (1000 is the worth they were housed by)";
                    break;
                }
                case "descalmanacsafe":
                {
                    FdfqService().GetTimeAlmanacDescendantHouseholdData();
                    sFdfqBug = !FdfqList("ActiveDescendantHouseholdsInfo").Contains(sFdfqInfo);
                    sFdfqWhat = "after a look at the almanac: still a living family " + !sFdfqBug + ", marked for removal " + FdfqList("InvalidDescendantHouseholdsInfo").Contains(sFdfqInfo);
                    break;
                }
                case "descoccultkeep":
                {
                    FdfqInFuture(delegate { ((FdfqInfoFn)FdfqFn(typeof(FdfqInfoFn), FdfqService(), typeof(FutureDescendantService), "FixupOccults"))(sFdfqInfo); });
                    bool vampire = sFdfqDesc[0].OccultManager.HasOccultType(Sims3.UI.Hud.OccultTypes.Vampire);
                    sFdfqBug = !vampire;
                    sFdfqWhat = "four vampire ancestors at home: the descendant is a vampire " + vampire + ", roll spent " + !sFdfqInfo.mFutureDescendantHouseholdInfoDirty;
                    break;
                }
                case "descemptyhome":
                {
                    FdfqInFuture(delegate { Info i = sFdfqInfo; ((FdfqHomeFn)FdfqFn(typeof(FdfqHomeFn), FdfqService(), typeof(FutureDescendantService), "UpdateHouseholdHomeLot"))(ref i); });
                    sFdfqBug = sFdfqHome[1].LotHome == null;
                    sFdfqWhat = "an empty home was free: the residents of the other one are homeless " + sFdfqBug + ", the descendants live in the empty one " + (sFdfqHome[0].LotHome == sFdfqLot[1]);
                    break;
                }
                case "descleaveoldhome":
                {
                    FdfqInFuture(delegate { ((FdfqVoidFn)FdfqFn(typeof(FdfqVoidFn), FdfqService(), typeof(FutureDescendantService), "BuildAvailableLotLists"))(); });
                    int n = 0;
                    foreach (Lot l in LotManager.AllLots) if (l.Household == sFdfqHome[0]) n++;
                    sFdfqBug = n != 1;
                    sFdfqWhat = "after one move the family is the household of " + n + " lots, home right " + (sFdfqHome[0].LotHome == sFdfqLot[1]);
                    break;
                }
                case "deschomebands":
                {
                    FdfqInFuture(delegate { ((FdfqVoidFn)FdfqFn(typeof(FdfqVoidFn), FdfqService(), typeof(FutureDescendantService), "BuildAvailableLotLists"))(); });
                    int[] b = FutureDescendantService.HouseholdWorthUiThresholds, idx = FutureDescendantService.HouseholdWorthUiIndices;
                    int wrong = 0, all = 0, rich = 0;
                    for (int i = 0; i < 4; i++)
                        foreach (Lot l in (List<Lot>)FdfqGet(FdfqService(), typeof(FutureDescendantService), kFdfqLots[i]))
                        {
                            all++;
                            if (i == 3) rich++;
                            if ((l.Cost < b[idx[0]] ? 0 : l.Cost < b[idx[1]] ? 1 : l.Cost < b[idx[2]] ? 2 : 3) != i) wrong++;
                        }
                    sFdfqBug = wrong > 0;
                    sFdfqWhat = "homes in another class than the tuning text says " + wrong + " of " + all + ", rich homes " + rich;
                    break;
                }
            }
        }

        static string FdfqRead(int part, out bool bug)
        {
            bug = sFdfqBug;
            return sFdfqWhat;
        }

        static void FdfqUndo()
        {
            if (FutureDescendantService.GetInstance() != null)
            {
                for (int i = 0; i < 4; i++) FdfqSet(FutureDescendantService.GetInstance(), typeof(FutureDescendantService), kFdfqLots[i], null);
                if (sFdfqWas != null) { sFdfqInfo.mPreviousHouseholdWealthScore = sFdfqWas[0]; sFdfqInfo.mCurrentHouseholdWealthScore = sFdfqWas[1]; }
                else if (sFdfqInfo != null) { FdfqList("ActiveDescendantHouseholdsInfo").Remove(sFdfqInfo); FdfqList("InvalidDescendantHouseholdsInfo").Remove(sFdfqInfo); }
            }
            System.Collections.IDictionary minis = (System.Collections.IDictionary)typeof(MiniSimDescription).GetField("sMiniSims", kFdfqAll).GetValue(null);
            foreach (ulong id in sFdfqMinis) if (minis != null) minis.Remove(id);
            sFdfqMinis.Clear();
            for (int i = 0; i < 2; i++)
            {
                Household h = sFdfqHome[i];
                foreach (Lot l in sFdfqLot) if (l != null && h != null && l.Household == h) l.MoveOut(h);
                SimDescription d = sFdfqDesc[i];
                if (d != null && d.CreatedSim != null) d.CreatedSim.Destroy();
                if (h != null && d != null) h.Remove(d);
                if (d != null) d.Dispose();
                if (h != null && Household.sHouseholdList.Contains(h)) h.Destroy();
                sFdfqHome[i] = null; sFdfqDesc[i] = null;
            }
            sFdfqLot[0] = null; sFdfqLot[1] = null;
            sFdfqInfo = null; sFdfqWas = null; sFdfqWhat = null; sFdfqBug = false;
            sFdfqSet = false; sFdfqBase = null;
        }
    }
}
