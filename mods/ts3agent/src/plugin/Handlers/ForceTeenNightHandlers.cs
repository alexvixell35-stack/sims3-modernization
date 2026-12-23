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
    public static partial class Handlers
    {
        static void RegisterForceTeenNight()
        {
            Dispatcher.Register("sneakcaughtlate_force", delegate (Args a) { return FtntRun(a, 0); });
            Dispatcher.Register("sneakwalkstuck_force", delegate (Args a) { return FtntRun(a, 1); });
            Dispatcher.Register("curfewparentwork_force", delegate (Args a) { return FtntRun(a, 2); });
            Dispatcher.Register("policeparentwait_force", delegate (Args a) { return FtntRun(a, 3); });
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
                if (part == 0) FtntGive(FtntWayOut.Singleton, FtntEmptyLot(), sFtntSims[0], InteractionPriorityLevel.UserDirected);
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
                Sim teen = FtntMember(CASAgeGenderFlags.Teen, "Sneaker", home.EntryPoint());
                if (!teen.CanBePunished) throw new McpException("setup: the teen cannot be grounded (Generations missing?)");
                if (teen.LotCurrent != home) throw new McpException("setup: the teen does not stand on the home lot");
                teen.BuffManager.AddElement(BuffNames.Grounded, Origin.FromBeingGrounded);
                if (!teen.BuffManager.HasElement(BuffNames.Grounded)) throw new McpException("setup: the teen did not get the Grounded moodlet");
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
            sFtntOrder = FtntGive(FtntStay.Singleton, teen, teen, InteractionPriorityLevel.UserDirected);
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
            Punishment.PunishmentPreRun(teen, way);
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
