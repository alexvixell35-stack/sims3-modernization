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
            Dispatcher.Register("descwealthkeep_force", delegate (Args a) { return FdfRun(a, 0); });
            Dispatcher.Register("descalmanacsafe_force", delegate (Args a) { return FdfRun(a, 1); });
            Dispatcher.Register("descoccultkeep_force", delegate (Args a) { return FdfRun(a, 2); });
            Dispatcher.Register("descemptyhome_force", delegate (Args a) { return FdfRun(a, 3); });
            Dispatcher.Register("descleaveoldhome_force", delegate (Args a) { return FdfRun(a, 4); });
            Dispatcher.Register("deschomebands_force", delegate (Args a) { return FdfRun(a, 5); });
        }

        static readonly string[] kFdfSwitch = { "descwealthkeep", "descalmanacsafe", "descoccultkeep", "descemptyhome", "descleaveoldhome", "deschomebands" };
        static readonly int[] kFdfWould = { 71030, 71033, 71036, 71039, 71042, 71045 };
        const BindingFlags kFdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFdfBase;
        static bool sFdfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FdfPick(params Sim[] not)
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
        static T FdfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFdfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFdfMade = new List<GameObject>();
        delegate void FdfVoidFn();
        static object FdfGet(object o, Type t, string f) { return t.GetField(f, kFdfAll).GetValue(o); }
        static void FdfSet(object o, Type t, string f, object v) { t.GetField(f, kFdfAll).SetValue(o, v); }
        static Delegate FdfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFdfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FdfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFdfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly string[] kFdfLots = { "mAvailableUltraPoorLots", "mAvailablePoorLots", "mAvailableMiddleLots", "mAvailableRichLots" };
        static readonly Household[] sFdfHome = new Household[2];
        static readonly SimDescription[] sFdfDesc = new SimDescription[2];
        static readonly Lot[] sFdfLot = new Lot[2];
        static readonly List<ulong> sFdfMinis = new List<ulong>();
        static Info sFdfInfo;
        static int[] sFdfWas;
        static bool sFdfBug;
        static string sFdfWhat;
        delegate void FdfInfoFn(Info i);
        delegate bool FdfHomeFn(ref Info i);
        delegate void FdfAct();

        static FutureDescendantService FdfService()
        {
            FutureDescendantService s = FutureDescendantService.GetInstance();
            if (s == null) throw new McpException("no descendant service (Into the Future is not installed)");
            return s;
        }

        static List<Info> FdfList(string name)
        {
            object d = typeof(FutureDescendantService).GetField("sPersistableData", kFdfAll).GetValue(null);
            return (List<Info>)d.GetType().GetField(name, kFdfAll).GetValue(d);
        }

        // Runs a step with EA's own world override set to Oasis Landing: the arrival code, on this world's lots.
        static void FdfInFuture(FdfAct a)
        {
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            GameUtils.CheatOverrideCurrentWorld = WorldName.FutureWorld;
            try { a(); }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
        }

        // A test household of one adult; the first one gets an entry as descendants.
        static void FdfFamily(int n)
        {
            sFdfHome[n] = Household.Create();
            sFdfDesc[n] = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult);
            sFdfHome[n].Add(sFdfDesc[n]);
            sFdfHome[n].Name = sFdfDesc[n].LastName;
            if (n != 0) return;
            sFdfInfo = new Info();
            sFdfInfo.mHouseholdId = sFdfHome[0].HouseholdId;
            sFdfInfo.mHouseholdMembers.Add(sFdfDesc[0].SimDescriptionId);
        }

        // Two residential lots without a household.
        static void FdfLots()
        {
            int n = 0;
            foreach (Lot l in LotManager.AllLots)
                if (n < 2 && l != null && l.IsResidentialLot && !l.IsWorldLot && l.Household == null && !l.IsApartmentLot && !l.IsHouseboatLot()) sFdfLot[n++] = l;
            if (n < 2) throw new McpException("no two empty residential lots");
        }

        static void FdfClasses(List<Lot> homes)
        {
            for (int i = 0; i < 4; i++) FdfSet(FdfService(), typeof(FutureDescendantService), kFdfLots[i], i == 0 ? homes : new List<Lot>());
        }

        static object FdfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FdfUndo(); sFdfSet = true; FdfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFdfSet; FdfUndo(); return r; }
            if (!sFdfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 71047) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFdfBase = (int[])c.Clone(); FdfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFdfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFdfWould[part];
            int would = c[ws] - sFdfBase[ws], fixd = c[ws + 1] - sFdfBase[ws + 1], err = c[ws + 2] - sFdfBase[ws + 2];
            bool bug;
            string detail = FdfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FdfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFdfSwitch[part];
            switch (sw)
            {
                case "descwealthkeep":
                {
                    FdfService().GetTimeAlmanacDescendantHouseholdData();  // makes the entries for the active household, as the almanac does
                    foreach (Info i in FdfList("ActiveDescendantHouseholdsInfo")) if (i.HasAncestorFromHousehold(Household.ActiveHousehold)) { sFdfInfo = i; break; }
                    if (sFdfInfo == null) throw new McpException("descwealthkeep_force: the active household has no descendants entry");
                    sFdfWas = new int[] { sFdfInfo.mPreviousHouseholdWealthScore, sFdfInfo.mCurrentHouseholdWealthScore };
                    break;
                }
                case "descalmanacsafe":
                {
                    Sim s = FdfPick();
                    sFdfInfo = new Info();  // the descendants of a relative who is not in the active household, as after a trip without him
                    sFdfInfo.AddProgenitorSim(s.SimDescription.SimDescriptionId);
                    sFdfInfo.AddAncestorSim(s.SimDescription.SimDescriptionId);
                    FdfList("ActiveDescendantHouseholdsInfo").Add(sFdfInfo);
                    break;
                }
                case "descoccultkeep":
                {
                    FdfFamily(0);
                    System.Collections.IDictionary minis = (System.Collections.IDictionary)typeof(MiniSimDescription).GetField("sMiniSims", kFdfAll).GetValue(null);
                    FieldInfo flags = typeof(MiniSimDescription).GetField("mStatusFlags", kFdfAll);
                    for (ulong n = 1; n <= 4; n++)
                    {
                        MiniSimDescription m = (MiniSimDescription)Activator.CreateInstance(typeof(MiniSimDescription), true);  // a vampire who stayed at home
                        ulong id = 0xFDF0000000000000UL + n;
                        FdfSet(m, typeof(MiniSimDescription), "mSimDescriptionId", id);
                        FdfSet(m, typeof(MiniSimDescription), "mHomeWorld", GameUtils.GetCurrentWorld());
                        flags.SetValue(m, Enum.ToObject(flags.FieldType, 0x200u));
                        minis[id] = m;
                        sFdfMinis.Add(id);
                        sFdfInfo.AddProgenitorSim(id);
                    }
                    break;
                }
                case "descemptyhome":
                {
                    FdfFamily(0); FdfFamily(1);
                    FdfLots();
                    sFdfLot[0].MoveIn(sFdfHome[1]);  // the residents
                    List<Lot> homes = new List<Lot>();
                    for (int n = 0; n < 99; n++) homes.Add(sFdfLot[0]);  // the occupied home, almost certain to be drawn
                    homes.Add(sFdfLot[1]);
                    FdfClasses(homes);
                    sFdfInfo.mCurrentHouseholdWealthScore = 0;
                    break;
                }
                case "descleaveoldhome":
                {
                    FdfFamily(0);
                    FdfLots();
                    FdfList("ActiveDescendantHouseholdsInfo").Add(sFdfInfo);
                    sFdfLot[0].MoveIn(sFdfHome[0]);
                    sFdfLot[1].MoveIn(sFdfHome[0]);  // the move as EA's UpdateHouseholdHomeLot makes it
                    break;
                }
            }
        }

        static void FdfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFdfSwitch[part];
            switch (sw)
            {
                case "descwealthkeep":
                {
                    sFdfInfo.mPreviousHouseholdWealthScore = 1000; sFdfInfo.mCurrentHouseholdWealthScore = 1000;  // the last trip found them poor
                    FdfService().GetTimeAlmanacDescendantHouseholdData();  // one look at the almanac
                    FdfService().BuildDescendantHouseholdSpecs();  // the next trip begins
                    sFdfBug = sFdfInfo.mPreviousHouseholdWealthScore != 1000;
                    sFdfWhat = "after a look at the almanac the trip compares the new worth " + sFdfInfo.mCurrentHouseholdWealthScore + " with " + sFdfInfo.mPreviousHouseholdWealthScore + " (1000 is the worth they were housed by)";
                    break;
                }
                case "descalmanacsafe":
                {
                    FdfService().GetTimeAlmanacDescendantHouseholdData();
                    sFdfBug = !FdfList("ActiveDescendantHouseholdsInfo").Contains(sFdfInfo);
                    sFdfWhat = "after a look at the almanac: still a living family " + !sFdfBug + ", marked for removal " + FdfList("InvalidDescendantHouseholdsInfo").Contains(sFdfInfo);
                    break;
                }
                case "descoccultkeep":
                {
                    FdfInFuture(delegate { ((FdfInfoFn)FdfFn(typeof(FdfInfoFn), FdfService(), typeof(FutureDescendantService), "FixupOccults"))(sFdfInfo); });
                    bool vampire = sFdfDesc[0].OccultManager.HasOccultType(Sims3.UI.Hud.OccultTypes.Vampire);
                    sFdfBug = !vampire;
                    sFdfWhat = "four vampire ancestors at home: the descendant is a vampire " + vampire + ", roll spent " + !sFdfInfo.mFutureDescendantHouseholdInfoDirty;
                    break;
                }
                case "descemptyhome":
                {
                    FdfInFuture(delegate { Info i = sFdfInfo; ((FdfHomeFn)FdfFn(typeof(FdfHomeFn), FdfService(), typeof(FutureDescendantService), "UpdateHouseholdHomeLot"))(ref i); });
                    sFdfBug = sFdfHome[1].LotHome == null;
                    sFdfWhat = "an empty home was free: the residents of the other one are homeless " + sFdfBug + ", the descendants live in the empty one " + (sFdfHome[0].LotHome == sFdfLot[1]);
                    break;
                }
                case "descleaveoldhome":
                {
                    FdfInFuture(delegate { ((FdfVoidFn)FdfFn(typeof(FdfVoidFn), FdfService(), typeof(FutureDescendantService), "BuildAvailableLotLists"))(); });
                    int n = 0;
                    foreach (Lot l in LotManager.AllLots) if (l.Household == sFdfHome[0]) n++;
                    sFdfBug = n != 1;
                    sFdfWhat = "after one move the family is the household of " + n + " lots, home right " + (sFdfHome[0].LotHome == sFdfLot[1]);
                    break;
                }
                case "deschomebands":
                {
                    FdfInFuture(delegate { ((FdfVoidFn)FdfFn(typeof(FdfVoidFn), FdfService(), typeof(FutureDescendantService), "BuildAvailableLotLists"))(); });
                    int[] b = FutureDescendantService.HouseholdWorthUiThresholds, idx = FutureDescendantService.HouseholdWorthUiIndices;
                    int wrong = 0, all = 0, rich = 0;
                    for (int i = 0; i < 4; i++)
                        foreach (Lot l in (List<Lot>)FdfGet(FdfService(), typeof(FutureDescendantService), kFdfLots[i]))
                        {
                            all++;
                            if (i == 3) rich++;
                            if ((l.Cost < b[idx[0]] ? 0 : l.Cost < b[idx[1]] ? 1 : l.Cost < b[idx[2]] ? 2 : 3) != i) wrong++;
                        }
                    sFdfBug = wrong > 0;
                    sFdfWhat = "homes in another class than the tuning text says " + wrong + " of " + all + ", rich homes " + rich;
                    break;
                }
            }
        }

        static string FdfRead(int part, out bool bug)
        {
            bug = sFdfBug;
            return sFdfWhat;
        }

        static void FdfUndo()
        {
            if (FutureDescendantService.GetInstance() != null)
            {
                for (int i = 0; i < 4; i++) FdfSet(FutureDescendantService.GetInstance(), typeof(FutureDescendantService), kFdfLots[i], null);
                if (sFdfWas != null) { sFdfInfo.mPreviousHouseholdWealthScore = sFdfWas[0]; sFdfInfo.mCurrentHouseholdWealthScore = sFdfWas[1]; }
                else if (sFdfInfo != null) { FdfList("ActiveDescendantHouseholdsInfo").Remove(sFdfInfo); FdfList("InvalidDescendantHouseholdsInfo").Remove(sFdfInfo); }
            }
            System.Collections.IDictionary minis = (System.Collections.IDictionary)typeof(MiniSimDescription).GetField("sMiniSims", kFdfAll).GetValue(null);
            foreach (ulong id in sFdfMinis) if (minis != null) minis.Remove(id);
            sFdfMinis.Clear();
            for (int i = 0; i < 2; i++)
            {
                Household h = sFdfHome[i];
                foreach (Lot l in sFdfLot) if (l != null && h != null && l.Household == h) l.MoveOut(h);
                SimDescription d = sFdfDesc[i];
                if (d != null && d.CreatedSim != null) d.CreatedSim.Destroy();
                if (h != null && d != null) h.Remove(d);
                if (d != null) d.Dispose();
                if (h != null && Household.sHouseholdList.Contains(h)) h.Destroy();
                sFdfHome[i] = null; sFdfDesc[i] = null;
            }
            sFdfLot[0] = null; sFdfLot[1] = null;
            sFdfInfo = null; sFdfWas = null; sFdfWhat = null; sFdfBug = false;
            sFdfSet = false; sFdfBase = null;
        }
    }
}
