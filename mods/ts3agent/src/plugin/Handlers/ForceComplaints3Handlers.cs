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
using Sims3.Gameplay.Situations;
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
            Dispatcher.Register("costumepartydress_force", delegate (Args a) { return FcmRun(a, 0); });
            Dispatcher.Register("adoptpetarrive_force", delegate (Args a) { return FcmRun(a, 1); });
            Dispatcher.Register("newsimvoice_force", delegate (Args a) { return FcmRun(a, 2); });
        }

        static readonly string[] kFcmSwitch = { "costumepartydress", "adoptpetarrive", "newsimvoice" };
        static readonly int[] kFcmWould = { 114760, 114763, 114766 };
        const BindingFlags kFcmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcmBase;
        static bool sFcmSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcmPick(params Sim[] not)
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

        delegate void FcmRoute(Sim actor, float x);
        delegate SimDescription FcmMake(PetPoolType type);
        static Sim sFcmSim;
        static SimDescription sFcmPet, sFcmPet2, sFcmWorker;
        static Sims3.Gameplay.Objects.Vehicles.CarService sFcmCar;
        static SocialWorkerPetAdoptionSituation sFcmSit;
        static bool sFcmBug;
        static string sFcmWhat;

        static Delegate FcmFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcmAll)); }  // bind-ok: EA's concrete method
        static void FcmSet(object o, Type t, string f, object v) { t.GetField(f, kFcmAll).SetValue(o, v); }

        static object FcmService()
        {
            Type t = typeof(SocialWorkerPetAdoptionSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerPetAdoption", false);
            object s = t == null ? null : t.GetField("sSocialWorker", kFcmAll).GetValue(null);
            if (s == null) throw new McpException("no adoption service (Pets is not installed)");
            return s;
        }

        // A cat of the adoption pool, not the one given; a new one from EA's creator when there is none.
        static SimDescription FcmCat(SimDescription not)
        {
            PetPool pool;
            if (PetPoolManager.TryGetPetPool(PetPoolType.AdoptCat, out pool) && pool.SimDescriptionIds != null)
                foreach (ulong id in pool.SimDescriptionIds)
                {
                    SimDescription d = Household.PetHousehold.CurrentMembers.GetSimDescriptionFromId(id);
                    if (d != null && d != not) return d;
                }
            SimDescription n = ((FcmMake)Delegate.CreateDelegate(typeof(FcmMake), typeof(PetPoolManager).GetMethod("CreatePetByType", kFcmAll)))(PetPoolType.AdoptCat);  // bind-ok: static
            if (n == null || !PetPoolManager.AddPet(PetPoolType.AdoptCat, n)) throw new McpException("no cat for the adoption pool");
            return n;
        }

        static void FcmGone(SimDescription d)
        {
            if (d == null || !d.IsValidDescription) return;
            if (d.CreatedSim != null) d.CreatedSim.Destroy();
            if (d.Household != null) d.Household.Remove(d);
            d.Dispose(true, false, false);
        }

        static object FcmRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcmUndo(); sFcmSet = true; FcmSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcmSet; FcmUndo(); return r; }
            if (!sFcmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114768) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcmBase = (int[])c.Clone(); FcmTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcmWould[part];
            int would = c[ws] - sFcmBase[ws], fixd = c[ws + 1] - sFcmBase[ws + 1], err = c[ws + 2] - sFcmBase[ws + 2];
            bool bug;
            string detail = FcmRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcmSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcmSwitch[part];
            switch (sw)
            {
                case "costumepartydress":
                {
                    sFcmSim = FcmPick();
                    break;
                }
                case "adoptpetarrive":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null || a.LotHome == null) throw new McpException("no active Sim with a home");
                    if (!a.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Cat)) throw new McpException("the household has no room for a cat");
                    sFcmSim = a;
                    sFcmPet = FcmCat(null);
                    sFcmPet2 = FcmCat(sFcmPet);
                    SimDescription w = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                    sFcmWorker = w;
                    Household.NpcHousehold.Add(w);
                    Sim worker = w.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(a.LotHome));
                    sFcmCar = CarNpcManager.Singleton.CreateServiceCar(ServiceType.SocialWorkerPetAdoption);
                    r["cats"] = sFcmPet.FullName + ", " + sFcmPet2.FullName;
                    break;
                }
            }
        }

        static void FcmTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcmSwitch[part];
            switch (sw)
            {
                case "costumepartydress":
                {
                    CostumeParty p = new CostumeParty();  // no lot, host or guests: only its dress rule is asked
                    typeof(Party).GetField("ClothingStyle", kFcmAll).SetValue(p, OutfitCategories.Everyday);
                    bool costume = p.IsClothingStyleInappropriate(sFcmSim, OutfitCategories.Special), night = p.IsClothingStyleInappropriate(sFcmSim, OutfitCategories.Sleepwear);
                    if (!night) throw new McpException("sleepwear is right at a party in everyday clothes: the rule was not reached");
                    sFcmBug = costume;
                    sFcmWhat = "costume party with the dress code Everyday: a guest in costume is dressed wrongly " + costume + ", a guest in sleepwear " + night;
                    break;
                }
                case "adoptpetarrive":
                {
                    object service = FcmService();
                    sFcmSit = new SocialWorkerPetAdoptionSituation((Service)service, sFcmSim.LotHome, sFcmWorker.CreatedSim, 0, sFcmCar, sFcmSim.ObjectId, sFcmPet);
                    SocialWorkerPetAdoptionSituation.RouteToLot route = new SocialWorkerPetAdoptionSituation.RouteToLot(sFcmSit);
                    ((FcmRoute)FcmFn(typeof(FcmRoute), route, typeof(SocialWorkerPetAdoptionSituation.RouteToLot), "OnRouteFailedCarless"))(sFcmWorker.CreatedSim, 0f);
                    FcmSet(service, service.GetType(), "mPetToAdopt", sFcmPet2);
                    PetPoolManager.RefreshPool(PetPoolType.AdoptCat, 1000);
                    FcmSet(service, service.GetType(), "mPetToAdopt", null);
                    bool home = sFcmPet.Household == sFcmSim.Household, pool = sFcmPet2.IsValidDescription && sFcmPet2.Household == Household.PetHousehold;
                    if (home != pool) throw new McpException("only one half worked: moved in " + home + ", kept for the family " + pool);
                    sFcmBug = !home;
                    sFcmWhat = "the social worker cannot get to the lot: cat moved in " + home + "; the adoption pool is changed while a cat is promised: cat still there " + pool;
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
                    if (same != 0 && same != 6) throw new McpException(same + " of 6 have the default voice");
                    sFcmBug = same == 6;
                    sFcmWhat = "six new Sims: with the default voice and pitch " + same;
                    break;
                }
            }
        }

        static string FcmRead(int part, out bool bug)
        {
            bug = sFcmBug;
            return sFcmWhat;
        }

        static void FcmUndo()
        {
            if (sFcmSit != null) sFcmSit.Exit();
            FcmGone(sFcmPet);
            FcmGone(sFcmPet2);
            FcmGone(sFcmWorker);
            if (sFcmCar != null && !sFcmCar.HasBeenDestroyed) sFcmCar.Destroy();
            sFcmSim = null; sFcmPet = null; sFcmPet2 = null; sFcmWorker = null; sFcmCar = null; sFcmSit = null; sFcmWhat = null; sFcmBug = false;
            sFcmSet = false; sFcmBase = null;
        }
    }
}
