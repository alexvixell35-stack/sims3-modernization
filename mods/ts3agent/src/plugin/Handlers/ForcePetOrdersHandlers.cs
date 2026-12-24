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
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12316, one agent step per switch: ops setup {case} | trigger | state | read | undo.
    //   state  {"ready": true} when setup or trigger is through (a task waits for EA's steps); "error": what went wrong
    //   read   "<switch> force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG", counters since trigger
    // Every case: a family made for the test in a free furnished house, one adult and its pets, without autonomy.
    // guardasleep {case: asleep|awake}: two cats and a kitty bag; EA's list of pets that can guard it. The sleep is only the state
    //   EA's sleep orders set, for the length of that one call.
    // borrowhorse {case: pregnant|control}: the selected Sim's order "Ask Permission to Ride" on the test family's mare. The pregnancy
    //   is EA's own, for the length of that one call. The part about swimmers has no repro.
    // lureempty {case: nobody|someone}: nobody: the adult is put on another lot. SIMULATED: the cat stands near the bag and has EA's posture
    //   "in the bag" only for the length of the call that asks for the lure orders; it does not walk or hide.
    // guardhouseroute {case: broken|free|cancel}: a dog gets the order far from the door. broken, cancel: the test ends EA's walk
    //   as a failed route, on the way. cancel: then the click on the queue on screen, for which the dog counts as the selected Sim.
    public static partial class Handlers
    {
        static void RegisterForcePetOrders()
        {
            Dispatcher.Register("guardasleep_force", FporGuard);
            Dispatcher.Register("borrowhorse_force", FporBorrow);
            Dispatcher.Register("lureempty_force", FporLureRun);
            Dispatcher.Register("guardhouseroute_force", FporDoor);
        }

        // one method each with its own RequireLive: realism.ts reads the gate from there
        static object FporGuard(Args a) { RequireLive(); return FporRun(a, 0); }
        static object FporBorrow(Args a) { RequireLive(); return FporRun(a, 1); }
        static object FporLureRun(Args a) { RequireLive(); return FporRun(a, 2); }
        static object FporDoor(Args a) { RequireLive(); return FporRun(a, 3); }

        static readonly string[] kFporSwitch = { "guardasleep", "borrowhorse", "lureempty", "guardhouseroute" };
        static readonly int[] kFporWould = { 116790, 116783, 116800, 116795 };  // fixed and errors are the next two
        static readonly string[][] kFporCases = { new string[] { "asleep", "awake" }, new string[] { "pregnant", "control" }, new string[] { "nobody", "someone" }, new string[] { "broken", "free", "cancel" } };
        const BindingFlags kFporAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FporVoid();
        delegate bool FporTest();
        delegate List<Sim> FporGuards(Sim actor, GameObject target);
        delegate bool FporAsk(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback why);
        delegate bool FporAskBag(Sim a, KittyBag target, bool isAutonomous, ref GreyedOutTooltipCallback why);
        delegate void FporLure(InteractionObjectPair iop, Sim actor, KittyBag target, List<InteractionObjectPair> results);

        static int sFporPart = -1, sFporGen;
        static bool sFporReady, sFporDone;
        static string sFporErr, sFporCase, sFporLine;
        static bool sFporBad, sFporGood;  // what the trigger saw: the fault, or the order as it should be
        static int[] sFporBase;
        static Household sFporHome, sFporFamily;  // sFporHome: the played family of the setup, another object after a load; then nothing here is touched any more
        static Lot sFporLot;
        static Sim sFporHuman;
        static readonly List<SimDescription> sFporMade = new List<SimDescription>();
        static readonly List<Sim> sFporPets = new List<Sim>();
        static KittyBag sFporBag;

        static object FporRun(Args a, int part)
        {
            string sw = kFporSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFporPart >= 0; FporUndo(); return r; }
            if (op == "setup")
            {
                FporUndo();
                string kind = a.Str("case", kFporCases[part][0]);
                if (Array.IndexOf(kFporCases[part], kind) < 0) throw new McpException(sw + "_force: case " + string.Join("|", kFporCases[part]));
                sFporHome = Household.ActiveHousehold; sFporPart = part; sFporCase = kind;
                FporTask(FporSetup(part));
                return r;
            }
            if (sFporPart != part) throw new McpException(sw + "_force: run op setup first");
            if (op == "state") { r["ready"] = sFporReady && sFporErr == null; r["error"] = sFporErr; return r; }
            if (sFporErr != null) throw new McpException(sFporErr);
            if (!sFporReady) throw new McpException(sw + "_force: not ready yet (op state)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116802) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sFporBase != null) throw new McpException(sw + "_force: this setup was used already, run op setup again");
                sFporBase = (int[])c.Clone();
                FporTask(FporTrigger(part));
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|state|read|undo");
            if (!sFporDone) throw new McpException(sw + "_force: run op trigger before read");
            bool on = ModOn(sw) == true, control = part == 3 ? sFporCase == "free" : sFporCase == kFporCases[part][1];
            int w = kFporWould[part], would = c[w] - sFporBase[w], fixd = c[w + 1] - sFporBase[w + 1], err = c[w + 2] - sFporBase[w + 2];
            string verdict = err > 0 ? "NOBUG"
                : control ? (sFporGood && would == 0 && fixd == 0 ? "CONTROL" : "NOBUG")
                : !on && sFporBad && would > 0 && fixd == 0 ? "BROKEN"
                : on && sFporGood && would == 0 && fixd > 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force " + sFporCase + " (switch " + (on ? "on" : "off") + "): " + sFporLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        static FporVoid FporSetup(int part)
        {
            FporFamily();
            switch (part)
            {
                case 1:
                {
                    Sim mare = FporPet(CASAgeGenderFlags.Horse, "Mare");
                    mare.TraitManager.RemoveElement(TraitNames.UntrainedHorse);  // a random trait; EA greys the order out for it
                    SimDescription sire = FporPetDesc(CASAgeGenderFlags.Horse, CASAgeGenderFlags.Male, "Sire");
                    FporBody(sire);  // EA's start of a pregnancy asks the father's moodlets: in the game he always has a body
                    return FporWaitHome;
                }
                case 2:
                    FporPet(CASAgeGenderFlags.Cat, "One"); FporBuyBag();
                    return FporAwayFromCat;
                case 3:
                {
                    Sim dog = FporPet(CASAgeGenderFlags.Dog, "One");
                    Vector3 door = sFporLot.FindOutsideDoor(sFporLot.EntryPoint()).Position, fwd = Vector3.UnitZ;
                    float far = 0f;
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 p = sFporLot.Corners[i];
                        if (!GlobalFunctions.FindGoodLocationNearby(dog, ref p, ref fwd) || (p - door).Length() <= far) continue;
                        far = (p - door).Length();
                        dog.SetPosition(p);
                    }
                    if (far < 8f) throw new McpException("setup: no place far enough from the door");
                    return FporWaitHome;
                }
                default:
                    FporPet(CASAgeGenderFlags.Cat, "One"); FporPet(CASAgeGenderFlags.Cat, "Two"); FporBuyBag();
                    return FporWaitHome;
            }
        }

        static FporVoid FporTrigger(int part)
        {
            switch (part)
            {
                case 1: return FporTrigBorrow;
                case 2: return FporTrigLure;
                case 3: return FporTrigDoor;
                default: return FporTrigGuards;
            }
        }

        static void FporTask(FporVoid work)
        {
            int gen = ++sFporGen;
            sFporReady = false;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { work(); if (gen == sFporGen) { sFporReady = true; sFporDone = sFporBase != null; } }
                catch (ResetException) { throw; }
                catch (Exception e) { if (gen == sFporGen) sFporErr = e is McpException ? e.Message : e.ToString(); }
            }));
        }

        static void FporUntil(FporTest ok, float simMin, string what)
        {
            int gen = sFporGen;
            float end = SimClock.ElapsedTime(TimeUnit.Minutes) + simMin;
            while (!ok())
            {
                if (gen != sFporGen) throw new McpException("stopped");
                if (SimClock.ElapsedTime(TimeUnit.Minutes) > end) throw new McpException(what);
                Simulator.Sleep(1u);
            }
        }

        // ---- the test family
        static void FporFamily()
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.IsApartmentLot || l.IsDormitoryLot || l.IsHouseboatLot() || l.IsPlayerHomeLot || l.IsReservedForPlayer || l.IsHomeLotOfVacationingFamily) continue;
                if (l.Household != null || l.HasVirtualResidentialSlots || l.IsFireOnLot() || l.GetObjects<GameObject>().Length < 20 || l.FindOutsideDoor(l.EntryPoint()) == null) continue;
                sFporLot = l;
                break;
            }
            if (sFporLot == null) throw new McpException("setup: no free furnished house with a door");
            sFporFamily = Household.Create();
            sFporFamily.SetName("Test");
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.Adult; spec.Gender = CASAgeGenderFlags.Female; spec.GivenName = "Owner"; spec.FamilyName = "Test";
            spec.Normalize();
            SimDescription d = spec.Instantiate();
            FporJoin(d, "Owner");
            sFporLot.MoveIn(sFporFamily);
            sFporHuman = FporBody(d);
        }

        static void FporJoin(SimDescription d, string first)
        {
            d.FirstName = first; d.LastName = "Test";
            sFporFamily.Add(d);
            sFporMade.Add(d);
            SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets them even when undo is not reached
        }

        static Sim FporBody(SimDescription d)
        {
            Sim s = d.CreatedSim ?? d.Instantiate(sFporLot.EntryPoint());
            if (s == null) throw new McpException("setup: " + d.FirstName + " got no body");
            s.Autonomy.IncrementAutonomyDisabled();  // nobody goes elsewhere on their own; undo destroys the body
            s.InteractionQueue.CancelAllInteractions();
            Vector3 at = sFporLot.EntryPoint(), fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref fwd)) throw new McpException("setup: no room at the house for " + d.FirstName);
            s.SetPosition(at);
            return s;
        }

        static SimDescription FporPetDesc(CASAgeGenderFlags species, CASAgeGenderFlags gender, string first)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, gender, species);
            if (d == null) throw new McpException("setup: the game made no " + species + " (Pets not installed?)");
            GeneticsPet.AssignRandomTraits(d);
            FporJoin(d, first);
            return d;
        }

        static Sim FporPet(CASAgeGenderFlags species, string first)
        {
            Sim s = FporBody(FporPetDesc(species, CASAgeGenderFlags.Female, first));
            sFporPets.Add(s);
            return s;
        }

        // The way of the buy_object step; when that makes none, the bag of Pets by its key.
        static void FporBuyBag()
        {
            Vector3 at = sFporLot.EntryPoint();
            Dictionary<string, object> b = Util.Obj();
            b["type"] = "KittyBag"; b["name"] = "bag"; b["free"] = true; b["must_place"] = true; b["max_tries"] = 5000L;
            b["x"] = (double)at.x; b["y"] = (double)at.y; b["z"] = (double)at.z;
            string why = "it was put on another lot";
            try { BuyObject(new Args(b)); }
            catch (McpException e) { why = e.Message; }
            KittyBag[] all = sFporLot.GetObjects<KittyBag>();
            sFporBag = all.Length > 0 ? all[all.Length - 1] : FporMakeBag(why);
        }

        static KittyBag FporMakeBag(string why)
        {
            KittyBag bag = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98AE06, 0x319E4F1D, 0x48000000)) as KittyBag;
            if (bag == null) throw new McpException("setup: no kitty bag, neither bought (" + why + ") nor made by its key (Pets not installed?)");
            Vector3 at = sFporLot.EntryPoint(), fwd = Vector3.UnitZ;
            if ((!GlobalFunctions.FindGoodLocationNearby(bag, ref at, ref fwd) || LotManager.GetLotAtPoint(at) != sFporLot) && !NearLotCorner(bag, sFporLot, ref at, ref fwd))
            {
                bag.Destroy();
                throw new McpException("setup: no room for the kitty bag on the test family's lot (buying: " + why + ")");
            }
            bag.SetPosition(at);
            bag.SetForward(fwd);
            bag.AddToWorld();
            if (bag.LotCurrent == sFporLot) return bag;
            bag.Destroy();
            throw new McpException("setup: the kitty bag is not on the test family's lot (buying: " + why + ")");
        }

        static void FporWaitHome()
        {
            FporUntil(delegate
            {
                if (sFporHuman.LotCurrent != sFporLot || !(sFporHuman.Posture is Sim.StandingPosture)) return false;
                foreach (Sim p in sFporPets) if (p.LotCurrent != sFporLot || !(p.Posture is Sim.StandingPosture)) return false;
                return true;
            }, 30f, "the test family does not stand on its lot");
            if (sFporBag != null && !sFporBag.SimIsInOwnerHousehold(sFporHuman)) throw new McpException("the kitty bag does not belong to the test family");
        }

        // ---- guardasleep
        static void FporTrigGuards()
        {
            Type def = typeof(PetGuardSitutation.CommandToGuardObject).GetNestedType("Definition", kFporAll);
            FporGuards list = (FporGuards)Delegate.CreateDelegate(typeof(FporGuards), def.GetMethod("GetPetsThatCanGuard", kFporAll));  // bind-ok: static; Invoke throws once the fix hooks it
            Sim sleeper = sFporPets[0], awake = sFporPets[1];
            bool sleep = sFporCase == "asleep";
            if (sleeper.IsSleeping || awake.IsSleeping) throw new McpException("a test pet sleeps already");
            List<Sim> got;
            if (sleep) sleeper.SetIsSleeping(true, false);
            try { got = list(sFporHuman, sFporBag); }
            finally { if (sleep) sleeper.SetIsSleeping(false, false); }
            bool a = got.Contains(sleeper), b = got.Contains(awake);
            sFporBad = sleep && a && b;
            sFporGood = b && a == !sleep;
            sFporLine = "pets to choose from " + got.Count + ", first cat (" + (sleep ? "asleep" : "awake") + ") listed " + (a ? "yes" : "no") + ", second cat (awake) listed " + (b ? "yes" : "no");
        }

        // ---- borrowhorse
        static void FporTrigBorrow()
        {
            Sim me = Sim.ActiveActor, mare = sFporPets[0];
            if (me == null || !me.IsHuman) throw new McpException("the selected Sim must be human");
            object def = BorrowHorseSituation.AskForPermissionToRideHorse.Singleton;
            FporAsk test = (FporAsk)Delegate.CreateDelegate(typeof(FporAsk), def, def.GetType().GetMethod("Test", kFporAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));  // bind-ok: harness only
            GreyedOutTooltipCallback why = null;
            bool pregnant = sFporCase == "pregnant", offered, begun = false;
            if (pregnant && (!Pregnancy.Start(mare, sFporMade[2]) || !mare.SimDescription.IsPregnant)) throw new McpException("the mare did not become pregnant");
            try
            {
                offered = test(me, mare, false, ref why);
                if (pregnant && ModOn("borrowhorse") == true)  // the last gate: an order given before the pregnancy
                {
                    BorrowHorseSituation b = BorrowHorseSituation.Create(me, mare);
                    begun = b != null;
                    if (begun) b.Exit();
                }
            }
            finally { if (pregnant) mare.SimDescription.ClearPregnancyData(); }
            sFporBad = pregnant && offered;
            sFporGood = pregnant ? !offered && why == null && !begun : offered;
            sFporLine = "mare pregnant " + (pregnant ? "yes" : "no") + ", order offered " + (offered ? "yes" : "no") + ", greyed out with a reason " + (why != null ? "yes" : "no") + ", borrow begun " + (begun ? "yes" : "no");
        }

        // ---- lureempty
        static void FporAwayFromCat()
        {
            FporWaitHome();
            if (sFporCase != "nobody") return;
            Lot away = null;
            foreach (Lot l in LotManager.AllLots) if (l != sFporLot && !l.IsWorldLot && l.IsCommunityLot && !l.IsHouseboatLot() && !l.IsDivingLot) { away = l; break; }
            if (away == null) throw new McpException("no other lot for the adult");
            sFporHuman.SetPosition(away.EntryPoint());
            FporUntil(delegate { return sFporHuman.LotCurrent != sFporLot; }, 10f, "the adult is still on the lot");
        }

        static void FporTrigLure()
        {
            Sim cat = sFporPets[0];
            int people = 0, offered = 0, allowed = 0;
            foreach (Sim s in sFporLot.GetSims()) if (s.SimDescription.ChildOrAbove && sFporBag.SimIsInOwnerHousehold(s) && s.IsHuman) people++;
            if (people != (sFporCase == "nobody" ? 0 : 1)) throw new McpException("people of the family at home: " + people);
            FieldInfo posture = typeof(Sim).GetField("mPosture", kFporAll);
            object stands = posture.GetValue(cat);
            try
            {
                posture.SetValue(cat, new CatInBagPosture(cat, sFporBag, null));
                foreach (InteractionDefinition d in new InteractionDefinition[] { KittyBag.LureMultiSimsToBag.FriendlySingleton, KittyBag.LureMultiSimsToBag.MeanSingleton })
                {
                    FporAskBag test = (FporAskBag)Delegate.CreateDelegate(typeof(FporAskBag), d, d.GetType().GetMethod("Test", kFporAll, null, new Type[] { typeof(Sim), typeof(KittyBag), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));  // bind-ok: harness only
                    GreyedOutTooltipCallback why = null;
                    if (test(cat, sFporBag, false, ref why)) allowed++;
                    FporLure add = (FporLure)Delegate.CreateDelegate(typeof(FporLure), d, d.GetType().GetMethod("AddInteractions", kFporAll, null, new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(KittyBag), typeof(List<InteractionObjectPair>) }, null));  // bind-ok: harness only
                    List<InteractionObjectPair> got = new List<InteractionObjectPair>();
                    add(new InteractionObjectPair(d, sFporBag), cat, sFporBag, got);
                    offered += got.Count;
                }
            }
            finally { posture.SetValue(cat, stands); }
            if (allowed != 2) throw new McpException("control: EA's own test refuses the lure orders to a cat in the bag (" + allowed + " of 2 allowed)");
            sFporBad = people == 0 && offered == 2;
            sFporGood = offered == (people == 0 ? 0 : 2);
            sFporLine = "cat in the bag (SIMULATED), people of the family at home " + people + ", lure orders offered " + offered + " of 2";
        }

        // ---- guardhouseroute
        static bool FporGuarding(InteractionInstance i) { return sFporPets[0].InteractionQueue.GetCurrentInteraction() == i; }

        static void FporTrigDoor()
        {
            Sim dog = sFporPets[0];
            bool brk = sFporCase != "free", on = ModOn("guardhouseroute") == true;
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            InteractionInstance i = PetGuardSitutation.GuardTheHouse.Singleton.CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!dog.InteractionQueue.Add(i)) throw new McpException("the order to guard was refused");
            FporUntil(delegate { return FporGuarding(i) && dog.IsRouting; }, 20f, "the dog did not start to walk");
            int broken = 0;
            if (brk)
                FporUntil(delegate  // EA may plan the walk again: then that one is ended too
                {
                    if (c[116795] != sFporBase[116795] || c[116796] != sFporBase[116796]) return true;
                    if (i.StandardEntryCalled) throw new McpException("the dog got to the door");
                    if (dog.IsRouting && !dog.HasExitReason(ExitReason.RouteFailed))
                    {
                        // the second reason makes EA end the walk as failed; it is no reason for the guard loop to stop, and goes at once
                        dog.AddExitReason(ExitReason.RouteFailed | ExitReason.MidRoutePushRequested);
                        dog.RemoveExitReason(ExitReason.MidRoutePushRequested);
                        broken++;
                    }
                    return false;
                }, 30f, "the broken walk left no mark");
            else FporUntil(delegate { return i.StandardEntryCalled || !FporGuarding(i); }, 60f, "the dog did not get to the door");
            float t0 = SimClock.ElapsedTime(TimeUnit.Minutes);
            while (FporGuarding(i) && SimClock.ElapsedTime(TimeUnit.Minutes) - t0 < 5f) Simulator.Sleep(1u);  // our number: EA guards 60 minutes or more
            bool guards = FporGuarding(i), ended = false;
            if (sFporCase == "cancel" && on && guards)
            {
                FieldInfo sel = typeof(PlumbBob).GetField("mSelectedActor", kFporAll);
                object bob = typeof(PlumbBob).GetField("sSingleton", kFporAll).GetValue(null), was = sel.GetValue(bob);
                try { sel.SetValue(bob, dog); Sims3.UI.Responder.Instance.HudModel.CancelInteraction(i.Id); }
                finally { sel.SetValue(bob, was); }
                FporUntil(delegate { return !FporGuarding(i); }, 30f, "the cancelled order does not end");
                ended = true;
            }
            sFporBad = brk && !guards;
            sFporGood = guards && (sFporCase != "cancel" || ended);
            sFporLine = "walks ended by the test " + broken + ", still guarding after 5 sim minutes " + (guards ? "yes" : "no") + ", ended by the player's cancel " + (ended ? "yes" : "no");
        }

        // ---- undo
        static void FporUndo()
        {
            sFporGen++;
            if (sFporHome != null && sFporHome == Household.ActiveHousehold) FporPutBack();
            sFporMade.Clear(); sFporPets.Clear();
            sFporHome = sFporFamily = null; sFporLot = null; sFporHuman = null; sFporBag = null;
            sFporBase = null; sFporErr = sFporCase = sFporLine = null; sFporPart = -1;
            sFporReady = sFporDone = sFporBad = sFporGood = false;
        }

        static void FporPutBack()
        {
            if (sFporLot != null && sFporFamily != null && sFporLot.Household == sFporFamily) sFporLot.MoveOut(sFporFamily);
            foreach (SimDescription d in sFporMade)
            {
                SpawnedSims().Remove(d.SimDescriptionId);
                if (d.CreatedSim != null) d.CreatedSim.Destroy();
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose(true, false, true);
            }
            if (sFporBag != null && !sFporBag.HasBeenDestroyed) sFporBag.Destroy();
            if (sFporFamily != null && Household.sHouseholdList.Contains(sFporFamily)) sFporFamily.Dispose();
        }
    }
}
