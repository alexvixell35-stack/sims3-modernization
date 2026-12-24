using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12292 (one agent step per switch; ops setup|trigger|act|read|undo, repairsmoke also afterload; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // skipwishsplit: EA's own end-of-day handlers of a school and a job, with both wishes really listening. The wishes that were granted are read.
    // repairsmoke: the active Sim really repairs a broken karaoke machine and is stopped; the smoke is read. The dance sphere: EA's own stop call.
    // nectarshock: the active Sim really repairs a broken nectar maker and is stopped; the shock is seen when its animation state is entered.
    // chewcancel: a pet of the kind EA lets chew (read from the order's own tuning) really chews a toy and is stopped, swallowing set to 100 %; the toy is there or gone.
    // digsitelast: one find left, two Sims' finds end one after the other; EA's own count of the finds picked is read.
    // raccoonwish: a raccoon really chases the active Sim, who has the wish.
    public static partial class Handlers
    {
        static void RegisterForceOldLeads()
        {
            Dispatcher.Register("skipwishsplit_force", delegate (Args a) { return FoldsRun(a, 0); });
            Dispatcher.Register("repairsmoke_force", delegate (Args a) { return FoldsRun(a, 1); });
            Dispatcher.Register("nectarshock_force", delegate (Args a) { return FoldsRun(a, 2); });
            Dispatcher.Register("chewcancel_force", delegate (Args a) { return FoldsRun(a, 3); });
            Dispatcher.Register("digsitelast_force", delegate (Args a) { return FoldsRun(a, 4); });
            Dispatcher.Register("raccoonwish_force", delegate (Args a) { return FoldsRun(a, 5); });
        }

        static readonly string[] kFoldsSwitch = { "skipwishsplit", "repairsmoke", "nectarshock", "chewcancel", "digsitelast", "raccoonwish" };
        const BindingFlags kFoldsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const uint kFoldsSkipSchool = 2111121351u, kFoldsSkipWork = 2426637644u, kFoldsRaccoon = 202586739u;
        static readonly FieldInfo sFoldsChance = typeof(CatToy).GetField("kChewChanceSwallow", kFoldsAll);
        static readonly FieldInfo sFoldsDone = typeof(DreamsAndPromisesManager).GetField("mCompletedNodes", kFoldsAll);
        static int[] sFoldsBase;
        static bool sFoldsSet, sFoldsBad, sFoldsShock, sFoldsExit, sFoldsStopped, sFoldsHandy, sFoldsSkill;
        static int sFoldsOldChance = -1;
        static string sFoldsLine;
        static Sim sFoldsSim, sFoldsPet;
        static GameObject sFoldsThing;
        static InteractionInstance sFoldsOrder;
        static ActiveDreamNode sFoldsWish;  // never listens itself: only asked whether an event would grant it
        static EventListener sFoldsEar;
        static bool sFoldsYes;
        static Vector3 sFoldsAt;  // where the karaoke machine stood when the save was made
        static readonly List<TraitNames> sFoldsTaken = new List<TraitNames>();  // his own, given back by undo
        static readonly List<GameObject> sFoldsMade = new List<GameObject>();
        static readonly List<Sim> sFoldsManagers = new List<Sim>();  // Sims whose wish manager was made here

        static object FoldsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFoldsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FoldsUndo(); sFoldsSet = true; FoldsSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFoldsSet; FoldsUndo(); return r; }
            if (op == "afterload" && part == 1) { r["line"] = FoldsLoaded(ModOn(sw) == true); return r; }
            if (!sFoldsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116310) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFoldsBase = (int[])c.Clone(); sFoldsLine = null; sFoldsBad = false;
                if (part == 0) FoldsSkip(); else if (part == 4) FoldsDig(); else FoldsPush(part);
                return r;
            }
            if (op == "act" && part >= 1 && part <= 3) { FoldsStop(part); r["stopped"] = true; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo" + (part >= 1 && part <= 3 ? "|act" : ""));
            if (sFoldsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part != 0 && part != 4 && sFoldsLine == null) FoldsAfter(part);
            if (sFoldsLine == null) throw new McpException(sw + "_force: nothing to read yet");
            int ws = 116293 + 3 * part;
            int would = c[ws] - sFoldsBase[ws], fixd = c[ws + 1] - sFoldsBase[ws + 1], err = c[ws + 2] - sFoldsBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFoldsBad ? "BROKEN" : fixd > 0 && would == 0 && !sFoldsBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFoldsLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static Sim FoldsMe()
        {
            Sim me = Util.ActiveSim();
            if (me == null || !me.IsHuman || !me.SimDescription.YoungAdultOrAbove || me.LotCurrent == null || me.LotCurrent.IsWorldLot || me.Parent != null)
                throw new McpException("setup: the active Sim is not a young adult or older on a lot");
            return me;
        }

        // By its key in the game's data: the catalogue does not list all of them under a name with the class in it.
        static GameObject FoldsReal(Type t, ulong instance, uint group)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(instance, 0x319E4F1D, group)) as GameObject;
            if (o == null || !t.IsInstanceOfType(o))
            {
                string got = o == null ? "nothing" : o.GetType().Name;
                if (o != null) o.Destroy();
                throw new McpException("setup: the game made " + got + " in place of a " + t.Name + " (pack missing?)");
            }
            sFoldsMade.Add(o);
            return o;
        }

        static void FoldsPlace(GameObject o, Vector3 near)
        {
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(near);
            if (!GlobalFunctions.PlaceAtGoodLocation(o, at, false)) throw new McpException("setup: no room for the " + o.GetType().Name);
            o.AddToWorld();  // CreateObjectOutOfWorld took it out, and setting a place does not put it back
        }

        // Which adult pet does the shipped tuning of Chew allow? The order's own test (Autonomy.CheckAvailability) asks the same flags.
        static CASAgeGenderFlags FoldsChewer()
        {
            InteractionTuning t = FoldsMake(typeof(CatToy), "Chew", sFoldsThing, sFoldsSim).InteractionObjectPair.Tuning;
            if (t == null) return CASAgeGenderFlags.Cat;
            foreach (CASAgeGenderFlags kind in new CASAgeGenderFlags[] { CASAgeGenderFlags.Cat, CASAgeGenderFlags.LittleDog, CASAgeGenderFlags.Dog })
            {
                CASAGSAvailabilityFlags f = CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(CASAgeGenderFlags.Adult | kind);
                if ((f & t.Availability.AgeSpeciesAvailabilityFlags) == f) return kind;
            }
            throw new McpException("setup: EA's tuning lets no adult cat or dog chew this toy (allowed: " + t.Availability.AgeSpeciesAvailabilityFlags + ")");
        }

        static Sim FoldsAnimal(CASAgeGenderFlags species, Household home, Vector3 at)
        {
            SimDescription sd = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (sd == null) throw new McpException("setup: the game made no " + species + " (Pets not installed?)");
            home.Add(sd);
            SpawnedSims().Add(sd.SimDescriptionId);  // remove_sims gets it even when undo is not reached
            Sim s = sd.Instantiate(at);
            if (s == null) throw new McpException("setup: the " + species + " was not instantiated");
            return s;
        }

        static void FoldsTake(TraitManager m, TraitNames t)
        {
            m.RemoveElement(t);
            if (m.HasElement(t)) throw new McpException("setup: the trait " + t + " does not make room for Handy");
            sFoldsTaken.Add(t);
        }

        // Handy: no real shock on this repair; Handiness: EA's test of the karaoke machine's repair asks for it.
        static void FoldsHandyman(Sim me)
        {
            if (!me.HasTrait(TraitNames.Handy))
            {
                // a trait against it, then one of his own while no slot is free: both wait until undo
                TraitManager m = me.TraitManager;
                Trait against;
                while (m.IsConflictingTrait(TraitNames.Handy, out against) && against != null && m.HasElement(against.Guid)) FoldsTake(m, against.Guid);
                foreach (Trait x in new List<Trait>(m.List))
                {
                    if (!m.TraitsMaxed()) break;
                    if (x.IsVisible && !x.IsReward && x.AddListenerFunction == null && !m.IsAcademicTrait(x.Guid)) FoldsTake(m, x.Guid);
                }
                sFoldsHandy = me.TraitManager.AddElement(TraitNames.Handy);
                if (!me.HasTrait(TraitNames.Handy)) throw new McpException("setup: the active Sim did not get the Handy trait (slots full " + me.TraitManager.TraitsMaxed() + ")");
            }
            if (!me.SkillManager.HasElement(SkillNames.Handiness)) { me.SkillManager.AddElement(SkillNames.Handiness); sFoldsSkill = true; }
        }

        static void FoldsSetup(int part)
        {
            if (part == 0)
            {
                // hour by hour to a time when both a school day and a work day are over (weekend, holiday, morning)
                for (int h = 0; ; h++)
                {
                    try { FoldsDay(true); FoldsDay(false); return; }
                    catch (McpException) { if (h >= 96) throw; }
                    SimClock.AddOneHour();
                }
            }
            if (part == 3)
            {
                if (sFoldsChance == null) throw new McpException("setup: CatToy.kChewChanceSwallow not found");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && !s.SimDescription.HasActiveRole && s.LotHome != null
                        && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Household != null && !s.Household.IsSpecialHousehold && s.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Cat)) { sFoldsSim = s; break; }
                if (sFoldsSim == null) throw new McpException("setup: no NPC on a lot whose household has room for a cat");
                // in the open at home: EA takes no order in a room the played family has never seen
                sFoldsThing = FoldsReal(typeof(CatToy), 0x98AA2F, 0x48000000);
                TstgPlace(sFoldsThing, sFoldsSim.LotHome);
                sFoldsThing.AddToWorld();
                sFoldsPet = FoldsAnimal(FoldsChewer(), sFoldsSim.Household, sFoldsThing.Position);
                TstgHold(sFoldsPet, false);
                TstgBeside(sFoldsPet, sFoldsThing, 4f);
                sFoldsOldChance = (int)sFoldsChance.GetValue(null);
                sFoldsChance.SetValue(null, 100);
                return;
            }
            sFoldsSim = FoldsMe();
            if (part == 1 || part == 2)
            {
                FoldsHandyman(sFoldsSim);
                sFoldsThing = part == 1 ? FoldsReal(typeof(KaraokeMachine), 0x98D144, 0x58000000) : FoldsReal(typeof(NectarMaker), 0x9896EC, 0x08000000);
                FoldsPlace(sFoldsThing, sFoldsSim.Position);
                sFoldsThing.Repairable.BreakObject(null, true);
                if (!sFoldsThing.Repairable.Broken) throw new McpException("setup: the " + sFoldsThing.GetType().Name + " did not break");
                if (part == 1)
                {
                    ((KaraokeMachine)sFoldsThing).StartBrokenVfx();  // EA's own call beside BreakObject
                    if (!FoldsSmoke(sFoldsThing)) throw new McpException("control: a broken karaoke machine does not smoke");
                }
            }
            if (part == 5)
            {
                if (sFoldsSim.DreamsAndPromisesManager == null) throw new McpException("setup: the active Sim has no wishes");
                if (Household.PetHousehold == null) throw new McpException("setup: no household for wild animals");
                sFoldsPet = FoldsAnimal(CASAgeGenderFlags.Raccoon, Household.PetHousehold, sFoldsSim.Position);
            }
        }

        // ---- wishes -------------------------------------------------------------------------------------------------------------

        // A wish of the shipped trees with this primitive, really listening for this Sim, as EA's nodes do (not shown in the wish slots).
        static ActiveDreamNode FoldsListen(Sim s, uint primitive)
        {
            FieldInfo f = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kFoldsAll);
            IDictionary all = (IDictionary)f.GetValue(null);
            foreach (object v in all.Values)
                foreach (DreamNodeInstanceBase b in ((DreamTree)v).Nodes)
                {
                    DreamNodeInstance d = b as DreamNodeInstance;
                    if (d == null || d.Primitive == null || d.PrimitiveId != primitive) continue;
                    ActiveDreamNode n = ActiveDreamNode.CreateNodeForPotentialStartTesting(s, d);
                    n.ResetListener();
                    return n;
                }
            throw new McpException("setup: no wish with primitive " + primitive + " in the loaded trees");
        }

        // Was the wish granted? Takes it out again before the manager pays for it.
        static bool FoldsGranted(Sim s, ActiveDreamNode n)
        {
            if (n == null) return false;
            IList done = s.DreamsAndPromisesManager == null ? null : (IList)sFoldsDone.GetValue(s.DreamsAndPromisesManager);
            bool yes = done != null && done.Contains(n);
            if (yes) done.Remove(n);
            n.RemoveListenerFromTracker();
            return yes;
        }

        delegate bool FoldsBoolFn();
        delegate void FoldsVoidFn();

        // A Sim whose school (job) had a day to go to today.
        static Career FoldsDay(bool school)
        {
            MethodInfo had = typeof(Occupation).GetMethod("ShouldHaveWorkedToday", kFoldsAll);
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.CareerManager == null) continue;
                Career k = school ? s.CareerManager.School : s.CareerManager.Occupation as Career;
                if (k == null || k.CurLevel == null) continue;
                FoldsBoolFn f = (FoldsBoolFn)Delegate.CreateDelegate(typeof(FoldsBoolFn), k, had); // bind-ok
                if (f()) return k;
            }
            throw new McpException("setup: nobody had " + (school ? "school" : "a job to go to") + " today (weekend or holiday?): set a weekday");
        }

        static void FoldsDayEnds(Career k, out bool school, out bool work)
        {
            Sim s = k.OwnerDescription.CreatedSim;
            if (s.DreamsAndPromisesManager == null)
            {
                DreamsAndPromisesManager.CreateAndIntitForSim(s);
                if (s.DreamsAndPromisesManager == null) throw new McpException("setup: no wish manager for the test Sim");
                sFoldsManagers.Add(s);
            }
            FieldInfo skipped = typeof(Career).GetField("mSkippedDayOfWork", kFoldsAll);
            skipped.SetValue(k, true);
            ActiveDreamNode ns = FoldsListen(s, kFoldsSkipSchool), nw = FoldsListen(s, kFoldsSkipWork);
            Type t = k.GetType();
            MethodInfo end = null;
            for (; end == null && t != null; t = t.BaseType) end = t.GetMethod("RegularWorkDayEndAlarmHandler", kFoldsAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            // SendEvent pays the granted wishes at its end and empties the list: held back until the list has been read
            FieldInfo busy = typeof(EventTracker).GetField("sCurrentlyUpdatingDreamsAndPromisesManagers", kFoldsAll);
            bool was = (bool)busy.GetValue(null), waited = DreamsAndPromisesManager.sNeedToUpdateList.Contains(s.DreamsAndPromisesManager);
            busy.SetValue(null, true);
            try { ((FoldsVoidFn)Delegate.CreateDelegate(typeof(FoldsVoidFn), k, end))(); } // bind-ok
            finally
            {
                school = FoldsGranted(s, ns); work = FoldsGranted(s, nw);
                if (!waited) DreamsAndPromisesManager.sNeedToUpdateList.Remove(s.DreamsAndPromisesManager);
                busy.SetValue(null, was);
            }
        }

        static void FoldsSkip()
        {
            Career sc = FoldsDay(true), job = FoldsDay(false);
            bool ss, sw, js, jw;
            FoldsDayEnds(sc, out ss, out sw);
            FoldsDayEnds(job, out js, out jw);
            if (!ss || !jw) throw new McpException("control: the right wish was not granted (school " + ss + ", work " + jw + ")");
            sFoldsBad = sw && js;
            sFoldsLine = "school skipped: Skip school granted " + ss + ", Skip work granted " + sw + "; work skipped: Skip work granted " + jw + ", Skip school granted " + js
                + (sw != js ? " (only one of the two is wrong)" : "");
            if (sw != js) throw new McpException(sFoldsLine);
        }

        // ---- the orders that are stopped ------------------------------------------------------------------------------------------

        static bool FoldsSmoke(GameObject o)
        {
            VisualEffect v = (VisualEffect)typeof(KaraokeMachine).GetField("mBrokenVfxHandle", kFoldsAll).GetValue(o);
            return v != null && v.HasEffectStarted();
        }

        static InteractionInstance FoldsMake(Type owner, string order, IGameObject target, Sim actor)
        {
            Type t = owner.GetNestedType(order, kFoldsAll);
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFoldsAll).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static void FoldsPush(int part)
        {
            Sim who = part == 3 || part == 5 ? sFoldsPet : sFoldsSim;
            who.InteractionQueue.CancelAllInteractions();
            if (part == 5)
            {
                sFoldsSim.InteractionQueue.CancelAllInteractions();
                sFoldsWish = FoldsListen(sFoldsSim, kFoldsRaccoon);
                sFoldsWish.RemoveListenerFromTracker();
                // controls: the event EA sends when the Sim begins the chase, and the wrong one it sends when the raccoon does
                if (!sFoldsWish.RunStandaloneFeedbackFunction(new Event(EventTypeId.kPetPlayedWithPet, sFoldsSim, sFoldsPet))) throw new McpException("control: the wish does not take the right event");
                if (sFoldsWish.RunStandaloneFeedbackFunction(new Event(EventTypeId.kPetPlayedWithPet, sFoldsSim, sFoldsSim))) throw new McpException("control: the wish takes the wrong event as well");
                sFoldsYes = false;
                // only while the raccoon's own order runs: EA lets the two swap roles in the next round, and that grants the wish without the fix
                sFoldsEar = EventTracker.AddListener(EventTypeId.kPetPlayedWithPet, delegate (Event e)
                {
                    if (sFoldsWish != null && FoldsRuns() && sFoldsWish.RunStandaloneFeedbackFunction(e)) sFoldsYes = true;
                    return ListenerAction.Keep;
                }, sFoldsSim);
                sFoldsOrder = new Sim.ChasePlay.ChasePlayDefinition().CreateInstance(sFoldsSim, sFoldsPet, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            }
            else sFoldsOrder = part == 1 ? FoldsMake(typeof(KaraokeMachine), "RepairKaraokeMachine", sFoldsThing, who) : part == 2 ? FoldsMake(typeof(NectarMaker), "Repair", sFoldsThing, who)
                : FoldsMake(typeof(CatToy), "Chew", sFoldsThing, who);
            sFoldsShock = sFoldsExit = sFoldsStopped = false;
            if (!who.InteractionQueue.Add(sFoldsOrder)) throw new McpException("setup: the order was not taken" + FoldsWhy(who));
        }

        static string FoldsWhy(Sim who)
        {
            InteractionInstanceParameters p = sFoldsOrder.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            GameObject o = sFoldsOrder.Target as GameObject;
            return " (EA's test: " + sFoldsOrder.InteractionDefinition.Test(ref p, ref tip) + (tip == null ? "" : ", " + tip()) + ", room of the object " + (o == null ? -1 : o.RoomId) + ", of the Sim " + who.RoomId + ", same lot " + (o != null && o.LotCurrent == who.LotCurrent) + ")";
        }

        static bool FoldsRuns() { return sFoldsOrder != null && sFoldsOrder.InstanceActor != null && sFoldsOrder.InstanceActor.CurrentInteraction == sFoldsOrder; }

        // The order is in its animation: listen for the states, then stop it as a cancel does.
        static void FoldsStop(int part)
        {
            if (!FoldsRuns() || sFoldsOrder.mCurrentStateMachine == null) throw new McpException("not yet: the order is not under way");
            if (part == 2)
            {
                sFoldsOrder.mCurrentStateMachine.AddOneShotStateEnteredEventHandler("Electrocute Fail", delegate (StateMachineClient s, IEvent e) { sFoldsShock = true; });
                sFoldsOrder.mCurrentStateMachine.AddOneShotStateEnteredEventHandler("Exit", delegate (StateMachineClient s, IEvent e) { sFoldsExit = true; });
            }
            sFoldsStopped = true;
            sFoldsOrder.InstanceActor.AddExitReason(ExitReason.UserCanceled);
        }

        static void FoldsAfter(int part)
        {
            if (FoldsRuns()) throw new McpException("not yet: the order is still running");
            if (part == 5)
            {
                bool granted = sFoldsYes;
                FoldsDeaf();
                sFoldsPet.InteractionQueue.CancelAllInteractions();  // the next rounds of the chase
                sFoldsSim.InteractionQueue.CancelAllInteractions();
                sFoldsBad = !granted;
                sFoldsLine = "a raccoon chased the active Sim in play: Play with a Raccoon granted " + granted;
                return;
            }
            if (!sFoldsStopped) throw new McpException("setup: the order was never stopped");
            if (part == 3)
            {
                sFoldsBad = sFoldsThing.HasBeenDestroyed;
                sFoldsLine = "chewing stopped early, swallowing at 100 %: the toy is gone " + sFoldsBad;
                return;
            }
            if (!sFoldsThing.Repairable.Broken) throw new McpException("setup: the repair was finished before it was stopped");
            if (part == 2)
            {
                if (!sFoldsExit) throw new McpException("control: the end of the animation was not seen, so a shock could not be either");
                sFoldsBad = sFoldsShock;
                sFoldsLine = "repair of the nectar maker stopped early: electric shock shown " + sFoldsShock;
                return;
            }
            bool smoke = FoldsSmoke(sFoldsThing);
            sFoldsAt = sFoldsThing.Position;
            // the dance sphere: the call its repair makes at the same place, on a broken one
            GameObject g = FoldsReal(typeof(ElectroDanceSphere), 0x98D190, 0x58000000);
            FoldsPlace(g, sFoldsSim.Position);
            g.Repairable.BreakObject(null, true);
            ElectroDanceSphere ball = (ElectroDanceSphere)g;
            ball.StartBrokenVFX();
            VisualEffect v = ((VisualEffect[])typeof(ElectroDanceSphere).GetField("mBrokenVFX", kFoldsAll).GetValue(ball))[0];
            if (v == null || !v.HasEffectStarted()) throw new McpException("control: a broken dance sphere does not smoke");
            ball.StopBrokenVFX();
            bool smoke2 = v.HasEffectStarted();
            if (smoke != smoke2) throw new McpException("karaoke machine and dance sphere differ: smoke " + smoke + " / " + smoke2);
            sFoldsBad = !smoke;
            sFoldsLine = "repair stopped early, still broken: karaoke machine smokes " + smoke + ", dance sphere smokes " + smoke2;
        }

        // Save test: the machine whose repair was broken off, in the loaded world. What was kept from before the load is dropped, not touched.
        static string FoldsLoaded(bool on)
        {
            sFoldsMade.Clear(); sFoldsManagers.Clear();
            sFoldsSim = sFoldsPet = null; sFoldsThing = null; sFoldsOrder = null;
            sFoldsHandy = sFoldsSkill = sFoldsSet = false; sFoldsTaken.Clear(); sFoldsBase = null; sFoldsLine = null;
            KaraokeMachine m = null;
            string seen = "";
            foreach (KaraokeMachine k in Sims3.Gameplay.Queries.GetObjects<KaraokeMachine>())
            {
                if (k == null || k.HasBeenDestroyed) continue;
                float far = (k.Position - sFoldsAt).Length();
                if (k.InWorld && far < 0.5f) m = k;
                seen += " [" + far.ToString("0.0") + " m away, in the world " + k.InWorld + "]";
            }
            if (m == null) return "repairsmoke afterload (switch " + (on ? "on" : "off") + "): the karaoke machine is there False; machines found:" + (seen.Length == 0 ? " none" : seen);
            sFoldsMade.Add(m); sFoldsSet = true;
            return "repairsmoke afterload (switch " + (on ? "on" : "off") + "): the karaoke machine is there True, broken " + m.Repairable.Broken + ", in use " + m.InUse + "; smokes " + FoldsSmoke(m);
        }

        // ---- digsitelast --------------------------------------------------------------------------------------------------------

        static void FoldsDig()
        {
            DigSiteData data = null;
            foreach (Type t in typeof(DigSiteSpawner).Assembly.GetTypes())
            {
                FieldInfo f = typeof(DigSiteSpawner).IsAssignableFrom(t) ? t.GetField("kSpawnerData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) : null;
                object sd = f == null ? null : f.GetValue(null);  // a protected nested class
                IList list = sd == null ? null : sd.GetType().GetField("DigSiteDataList", kFoldsAll).GetValue(sd) as IList;
                if (list != null && list.Count > 0) { data = (DigSiteData)list[0]; break; }
            }
            if (data == null) throw new McpException("setup: no dig site data (World Adventures not installed?)");
            DigSite site = DigSite.CreateDigSite(data.SiteType, data.TreasureID, 2);
            if (site == null) throw new McpException("setup: the game made no dig site");
            sFoldsMade.Add(site);
            List<IGameObject> had = new List<IGameObject>(sFoldsSim.Inventory.FindAll<IGameObject>(false));
            InteractionInstance mine = FoldsMake(typeof(DigSite), "Excavate", site, sFoldsSim);
            // A find can also be ancient coins (the household's count) or a trash pile (put down beside the Sim), which no inventory shows.
            // So EA's own count of the finds the site has picked is read, and both kinds are taken back.
            Household hh = sFoldsSim.Household;
            int coins = hh.AncientCoinCount;
            List<TrashPile> piles = new List<TrashPile>(Sims3.Gameplay.Queries.GetObjects<TrashPile>());
            TreasureComponent finds = site.TreasureComponent;
            int n2, n3, left, digs = 0;
            try
            {
                // control and the rightful last find: the site gives its finds (digsiteemptypick keeps the count on an empty one, at most 3 in a row)
                while (site.NumTreasuresRemaining > 0 && digs < 8) { site.ExcavateSomething(mine); digs++; }
                n2 = finds.NumberOfTreasuresGivenThisVisit; left = site.NumTreasuresRemaining;
                // a second digger, whose animation began before the last find was taken, ends his now
                site.ExcavateSomething(mine);
                n3 = finds.NumberOfTreasuresGivenThisVisit;
            }
            finally
            {
                mine.Cleanup();
                foreach (IGameObject o in sFoldsSim.Inventory.FindAll<IGameObject>(false))
                    if (!had.Contains(o)) { GameObject g = o as GameObject; if (g != null) { sFoldsSim.Inventory.RemoveByForce(g); sFoldsMade.Add(g); } }
                foreach (TrashPile t in Sims3.Gameplay.Queries.GetObjects<TrashPile>()) if (!piles.Contains(t)) sFoldsMade.Add(t);
                if (hh.AncientCoinCount != coins) hh.SetAncientCoinCount(coins);
            }
            if (digs < 2 || n2 != digs || left != 0) throw new McpException("control: the site did not give its two finds (digs " + digs + ", finds " + n2 + ", left " + left + ")");
            sFoldsBad = n3 > n2;
            sFoldsLine = "a dig site with two finds: EA picked " + n2 + " finds in " + digs + " digs, and " + (n3 - n2) + " more for a dig that ended after the last one (EA's count " + (site.HasBeenDestroyed ? 0 : site.NumTreasuresRemaining) + ")";
        }

        static void FoldsDeaf()
        {
            if (sFoldsEar != null) EventTracker.RemoveListener(sFoldsEar);
            sFoldsEar = null; sFoldsWish = null;
        }

        static void FoldsUndo()
        {
            if (sFoldsOldChance >= 0) { sFoldsChance.SetValue(null, sFoldsOldChance); sFoldsOldChance = -1; }
            if (FoldsRuns()) sFoldsOrder.InstanceActor.InteractionQueue.CancelAllInteractions();
            sFoldsOrder = null;
            TstgBack();
            FoldsDeaf();
            foreach (Sim s in sFoldsManagers) if (s != null && !s.HasBeenDestroyed) s.NullDnPManager();
            sFoldsManagers.Clear();
            if (sFoldsSim != null && !sFoldsSim.HasBeenDestroyed)
            {
                if (sFoldsHandy) sFoldsSim.TraitManager.RemoveElement(TraitNames.Handy);
                foreach (TraitNames t in sFoldsTaken) sFoldsSim.TraitManager.AddElement(t);
                if (sFoldsSkill) sFoldsSim.SkillManager.RemoveElement(SkillNames.Handiness);
            }
            sFoldsHandy = sFoldsSkill = false;
            sFoldsTaken.Clear();
            foreach (GameObject o in sFoldsMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFoldsMade.Clear();
            if (sFoldsPet != null)
            {
                SimDescription sd = sFoldsPet.SimDescription;
                if (sd != null && SpawnedSims().Remove(sd.SimDescriptionId))
                {
                    if (sd.Household != null) sd.Household.Remove(sd);
                    sd.Dispose(true, false, true);
                }
            }
            sFoldsSim = sFoldsPet = null; sFoldsThing = null;
            sFoldsSet = false; sFoldsBase = null; sFoldsLine = null;
        }
    }
}
