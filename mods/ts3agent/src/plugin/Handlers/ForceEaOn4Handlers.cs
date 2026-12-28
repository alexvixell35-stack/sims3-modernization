using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // eaon_force, fourth part (repro eaon4-force): two walk styles that EA never takes back (docs/955), the watcher of a cat on
    // its gym (docs/582), the SimFest award and the university diploma that are lost (docs/546), a boat without a routing part.
    public static partial class Handlers
    {
        delegate bool EofBoatRoute(Sim a, Vector3 pos);
        static EofRead EofStart4(string sw)
        {
            switch (sw)
            {
                case "gnomegrabwalk": return EofGnome();
                case "snoopleak": return EofSnoop();
                case "catgymwatch": return EofCatGym();
                case "simfestkeep": return EofSimFest();
                case "unigradkeep": return EofUniGrad;
                case "boatroutenull": return EofBoat;
                case "slidehang": return EofSlide();
                case "showstagethrowables": return EofThrown();
                case "firepitchair": return EofPitChair();
                case "socialworkeronlot": return EofSocialWorker();
                case "strayleave": return EofStray();
            }
            return null;
        }

        // Runs a piece of code in the Sim's own task, as the Run of an interaction.
        sealed class EofJob : Interaction<Sim, GameObject>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, GameObject, EofJob>
            {
                protected override bool Test(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, GameObject target, InteractionObjectPair iop) { return "test job"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public EofVoid Do, End;
            public bool Over;
            protected override bool Run() { Actor.ClearExitReasons(); Do(); Over = true; return true; }
            public override void Cleanup() { Over = true; if (End != null) End(); base.Cleanup(); }
        }
        static EofJob EofDo(Sim s, GameObject target, EofVoid run, EofVoid end)
        {
            EofJob j = (EofJob)EofJob.Singleton.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            j.Do = run; j.End = end;
            s.InteractionQueue.CancelAllInteractions();
            if (!s.InteractionQueue.AddNext(j)) throw new McpException("setup: the queue of " + s.FullName + " refused the job");
            return j;
        }
        static int EofStyle(Sim s, Sim.WalkStyle w)
        {
            IDictionary<Sim.WalkStyle, int> t = (IDictionary<Sim.WalkStyle, int>)EofF(typeof(SimRoutingComponent), "mWalkStyleRequests").GetValue(s.SimRoutingComponent);
            int n;
            return t.TryGetValue(w, out n) ? n : 0;
        }
        // A new Sim with a household of their own: no job, no role and nothing in the queue, unlike a townsperson.
        static Sim EofMade(CASAgeGenderFlags age, Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Test"; d.LastName = "Made";
            Household h = Household.Create();
            h.SetName("Made");
            h.Add(d);
            Sim s = d.Instantiate(at);
            if (s == null) throw new McpException("setup: the new Sim did not appear");
            s.GreetSimOnLot(EofHome());  // a stranger who was not asked in finds no route on a home lot
            return s;
        }
        // On the ground of the home lot, with room for a second Sim 3 m further on: both have a way to the edge of the lot.
        static Vector3 EofSpot()
        {
            for (int i = 0; i < 60; i++)
            {
                Vector3 p = EofHome().GetRandomPosition(false, true, TerrainType.LotTerrain | TerrainType.LotFloor, (sbyte)0);
                if (Sim.ActiveActor.IsPointInLotSafelyRoutable(EofHome(), p) && Sim.ActiveActor.IsPointInLotSafelyRoutable(EofHome(), p + new Vector3(3f, 0f, 0f))) return p;
            }
            throw new McpException("setup: no free spot on the home lot");
        }
        static EofBool EofRunOf(InteractionInstance i) { return (EofBool)Delegate.CreateDelegate(typeof(EofBool), i, i.GetType().GetMethod("Run", kEof, null, Type.EmptyTypes, null)); }  // bind-ok: EA's method, swapped or not

        // A Sim with a stronger walk (a mummy) grabs an angry gnome.
        static EofRead EofGnome()
        {
            Vector3 p = EofSpot();
            Sim n = EofMade(CASAgeGenderFlags.Adult, p + new Vector3(3f, 0f, 0f));
            MagicGnomeBase g = (MagicGnomeBase)EofPlace("MagicGnome");
            g.SetPosition(p);
            n.RequestWalkStyle(Sim.WalkStyle.MummyWalk);
            int had = EofStyle(n, Sim.WalkStyle.Sneak);
            InteractionInstance grab = null;
            return delegate(out bool bug)
            {
                bug = false;
                if (grab == null)
                {
                    if (n.LotCurrent != EofHome()) return null;
                    g.IsAngry = true;
                    grab = ((InteractionDefinition)EofF(EofNested(typeof(MagicGnomeBase), "GrabAngryGnome"), "Singleton").GetValue(null)).CreateInstance(g, n, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                    if (!n.InteractionQueue.AddNext(grab)) throw new McpException("setup: the grab was refused");
                    return null;
                }
                if (n.InteractionQueue.HasInteraction(grab)) return null;
                float away = (n.Position - p).Length();
                int left = EofStyle(n, Sim.WalkStyle.Sneak) - had;
                n.UnrequestWalkStyle(Sim.WalkStyle.MummyWalk);
                for (int i = 0; i < left; i++) n.UnrequestWalkStyle(Sim.WalkStyle.Sneak);
                EofGoneNow(g);
                if (away > 2.5f) throw new McpException("setup: the Sim did not get to the gnome, " + away.ToString("0.0") + " m away");
                bug = left > 0;
                return "a mummy sneaked up on an angry gnome and is done; sneaking for good " + bug + " (requests left " + left + ")";
            };
        }

        static int EofAlarmsOf(Sim s, object target)
        {
            IDictionary idx = (IDictionary)EofF(typeof(AlarmManager), "mGameObjectIndex").GetValue(AlarmManager.Global), all = (IDictionary)EofF(typeof(AlarmManager), "mTimers").GetValue(AlarmManager.Global);
            int n = 0;
            if (!idx.Contains(s)) return 0;
            foreach (object h in new ArrayList((ICollection)idx[s]))
                if (all.Contains(h)) foreach (object t in (IEnumerable)all[h])
                {
                    Delegate d = EofF(t.GetType(), "CallBack").GetValue(t) as Delegate;
                    if (d != null && ReferenceEquals(d.Target, target)) n++;
                }
            return n;
        }

        // A snoop for clues ends with a reset.
        static EofRead EofSnoop()
        {
            Sim n = EofMade(CASAgeGenderFlags.Adult, EofSpot());
            int had = EofStyle(n, Sim.WalkStyle.Sneak), step = 0;
            InteractionInstance snoop = null;
            EofJob job = null;
            DateAndTime from = SimClock.CurrentTime();
            return delegate(out bool bug)
            {
                bug = false;
                if (step == 0)
                {
                    if (n.LotCurrent != EofHome()) return null;
                    snoop = PrivateEyeInteractions.SnoopForClues.Singleton.CreateInstance(EofHome(), n, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                    job = EofDo(n, n, delegate { EofRunOf(snoop)(); }, snoop.Cleanup);
                    step = 1;
                    return null;
                }
                if (step == 1)
                {
                    sEofAt = "the Sim snoops: sneaking " + EofStyle(n, Sim.WalkStyle.Sneak) + " (before " + had + "), alarms " + EofAlarmsOf(n, snoop) + ", doing " + (n.CurrentInteraction == null ? "nothing" : n.CurrentInteraction.GetType().Name);
                    if (job.Over) throw new McpException("setup: the snoop ended at once");
                    if (EofStyle(n, Sim.WalkStyle.Sneak) <= had || EofAlarmsOf(n, snoop) == 0) return null;
                    n.SetObjectToReset();
                    from = SimClock.CurrentTime();
                    step = 2;
                    return null;
                }
                sEofAt = "the reset of the snoop";
                if (!job.Over || SimClock.ElapsedTime(TimeUnit.Minutes, from) < 3f) return null;
                int left = EofStyle(n, Sim.WalkStyle.Sneak) - had, alarms = EofAlarmsOf(n, snoop);
                for (int i = 0; i < left; i++) n.UnrequestWalkStyle(Sim.WalkStyle.Sneak);
                bug = left > 0 || alarms > 0;
                return "a snoop for clues ended with a reset; sneaking for good " + (left > 0) + ", its alarm that ends whatever the Sim does later still runs " + (alarms > 0);
            };
        }

        static Sim sEofCat;
        // A cat plays on its gym and a Sim passes by; EA's chance to watch is set to 100.
        static EofRead EofCatGym()
        {
            if (sEofCat == null || sEofCat.HasBeenDestroyed) sEofCat = Sim.MakePet(EofSpot(), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (sEofCat == null) throw new McpException("setup: the game made no cat");
            Vector3 p = EofSpot();
            Sim cat = sEofCat, n = EofMade(CASAgeGenderFlags.Adult, p + new Vector3(3f, 0f, 0f));
            CatJungleGym gym = (CatJungleGym)EofPlace("CatJungleGym");
            gym.SetPosition(p);
            cat.InteractionQueue.CancelAllInteractions();
            cat.SetPosition(p + new Vector3(1f, 0f, 0f));
            string[] f = { "kDefaultChanceToWatchAndLaughAtPet", "kChanceToWatchAndLaughAtHouseholdPet", "kTraitChanceToWatchAndLaughAtPet" };
            bool stop = false, watched = false;
            EofJob play = EofDo(cat, gym, delegate { while (!stop && !cat.HasExitReason()) Simulator.Sleep(30); }, null);
            EventListener ear = null;
            int step = 0;
            return delegate(out bool bug)
            {
                bug = false;
                if (step == 0)
                {
                    sEofAt = "the cat gets on: Sim on the lot " + (n.LotCurrent == EofHome()) + ", cat does " + (cat.CurrentInteraction == null ? "nothing" : cat.CurrentInteraction.GetType().Name);
                    if (n.LotCurrent != EofHome() || cat.CurrentInteraction != play) return null;
                    gym.AddToUseList(cat);
                    ear = EventTracker.AddListener(EventTypeId.kWatchCatInCatJungleGym, delegate { watched = true; return ListenerAction.Keep; }, n);
                    object[] was = new object[f.Length];
                    for (int i = 0; i < f.Length; i++) { FieldInfo x = EofF(typeof(CatJungleGym), f[i]); was[i] = x.GetValue(null); x.SetValue(null, 100); }
                    try { typeof(CatJungleGym).GetMethod("OnEnterWatchPetBroadcaster", kEof).Invoke(gym, new object[] { n, null }); }
                    finally { for (int i = 0; i < f.Length; i++) EofF(typeof(CatJungleGym), f[i]).SetValue(null, was[i]); }
                    if (!n.InteractionQueue.HasInteractionOfType(CatJungleGym.WatchCatJungleGym.Singleton)) throw new McpException("setup: EA did not ask the Sim to watch");
                    step = 1;
                    return null;
                }
                sEofAt = "the Sim was asked to watch and does " + (n.CurrentInteraction == null ? "nothing" : n.CurrentInteraction.GetType().Name);
                if (!watched && n.InteractionQueue.HasInteractionOfType(CatJungleGym.WatchCatJungleGym.Singleton)) return null;
                stop = true;
                bug = !watched;
                EventTracker.RemoveListener(ear);
                n.InteractionQueue.CancelAllInteractions();
                EofTry(delegate { gym.RemoveFromUseList(cat); });
                EofGoneNow(gym);
                return "a Sim passes a cat on its gym and EA asks them to watch; watched " + watched;
            };
        }

        // The emcee is interrupted on the way into the award: does the SimFest still get its end (prize and clean up)?
        static EofRead EofSimFest()
        {
            Sim host = EofMade(CASAgeGenderFlags.Adult, EofSpot()), winner = EofMade(CASAgeGenderFlags.Adult, EofSpot());
            GameObject stage = EofPlace("ShowStageSmall");
            stage.SetPosition(EofSpot());
            Type t = EofNested(typeof(Sims3.Gameplay.Objects.PerformanceObjects.ShowStage), "EmceePresentSimFestAward"), end = EofNested(typeof(Sims3.Gameplay.Objects.PerformanceObjects.ShowStage), "EmceeAwardCeremonyWrapUp");
            InteractionInstance give = ((InteractionDefinition)EofF(t, "Singleton").GetValue(null)).CreateInstance(winner, host, new InteractionPriority(InteractionPriorityLevel.High), true, true);
            EofF(t, "IsMaster").SetValue(give, true);
            EofF(t, "mShowStage").SetValue(give, stage);
            bool ran = false, queued = false, result = false;
            string refused = null;
            EofJob job = EofDo(host, host, delegate
            {
                host.AddExitReason(ExitReason.CanceledByScript);
                result = EofRunOf(give)();
                foreach (InteractionInstance i in new List<InteractionInstance>(host.InteractionQueue.InteractionList))
                    if (i.GetType() == end) { queued = true; host.InteractionQueue.CancelInteraction(i, false); }
                InteractionInstance own = ((InteractionDefinition)EofF(end, "Singleton").GetValue(null)).CreateInstance(stage, host, new InteractionPriority(InteractionPriorityLevel.RequiredNPCBehavior), true, false);
                if (!host.InteractionQueue.AddNext(own))  // control: the queue of the emcee takes the end when somebody asks
                {
                    InteractionInstanceParameters ip = own.GetInteractionParameters();
                    GreyedOutTooltipCallback tip = null;
                    refused = own.InteractionDefinition.Test(ref ip, ref tip).ToString();
                }
                host.InteractionQueue.CancelInteraction(own, false);
                ran = true;
            }, null);
            return delegate(out bool bug)
            {
                bug = false;
                sEofAt = "the award, stage on the lot " + (stage.LotCurrent == EofHome());
                if (!job.Over) return null;
                EofGoneNow(stage);
                if (!ran || result) throw new McpException("setup: the award " + (ran ? "went through" : "did not run"));
                if (refused != null) throw new McpException("setup: the queue of the emcee refuses the end of the SimFest: " + refused);
                bug = !queued;
                return "the emcee is interrupted before the award; the end of the SimFest (prize and clean up) is queued " + queued;
            };
        }

        // The route to the university graduation fails: does the student with a finished degree still get the diploma?
        static string EofUniGrad(out bool bug)
        {
            Sim n = EofNpc();
            Type t = typeof(Annex.UniversityGraduationCeremony);
            AcademicDegree d = new AcademicDegree(AcademicDegreeNames.Business, AcademicDegreeManager.GetStaticElement(AcademicDegreeNames.Business));
            EofF(typeof(AcademicDegree), "mEarnedNumberOfCreditsTowardDegree").SetValue(d, d.RequiredNumberOfCredit);
            if (!d.IsDegreeCompleted || d.IsRewardsGranted) throw new McpException("setup: the degree is not a finished one");
            GameObject hall = EofPlace("Annex");
            try
            {
                n.InteractionQueue.CancelAllInteractions();
                InteractionInstance go = Annex.UniversityGraduationCeremony.Singleton.CreateInstance(hall, n, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                EofF(t, "mDegree").SetValue(go, d);
                string err = EofTry(go.Cleanup);
                bool got = false;
                foreach (InteractionInstance i in new List<InteractionInstance>(n.InteractionQueue.InteractionList))
                    if (i is CollegeGraduation.GraduateInPlace) { got = true; n.InteractionQueue.CancelInteraction(i, false); }
                bug = !got;
                return "the walk to the graduation failed; the student with a finished degree graduates on the spot instead " + got + (err == null ? "" : " (" + err + ")");
            }
            finally { EofGoneNow(hall); }
        }

        // A teen hangs out on the slide of the home lot and another one waits for the ladder.
        static EofRead EofSlide()
        {
            JungleGymSlide slide = null;
            foreach (JungleGymSlide g in Sims3.Gameplay.Queries.GetObjects<JungleGymSlide>()) if (g.LotCurrent == EofHome()) slide = g;
            if (slide == null) throw new McpException("setup: no slide on the home lot");
            Vector3 p = slide.GetPositionOfSlot(Slot.RoutingSlot_0);
            Sim head = null, next = null;
            InteractionDefinition hang = (InteractionDefinition)EofF(EofNested(typeof(JungleGym), "HangOutOn"), "Singleton").GetValue(null);
            InteractionInstance first = null, second = null;
            DateAndTime from = SimClock.CurrentTime();
            float cap = slide.JungleGymTuning.HangOutTimeMax;
            int step = 0;
            return delegate(out bool bug)
            {
                bug = false;
                float min = SimClock.ElapsedTime(TimeUnit.Minutes, from);
                if (step == 0)
                {
                    sEofAt = "the slide is not free, " + slide.SimLine.MemberCount() + " in line, " + slide.UseCount + " on it";  // the two of the other arm
                    if (head == null)
                    {
                        if (slide.SimLine.MemberCount() > 0 || slide.UseCount > 0) return null;
                        head = EofMade(CASAgeGenderFlags.Teen, p);
                        next = EofMade(CASAgeGenderFlags.Teen, p + new Vector3(2f, 0f, 0f));
                        first = hang.CreateInstance(slide, head, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                        return null;
                    }
                    if (head.LotCurrent != EofHome() || next.LotCurrent != EofHome()) return null;
                    head.InteractionQueue.CancelAllInteractions();
                    if (!head.InteractionQueue.AddNext(first)) throw new McpException("setup: the first teen may not hang out on the slide");
                    step = 1;
                    return null;
                }
                if (step == 1)
                {
                    if (slide.SimLine.FirstSim != head || head.CurrentInteraction != first)
                    {
                        if (!head.InteractionQueue.HasInteraction(first)) throw new McpException("setup: the first teen did not get up the slide");
                        return null;
                    }
                    from = SimClock.CurrentTime();
                    step = 2;
                    return null;
                }
                if (step == 2)  // the second one comes later: it waits 20 min at most, and the way down takes a few
                {
                    if (min < 0.6f * cap) return null;
                    second = hang.CreateInstance(slide, next, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                    next.InteractionQueue.CancelAllInteractions();
                    if (!next.InteractionQueue.AddNext(second)) throw new McpException("setup: the second teen may not hang out on the slide");
                    step = 3;
                    return null;
                }
                bool turn = slide.SimLine.FirstSim == next, waits = next.InteractionQueue.HasInteraction(second);
                if (step == 3)
                {
                    if (slide.SimLine.MemberCount() > 1) step = 4;
                    else if (!waits) throw new McpException("setup: the second teen did not join the line");
                    return null;
                }
                if (!turn && waits && min < cap + 20f) return null;
                bug = !turn;
                bool still = slide.SimLine.FirstSim == head;
                head.InteractionQueue.CancelAllInteractions(); next.InteractionQueue.CancelAllInteractions();
                return "a teen hangs out on the slide (longest time " + cap.ToString("0") + " min) and another one waits for the ladder; after " + min.ToString("0") + " min the one who waits has the turn " + turn
                    + ", the first one is still up there " + still;
            };
        }

        // An object of the catalogue, out of the world, that takes the home lot for its lot.
        static GameObject EofBuy(string type, string hint)
        {
            foreach (Sims3.SimIFace.BuildBuy.BuildBuyProduct p in Catalog())
            {
                if (((p.CatalogName ?? "") + (p.ObjectInstanceName ?? "")).ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                if (IsOfTypeName(g.GetType(), type)) { EofLot(g); return g; }
                EofGoneNow(g);
            }
            throw new McpException("setup: the catalogue has no " + type);
        }

        static int EofOutside()  // things in no world, no inventory and on nothing: they go into every save
        {
            int n = 0;
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                if (!g.InWorld && !g.InInventory && g.Parent == null && !(g is Sim) && !(g is Lot)) n++;
            return n;
        }

        // The list of things an audience can throw, made at each world load: one thing of each kind is made to ask its price.
        static EofRead EofThrown()
        {
            int before = EofOutside();
            ThrownObjectList.CreateThrowableObjectDb();
            DateAndTime at = SimClock.CurrentTime();
            return delegate(out bool bug)
            {
                bug = false;
                sEofAt = "waiting for the made things to register (or go)";
                if (SimClock.ElapsedTime(TimeUnit.Minutes, at) < 3f) return null;
                int more = EofOutside() - before;
                bug = more >= 10;  // about 13 of the 30 (food) are cleared away by EA after a while
                return "the list of " + ThrownObjectList.AvailableObjects.Length + " things to throw is made again: " + more + " more things lie outside the world";
            };
        }

        // The chair with which a fire pit tests its places. The pit forgets it in a save, the chair itself is saved.
        static EofRead EofPitChair()
        {
            GameObject pit = EofBuy("FirePit", "fire");
            GameObject chair = (GameObject)typeof(FirePit).GetProperty("TestChair", kEof).GetValue(pit, null);
            if (chair == null || chair.InWorld) throw new McpException("setup: the pit made no test chair");
            DateAndTime at = SimClock.CurrentTime();
            bool swept = false;
            return delegate(out bool bug)
            {
                bug = false;
                sEofAt = "waiting for the tick, swept " + swept;
                if (SimClock.ElapsedTime(TimeUnit.Minutes, at) < 2f) return null;
                if (!swept)
                {
                    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type t = a.GetType("Ts3Fixes.Fixes", false);
                        MethodInfo m = t == null ? null : t.GetMethod("FirePitChairSweep", kEof);
                        if (m != null) { m.Invoke(null, null); swept = true; break; }  // our own method: what runs before each save
                    }
                    if (!swept) throw new McpException("setup: ts3fixes has no FirePitChairSweep");
                    at = SimClock.CurrentTime();
                    return null;
                }
                bug = !chair.HasBeenDestroyed;
                string text = "a fire pit made its test chair outside the world, the game is about to save: the chair is still there " + bug;
                EofGoneNow(chair); EofGoneNow(pit);
                return text;
            };
        }

        // A social worker who is on the lot already comes for a child (issue #87).
        // A stray cat without the moodlet of a visit; EA's hourly look at the strays is called twice, a little more than the limit apart.
        static EofRead EofStray()
        {
            FieldInfo most = typeof(PetPoolConfig).GetField(GameUtils.GetCurrentWorld() == WorldName.AppaloosaPlains ? "mEP5Range" : "mOtherWorldRange", kEof);
            int[] range = (int[])most.GetValue(PetPoolManager.GetPetPoolConfig(PetPoolType.StrayCat));
            int[] was = (int[])range.Clone();
            for (int i = 1; i < range.Length; i++) range[i] = 1000;  // room for one more, and none over the cap (straycap)
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            d.FirstName = "Test"; d.LastName = "Stray";
            bool added = PetPoolManager.AddPet(PetPoolType.StrayCat, d);
            if (!added) was.CopyTo(range, 0);
            if (!added) throw new McpException("setup: the cat did not get into the pool of the strays");
            Sim cat = d.Instantiate(EofSpot());
            cat.Autonomy.IncrementAutonomyDisabled();  // stands for the strays that always find something to do (docs/656): EA's own go-home needs an idle one
            EofVoid look = (EofVoid)Delegate.CreateDelegate(typeof(EofVoid), typeof(StrayPets).GetMethod("StrayPetHelper", kEof)); // bind-ok: EA's method, swapped or not
            FieldInfo hours = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetType("Ts3Fixes.Instantiator") != null) hours = a.GetType("Ts3Fixes.Instantiator").GetField("kStrayLeaveHours");
            DateAndTime at = SimClock.CurrentTime();
            int looks = 0;
            return delegate(out bool bug)
            {
                bug = false;
                sEofAt = "looks " + looks;
                if (looks == 0 && !cat.InWorld || looks == 1 && SimClock.ElapsedTime(TimeUnit.Minutes, at) < 10f) return null;
                float old = hours == null ? 0f : (float)hours.GetValue(null);
                if (hours != null) hours.SetValue(null, 0.1f);
                try { look(); } finally { if (hours != null) hours.SetValue(null, old); }
                at = SimClock.CurrentTime();
                if (++looks < 2) return null;
                bool leaves = cat.HasBeenDestroyed;
                if (!leaves) foreach (InteractionInstance i in cat.InteractionQueue.InteractionList) if (i.GetType().FullName.Contains("GoToVirtualHome")) leaves = true;
                bug = !leaves;
                was.CopyTo(range, 0);
                PetPoolManager.RemovePet(PetPoolType.StrayCat, d, false);
                EofGoneNow(cat);
                return "a stray cat that keeps itself busy on the lot has no visit moodlet, which is what sends a stray home; after two of EA's hourly looks at the strays it goes home " + leaves;
            };
        }
        static EofRead EofSocialWorker()
        {
            Vector3 p = EofSpot();
            Sim worker = EofMade(CASAgeGenderFlags.Adult, p), kid = EofMade(CASAgeGenderFlags.Child, p + new Vector3(2f, 0f, 0f));
            Household before = kid.Household;
            SocialWorkerChildAbuseSituation visit = null;
            DateAndTime at = SimClock.CurrentTime();
            bool begun = false;
            string err = null;
            return delegate(out bool bug)
            {
                bug = false;
                sEofAt = "begun " + begun + ", child moved " + (kid.Household != before);
                if (!begun)
                {
                    if (worker.LotCurrent != EofHome() || kid.LotCurrent != EofHome()) return null;
                    Service office = (Service)EofType("Sims3.Gameplay.Services.SocialWorkerChildAbuse").GetProperty("Instance", kEof).GetValue(null, null);
                    err = EofTry(delegate { visit = new SocialWorkerChildAbuseSituation(office, EofHome(), new List<ObjectGuid> { kid.ObjectId }, worker, 0, null); });
                    begun = true;
                    at = SimClock.CurrentTime();
                    return null;
                }
                bool moved = kid.Household != null && kid.Household != before;
                if (!moved && err == null && SimClock.ElapsedTime(TimeUnit.Minutes, at) < 15f) return null;
                bug = !moved;
                foreach (Situation v in new List<Situation>(Situation.sAllSituations))
                {
                    SocialWorkerChildAbuseSituation w = v as SocialWorkerChildAbuseSituation;
                    if (w != null && w.Worker == worker) EofTry(delegate { w.Exit(); });
                }
                EofGoneNow(kid); EofGoneNow(worker);
                return "a social worker who is on the lot already comes for a child: " + (err ?? "no error") + ", the child has a new family " + moved;
            };
        }

        // A Sim sits in a boat that has no routing part any more and wants to go ashore.
        static string EofBoat(out bool bug)
        {
            Sim n = EofNpc();
            Boat boat = (Boat)EofBuy("BoatOwnable", "boat");
            FieldInfo f = EofF(typeof(Sim), "mPosture");
            object was = f.GetValue(n);
            try
            {
                IList parts = (IList)EofF(typeof(GameObject), "mObjComponents").GetValue(boat);
                for (int i = parts.Count - 1; i >= 0; i--) if (parts[i] is Sims3.Gameplay.ObjectComponents.RoutingComponent) parts.RemoveAt(i);
                if (boat.RoutingComponent != null) throw new McpException("setup: the boat still has its routing part");
                f.SetValue(n, new SittingInBoat(boat, n, Slot.None, "Gameplay/Objects/Vehicles/Boat:SittingInBoat"));
                bool ashore = false;
                EofBoatRoute route = (EofBoatRoute)Delegate.CreateDelegate(typeof(EofBoatRoute), boat, typeof(Boat).GetMethod("RouteBoatToLandOnWayToPosition", kEof));  // bind-ok: EA's method, swapped or not
                string err = EofTry(delegate { ashore = route(n, n.Position); });
                bug = err != null;
                return "a boat without a routing part looks for land: " + (err ?? "answer " + ashore);
            }
            finally { f.SetValue(n, was); EofGoneNow(boat); }
        }
    }
}
