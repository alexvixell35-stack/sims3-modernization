using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12235 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // adoptpetarrive empties the pool of cats to adopt (the game fills it again) and disposes of its two cats and its worker.
    public static partial class Handlers
    {
        static void RegisterForceComplaints3()
        {
            Dispatcher.Register("adoptpetarrive_force", delegate (Args a) { return FcmqRun(a, 0); });
            Dispatcher.Register("newsimvoice_force", delegate (Args a) { return FcmqRun(a, 1); });
        }

        static readonly string[] kFcmqSwitch = { "adoptpetarrive", "newsimvoice" };
        static readonly int[] kFcmqWould = { 114760, 114763 };
        const BindingFlags kFcmqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcmqBase;
        static bool sFcmqSet;
        delegate void FcmqRoute(Sim actor, float x);
        delegate SimDescription FcmqMake(PetPoolType type);
        static Sim sFcmqSim;
        static SimDescription sFcmqPet, sFcmqPet2, sFcmqWorker;
        static Sims3.Gameplay.Objects.Vehicles.CarService sFcmqCar;
        static SocialWorkerPetAdoptionSituation sFcmqSit;
        static bool sFcmqBug;
        static string sFcmqWhat;

        static Delegate FcmqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcmqAll)); }  // bind-ok: EA's concrete method
        static void FcmqSet(object o, Type t, string f, object v) { t.GetField(f, kFcmqAll).SetValue(o, v); }

        static object FcmqService()
        {
            Type t = typeof(SocialWorkerPetAdoptionSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerPetAdoption", false);
            object s = t == null ? null : t.GetField("sSocialWorker", kFcmqAll).GetValue(null);
            if (s == null) throw new McpException("no adoption service (Pets is not installed)");
            return s;
        }

        // A cat of the adoption pool, not the one given; a new one from EA's creator when there is none.
        static SimDescription FcmqCat(SimDescription not)
        {
            PetPool pool;
            if (PetPoolManager.TryGetPetPool(PetPoolType.AdoptCat, out pool) && pool.SimDescriptionIds != null)
                foreach (ulong id in pool.SimDescriptionIds)
                {
                    SimDescription d = Household.PetHousehold.CurrentMembers.GetSimDescriptionFromId(id);
                    if (d != null && d != not) return d;
                }
            SimDescription n = ((FcmqMake)Delegate.CreateDelegate(typeof(FcmqMake), typeof(PetPoolManager).GetMethod("CreatePetByType", kFcmqAll)))(PetPoolType.AdoptCat);  // bind-ok: static
            if (n == null || !PetPoolManager.AddPet(PetPoolType.AdoptCat, n)) throw new McpException("no cat for the adoption pool");
            return n;
        }

        static void FcmqGone(SimDescription d)
        {
            if (d == null || !d.IsValidDescription) return;
            if (d.CreatedSim != null) d.CreatedSim.Destroy();
            if (d.Household != null) d.Household.Remove(d);
            d.Dispose(true, false, false);
        }

        static object FcmqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcmqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcmqUndo(); sFcmqSet = true; FcmqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcmqSet; FcmqUndo(); return r; }
            if (!sFcmqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114765) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcmqBase = (int[])c.Clone(); FcmqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcmqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcmqWould[part];
            int would = c[ws] - sFcmqBase[ws], fixd = c[ws + 1] - sFcmqBase[ws + 1], err = c[ws + 2] - sFcmqBase[ws + 2];
            bool bug;
            string detail = FcmqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcmqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcmqSwitch[part];
            switch (sw)
            {
                case "adoptpetarrive":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null || a.LotHome == null) throw new McpException("no active Sim with a home");
                    if (!a.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Cat)) throw new McpException("the household has no room for a cat");
                    sFcmqSim = a;
                    sFcmqPet = FcmqCat(null);
                    sFcmqPet2 = FcmqCat(sFcmqPet);
                    SimDescription w = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                    sFcmqWorker = w;
                    Household.NpcHousehold.Add(w);
                    Sim worker = w.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(a.LotHome));
                    sFcmqCar = CarNpcManager.Singleton.CreateServiceCar(ServiceType.SocialWorkerPetAdoption);
                    r["cats"] = sFcmqPet.FullName + ", " + sFcmqPet2.FullName;
                    break;
                }
            }
        }

        static void FcmqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcmqSwitch[part];
            switch (sw)
            {
                case "adoptpetarrive":
                {
                    object service = FcmqService();
                    sFcmqSit = new SocialWorkerPetAdoptionSituation((Service)service, sFcmqSim.LotHome, sFcmqWorker.CreatedSim, 0, sFcmqCar, sFcmqSim.ObjectId, sFcmqPet);
                    SocialWorkerPetAdoptionSituation.RouteToLot route = new SocialWorkerPetAdoptionSituation.RouteToLot(sFcmqSit);
                    ((FcmqRoute)FcmqFn(typeof(FcmqRoute), route, typeof(SocialWorkerPetAdoptionSituation.RouteToLot), "OnRouteFailedCarless"))(sFcmqWorker.CreatedSim, 0f);
                    FcmqSet(service, service.GetType(), "mPetToAdopt", sFcmqPet2);
                    PetPoolManager.RefreshPool(PetPoolType.AdoptCat, 1000);
                    FcmqSet(service, service.GetType(), "mPetToAdopt", null);
                    bool home = sFcmqPet.Household == sFcmqSim.Household, pool = sFcmqPet2.IsValidDescription && sFcmqPet2.Household == Household.PetHousehold;
                    if (home != pool) throw new McpException("only one half worked: moved in " + home + ", kept for the family " + pool);
                    sFcmqBug = !home;
                    sFcmqWhat = "the social worker cannot get to the lot: cat moved in " + home + "; the adoption pool is changed while a cat is promised: cat still there " + pool;
                    break;
                }
                case "newsimvoice":
                {
                    int same = 0;
                    for (int i = 0; i < 6; i++)
                    {
                        SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                        if (d == null) throw new McpException("no Sim was made");
                        if (d.VoiceVariation == VoiceVariationType.A && d.VoicePitchModifier == 0.5f) same++;
                        d.Dispose(true, false, false);
                    }
                    // simler90's core gives every new Sim a voice and a pitch itself, so with it there is no fault to show.
                    if (same == 0 && ModOn(sw) != true) throw new McpException("the installed Genetics.MakeSim gives new Sims a voice already (simler90's core mod): run this in the load without it");
                    if (same != 0 && same != 6) throw new McpException(same + " of 6 have the default voice");
                    sFcmqBug = same == 6;
                    sFcmqWhat = "six new Sims: with the default voice and pitch " + same;
                    break;
                }
            }
        }

        static string FcmqRead(int part, out bool bug)
        {
            bug = sFcmqBug;
            return sFcmqWhat;
        }

        static void FcmqUndo()
        {
            if (sFcmqSit != null) sFcmqSit.Exit();
            FcmqGone(sFcmqPet);
            FcmqGone(sFcmqPet2);
            FcmqGone(sFcmqWorker);
            if (sFcmqCar != null && !sFcmqCar.HasBeenDestroyed) sFcmqCar.Destroy();
            sFcmqSim = null; sFcmqPet = null; sFcmqPet2 = null; sFcmqWorker = null; sFcmqCar = null; sFcmqSit = null; sFcmqWhat = null; sFcmqBug = false;
            sFcmqSet = false; sFcmqBase = null;
        }
    }
}
