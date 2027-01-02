using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // halfending_force (docs/2322, ts3fixes HalfEndings.cs). For a scratch save. {"case": "ghost"|"wedding"|"club", "op": "setup"|"reset"|"end"|"read"}
    //   ghost: setup = a townie becomes ghost hunter with a job, one object in the home is possessed; reset = the hunter; read = the object is freed and its interactions are counted.
    //   wedding: setup = two townies and a guest gather round; end = the wedding is cancelled and its last state ends in the same moment; read = what the guest does.
    //   club: setup = a teen joins the household; read = the teen with Study Club and Music Club grows up (EA's loop of AgeUp); the trophies in the pocket are counted.
    public static partial class Handlers
    {
        static void RegisterForceHalfEndings() { Dispatcher.Register("halfending_force", HalfEnding); }

        static Sim sHeSim;
        static SimDescription sHeTeen;
        static SimDescription sHeHunter;
        static GhostHunter.GhostHunterJob sHeJob;
        static GameObject sHeObject;
        static int sHeCount;
        static WeddingCeremony sHeWedding;
        const BindingFlags kHeAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static object HeField(object o, Type t, string name) { return t.GetField(name, kHeAll).GetValue(o); }

        static object HalfEnding(Args a)
        {
            RequireLive();
            string what = a.Str("case") + " " + a.Str("op");
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            if (what == "ghost reset")
            {
                StateMachineClient m = HeGhostMachine();
                if (m == null || !m.IsValid) throw new McpException("the animation does not run");
                sHeHunter.CreatedSim.SetObjectToReset();
                r["line"] = sHeHunter.FullName + " is reset";
            }
            else if (what == "ghost setup") r["line"] = HeGhostSetup();
            else if (what == "ghost read") r["line"] = HeGhostRead(out bad);
            else if (what == "wedding setup") r["line"] = HeWeddingSetup();
            else if (what == "wedding end") r["line"] = HeWeddingEnd();
            else if (what == "wedding ready") 
            {
                r["line"] = sHeSim.CurrentInteraction == null ? "nothing" : sHeSim.CurrentInteraction.GetType().Name;
                r["ready"] = (string)r["line"] == "WatchAndReactStanding";
            }
            else if (what == "wedding read")
            {
                bool still = sHeSim.CurrentInteraction is PlayWeddingCanceledReactionsIndefinitely || sHeSim.InteractionQueue.HasInteractionOfType(PlayWeddingCanceledReactionsIndefinitely.Singleton);
                bad = still;
                r["line"] = "after the wedding " + sHeSim.FullName + (still ? " still reacts to it" : " is free") + ", current action " + (sHeSim.CurrentInteraction == null ? "none" : sHeSim.CurrentInteraction.GetType().Name);
                if (still) sHeSim.InteractionQueue.CancelAllInteractions();
            }
            else if (what == "club setup") r["line"] = HeClubSetup();
            else if (what == "club ready")
            {
                Sim s = sHeTeen.CreatedSim;
                r["ready"] = s != null && s.School != null && s.IsSelectable;
                r["line"] = s == null ? "no body" : s.School == null ? "no school" : s.School.GetType().Name;
            }
            else if (what == "club read") r["line"] = HeClubRead(out bad);
            else throw new McpException("halfending_force: unknown case or op " + what);
            if (bad.HasValue) r["verdict"] = bad.Value ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }

        static object HeGhostInfo()
        {
            object infos = HeField(sHeJob, typeof(GhostHunter.GhostHunterJob), "mPossessedObjectInfos");
            object[] args = { sHeObject, null };
            return infos != null && (bool)infos.GetType().GetMethod("TryGetValue").Invoke(infos, args) ? args[1] : null;
        }

        static StateMachineClient HeGhostMachine()
        {
            object i = HeGhostInfo();
            return i == null ? null : (StateMachineClient)HeField(i, i.GetType(), "mStateMachineClient");
        }

        static string HeGhostSetup()
        {
            if (sHeJob == null)
            {
                List<Sim> npcs = new List<Sim>();
                foreach (Sim s in LotManager.Actors)
                    if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.YoungAdultOrAdult && s.Household != null && s.Household != Household.ActiveHousehold && !s.Household.IsSpecialHousehold) npcs.Add(s);
                GhostHunter gh = null;
                foreach (Sim s in npcs)
                {
                    if (s.SimDescription.Occupation != null) continue;
                    AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.GhostHunter, false, true);
                    p.CharacterImportRequest = false;
                    if (!s.AcquireOccupation(p)) continue;
                    sHeHunter = s.SimDescription;
                    gh = sHeHunter.Occupation as GhostHunter;
                    break;
                }
                if (gh == null) throw new McpException("no townie could become ghost hunter");
                foreach (Sim customer in npcs)
                {
                    if (customer.SimDescription == sHeHunter || customer.LotHome == null || !gh.CreateRandomJobForCustomer(customer)) continue;
                    foreach (Job j in gh.Jobs) if (j is GhostHunter.GhostHunterJob) { sHeJob = (GhostHunter.GhostHunterJob)j; break; }
                    if (sHeJob != null) break;
                }
                if (sHeJob == null) throw new McpException("no ghost hunter job was made");
                FieldInfo f = typeof(GhostHunter.GhostHunterJob).GetField("mPossessableObjects", kHeAll);
                if (f.GetValue(sHeJob) == null) f.SetValue(sHeJob, new List<IGameObject>());
            }
            sHeObject = null;
            foreach (GameObject g in Household.ActiveHousehold.LotHome.GetObjects<GameObject>()) if ((g is IFridge || g is ITelevision || g is IToilet || g is IShower || g is IStove) && g.Interactions.Count > 2) { sHeObject = g; break; }   // an object of the first round has lost its menu
            if (sHeObject == null) throw new McpException("nothing to possess at home");
            sHeCount = sHeObject.Interactions.Count;
            sHeJob.PossessObject(sHeObject);
            return sHeHunter.FullName + " hunts ghosts, possessed: " + sHeObject.GetType().Name + " with " + sHeCount + " interactions, now " + sHeObject.Interactions.Count;
        }

        static string HeGhostRead(out bool? bad)
        {
            StateMachineClient m = HeGhostMachine();
            if (m == null || m.IsValid) throw new McpException("the reset did not stop the animation: no case");
            string error = "no error";
            try { sHeJob.UnpossessObject(sHeObject); }
            catch (ResetException) { throw; }
            catch (Exception e) { error = e.GetType().Name; }
            int now = sHeObject.Interactions.Count;
            bool listed = HeGhostInfo() != null;
            bad = now != sHeCount || listed || error != "no error";
            return "freed after the hunter's reset: " + error + ", the " + sHeObject.GetType().Name + " has " + now + " of " + sHeCount + " interactions, the job " + (listed ? "still counts it as possessed" : "is done with it");
        }

        static string HeWeddingSetup()
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.YoungAdultOrAdult && s.Household != null && s.Household != Household.ActiveHousehold && !s.Household.IsSpecialHousehold && !s.SimDescription.IsPregnant
                    && s.SimDescription.AssignedRole == null && s.Conversation == null && l.Count < 3) l.Add(s);
            if (l.Count < 3) throw new McpException("fewer than three townies are free");
            Lot lot = Household.ActiveHousehold.LotHome;
            SetupSimsAt(l, lot, lot.GetCenterPosition(), true, true, true, false);
            sHeSim = l[2];
            List<Sim> guests = new List<Sim>();
            guests.Add(sHeSim);
            sHeWedding = new WeddingCeremony(l[0], l[1], guests, lot, null);
            sHeWedding.SetState(new WeddingCeremony.GatherRound(sHeWedding));
            return l[0].FullName + " and " + l[1].FullName + " want to marry, guest " + sHeSim.FullName;
        }

        static string HeWeddingEnd()
        {
            InteractionInstance busy = sHeSim.CurrentInteraction;
            if (busy == null) throw new McpException("the guest does nothing");
            sHeWedding.SetState(new WeddingCeremony.WeddingCanceled(sHeWedding, sHeWedding.RingGiver));
            bool waits = sHeSim.InteractionQueue.HasInteractionOfType(PlayWeddingCanceledReactionsIndefinitely.Singleton) && sHeSim.CurrentInteraction == busy;
            if (!waits) throw new McpException("the reaction does not wait behind another action: no case");
            sHeWedding.Child.Exit();
            return "the wedding is cancelled and over, " + sHeSim.FullName + " was busy with " + busy.GetType().Name + " and had not reacted yet";
        }

        // the game throws away things that an NPC gets, so the teen has to be played
        static string HeClubSetup()
        {
            Household h = Household.ActiveHousehold;
            if (sHeTeen != null) throw new McpException("the test teen is there already");
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test teen");
            d.FirstName = "Test";
            d.LastName = "Teen";
            h.Add(d);
            sHeTeen = d;
            Sim s = d.Instantiate(h.LotHome);
            if (s == null) throw new McpException("the test teen got no body");
            return d.FullName + " lives in the household";
        }

        static string HeClubRead(out bool? bad)
        {
            Sim teen = sHeTeen == null ? null : sHeTeen.CreatedSim;
            if (teen == null || teen.School == null || teen.CareerManager == null || !teen.IsSelectable) throw new McpException("the test teen has no body or no school");
            School school = teen.School;
            List<AfterschoolActivity> before = school.AfterschoolActivities;
            List<AfterschoolActivityType> done = school.CompletedAfterschoolActivityRecitals;
            bool recital = school.HasCompletedTeenAfterschoolActivityRecital;
            school.HasCompletedTeenAfterschoolActivityRecital = false;
            int had = teen.Inventory.FindAll<GameObject>(false).Count;
            int[] got = new int[2];
            for (int i = 0; i < 2; i++)
            {
                AfterschoolActivityType[] order = i == 0 ? new AfterschoolActivityType[] { AfterschoolActivityType.StudyClub, AfterschoolActivityType.MusicClub } : new AfterschoolActivityType[] { AfterschoolActivityType.MusicClub, AfterschoolActivityType.StudyClub };
                school.CompletedAfterschoolActivityRecitals = null;
                school.AfterschoolActivities = new List<AfterschoolActivity>();
                foreach (AfterschoolActivityType t in order) school.AfterschoolActivities.Add(new AfterschoolActivity(t));
                foreach (AfterschoolActivity x in school.AfterschoolActivities)   // as AgeUp does it
                    if (!AfterschoolActivity.HasCompletedRecitalForType(school, x.CurrentActivityType))
                    {
                        AfterschoolActivity.GiveActivityRecitalReward(teen, null, AfterschoolActivity.GetRecitalOppNameForActivityType(x.CurrentActivityType));
                        break;
                    }
                int now = teen.Inventory.FindAll<GameObject>(false).Count;
                got[i] = now - had;
                had = now;
            }
            bool ran = school.HasCompletedTeenAfterschoolActivityRecital;
            school.AfterschoolActivities = before;
            school.CompletedAfterschoolActivityRecitals = done;
            school.HasCompletedTeenAfterschoolActivityRecital = recital;
            if (got[1] != 1)
            {
                GameObject o = GlobalFunctions.CreateObject("sculptureRewardTrophyMusic", ProductVersion.EP4, Vector3.OutOfWorld, 0, Vector3.UnitZ, null, null) as GameObject;
                bool added = o != null && teen.Inventory.TryToAdd(o);
                throw new McpException("Music Club first gives " + got[1] + " trophies, not one: no case (EA's body ran: " + ran + "; trophy made: " + (o == null ? "no" : o.GetType().Name) + ", fits " + added + ", pocket " + had + " -> " + teen.Inventory.FindAll<GameObject>(false).Count + ")");
            }
            bad = got[0] != 1;
            return teen.FullName + " grows up: Study Club first gives " + got[0] + " trophies, Music Club first gives " + got[1];
        }
    }
}
