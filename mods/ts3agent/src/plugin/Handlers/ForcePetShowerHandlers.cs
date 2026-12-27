using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12304, one agent step per switch: ops setup | trigger | state | read | undo.
    //   state  {"ready": true} when setup or trigger is through (a task does the work: EA's steps sleep); throws what went wrong
    //   read   "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", counters since trigger
    // petputupitems / petputupfree: a new dog in the played family per arm; a real put-up visit of EA's service, without the drive.
    //   petputupfree also: find (a pet that is still frozen, after a load), and undo works on that one.
    // showerwoohoowait {case: cancel|end|two|third}: SIMULATED, nobody walks or showers. EA's real WooHoo orders stand behind two
    //   stand-in orders in A's (third: also C's) queue.
    //   end, two, third: EA's own shower step (TakeShower.DuringShower) is called directly for a shower whose own time is up. Control in
    //   both arms: with the order next in line the same call must still hold B.
    //   cancel: the shower loop is over; our step for that moment (PshLeaves) is called directly. Broken = EA's HavingWooHoo is still set,
    //   on which EA's Run waits (that loop is read, not run).
    public static partial class Handlers
    {
        static void RegisterForcePetShower()
        {
            Dispatcher.Register("petputupitems_force", delegate (Args a) { return FpshRun(a, 0); });
            Dispatcher.Register("petputupfree_force", delegate (Args a) { return FpshRun(a, 1); });
            Dispatcher.Register("showerwoohoowait_force", delegate (Args a) { return FpshRun(a, 2); });
        }

        static readonly string[] kFpshSwitch = { "petputupitems", "petputupfree", "showerwoohoowait" };
        static readonly int[] kFpshWould = { 116523, 116530, 116535 };
        const BindingFlags kFpshAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FpshVoid();
        delegate SimDescription FpshFind(Lot lot);
        delegate ServiceSituation FpshMake(Lot lot, Sim worker, int cost, ObjectGuid from);

        class FpshLove { public Relationship R; public float Liking; public bool Kissed, WooHoo; }

        static int sFpshPart = -1, sFpshGen;
        static bool sFpshReady;
        static string sFpshErr, sFpshCase;
        static int[] sFpshBase;
        static Sim sFpshWas;  // who was selected before the test
        static Household sFpshHome;  // the played family of the setup: another object after a load, then nothing here is touched any more
        static Sim sFpshPet, sFpshWorker, sFpshA, sFpshB, sFpshC;
        static SimDescription sFpshPetDesc;
        static SocialWorkerPetPutUpSituation sFpshVisit;
        static readonly List<GameObject> sFpshItems = new List<GameObject>();
        static Shower sFpshShower;
        static Shower.TakeShower sFpshBath;
        static readonly List<FpshLove> sFpshLove = new List<FpshLove>();
        static bool sFpshOut;
        static readonly List<FpshStay> sFpshStays = new List<FpshStay>();  // the stand-in orders that still hold their Sim
        delegate void FpshStep(StateMachineClient smc, InteractionInstance.LoopData data);

        static object FpshRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpshSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFpshPart >= 0; FpshUndo(); return r; }
            if (op == "find" && part == 1) { FpshUndo(); FpshFindFrozen(r); return r; }
            if (op == "setup")
            {
                FpshUndo();
                sFpshHome = Household.ActiveHousehold; sFpshPart = part; sFpshErr = null; sFpshCase = a.Str("case", "cancel");
                if (part == 2 && Array.IndexOf(new string[] { "cancel", "end", "two", "third" }, sFpshCase) < 0) throw new McpException("case: cancel|end|two|third");
                if (part < 2) FpshTask(FpshPetSetup); else FpshTask(FpshShowerSetup);
                return r;
            }
            if (sFpshPart != part) throw new McpException(sw + "_force: run op setup first");
            if (sFpshErr != null) throw new McpException("setup: " + sFpshErr);
            if (op == "state") { r["ready"] = sFpshReady; return r; }
            if (!sFpshReady) throw new McpException(sw + "_force: not ready yet (op state)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116552) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFpshBase = (int[])c.Clone();
                FpshTask(part == 0 ? (FpshVoid)FpshTrigItems : part == 1 ? (FpshVoid)FpshTrigFree : (FpshVoid)FpshTrigDirect);
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|state|read|undo");
            if (sFpshBase == null) throw new McpException(sw + "_force: run op trigger before read");
            bool bad;
            string line = FpshRead(part, out bad);
            int w = kFpshWould[part], would = c[w] - sFpshBase[w], fixd = c[w + 1] - sFpshBase[w + 1], err = c[w + 2] - sFpshBase[w + 2];
            if (part == 2)
            {
                int stop = c[116539] - sFpshBase[116539];
                line += "; B let go " + fixd + ", A told to stop " + stop;
                fixd += stop;
            }
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bad ? "BROKEN" : fixd > 0 && would == 0 && !bad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + line + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpshTask(FpshVoid work)
        {
            int gen = ++sFpshGen;
            sFpshReady = false;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { work(); if (gen == sFpshGen) sFpshReady = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { if (gen == sFpshGen) sFpshErr = e is McpException ? e.Message : e.ToString(); }
            }));
        }

        static float FpshNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        delegate bool FpshTest();
        static void FpshUntil(FpshTest ok, float simMin, string what)
        {
            int gen = sFpshGen;
            float end = FpshNow() + simMin;
            while (!ok())
            {
                if (gen != sFpshGen) throw new McpException("stopped");
                if (FpshNow() > end) throw new McpException(what);
                Simulator.Sleep(1u);
            }
        }

        // ---- the pet
        static void FpshPetSetup()
        {
            SocialWorkerPetPutUp svc = SocialWorkerPetPutUp.Instance;
            Household h = Household.ActiveHousehold;
            Lot lot = h != null ? h.LotHome : null;
            if (svc == null || lot == null) throw new McpException("needs Pets (EP5) and a played family with a home");
            if (svc.IsAnySimAssignedToLot(lot) || svc.IsServiceRequested(lot)) throw new McpException("a pet is being put up already");
            if (!h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Dog)) throw new McpException("no room for a dog in the played family");
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotCurrent != lot) throw new McpException("the selected Sim must be at home");
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
            if (d == null) throw new McpException("the game made no dog");
            GeneticsPet.AssignRandomTraits(d);
            sFpshPetDesc = d;
            h.Add(d);
            sFpshPet = d.Instantiate(me.Position);
            if (sFpshPet == null) throw new McpException("the dog is not in the world");
            if (sFpshPart == 0)
                for (int i = 0; i < 2; i++)
                {
                    GameObject o = null;
                    // EA makes nothing of an abstract ingredient: the next one is taken
                    foreach (IngredientData g in IngredientData.IngredientDataList) if (g != null && !g.IsAbstract && (o = Ingredient.Create(g)) != null) break;
                    if (o == null) throw new McpException("no thing for the pet to carry");
                    sFpshItems.Add(o);
                    if (!sFpshPet.Inventory.TryToAddTemporary(o) || !sFpshPet.Inventory.Contains(o)) throw new McpException("the pet does not take the thing");
                }
            FpshFind find = (FpshFind)Delegate.CreateDelegate(typeof(FpshFind), svc, typeof(Service).GetMethod("FindSimForAssignment", kFpshAll));  // bind-ok: harness only
            SimDescription w = find(lot);
            if (w == null) throw new McpException("no social worker");
            sFpshWorker = svc.CreateSim(lot, w);
            if (sFpshWorker == null) throw new McpException("the social worker is not in the world");
            if (sFpshWorker.LotCurrent == lot) throw new McpException("the social worker is on the lot already");  // else the visit starts at once
            svc.PetToPutUp = d;
            FpshMake make = (FpshMake)Delegate.CreateDelegate(typeof(FpshMake), svc, typeof(Service).GetMethod("CreateSituation", kFpshAll));  // bind-ok: harness only
            sFpshVisit = make(lot, sFpshWorker, 0, me.ObjectId) as SocialWorkerPetPutUpSituation;
            if (sFpshVisit == null || sFpshVisit.SituationExited) throw new McpException("no visit");
        }

        static void FpshTrigItems()  // the pet leaves: EA's own step
        {
            SocialWorkerPetPutUpSituation.Leave go = new SocialWorkerPetPutUpSituation.Leave(sFpshVisit);
            ((FpshVoid)Delegate.CreateDelegate(typeof(FpshVoid), go, typeof(SocialWorkerPetPutUpSituation.Leave).GetMethod("CleanUpPet", kFpshAll)))();  // bind-ok: harness only
            if (!sFpshVisit.SituationExited) sFpshVisit.Exit();
            Simulator.Sleep(30u);
        }

        static void FpshTrigFree()  // the worker has the pet, and the visit ends before they leave
        {
            sFpshVisit.SetState(new SocialWorkerPetPutUpSituation.GrabPet(sFpshVisit));
            if (!FpshFrozen(sFpshPet)) throw new McpException("the worker did not take the pet (never selectable " + sFpshPet.SimDescription.IsNeverSelectable + ", closed to others " + sFpshPet.InteractionsAreDisabled(InteractionsDisabledType.Autonomous) + ", to the player " + sFpshPet.InteractionsAreDisabled(InteractionsDisabledType.UserDirected) + ", no free will " + sFpshPet.Autonomy.AutonomyDisabled + ", visit over " + sFpshVisit.SituationExited + ")");
            sFpshVisit.Exit();
            Simulator.Sleep(30u);
        }

        static bool FpshFrozen(Sim p)
        {
            return p.SimDescription.IsNeverSelectable && (p.InteractionsAreDisabled(InteractionsDisabledType.Autonomous) || p.Autonomy.AutonomyDisabled);  // a reset takes the first of the two off
        }

        // after a load: the family's pet that nobody can use; the statics of before the load are gone
        static void FpshFindFrozen(Dictionary<string, object> r)
        {
            Household h = Household.ActiveHousehold;
            if (h == null) throw new McpException("no played family");
            int n = 0, frozen = 0;
            string each = "";
            foreach (Sim p in h.Pets)
            {
                n++;
                each += " [never selectable " + p.SimDescription.IsNeverSelectable + ", closed to others " + p.InteractionsAreDisabled(InteractionsDisabledType.Autonomous) + ", no free will " + p.Autonomy.AutonomyDisabled + "]";
                if (!FpshFrozen(p)) continue;
                frozen++;
                sFpshHome = h; sFpshPet = p; sFpshPetDesc = p.SimDescription; sFpshPart = 1; sFpshReady = true;
            }
            r["line"] = "petputupfree after the load (switch " + (ModOn("petputupfree") == true ? "on" : "off") + "): pets " + n + ", frozen " + frozen + each + "; verdict: " + (n == 0 ? "NOCASE" : frozen > 0 ? "FROZEN" : "FREE");
        }

        // ---- the shower
        static void FpshLike(Sim a, Sim b)
        {
            FpshLove l = new FpshLove();
            l.R = Relationship.Get(a, b, true);
            l.Liking = l.R.LTR.Liking;
            l.Kissed = l.R.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Kissed);
            l.WooHoo = l.R.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
            sFpshLove.Add(l);
            l.R.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Kissed);
            l.R.LTR.SetLiking(100f);
        }

        static void FpshUnlike(FpshLove l)
        {
            l.R.LTR.SetLiking(l.Liking);
            if (!l.Kissed) l.R.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.Kissed);
            if (!l.WooHoo) l.R.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
        }

        static bool FpshAdult(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsRobot && !s.SimDescription.IsFrankenstein && !s.SimDescription.IsGhost && !s.SimDescription.IsPregnant
                && !s.IsSleeping && s.Parent == null && s.Service == null && s.SimDescription.AssignedRole == null && !s.TraitManager.HasElement(TraitNames.Hydrophobic);
        }

        static Sim FpshLover(Sim me, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == me || s == not || !FpshAdult(s)) continue;
                FpshLike(me, s);
                if (me.CanGetRomantic(s, true) && s.CanGetRomantic(me, true)) return s;
                FpshUnlike(sFpshLove[sFpshLove.Count - 1]);
                sFpshLove.RemoveAt(sFpshLove.Count - 1);
            }
            throw new McpException("no adult the selected Sim can have a romance with");
        }

        static Sim FpshPlayed()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) throw new McpException("needs a played family with a home");
            List<Sim> all = new List<Sim>(h.Sims);
            Sim was = Sim.ActiveActor;
            if (was != null && all.Remove(was)) all.Insert(0, was);
            for (int round = 0; round < 2; round++)
                foreach (Sim s in all)
                {
                    if (round == 1 && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSleeping) FpshStill(s);
                    if (!FpshAdult(s)) continue;
                    if (s != was) { sFpshWas = was; Util.SelectGuard(s, new Args(new Dictionary<string, object>())); PlumbBob.SelectActor(s); }
                    return s;
                }
            throw new McpException("no grown-up in the played family who can take a shower");
        }

        // Stands still without orders until undo
        static void FpshStill(Sim s)
        {
            TstgHold(s, true);
            FpshUntil(delegate { return s.CurrentInteraction == null && !s.IsSleeping; }, 10f, "a test Sim does not get free");
        }

        static void FpshShowerSetup()
        {
            Sim me = FpshPlayed();
            FpshStill(me);
            sFpshShower = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x489, 0x319E4F1D, 0)) as Shower;  // EA's cheapest shower
            if (sFpshShower == null) throw new McpException("the game makes no shower");
            TstgPlace(sFpshShower, me.LotHome);
            Sim lover = FpshLover(me, null);
            sFpshB = me;  // B showers
            sFpshA = lover;
            if (sFpshCase == "third") sFpshC = FpshLover(me, lover);
            foreach (Sim s in new Sim[] { sFpshA, sFpshB, sFpshC })
            {
                if (s == null) continue;
                if (s != me) FpshStill(s);
                TstgGreet(s, me.LotHome);
            }
        }

        static Shower.TakeShower FpshMakeBath()
        {
            Shower.TakeShower ts = Shower.TakeShower.Singleton.CreateInstance(sFpshShower, sFpshB, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Shower.TakeShower;
            if (ts == null) throw new McpException("the game makes no shower order");
            return ts;
        }

        // Stand-in for any longer order in a queue: the Sim stands there until the test lets it go
        public sealed class FpshStay : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, FpshStay>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair i) { return "stay"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback why) { return a == target; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run()
            {
                while (sFpshStays.Contains(this) && !Actor.HasExitReason(ExitReason.Default)) Simulator.Sleep(10u);
                return true;
            }
        }

        static FpshStay FpshAddStay(Sim s)
        {
            FpshStay o = (FpshStay)FpshStay.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sFpshStays.Add(o);
            if (!s.InteractionQueue.Add(o)) throw new McpException("a stand-in order was refused");
            return o;
        }

        // One pass of EA's shower loop for B, whose own shower time is up; true = B may go
        static bool FpshPass(FpshStep step)
        {
            sFpshBath.HavingWooHoo = true;
            sFpshB.RemoveExitReason(ExitReason.Finished);
            sFpshB.AddExitReason(ExitReason.StageComplete);
            try
            {
                step(null, new InteractionInstance.LoopData());
                bool go = !sFpshBath.HavingWooHoo;
                if (go != sFpshB.HasExitReason(ExitReason.Finished)) throw new McpException("the wait and the end of the shower do not agree");
                return go;
            }
            finally { sFpshB.RemoveExitReason(ExitReason.StageComplete | ExitReason.Finished); }
        }

        static MethodInfo FpshLeaves()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("PshLeaves", kFpshAll);
                if (m != null) return m;
            }
            throw new McpException("ts3fixes has no PshLeaves");
        }

        static void FpshTrigDirect()
        {
            int place;
            sFpshOut = false;
            sFpshBath = FpshMakeBath();
            Sim[] all = sFpshC != null ? new Sim[] { sFpshA, sFpshC } : new Sim[] { sFpshA };
            FpshStay first = null;
            foreach (Sim s in all)
            {
                FpshStay o = FpshAddStay(s);
                if (first == null) first = o;
                FpshAddStay(s);
                for (int i = sFpshCase == "two" ? 2 : 1; i > 0; i--)
                {
                    Shower.WooHoo w = Shower.WooHoo.Singleton.CreateInstance(sFpshB, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Shower.WooHoo;
                    if (w == null) throw new McpException("the game makes no WooHoo order");
                    w.TakeShowerInst = sFpshBath; w.Shower = sFpshShower;
                    if (!s.InteractionQueue.Add(w)) throw new McpException("the WooHoo order was refused");
                }
                FpshUntil(delegate { return s.InteractionQueue.GetCurrentInteraction() == o; }, 10f, "a stand-in order does not start");
            }
            foreach (Sim s in all)
            {
                FpshWooHoo(s, out place);
                if (place < 2) throw new McpException("an order is not behind the two stand-in orders (place " + place + ")");
            }
            if (sFpshCase == "cancel")
            {
                // B's shower loop is over after a cancel: EA now waits as long as HavingWooHoo is set. Our step for that moment, called directly
                sFpshBath.HavingWooHoo = true;
                try { FpshLeaves().Invoke(null, new object[] { sFpshBath }); }
                catch (TargetInvocationException e) { throw new McpException("the step after the shower: " + e.InnerException.GetType().Name); }
                sFpshOut = !sFpshBath.HavingWooHoo;
                return;
            }
            MethodInfo m = typeof(Shower.TakeShower).GetMethod("DuringShower", kFpshAll);
            if (m == null) throw new McpException("EA's shower step is not there");
            FpshStep step = (FpshStep)Delegate.CreateDelegate(typeof(FpshStep), sFpshBath, m);  // bind-ok: private method of a concrete class
            sFpshOut = FpshPass(step);
            // control: next in line, B is still held in both arms
            sFpshStays.Remove(first);
            FpshUntil(delegate { FpshWooHoo(sFpshA, out place); return place == 1; }, 10f, "the first stand-in order does not end");
            if (FpshPass(step)) throw new McpException("control: an order that is next in line does not hold B");
        }

        static Shower.WooHoo FpshWooHoo(Sim s, out int place)
        {
            place = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                Shower.WooHoo w = i as Shower.WooHoo;
                if (w != null && w.TakeShowerInst == sFpshBath) return w;
                place++;
            }
            place = -1;
            return null;
        }

        static string FpshRead(int part, out bool bad)
        {
            switch (part)
            {
                case 0:
                {
                    int gone = 0, kept = 0, ground = 0;
                    foreach (GameObject o in sFpshItems)
                        if (o.HasBeenDestroyed) gone++;
                        else if (o.ItemComp != null && o.ItemComp.InventoryParent != null) kept++;
                        else ground++;
                    if (sFpshPet != null && !sFpshPet.HasBeenDestroyed) throw new McpException("setup: the pet is still here");
                    bad = gone > 0;
                    return "the pet is gone with 2 things: with the family " + kept + ", on the ground " + ground + ", destroyed " + gone;
                }
                case 1:
                {
                    SimDescription d = sFpshPetDesc;
                    bool sel = !d.IsNeverSelectable, act = !sFpshPet.InteractionsAreDisabled(InteractionsDisabledType.All), aut = !sFpshPet.Autonomy.AutonomyDisabled;
                    bad = !sel || !act || !aut;
                    return "the visit ended early and the pet stays: selectable " + sel + ", interactions " + act + ", autonomy " + aut;
                }
                default:
                    bad = !sFpshOut;
                    if (sFpshCase == "cancel") return "case cancel: SIMULATED, our step after a cancelled shower called directly, the WooHoo order behind two others; EA's wait is over " + sFpshOut;
                    return "case " + sFpshCase + ": SIMULATED, EA's shower step called directly; B may leave the shower " + sFpshOut + ", with the order next in line B is held";
            }
        }

        static void FpshPutBack()
        {
            if (sFpshVisit != null && !sFpshVisit.SituationExited) sFpshVisit.Exit();
            if (sFpshPetDesc != null)
            {
                if (sFpshPet != null && !sFpshPet.HasBeenDestroyed)
                {
                    if (FpshFrozen(sFpshPet))
                    {
                        sFpshPetDesc.IsNeverSelectable = false;
                        sFpshPet.EnableInteractions(); sFpshPet.EnableAutonomousInteractions(); sFpshPet.Autonomy.DecrementAutonomyDisabled();
                    }
                }
                // the pet was made for this test: out of the family or EA's pool again
                PetPoolType t = PetAdoption.GetTypeBySpecies(sFpshPetDesc.Species);
                List<SimDescription> pool = PetPoolManager.GetPetsByType(t);
                if (pool != null && pool.Contains(sFpshPetDesc)) PetPoolManager.RemovePet(t, sFpshPetDesc, false);
                if (sFpshPetDesc.Household != null) sFpshPetDesc.Household.Remove(sFpshPetDesc);
                if (sFpshPet != null && !sFpshPet.HasBeenDestroyed) sFpshPet.Destroy();
                if (sFpshPetDesc.IsValidDescription) sFpshPetDesc.Dispose();
            }
            if (sFpshWorker != null && !sFpshWorker.HasBeenDestroyed) sFpshWorker.Destroy();  // his description stays in EA's pool, as after a visit
            foreach (GameObject o in sFpshItems) if (!o.HasBeenDestroyed) o.Destroy();
            foreach (FpshLove l in sFpshLove) FpshUnlike(l);
            if (sFpshBath != null) sFpshBath.HavingWooHoo = false;
            TstgBack();
            if (sFpshWas != null && !sFpshWas.HasBeenDestroyed) { Util.SelectGuard(sFpshWas, new Args(new Dictionary<string, object>())); PlumbBob.SelectActor(sFpshWas); }
            if (sFpshShower != null && !sFpshShower.HasBeenDestroyed) sFpshShower.Destroy();
        }

        static void FpshUndo()
        {
            sFpshGen++;
            if (sFpshHome != null && sFpshHome == Household.ActiveHousehold) FpshPutBack();
            sFpshHome = null; sFpshWas = null;
            sTstg.Clear();
            sFpshStays.Clear();
            sFpshItems.Clear(); sFpshLove.Clear();
            sFpshVisit = null; sFpshPet = sFpshWorker = sFpshA = sFpshB = sFpshC = null; sFpshPetDesc = null; sFpshShower = null; sFpshBath = null;
            sFpshBase = null; sFpshErr = null; sFpshPart = -1; sFpshReady = false;
        }
    }
}
