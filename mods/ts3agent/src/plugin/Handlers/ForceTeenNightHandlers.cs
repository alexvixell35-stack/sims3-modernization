using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12270 (one agent step per switch; ops setup|trigger|read|undo, sneakcaughtlate also meet; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). The Sims are new members of
    // the player's household without choices of their own; undo takes them away.
    // sneakcaughtlate: a grounded teen's way out ends at once at home; then he does something else and an adult comes by.
    // sneakwalkstuck: EA's PunishmentPreRun starts the sneaking, then the two calls EA makes at a household switch; then two orders inside one another.
    // curfewparentwork: an adult's shift in a building stands in for a real job; EA's EnforceChildCurfew is called for a child who is out.
    // policeparentwait: EA's BringTeensHome starts, then the visit goes to Leave as in EA's branch without a place for the teen.
    // teennight_save (ops setup|start|run|count|end|next|meet|caught|undo): the save and load repro. One teen gave up at home, one sneaks out with EA's
    // own order, a child is on the way home at curfew. After a load the old references are dead, so the Sims are found by name.
    public static partial class Handlers
    {
        static void RegisterForceTeenNight()
        {
            Dispatcher.Register("sneakcaughtlate_force", delegate (Args a) { return FtntRun(a, 0); });
            Dispatcher.Register("sneakwalkstuck_force", delegate (Args a) { return FtntRun(a, 1); });
            Dispatcher.Register("curfewparentwork_force", delegate (Args a) { return FtntRun(a, 2); });
            Dispatcher.Register("policeparentwait_force", delegate (Args a) { return FtntRun(a, 3); });
            Dispatcher.Register("teennight_save", FtntSave);
        }

        // A way to another lot that fails at once.
        public class FtntWayOut : Interaction<Sim, Lot>
        {
            [DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, Lot, FtntWayOut>
            {
                protected override bool Test(Sim a, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim a, Lot target, InteractionObjectPair interaction) { return "Test way out"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run() { return false; }
        }

        // Something to do at home until it is cancelled.
        public class FtntStay : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, Sim, FtntStay>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair interaction) { return "Test stay"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run() { DoLoop(ExitReason.Default); return true; }
        }

        // EA's shift in a building without the job.
        public class FtntShift : WorkInRabbitHole
        {
            [DoesntRequireTuning]
            public new class Definition : InteractionDefinition<Sim, RabbitHole, FtntShift>
            {
                protected override bool Test(Sim a, RabbitHole target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim a, RabbitHole target, InteractionObjectPair interaction) { return "Test shift"; }
            }
            public static new readonly InteractionDefinition Singleton = new Definition();
            public override void ConfigureInteraction() { }
            protected override bool Run() { DoLoop(ExitReason.Default); return true; }
        }

        static readonly string[] kFtntSwitch = { "sneakcaughtlate", "sneakwalkstuck", "curfewparentwork", "policeparentwait" };
        const int kFtntFirst = 115733, kFtntLast = 115744;
        const BindingFlags kFtntAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtntBase;
        static bool sFtntSet, sFtntBug;
        static string sFtntWhat;
        static readonly List<Sim> sFtntSims = new List<Sim>();
        static InteractionInstance sFtntOrder;
        static PoliceSituation sFtntPolice;

        static Sim FtntMember(CASAgeGenderFlags age, string name, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: the game made no Sim for " + name);
            d.FirstName = name;
            d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("setup: " + name + " did not appear"); }
            sFtntSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            FtntTo(s, near);
            return s;
        }

        static void FtntTo(Sim s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("setup: no room for " + s.FirstName);
            s.SetPosition(at);
            s.SetForward(to);
        }

        static Lot FtntEmptyLot()
        {
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && l.IsCommunityLot && new List<Sim>(l.GetSims()).Count == 0) return l;
            throw new McpException("setup: no empty community lot");
        }

        static InteractionInstance FtntGive(InteractionDefinition d, IGameObject target, Sim s, InteractionPriorityLevel level)
        {
            InteractionInstance i = d.CreateInstance(target, s, new InteractionPriority(level), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("setup: " + s.FirstName + " does not take the order");
            return i;
        }

        static object FtntRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtntSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtntUndo(); sFtntSet = true; FtntSetup(part); r["sims"] = sFtntSims.Count; return r; }
            if (op == "undo") { r["undone"] = sFtntSet; FtntUndo(); return r; }
            if (!sFtntSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFtntLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFtntBase = (int[])c.Clone(); sFtntWhat = null;
                if (part == 0)
                {
                    FtntGive(FtntWayOut.Singleton, FtntEmptyLot(), sFtntSims[0], InteractionPriorityLevel.UserDirected);
                    // it must already run when the adult comes: the queue clears the exit reasons before it starts an order
                    sFtntOrder = FtntGive(FtntStay.Singleton, sFtntSims[0], sFtntSims[0], InteractionPriorityLevel.UserDirected);
                }
                else if (part == 1) FtntWalk();
                else if (part == 2) FtntCurfew();
                else FtntCar();
                return r;
            }
            if (part == 0 && op == "meet") { FtntMeet(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtntBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part == 0) FtntCaught();
            if (part == 3) FtntWaits();
            if (sFtntWhat == null) throw new McpException(sw + "_force: the trigger did not finish");
            int ws = kFtntFirst + 3 * part;
            int would = c[ws] - sFtntBase[ws], fixd = c[ws + 1] - sFtntBase[ws + 1], err = c[ws + 2] - sFtntBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFtntBug ? "BROKEN" : fixd > 0 && would == 0 && !sFtntBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFtntWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtntSetup(int part)
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null) throw new McpException("setup: the player's household has no home");
            if (part < 2)
            {
                FtntGrounded("Sneaker", home);
                // the adult waits on another lot until op meet
                if (part == 0) FtntMember(CASAgeGenderFlags.Adult, "Parent", FtntEmptyLot().EntryPoint());
                return;
            }
            if (part == 3)
            {
                FtntMember(CASAgeGenderFlags.Teen, "Late", home.EntryPoint());
                FtntMember(CASAgeGenderFlags.Adult, "Parent", home.EntryPoint());
                return;
            }
            RabbitHole work = null;
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                if (h != null && h.InWorld && h.LotCurrent != null && !h.LotCurrent.IsWorldLot && home.GetDistanceToObject(h) > 150f) { work = h; break; }
            if (work == null) throw new McpException("setup: no workplace building further than 150 m from home");
            Sim parent = FtntMember(CASAgeGenderFlags.Adult, "Nightshift", work.Position);
            FtntGive(FtntShift.Singleton, work, parent, InteractionPriorityLevel.High);
            Sim child = null;
            Vector3 toHome = (home.EntryPoint() - work.Position).Normalize();
            for (float d = 40f; d <= 70f; d += 10f)
            {
                if (child == null) child = FtntMember(CASAgeGenderFlags.Child, "Curfew", work.Position + toHome * d);
                else FtntTo(child, work.Position + toHome * d);
                float to = parent.GetDistanceToObject(child);
                if (to > 30f && to < home.GetDistanceToObject(child) && child.LotCurrent != home) return;
            }
            throw new McpException("setup: no place for the child 30 m or more from the building and nearer to it than to home");
        }

        static Sim FtntGrounded(string name, Lot home)
        {
            Sim teen = FtntMember(CASAgeGenderFlags.Teen, name, home.EntryPoint());
            if (!teen.CanBePunished) throw new McpException("setup: the teen cannot be grounded (Generations missing?)");
            if (teen.LotCurrent != home) throw new McpException("setup: the teen does not stand on the home lot");
            teen.BuffManager.AddElement(BuffNames.Grounded, Origin.FromBeingGrounded);
            if (!teen.BuffManager.HasElement(BuffNames.Grounded)) throw new McpException("setup: the teen did not get the Grounded moodlet");
            return teen;
        }

        // ---- sneakcaughtlate -----------------------------------------------------------------------------------------------------

        static object FtntField(Sim s, string name)
        {
            FieldInfo f = typeof(Punishment).GetField(name, kFtntAll);
            if (f == null) throw new McpException("setup: Punishment." + name + " not found");
            return f.GetValue(s.Punishment);
        }

        static void FtntMeet()
        {
            Sim teen = sFtntSims[0], adult = sFtntSims[1];
            if (teen.LotCurrent != teen.LotHome) throw new McpException("setup: the teen has left the home lot");
            if (teen.InteractionQueue.GetCurrentInteraction() is FtntWayOut) throw new McpException("setup: the way out is not over yet");
            bool watched = FtntField(teen, "mSneakOutBroadcaster") != null;
            if (!watched && ModOn("sneakcaughtlate") != true) throw new McpException("setup: the watch is over before the adult comes: another adult of the household has caught the teen");
            if (sFtntOrder == null || teen.InteractionQueue.RunningInteraction != sFtntOrder) throw new McpException("setup: the teen's other order does not run yet");
            FtntTo(adult, teen.Position);
            if (!Punishment.IsSimValidPunisher(adult)) throw new McpException("setup: the adult cannot scold (asleep or not of the household)");
        }

        static void FtntCaught()
        {
            if (sFtntOrder == null) throw new McpException("sneakcaughtlate_force: run op meet before read");
            Sim teen = sFtntSims[0], adult = sFtntSims[1];
            if (adult.LotCurrent != teen.LotCurrent) throw new McpException("setup: the adult is not with the teen");
            bool goesOn = teen.InteractionQueue.HasInteraction(sFtntOrder) && !teen.HasExitReason();
            sFtntBug = !goesOn;
            sFtntWhat = "the way out was given up at home; an adult comes by while the teen does something else: his order goes on " + goesOn + ", still watched " + (FtntField(teen, "mSneakOutBroadcaster") != null);
        }

        // ---- sneakwalkstuck ------------------------------------------------------------------------------------------------------

        static void FtntWalk()
        {
            Sim teen = sFtntSims[0];
            InteractionInstance way = FtntWayOut.Singleton.CreateInstance(FtntEmptyLot(), teen, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (teen.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.Sneak)) throw new McpException("setup: the teen sneaks already");
            Punishment.PunishmentPreRun(teen, way);
            if (!teen.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.Sneak)) throw new McpException("setup: the teen does not start to sneak");
            teen.Punishment.Cleanup();
            teen.Punishment = null;
            bool afterSwitch = teen.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.Sneak);
            teen.SimRoutingComponent.ClearWalkStyle(Sim.WalkStyle.Sneak);
            // Cleanup has also taken the Grounded moodlet away
            teen.BuffManager.AddElement(BuffNames.Grounded, Origin.FromBeingGrounded);
            Punishment.PunishmentPreRun(teen, way);
            if (!teen.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.Sneak)) throw new McpException("setup: the teen does not sneak a second time");
            Punishment.PunishmentPreRun(teen, way);
            Punishment.PunishmentPostRun(teen);
            Punishment.PunishmentPostRun(teen);
            bool afterTwo = teen.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.Sneak);
            teen.SimRoutingComponent.ClearWalkStyle(Sim.WalkStyle.Sneak);
            if (afterSwitch != afterTwo) throw new McpException("only one of the two: sneaks after the household switch " + afterSwitch + ", after two orders " + afterTwo);
            sFtntBug = afterSwitch;
            sFtntWhat = "sneaks on after the household switch " + afterSwitch + ", after two orders inside one another " + afterTwo;
        }

        // ---- curfewparentwork ----------------------------------------------------------------------------------------------------

        static void FtntCurfew()
        {
            Sim parent = sFtntSims[0], child = sFtntSims[1];
            if (!(parent.CurrentInteraction is FtntShift)) throw new McpException("setup: the parent's shift has not started");
            MethodInfo m = typeof(Sim).GetMethod("EnforceChildCurfew", kFtntAll, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("setup: Sim.EnforceChildCurfew not found");
            child.InteractionQueue.CancelAllInteractions();
            ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), child, m))();  // bind-ok: concrete; hooked, so Invoke would throw
            bool toWork = false, toHome = false;
            foreach (InteractionInstance i in child.InteractionQueue.InteractionList)
            {
                if (i is GoHome) toHome = true;
                else if (i.GetType().Name == "FollowParent" && i.Target == parent && !i.Cancelled) toWork = true;
            }
            if (toWork == toHome) throw new McpException("setup: the child got " + (toWork ? "both orders" : "no curfew order"));
            sFtntBug = toWork;
            sFtntWhat = "curfew, a child is " + (int)parent.GetDistanceToObject(child) + " m from the building where the parent works: sent there " + toWork + ", sent home " + toHome;
        }

        // ---- policeparentwait ----------------------------------------------------------------------------------------------------

        static void FtntCar()
        {
            Sim teen = sFtntSims[0], cop = null;
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && !s.SimDescription.HasActiveRole
                    && !s.IsSleeping && s.Parent == null && s.Conversation == null && s.InteractionQueue != null && !(s.CurrentInteraction is WorkInRabbitHole)) { cop = s; break; }
            if (cop == null || Police.Instance == null) throw new McpException("setup: no free NPC adult or no police service");
            CarService car = CarNpcManager.Singleton.CreateServiceCar(ServiceType.Police);
            if (car == null) throw new McpException("setup: no police car");
            sFtntPolice = new PoliceSituation(Police.Instance, teen.LotHome, cop, 0, false, true, car, teen.ObjectId);
            if (sFtntPolice.SituationExited) throw new McpException("setup: the police visit ended at once");
            sFtntPolice.Teens.Add(teen);
            sFtntPolice.SetState(new PoliceSituation.BringTeensHome(sFtntPolice));
            sFtntOrder = null;
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s != teen) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is PoliceSituation.Wait) sFtntOrder = i;
            if (sFtntOrder == null) throw new McpException("setup: no parent was told to wait");
            sFtntPolice.SetState(new PoliceSituation.Leave(sFtntPolice));
        }

        static void FtntWaits()
        {
            if (sFtntOrder == null) throw new McpException("setup: nobody waits");
            Sim s = sFtntOrder.InstanceActor;
            bool waits = s != null && s.InteractionQueue.HasInteraction(sFtntOrder);
            sFtntBug = waits;
            sFtntWhat = "the police visit ended without the car; the parent still waits " + waits;
        }

        // ---- save and load ---------------------------------------------------------------------------------------------------------

        // EA takes the sneaking back on the way, not in the tick she leaves the lot: judged once it is gone, or an hour later (our own number)
        static bool sFtntOut;
        static Sims3.Gameplay.Utilities.DateAndTime sFtntOutAt;

        static object FtntSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "count");
            Dictionary<string, object> r = Util.Obj();
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) throw new McpException("setup: the player's household has no home");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFtntLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "undo") { FtntUndo(); return r; }
            if (op == "setup")
            {
                FtntUndo();
                sFtntSet = true;
                foreach (string n in new string[] { "Nightshift", "Curfew", "Sneaker", "Runaway" }) if (FtntNamed(n) != null) throw new McpException("setup: the household has a " + n + " already");
                FtntSetup(2);  // Nightshift at work in a building, Curfew out there
                FtntGrounded("Sneaker", h.LotHome);
                FtntAway(FtntGrounded("Runaway", h.LotHome), h.LotHome);
                r["sims"] = sFtntSims.Count; r["household"] = h.Sims.Count;
                return r;
            }
            if (op == "start")
            {
                if (sFtntSims.Count != 4) throw new McpException("teennight_save: run op setup first");
                sFtntBase = (int[])c.Clone();
                FtntCurfew();
                if (sFtntBug) throw new McpException("control: the child is sent to the building: " + sFtntWhat);
                sFtntSims[0].InteractionQueue.CancelAllInteractions();  // the test's shift must not get into the save
                FtntGive(FtntWayOut.Singleton, FtntEmptyLot(), sFtntSims[2], InteractionPriorityLevel.UserDirected);
                r["line"] = sFtntWhat;
                return r;
            }
            if (op == "run") { r["to"] = FtntLeave(sFtntSims.Count == 4 ? sFtntSims[3] : null); return r; }
            Sim gaveUp = FtntNamed("Sneaker"), out1 = FtntNamed("Runaway"), child = FtntNamed("Curfew"), adult = FtntNamed("Nightshift");
            if (gaveUp == null || out1 == null || child == null || adult == null) throw new McpException("control: a test Sim is missing in the household");
            if (op == "next")
            {
                // after the load nothing gave her another order yet; asked again until it runs
                if (sFtntOrder == null) sFtntOrder = FtntGive(FtntStay.Singleton, gaveUp, gaveUp, InteractionPriorityLevel.UserDirected);
                if (!gaveUp.InteractionQueue.HasInteraction(sFtntOrder)) throw new McpException("setup: the teen's other order is gone before the adult comes");
                r["runs"] = gaveUp.InteractionQueue.RunningInteraction == sFtntOrder;
                return r;
            }
            if (op == "meet")
            {
                sFtntSims.Clear(); sFtntSims.Add(gaveUp); sFtntSims.Add(adult); sFtntSims.Add(out1); sFtntSims.Add(child);
                sFtntSet = true;
                FtntMeet();
                return r;
            }
            if (op == "caught")
            {
                FtntCaught();
                r["line"] = "teennight save: " + sFtntWhat + "; verdict: " + (sFtntBug ? "WRONG" : "RIGHT");
                return r;
            }
            bool watched = FtntField(gaveUp, "mSneakOutBroadcaster") != null, still = FtntAsks(gaveUp) || (bool)FtntField(gaveUp, "mIsSneaking");
            bool watched1 = FtntField(out1, "mSneakOutBroadcaster") != null, sneaks = (bool)FtntField(out1, "mIsSneaking"), asks = FtntAsks(out1), order = false, goesHome = false;
            foreach (InteractionInstance i in out1.InteractionQueue.InteractionList) if (i is VisitCommunityLot && !i.Cancelled) order = true;
            foreach (InteractionInstance i in child.InteractionQueue.InteractionList) if (i is GoHome && !i.Cancelled) goesHome = true;
            bool left = out1.LotCurrent != h.LotHome, arrived = child.LotCurrent == h.LotHome;
            string gave = "gave up: watched " + watched + ", sneaks " + still;
            if (op == "count")
            {
                sFtntOut = false;
                int own = 0, ended = sFtntBase == null ? 0 : c[kFtntFirst + 1] - sFtntBase[kFtntFirst + 1];
                foreach (Sim s in h.Sims) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetType().Namespace == "Ts3Agent") own++;
                string why = null;
                Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
                bool save = !Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why) && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
                r["line"] = "teennight save: Sims 4; " + gave + "; on the way out: watched " + watched1 + ", sneaks " + sneaks + ", walk asked for " + asks + ", order " + order + ", left home " + left
                    + "; child: goes home " + goesHome + ", at home " + arrived;
                r["ready"] = save && own == 0 && ended > 0 && !watched && !still && sneaks && asks && order && !left && goesHome && !arrived;
                r["cansave"] = save; r["emergency"] = why; r["test_orders"] = own; r["watches_ended"] = ended;
                return r;
            }
            if (op != "end") throw new McpException("teennight_save: op setup|start|run|count|end|next|meet|caught|undo");
            int err = 0;
            if (sFtntBase != null) for (int i = kFtntFirst + 2; i <= kFtntLast; i += 3) err += c[i] - sFtntBase[i];
            if (left && !sFtntOut) { sFtntOut = true; sFtntOutAt = Sims3.Gameplay.Utilities.SimClock.CurrentTime(); }
            float outside = sFtntOut ? Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Minutes, sFtntOutAt) : 0f;
            bool stillSneaks = left && (sneaks || asks), late = outside >= 60f;
            bool wrong = watched || still || (stillSneaks && late) || (!sneaks && asks) || err > 0;
            r["line"] = "teennight save, end: " + gave + "; on the way out: left home " + left + ", sneaks " + sneaks + ", walk asked for " + asks + ", order " + order
                + "; child: at home " + arrived + ", goes home " + goesHome + "; off the lot for " + outside.ToString("0") + " Sim minutes; errors " + err + "; verdict: " + (wrong ? "WRONG" : left && arrived && !stillSneaks ? "RIGHT" : "NOT THROUGH");
            r["done"] = left && arrived && (!stillSneaks || late);
            return r;
        }

        static bool FtntAsks(Sim s) { return s.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.Sneak); }

        static Sim FtntNamed(string name)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && !s.HasBeenDestroyed && s.SimDescription.FirstName == name) return s;
            return null;
        }

        // A spot on the home lot from which the way out takes a few seconds and where no adult of the household catches the teen at once.
        static void FtntAway(Sim teen, Lot home)
        {
            Vector3 mid = Vector3.Zero, best = Vector3.Zero;
            for (int i = 0; i < 4; i++) mid += home.Corners[(Corner)i] * 0.25f;
            float far = 0f;
            for (int i = 0; i < 5; i++)
            {
                Vector3 at = i == 4 ? mid : mid + (home.Corners[(Corner)i] - mid) * 0.6f;
                at.y = World.GetTerrainHeight(at.x, at.z);
                float d = (at - home.EntryPoint()).Length();
                foreach (Sim s in home.GetSims()) if (s != teen && Punishment.IsSimValidPunisher(s)) d = Math.Min(d, (s.Position - at).Length());
                if (d > far) { far = d; best = at; }
            }
            if (far < 10f) throw new McpException("setup: no spot at home 10 m away from the adults and the entry");
            FtntTo(teen, best);
            if (teen.LotCurrent != home) throw new McpException("setup: the teen does not stand on the home lot");
        }

        // EA's own order to the nearest community lot she may visit now.
        static string FtntLeave(Sim teen)
        {
            if (teen == null) throw new McpException("teennight_save: run op setup first");
            InteractionInstance go = null;
            float near = float.MaxValue;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.IsDivingLot || l.GetDistanceToObject(teen) >= near) continue;
                InteractionInstance i = VisitCommunityLot.Singleton.CreateInstance(l, teen, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (i == null || !i.Test()) continue;
                go = i; near = l.GetDistanceToObject(teen);
            }
            if (go == null || !teen.InteractionQueue.Add(go)) throw new McpException("setup: the teen gets no order to another lot");
            return ((Lot)go.Target).Name;
        }

        static void FtntUndo()
        {
            if (sFtntPolice != null && !sFtntPolice.SituationExited) sFtntPolice.Exit();
            sFtntPolice = null;
            if (sFtntOrder != null && sFtntOrder.InstanceActor != null && !sFtntOrder.InstanceActor.HasBeenDestroyed) sFtntOrder.InstanceActor.InteractionQueue.CancelInteraction(sFtntOrder, false);
            sFtntOrder = null;
            foreach (Sim s in sFtntSims)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.InteractionQueue.CancelAllInteractions();
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFtntSims.Clear();
            sFtntSet = false; sFtntBug = false; sFtntBase = null; sFtntWhat = null;
        }
    }
}
