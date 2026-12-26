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
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11304 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Pets, metals and the mayor are made for the test. littermomkeep_save: the save test (ops setup, read).
    public static partial class Handlers
    {
        static void RegisterForceKeptThings()
        {
            Dispatcher.Register("littermomkeep_force", delegate (Args a) { return FkpRun(a, 0); });
            Dispatcher.Register("scavengerkeep_force", delegate (Args a) { return FkpRun(a, 1); });
            Dispatcher.Register("holidayselect_force", delegate (Args a) { return FkpRun(a, 2); });
            Dispatcher.Register("stallionrefresh_force", delegate (Args a) { return FkpRun(a, 3); });
            Dispatcher.Register("littermomkeep_save", FkpSave);
            Dispatcher.Register("mayordispose_force", delegate (Args a) { return FkpRun(a, 4); });
        }

        static readonly string[] kFkpSwitch = { "littermomkeep", "scavengerkeep", "holidayselect", "stallionrefresh", "mayordispose" };
        static readonly int[] kFkpWould = { 100070, 100073, 100076, 100079, 100082 };
        const BindingFlags kFkpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFkpBase;
        static bool sFkpSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FkpPick(params Sim[] not)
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
        static T FkpObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFkpMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFkpMade = new List<GameObject>();
        delegate void FkpVoidFn();
        static object FkpGet(object o, Type t, string f) { return t.GetField(f, kFkpAll).GetValue(o); }
        static void FkpSet(object o, Type t, string f, object v) { t.GetField(f, kFkpAll).SetValue(o, v); }
        static Delegate FkpFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFkpAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FkpMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFkpAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static SimDescription sFkpPet;
        static ulong sFkpId;
        static PetAdoption.NeighborAdoption sFkpLitter;
        static ScavengerOpportunity sFkpHunt;
        static GameObject sFkpFound, sFkpLeft;
        static Sim sFkpSim, sFkpWas;
        static CityHall sFkpHall;
        static bool sFkpBug;
        static string sFkpWhat;

        static SimDescription FkpCat(string first, string last)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (d == null) throw new McpException("no cat (Pets is not installed)");
            d.FirstName = first; d.LastName = last;
            Household.ActiveHousehold.Add(d);
            return d;
        }

        // The save test: a cat who came as the mother of a litter is saved, loaded, and then the litter's time is over.
        static object FkpSave(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "read") == "setup")
            {
                PetAdoption.ResetNeighborAdoption();  // no other litter in town
                SimDescription d = FkpCat("Litter", "Savetest");
                FkpSet(null, typeof(PetAdoption), "sNeighborAdoption", new PetAdoption.NeighborAdoption(d, true));
                Sim s = d.Instantiate(Household.ActiveHousehold.LotHome);
                PetAdoption.CheckRemoveAdoptionPetOnBecameSelectable(d);  // as when she moves in
                r["cat"] = s != null;
                r["marked"] = FkpGet(FkpGet(null, typeof(PetAdoption), "sNeighborAdoption"), typeof(PetAdoption.NeighborAdoption), "mNeedToRemoveMomAfterAdoption");
                return r;
            }
            bool litter = FkpGet(null, typeof(PetAdoption), "sNeighborAdoption") != null;
            PetAdoption.ResetNeighborAdoption();  // the three days are over
            SimDescription cat = null;
            foreach (SimDescription d in Household.ActiveHousehold.AllSimDescriptions) if (d.FirstName == "Litter" && d.LastName == "Savetest") cat = d;
            bool ok = litter && cat != null && cat.CreatedSim != null && !cat.CreatedSim.HasBeenDestroyed;
            r["line"] = "littermomkeep save test: the litter came back with the save " + litter + ", after its end the cat is in the household " + (cat != null) + " and on the lot " + (cat != null && cat.CreatedSim != null) + "; verdict: " + (ok ? "KEPT" : "LOST");
            return r;
        }

        static object FkpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFkpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FkpUndo(a); sFkpSet = true; FkpSetup(part, r, a); return r; }
            if (op == "undo") { r["undone"] = sFkpSet; FkpUndo(a); return r; }
            if (!sFkpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 100084) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFkpBase = (int[])c.Clone(); FkpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFkpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFkpWould[part];
            int would = c[ws] - sFkpBase[ws], fixd = c[ws + 1] - sFkpBase[ws + 1], err = c[ws + 2] - sFkpBase[ws + 2];
            bool bug;
            string detail = FkpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FkpSetup(int part, Dictionary<string, object> r, Args a)
        {
            string sw = kFkpSwitch[part];
            switch (sw)
            {
                case "littermomkeep":
                {
                    sFkpPet = FkpCat("Litter", "Test");
                    sFkpId = sFkpPet.SimDescriptionId;
                    sFkpLitter = new PetAdoption.NeighborAdoption(sFkpPet, true);  // EA made her for the litter; she has moved in with the player since
                    break;
                }
                case "scavengerkeep":
                {
                    object all = null;
                    for (Type t = typeof(OpportunityManager); t != null && all == null; t = t.BaseType) { FieldInfo f = t.GetField("sDictionary", kFkpAll | BindingFlags.DeclaredOnly); if (f != null) all = f.GetValue(null); }
                    if (all == null) throw new McpException("the table of opportunities is not found");
                    foreach (object o in ((System.Collections.IDictionary)all).Values) if (sFkpHunt == null && o is ScavengerOpportunity) sFkpHunt = (ScavengerOpportunity)((Opportunity)o).Clone();
                    if (sFkpHunt == null) throw new McpException("no scavenger hunt in the game's table (Generations is not installed)");
                    sFkpSim = Sim.ActiveActor;  // EA deletes what goes into the pocket of a Sim who is not in the active household
                    if (sFkpSim == null) throw new McpException("no active Sim");
                    sFkpFound = (GameObject)RockGemMetalBase.Make(RockGemMetal.Iron, false);
                    sFkpLeft = (GameObject)RockGemMetalBase.Make(RockGemMetal.Iron, false);
                    sFkpMade.Add(sFkpFound); sFkpMade.Add(sFkpLeft);
                    if (!sFkpSim.Inventory.TryToAdd(sFkpFound)) throw new McpException("scavengerkeep_force: the find does not go into the pocket");
                    sFkpLeft.SetPosition(sFkpSim.Position);
                    sFkpLeft.AddToWorld();
                    break;
                }
                case "holidayselect":
                {
                    List<Sim> home = new List<Sim>();
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (s.IsSelectable) home.Add(s);
                    if (home.Count < 2) throw new McpException("holidayselect_force: the household needs two Sims");
                    sFkpWas = PlumbBob.SelectedActor;
                    sFkpSim = home[home.Count - 1];  // not the first of the household
                    Util.SelectGuard(sFkpSim, a);
                    PlumbBob.SelectActor(sFkpSim);
                    break;
                }
                case "stallionrefresh":
                {
                    PetPool pool;
                    int n = PetPoolManager.TryGetPetPool(PetPoolType.Stallion, out pool) ? pool.GetPoolSize() : 0;
                    for (; n < 5; n++) if (!PetPoolManager.AddPet(PetPoolType.Stallion, new StallionCreator().CreatePet())) break;
                    if (!PetPoolManager.TryGetPetPool(PetPoolType.Stallion, out pool, false) || pool.GetPoolSize() < 4) throw new McpException("no studs (Pets is not installed)");
                    r["studs"] = pool.GetPoolSize();
                    break;
                }
                case "mayordispose":
                {
                    foreach (CityHall h in Sims3.Gameplay.Queries.GetObjects<CityHall>()) if (sFkpHall == null && h.NPCMayor == null && h.RabbitHoleProxy != null) sFkpHall = h;
                    if (sFkpHall == null) throw new McpException("no city hall without a ceremony");
                    ((FkpVoidFn)FkpFn(typeof(FkpVoidFn), sFkpHall, typeof(CityHall), "TryCreateNPCMayor"))();
                    if (sFkpHall.NPCMayor == null) throw new McpException("mayordispose_force: no mayor");
                    sFkpPet = sFkpHall.NPCMayor.SimDescription;
                    sFkpId = sFkpPet.SimDescriptionId;
                    break;
                }
            }
        }

        static void FkpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFkpSwitch[part];
            switch (sw)
            {
                case "littermomkeep":
                {
                    ((FkpVoidFn)FkpFn(typeof(FkpVoidFn), sFkpLitter, typeof(PetAdoption.NeighborAdoption), "CheckRemoveMom"))();  // the end of the litter
                    bool there = SimDescription.Find(sFkpId) != null;
                    sFkpBug = !there;
                    sFkpWhat = "the mother lives with the player True, she is still there after the end of the litter " + there;
                    break;
                }
                case "scavengerkeep":
                {
                    FkpSet(sFkpHunt, typeof(ScavengerOpportunity), "mObjectsAdded", new List<ObjectGuid>(new ObjectGuid[] { sFkpFound.ObjectId, sFkpLeft.ObjectId }));
                    try { sFkpHunt.Cleanup(false); }
                    catch (NullReferenceException) { r["note"] = "EA's base part needs a running opportunity; the finds are handled before it"; }
                    // judged in the read: a destroyed thing is gone only after the tick
                    break;
                }
                case "holidayselect":
                {
                    if (PlumbBob.SelectedActor != sFkpSim) throw new McpException("holidayselect_force: the second Sim is not selected");
                    FreeVacationPickupSituation s = (FreeVacationPickupSituation)Activator.CreateInstance(typeof(FreeVacationPickupSituation), true);
                    s.Adults = new List<Sim>();  // nobody leaves in the test, so nobody is destroyed
                    FkpSet(s, typeof(FreeVacationPickupSituation), "mParentSituation", Activator.CreateInstance(typeof(ParentsLeavingTownSituation), true));
                    s.Car = Sims3.Gameplay.Objects.Vehicles.CarNpcManager.Singleton.CreateNpcCarWithDriver(Sims3.Gameplay.Objects.Vehicles.CarNpcManager.NpcCars.Taxi);
                    if (s.Car == null) throw new McpException("holidayselect_force: no taxi");
                    Sim driver = s.Car.Driver;
                    s.Dispose();
                    if (driver != null && !driver.HasBeenDestroyed) driver.Destroy();
                    sFkpBug = PlumbBob.SelectedActor != sFkpSim;
                    sFkpWhat = "the parents are gone, the game has gone to another Sim " + sFkpBug;
                    break;
                }
                case "stallionrefresh":
                {
                    List<ulong> before = new List<ulong>();
                    foreach (SimDescription d in PetPoolManager.GetPetsByType(PetPoolType.Stallion)) before.Add(d.SimDescriptionId);
                    ((FkpVoidFn)Delegate.CreateDelegate(typeof(FkpVoidFn), typeof(PetAdoption).GetMethod("RefreshCallBack", kFkpAll)))();  // bind-ok: static; EA's alarm at midnight
                    int gone = before.Count;
                    foreach (SimDescription d in PetPoolManager.GetPetsByType(PetPoolType.Stallion) ?? new List<SimDescription>()) if (before.Contains(d.SimDescriptionId)) gone--;
                    sFkpBug = gone == 0;
                    sFkpWhat = "studs before the night " + before.Count + ", of these gone after it " + gone;
                    break;
                }
                case "mayordispose":
                {
                    sFkpHall.GreatSuccessCelebrationCleanup();  // the end of the ceremony
                    sFkpBug = SimDescription.Find(sFkpId) != null;
                    sFkpWhat = "the ceremony is over, the mayor made for it is still in the save " + sFkpBug;
                    break;
                }
            }
        }

        static string FkpRead(int part, out bool bug)
        {
            if (part == 1)
            {
                bool kept = !sFkpFound.HasBeenDestroyed && sFkpSim.Inventory.Contains(sFkpFound);
                sFkpBug = !kept;
                sFkpWhat = "the hunt is over, the metal in the pocket is still there " + kept + ", the one nobody found is gone " + sFkpLeft.HasBeenDestroyed;
                if (!sFkpLeft.HasBeenDestroyed) throw new McpException("scavengerkeep_force: the metal nobody found is still there");
            }
            bug = sFkpBug;
            return sFkpWhat;
        }

        static void FkpUndo(Args a)
        {
            if (sFkpPet != null && SimDescription.Find(sFkpId) != null)
            {
                if (sFkpPet.CreatedSim != null) sFkpPet.CreatedSim.Destroy();
                if (sFkpPet.Household != null) sFkpPet.Household.Remove(sFkpPet);
                sFkpPet.Dispose();
            }
            if (sFkpWas != null && !sFkpWas.HasBeenDestroyed && sFkpWas.Household == Household.ActiveHousehold) { Util.SelectGuard(sFkpWas, a); PlumbBob.SelectActor(sFkpWas); }
            foreach (GameObject o in sFkpMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFkpMade.Clear();
            sFkpPet = null; sFkpId = 0; sFkpLitter = null; sFkpHunt = null; sFkpFound = sFkpLeft = null; sFkpSim = sFkpWas = null; sFkpHall = null; sFkpWhat = null; sFkpBug = false;
            sFkpSet = false; sFkpBase = null;
        }
    }
}
