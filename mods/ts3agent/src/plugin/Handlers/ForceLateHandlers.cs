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
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/7703 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   withpicker_force:       an NPC with a dog as a friend beside him asks EA for followers without animals; BROKEN = the dog is on the list.
    //   visithostadult_force:   a guest at a home with a toddler; every adult host is taken off the list and put on again, as after work;
    //                           BROKEN = the toddler is the first host.
    //   proprietoroutfit_force: the start of a proprietor's shift; BROKEN = the venue type is still not stored.
    // undo removes the dog and ends the visit. visithostadult needs a town home with a toddler, proprietoroutfit a venue with a proprietor.
    public static partial class Handlers
    {
        static void RegisterForceLate()
        {
            Dispatcher.Register("withpicker_force", delegate (Args a) { return WlnRun(a, 0); });
            Dispatcher.Register("visithostadult_force", delegate (Args a) { return WlnRun(a, 1); });
            Dispatcher.Register("proprietoroutfit_force", delegate (Args a) { return WlnRun(a, 2); });
        }

        static readonly string[] kWlnSwitch = { "withpicker", "visithostadult", "proprietoroutfit" };
        static readonly int[] kWlnWould = { 66100, 66103, 66106 };
        const BindingFlags kWlnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWlnBase;
        static bool sWlnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        // No toddler in town: a townie family gets one, where a grown Sim of it stands.
        static Sim WlnToddler()
        {
            foreach (Sim p in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (p == null || p.HasBeenDestroyed || !p.InWorld || !p.IsHuman || p.IsSelectable || !p.SimDescription.YoungAdultOrAbove || p.Household == null || p.Household.IsSpecialHousehold || p.LotHome == null || p.LotCurrent == null || p.LotCurrent.IsWorldLot || p.SimDescription.IsGhost) continue;
                SimDescription d = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.Toddler, Sims3.SimIFace.CAS.CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                if (d == null) throw new McpException("the game made no toddler");
                d.FirstName = "Test"; d.LastName = p.SimDescription.LastName;
                p.Household.Add(d);
                Sim k = d.Instantiate(p.Position);
                if (k == null) throw new McpException("the toddler did not appear");
                return k;
            }
            throw new McpException("no townie family for a toddler");
        }

        static Sim WlnPick(params Sim[] not)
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
        static T WlnObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWlnMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWlnMade = new List<GameObject>();
        delegate void WlnVoidFn();
        static object WlnGet(object o, Type t, string f) { return t.GetField(f, kWlnAll).GetValue(o); }
        static void WlnSet(object o, Type t, string f, object v) { t.GetField(f, kWlnAll).SetValue(o, v); }
        static Delegate WlnFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWlnAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WlnMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWlnAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWlnSim, sWlnDog;
        static VisitSituation sWlnVisit;
        static Lot sWlnHome;
        static Proprietor sWlnRole;
        static bool sWlnBug;
        static string sWlnWhat;
        delegate void WlnSimFn(Sim s);

        static object WlnRun(Args a, int part)
        {
            RequireLive();
            string sw = kWlnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WlnUndo(); sWlnSet = true; WlnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWlnSet; WlnUndo(); return r; }
            if (!sWlnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 66108) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWlnBase = (int[])c.Clone(); WlnTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWlnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWlnWould[part];
            int would = c[ws] - sWlnBase[ws], fixd = c[ws + 1] - sWlnBase[ws + 1], err = c[ws + 2] - sWlnBase[ws + 2];
            bool bug;
            string detail = WlnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WlnSetup(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                sWlnSim = WlnPick();
                SimDescription dog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                if (dog == null) throw new McpException("no dog (Pets is not installed)");
                Household.PetHousehold.Add(dog);
                sWlnDog = dog.Instantiate(sWlnSim.Position);
                Relationship.Get(sWlnSim, sWlnDog, true).LTR.SetLiking(80f);
            }
            else if (part == 1)
            {
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.Household == null || l.Household.IsActive) continue;
                    bool small = false, big = false;
                    foreach (Sim s in l.Household.Sims) if (s != null && s.LotCurrent == l) { if (s.SimDescription.ToddlerOrBelow) small = true; else if (s.SimDescription.TeenOrAbove) big = true; }
                    if (small && big) { sWlnHome = l; break; }
                }
                if (sWlnHome == null)
                {
                    foreach (Lot l in LotManager.AllLots)  // at work or in town: call the family home
                    {
                        if (l == null || l.Household == null || l.Household.IsActive) continue;
                        bool small = false, big = false;
                        List<Sim> all = new List<Sim>();
                        foreach (Sim s in l.Household.Sims) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman) { all.Add(s); if (s.SimDescription.ToddlerOrBelow) small = true; else if (s.SimDescription.TeenOrAbove) big = true; }
                        if (!small || !big) continue;
                        SetupSimsAt(all, l, l.EntryPoint(), true, true, false, false);
                        throw new McpException("the " + l.Household.Name + " family is not at home yet");
                    }
                    WlnToddler();
                    throw new McpException("the new toddler is not at home yet");
                }
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && s.Household != null && s.Household != sWlnHome.Household && s.LotCurrent != null && !s.IsSleeping && s.Parent == null
                        && VisitSituation.FindVisitSituationInvolvingGuest(s) == null && s.LotHome != null) { sWlnSim = s; break; }
                if (sWlnSim == null) throw new McpException("no NPC who can visit");
                sWlnSim.InteractionQueue.CancelAllInteractions();
                sWlnSim.SetPosition(sWlnHome.EntryPoint());
                r["home"] = sWlnHome.Household.Name;
            }
            else
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.SimDescription != null && s.SimDescription.AssignedRole is Proprietor) { sWlnRole = (Proprietor)s.SimDescription.AssignedRole; sWlnSim = s; break; }
                if (sWlnRole == null) WlnBoss();
                if (sWlnRole.RoleGivingObject == null) throw new McpException("the proprietor of this town has no stage");
                WlnSet(sWlnRole, typeof(Proprietor), "mOutfitVenueType", Enum.ToObject(typeof(Lot.MetaAutonomyType), 0));
            }
            r["sim"] = sWlnSim.FullName;
        }

        // No proprietor in town: a stage (any model will do) goes to a community lot and an NPC gets EA's own role for it.
        static void WlnBoss()
        {
            Sims3.Gameplay.Objects.PerformanceObjects.ShowStage stage = null;
            foreach (ulong id in CreatedObjects())
            {
                stage = GlobalFunctions.ConvertGuidToObject<GameObject>(new ObjectGuid(id)) as Sims3.Gameplay.Objects.PerformanceObjects.ShowStage;
                if (stage != null && !stage.HasBeenDestroyed) break;
                stage = null;
            }
            if (stage == null)
            {
                stage = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.PerformanceObjects.ShowStageSmall", null) as Sims3.Gameplay.Objects.PerformanceObjects.ShowStage;
                if (stage == null) throw new McpException("no proprietor in town and the game made no stage");
                CreatedObjects().Add(stage.ObjectId.Value);
            }
            if (stage.LotCurrent == null || !stage.LotCurrent.IsCommunityLot || stage.LotCurrent.IsWorldLot)
            {
                Lot far = FarLot(Util.ActiveSim());
                if (far == null) throw new McpException("no community lot in this world");
                stage.SetPosition(far.GetCenterPosition());
                stage.AddToWorld();
                throw new McpException("the stage is not on the community lot yet");
            }
            sWlnSim = WlnPick();
            sWlnRole = new Proprietor(RoleData.GetDataForCurrentWorld(Role.RoleType.Proprietor, true), sWlnSim.SimDescription, stage);
        }

        static void WlnTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                int animals = 0;
                List<Sim> l = Terrain.GoHereWith.GetValidFollowers(sWlnSim, CASAGSAvailabilityFlags.AllAnimalsMask, true);
                foreach (Sim s in l) if (!s.IsHuman) animals++;
                sWlnBug = animals > 0;
                sWlnWhat = "followers without animals asked for: " + l.Count + ", animals among them " + animals;
            }
            else if (part == 1)
            {
                sWlnVisit = VisitSituation.FindVisitSituationInvolvingGuest(sWlnSim);
                if (sWlnVisit == null) { VisitSituation.Create(sWlnSim, sWlnHome); sWlnVisit = VisitSituation.FindVisitSituationInvolvingGuest(sWlnSim); }
                if (sWlnVisit == null)  // EA wants a host the guest knows, or ends it at once: the visit itself, without its first state
                    sWlnVisit = (VisitSituation)typeof(VisitSituation).GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Sim), typeof(Lot), typeof(Sim) }, null).Invoke(new object[] { sWlnSim, sWlnHome, null });
                WlnSimFn add = (WlnSimFn)WlnFn(typeof(WlnSimFn), sWlnVisit, typeof(VisitSituation), "AddHost"), remove = (WlnSimFn)WlnFn(typeof(WlnSimFn), sWlnVisit, typeof(VisitSituation), "RemoveHost");
                List<Sim> adults = new List<Sim>();
                if (((List<Sim>)WlnGet(sWlnVisit, typeof(VisitSituation), "mHosts")).Count == 0)  // the family is out of the house or EA's first state has not run: everybody becomes a host, as when they come home
                    foreach (Sim s in sWlnHome.Household.Sims) if (s != null && s.IsHuman) add(s);
                foreach (Sim s in sWlnHome.Household.Sims) if (sWlnVisit.IsHost(s) && !s.SimDescription.ToddlerOrBelow) adults.Add(s);
                foreach (Sim s in adults) { remove(s); add(s); }
                List<Sim> hosts = (List<Sim>)WlnGet(sWlnVisit, typeof(VisitSituation), "mHosts");
                if (adults.Count == 0 || hosts.Count == adults.Count) throw new McpException("visithostadult_force: the toddler or the adults are not on the host list (hosts " + hosts.Count + ", adults " + adults.Count + ")");
                sWlnBug = hosts[0].SimDescription.ToddlerOrBelow;
                sWlnWhat = "parents back from work, first host is a toddler " + sWlnBug;
            }
            else
            {
                ((WlnVoidFn)WlnFn(typeof(WlnVoidFn), sWlnRole, typeof(Proprietor), "StartRole"))();
                object venue = WlnGet(sWlnRole, typeof(Proprietor), "mOutfitVenueType"), lot = sWlnRole.RoleGivingObject.LotCurrent.GetMetaAutonomyType;
                sWlnBug = !venue.Equals(lot);
                sWlnWhat = "venue type " + lot + ", stored for the outfit " + venue;
            }
        }

        static string WlnRead(int part, out bool bug)
        {
            bug = sWlnBug;
            return sWlnWhat;
        }

        static void WlnUndo()
        {
            if (sWlnVisit != null) { sWlnVisit.Exit(); if (sWlnSim != null && !sWlnSim.HasBeenDestroyed) Sim.MakeSimGoHome(sWlnSim, false); }
            if (sWlnDog != null && !sWlnDog.HasBeenDestroyed)
            {
                SimDescription d = sWlnDog.SimDescription;
                sWlnDog.Destroy();
                if (d != null && d.Household != null) d.Household.Remove(d);
            }
            sWlnSim = null; sWlnDog = null; sWlnVisit = null; sWlnHome = null; sWlnRole = null; sWlnBug = false; sWlnWhat = null;
            sWlnSet = false; sWlnBase = null;
        }
    }
}
