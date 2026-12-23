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
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/12216 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The active Sim's marks are changed for the test and put back; genderprefkeep makes a real trip per arm (op do on the trip).
    public static partial class Handlers
    {
        static void RegisterForceTripLoss()
        {
            Dispatcher.Register("genderprefkeep_force", delegate (Args a) { return FtlRun(a, 0); });
            Dispatcher.Register("selfregnohall_force", delegate (Args a) { return FtlRun(a, 1); });
            Dispatcher.Register("dischold_force", delegate (Args a) { return FtlRun(a, 2); });
        }

        static readonly string[] kFtlSwitch = { "genderprefkeep", "selfregnohall", "dischold" };
        static readonly int[] kFtlWould = { 113900, 113903, 113906 };
        const BindingFlags kFtlAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtlBase;
        static bool sFtlSet;
        delegate void FtlVoid();
        static bool sFtlBug;
        static string sFtlWhat;
        static ulong sFtlId;
        static int sFtlOldW, sFtlOldM;
        static bool sFtlOldAdopted, sFtlOldCas;
        static TraitNames sFtlTrait;
        static string sFtlTrip;
        static FieldInfo FtlF(string name) { return typeof(SimDescription).GetField(name, kFtlAll); }
        static FieldInfo FtlTrained() { return typeof(TraitManager).GetField("mTrainedTraits", kFtlAll); }
        static string FtlState(SimDescription d)
        {
            return "women " + FtlF("mGenderPreferenceFemale").GetValue(d) + ", men " + FtlF("mGenderPreferenceMale").GetValue(d) + ", adopted " + d.WasAdopted
                + ", born in game " + !d.WasCasCreated + ", trained mark " + d.TraitManager.HasTraitBeenTrained(sFtlTrait);
        }

        // What happens on the trip: one step of EA's towards men (+2, and -1 for women).
        static object FtlDo(string what, Dictionary<string, object> r)
        {
            SimDescription d = SimDescription.Find(sFtlId);
            if (d == null || !GameUtils.IsAnyTravelBasedWorld()) throw new McpException("the Sim is not on a trip");
            string before = FtlState(d);
            ((FtlVoid)Delegate.CreateDelegate(typeof(FtlVoid), d, typeof(SimDescription).GetMethod("InternalIncreaseGenderPreferenceMale", kFtlAll)))();  // bind-ok: EA's concrete method
            sFtlTrip = "on arrival " + before;
            r["trip"] = sFtlTrip;
            return r;
        }

        static Sim sFtlSim;
        static string sFtlDone;
        static Occupation sFtlJob;  // set aside for the test, put back by undo
        static Phone sFtlPhone;     // given for the test
        static FieldInfo FtlJobField() { return typeof(CareerManager).GetField("mJob", kFtlAll); }

        // The game's lookup, except that the town has no city hall.
        class FtlNoHall : IQueries
        {
            readonly IQueries mReal;
            public FtlNoHall(IQueries real) { mReal = real; }
            public uint CountObjects(Type type) { return mReal.CountObjects(type); }
            public uint CountObjects(Type type, ulong lotId, int roomId) { return mReal.CountObjects(type, lotId, roomId); }
            public uint CountObjects(Type type, Vector3 center, float radius) { return mReal.CountObjects(type, center, radius); }
            public uint CountGlobalObjects(Type type) { return mReal.CountGlobalObjects(type); }
            public Array GetObjects(Type type) { return type == typeof(CityHall) ? new CityHall[0] : mReal.GetObjects(type); }
            public Array GetObjects(Type type, ulong lotId, int roomId) { return mReal.GetObjects(type, lotId, roomId); }
            public Array GetObjects(Type type, Vector3 center, float radius) { return mReal.GetObjects(type, center, radius); }
            public Array GetGlobalObjects(Type type) { return mReal.GetGlobalObjects(type); }
            public Array GetSimsIntersectingFootprint(Type type, ObjectGuid objId, uint footprintNameHash, float simRadius) { return mReal.GetSimsIntersectingFootprint(type, objId, footprintNameHash, simRadius); }
            public Array GetObjectsIntersectingObject(Type type, ObjectGuid objId) { return mReal.GetObjectsIntersectingObject(type, objId); }
        }

        static readonly DataDiscStorage[] sFtlBox = new DataDiscStorage[2];
        static readonly DataDisc[] sFtlDisc = new DataDisc[2];

        static T FtlMake<T>() where T : GameObject
        {
            IGameObject g = GlobalFunctions.CreateObjectOutOfWorld("Package", typeof(T).FullName, null);
            T t = g as T;
            if (t == null) { if (g != null) g.Destroy(); throw new McpException("no object of class " + typeof(T).Name); }
            return t;
        }

        // A disc holder with one disc: 0 is deleted in buy mode, 1 lies in the pocket of the active Sim and is sold.
        static void FtlHolder(int i)
        {
            sFtlBox[i] = FtlMake<DataDiscStorage>();
            sFtlDisc[i] = FtlMake<DataDiscCheap>();
            if (sFtlBox[i].Inventory == null || !sFtlBox[i].Inventory.TryToAdd(sFtlDisc[i])) throw new McpException("the holder did not take the disc");
            if (i == 0) sFtlBox[i].SetOwnerLot(Household.ActiveHousehold.LotHome);
            else if (!Sim.ActiveActor.Inventory.TryToAdd(sFtlBox[i])) throw new McpException("the pocket did not take the holder");
        }

        static bool FtlSaved(int i) { return !sFtlDisc[i].HasBeenDestroyed && Household.ActiveHousehold.SharedFamilyInventory.Inventory.Contains(sFtlDisc[i]); }

        static object FtlRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtlSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtlUndo(); sFtlSet = true; FtlSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtlSet; FtlUndo(); return r; }
            if (!sFtlSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113908) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtlBase = (int[])c.Clone(); FtlTrigger(part, r); return r; }
            if (op == "do") return FtlDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFtlBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtlWould[part];
            int would = c[ws] - sFtlBase[ws], fixd = c[ws + 1] - sFtlBase[ws + 1], err = c[ws + 2] - sFtlBase[ws + 2];
            bool bug;
            string detail = FtlRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtlSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtlSwitch[part];
            switch (sw)
            {
                case "genderprefkeep":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null) throw new McpException("no active Sim");
                    if (GameUtils.IsAnyTravelBasedWorld()) throw new McpException("not at home");
                    SimDescription d = a.SimDescription;
                    sFtlId = d.SimDescriptionId;
                    sFtlOldW = (int)FtlF("mGenderPreferenceFemale").GetValue(d);
                    sFtlOldM = (int)FtlF("mGenderPreferenceMale").GetValue(d);
                    sFtlOldAdopted = d.WasAdopted;
                    sFtlOldCas = d.WasCasCreated;
                    sFtlTrait = TraitNames.Unknown;
                    foreach (Trait t in d.TraitManager.List) if (!t.IsHidden && !t.IsReward) { sFtlTrait = t.Guid; break; }
                    if (sFtlTrait == TraitNames.Unknown) throw new McpException("the active Sim has no trait");
                    FtlF("mGenderPreferenceFemale").SetValue(d, 4);
                    FtlF("mGenderPreferenceMale").SetValue(d, -2);
                    d.WasAdopted = true;
                    d.WasCasCreated = false;
                    FtlTrained().SetValue(d.TraitManager, new List<TraitNames>(new TraitNames[] { sFtlTrait }));
                    sFtlTrip = "no step";
                    break;
                }
                case "selfregnohall":
                {
                    sFtlSim = null;
                    // Best: without a job. Otherwise the first grown-up, whose job is set aside until undo.
                    foreach (Sim s in Household.ActiveHousehold.Sims)
                        if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && (sFtlSim == null || sFtlSim.Occupation != null && s.Occupation == null)) sFtlSim = s;
                    if (sFtlSim == null) throw new McpException("setup: no grown-up human in the active household");
                    r["jobSetAside"] = sFtlSim.Occupation != null;
                    if (sFtlSim.Occupation != null)
                    {
                        sFtlJob = sFtlSim.Occupation;
                        FtlJobField().SetValue(sFtlSim.SimDescription.CareerManager, null);
                        if (sFtlSim.Occupation != null) throw new McpException("setup: the job could not be set aside");
                    }
                    r["phoneGiven"] = sFtlSim.Inventory.Find<Phone>() == null;
                    if (sFtlSim.Inventory.Find<Phone>() == null)
                    {
                        sFtlPhone = GlobalFunctions.CreateObjectOutOfWorld("PhoneCell") as Phone;
                        if (sFtlPhone == null || !sFtlSim.Inventory.TryToAddTemporary(sFtlPhone) || sFtlSim.Inventory.Find<Phone>() == null) throw new McpException("setup: the Sim has no phone and did not take one");
                    }
                    sFtlDone = "not finished";
                    r["cityHalls"] = Sims3.Gameplay.Queries.GetObjects<CityHall>().Length;
                    break;
                }
                case "dischold":
                {
                    if (Household.ActiveHousehold == null || Household.ActiveHousehold.LotHome == null || Sim.ActiveActor == null) throw new McpException("no active household with a home");
                    FtlHolder(0);
                    FtlHolder(1);
                    break;
                }
            }
        }

        static void FtlTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtlSwitch[part];
            switch (sw)
            {
                case "genderprefkeep":
                {
                    SimDescription d = SimDescription.Find(sFtlId);
                    r["home"] = FtlState(d);
                    break;
                }
                case "selfregnohall":
                {
                    Type call = typeof(Phone).GetNestedType("CallRegisterAsSelfEmployed", kFtlAll);
                    object def = Activator.CreateInstance(call.GetNestedType("Definition", kFtlAll), true);
                    FieldInfo entry = def.GetType().GetField("OccupationEntry", kFtlAll);
                    SkillBasedCareer.ValidSkillBasedCareerEntry e = (SkillBasedCareer.ValidSkillBasedCareerEntry)entry.GetValue(def);
                    e.Occupation = OccupationNames.Painter;
                    e.SkillLevelMet = true;
                    entry.SetValue(def, e);
                    InteractionInstance i = ((InteractionDefinition)def).CreateInstance(sFtlSim.Inventory.Find<Phone>(), sFtlSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    FtlVoid end = (FtlVoid)Delegate.CreateDelegate(typeof(FtlVoid), i, call.GetMethod("OnPhoneFinished", kFtlAll));  // bind-ok: EA's concrete method
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        FieldInfo inst = typeof(Sims3.SimIFace.Queries).GetField("Instance", kFtlAll);
                        IQueries was = (IQueries)inst.GetValue(null);
                        try
                        {
                            inst.SetValue(null, new FtlNoHall(was));
                            if (Sims3.Gameplay.Queries.GetObjects<CityHall>().Length != 0) { sFtlDone = "the lookup still finds a city hall"; return; }
                            end();
                            sFtlDone = "finished";
                        }
                        catch (Exception x) { sFtlDone = x.GetType().Name; }
                        finally { inst.SetValue(null, was); }
                    }));
                    break;
                }
                case "dischold":
                {
                    // Destroy ends only after the call: the mode stays on until the holder is gone, then the other one is sold in live mode.
                    DataDiscStorage bought = sFtlBox[0], pocket = sFtlBox[1];
                    sFtlDone = "the mode ended before the holder was gone";
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        bool was = LotManager.sIsBuildBuyModeOn;
                        LotManager.sIsBuildBuyModeOn = true;
                        try
                        {
                            bought.Destroy();
                            for (int i = 0; i < 60 && !bought.HasBeenDestroyed; i++) Simulator.Sleep(0u);
                            Simulator.Sleep(0u);
                            if (bought.HasBeenDestroyed) sFtlDone = "finished";
                        }
                        catch (Exception x) { sFtlDone = x.GetType().Name; }
                        finally { LotManager.sIsBuildBuyModeOn = was; }
                        pocket.SellBase(0);
                    }));
                    break;
                }
            }
        }

        static string FtlRead(int part, out bool bug)
        {
            switch (kFtlSwitch[part])
            {
                case "genderprefkeep":
                {
                    SimDescription d = SimDescription.Find(sFtlId);
                    if (d == null || GameUtils.IsAnyTravelBasedWorld()) throw new McpException("the Sim is not back home");
                    if (sFtlTrip == "no step") throw new McpException("nothing was changed on the trip");
                    sFtlBug = (int)FtlF("mGenderPreferenceFemale").GetValue(d) != 3 || (int)FtlF("mGenderPreferenceMale").GetValue(d) != 0 || !d.WasAdopted || d.WasCasCreated || !d.TraitManager.HasTraitBeenTrained(sFtlTrait);
                    sFtlWhat = "set out with women 4, men -2 and all marks, " + sFtlTrip + "; one step towards men there; back home " + FtlState(d) + " (right: women 3, men 0, all True)";
                    break;
                }
                case "selfregnohall":
                {
                    if (sFtlDone != "finished") throw new McpException("the end of the call: " + sFtlDone);
                    sFtlBug = sFtlSim.Occupation == null;
                    sFtlWhat = "the call to register as a painter ended without a city hall: job " + (sFtlSim.Occupation == null ? "none" : sFtlSim.Occupation.Guid.ToString());
                    break;
                }
                case "dischold":
                {
                    if (sFtlDone != "finished") throw new McpException("setup: the delete in buy mode: " + sFtlDone);
                    if (!sFtlBox[0].HasBeenDestroyed || !sFtlBox[1].HasBeenDestroyed) throw new McpException("a holder is still there");
                    sFtlBug = !FtlSaved(0) && !FtlSaved(1);
                    sFtlWhat = "disc of the holder deleted in buy mode in the family inventory " + FtlSaved(0) + ", of the holder sold from a pocket " + FtlSaved(1);
                    if (FtlSaved(0) != FtlSaved(1)) throw new McpException("only one of the two was kept: " + sFtlWhat);
                    break;
                }
            }
            bug = sFtlBug;
            return sFtlWhat;
        }

        static void FtlUndo()
        {
            SimDescription d = sFtlId == 0 ? null : SimDescription.Find(sFtlId);
            if (d != null)
            {
                FtlF("mGenderPreferenceFemale").SetValue(d, sFtlOldW);
                FtlF("mGenderPreferenceMale").SetValue(d, sFtlOldM);
                d.WasAdopted = sFtlOldAdopted;
                d.WasCasCreated = sFtlOldCas;
                FtlTrained().SetValue(d.TraitManager, null);
            }
            sFtlId = 0;
            if (sFtlSim != null && sFtlSim.Occupation != null && sFtlSim.Occupation.Guid == OccupationNames.Painter) sFtlSim.Occupation.LeaveJob(false, Career.LeaveJobReason.kNone);
            if (sFtlSim != null && sFtlJob != null && sFtlSim.Occupation == null) FtlJobField().SetValue(sFtlSim.SimDescription.CareerManager, sFtlJob);
            if (sFtlPhone != null && !sFtlPhone.HasBeenDestroyed) sFtlPhone.Destroy();
            sFtlJob = null; sFtlPhone = null; sFtlDone = null;
            sFtlSim = null;
            for (int i = 0; i < 2; i++)
            {
                if (sFtlDisc[i] != null && !sFtlDisc[i].HasBeenDestroyed) sFtlDisc[i].Destroy();
                if (sFtlBox[i] != null && !sFtlBox[i].HasBeenDestroyed) sFtlBox[i].Destroy();
                sFtlDisc[i] = null; sFtlBox[i] = null;
            }
            sFtlBug = false; sFtlWhat = null;
            sFtlSet = false; sFtlBase = null;
        }
    }
}
