using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/12571 (combined buildings; Appaloosa Plains has six kinds). Each op is one step and puts back what it changed.
    // combovisitors_force: run = EA's "can a visitor do something here" test on every combined building, and the lot list; control = the same
    //   test on every other building; visit = EA's service makes a visitor for a lot with one; inside = is the visitor in it?
    // combotopics_force: run = the topics of every lot with a combined building, rebuilt by EA; loaded = as they are, not rebuilt;
    //   control = lots with an ordinary restaurant, bookstore or theatre.
    // comborecital_force: run = a recital with a family member inside the building; control = with the family member still outside.
    // comboplace_force: run = a townsperson who works in a part of a combined building on a work day, and an opportunity of a lot;
    //   control = the same Sim and another building, and a lot without the place.
    // Lines: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "<switch> control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        delegate bool FctCheck(RabbitHole rabbitHole);          // FakeMetaAutonomySituation.HasMetaAutonomyCheck
        delegate void FctVoid();                                // Lot.UpdateActiveTopics, AttendRecital.OnCompletion
        delegate bool FctEnter();                               // AttendRecital.BeforeEnteringRabbitHole
        const BindingFlags kFctAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FctAssign(Lot lot, ref ServiceSituation situation, ref Lot assignedLot, ref Sim createdSim);  // Service.FindAssignmentOnLot
        static RabbitHole sFctGoal;
        static Sim sFctVisitor;

        static void RegisterForceComboTown()
        {
            Dispatcher.Register("combovisitors_force", ForceCombovisitors);
            Dispatcher.Register("combotopics_force", ForceCombotopics);
            Dispatcher.Register("comborecital_force", ForceComborecital);
            Dispatcher.Register("comboplace_force", ForceComboplace);
        }

        static int[] FctStart(int slot)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= slot + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return new int[] { c[slot], c[slot + 1], c[slot + 2] };
        }

        static object FctEnd(string sw, bool control, int slot, int[] was, bool bug, bool right, string tail)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool on = ModOn(sw) == true;
            int would = c[slot] - was[0], fix = c[slot + 1] - was[1], err = c[slot + 2] - was[2];
            tail += "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            string line = control
                ? sw + " control, switch " + (on ? "on" : "off") + ": " + tail + (right && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG")
                : sw + " force (switch " + (on ? "on" : "off") + "): " + tail + (err != 0 ? "NOBUG" : !on && bug && would > 0 && fix == 0 ? "BROKEN" : on && right && would == 0 && fix > 0 ? "FIXED" : "NOBUG");
            return FctLine(line);
        }

        static object FctLine(string line)
        {
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line;
            return r;
        }

        static bool FctOffers(RabbitHole rh)
        {
            if (rh != null && rh.Interactions != null)
                foreach (InteractionObjectPair p in rh.Interactions) if (p != null && p.InteractionDefinition is IMetaRabbitHoleInteraction) return true;
            return false;
        }

        static bool FctComboOffers(ComboRabbitHole combo)
        {
            foreach (RabbitHole part in combo.ContainedRabbitholes.Keys) if (FctOffers(part)) return true;
            return false;
        }

        static object ForceCombovisitors(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op == "inside") return FctLine("combovisitors visit: the visitor is " + (sFctGoal != null && sFctVisitor != null && sFctVisitor.RabbitHoleCurrent == sFctGoal ? "inside the combined building" : sFctVisitor == null || sFctVisitor.HasBeenDestroyed ? "gone" : "not inside"));
            if (op == "visit")
            {
                sFctGoal = null;
                foreach (ComboRabbitHole combo in Sims3.Gameplay.Queries.GetObjects<ComboRabbitHole>()) if (FctComboOffers(combo)) { sFctGoal = combo; break; }
                if (sFctGoal == null) throw new McpException("setup: no combined building with something for visitors");
                Type t = typeof(Service).Assembly.GetType("Sims3.Gameplay.Services.FakeMetaAutonomy");
                object service = t == null ? null : t.GetField("sFakeMetaAutonomy", kFctAll).GetValue(null);
                if (service == null) throw new McpException("setup: the visitor service is not running");
                FctAssign assign = (FctAssign)Delegate.CreateDelegate(typeof(FctAssign), service, typeof(Service).GetMethod("FindAssignmentOnLot", kFctAll));  // bind-ok: not a hooked method
                ServiceSituation situation = null;
                Lot lot = null;
                sFctVisitor = null;
                bool ok = assign(sFctGoal.LotCurrent, ref situation, ref lot, ref sFctVisitor);
                InteractionInstance go = null;
                if (sFctVisitor != null) foreach (InteractionInstance i in sFctVisitor.InteractionQueue.InteractionList) if (i is RabbitHole.EnterAndExitRabbitHole) go = i;
                RabbitHole to = go == null ? null : go.Target as RabbitHole;
                return FctLine("combovisitors visit: " + (ok && to != null && to.RabbitHoleProxy == sFctGoal ? "sent" : "not sent") + ", " + sFctGoal.GetType().Name + (to == null ? "" : to == sFctGoal ? ", to the building" : ", to its part " + to.GetType().Name)
                    + ", places without a kind can be visited: " + (MetaAutonomyManager.GetTuning(MetaAutonomyVenueType.None) != null ? "yes" : "no"));
            }
            if (op != "run" && op != "control") throw new McpException("op: run | control | visit | inside");
            int[] was = FctStart(120600);
            FakeMetaAutonomySituation s = new FakeMetaAutonomySituation();
            FctCheck ask = (FctCheck)Delegate.CreateDelegate(typeof(FctCheck), s, typeof(FakeMetaAutonomySituation).GetMethod("HasMetaAutonomyCheck", kFctAll));  // bind-ok: typed delegate on the hooked method
            int offer = 0, taken = 0, wrong = 0;
            foreach (RabbitHole rh in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
            {
                ComboRabbitHole combo = rh as ComboRabbitHole;
                if ((combo != null) != (op == "run")) continue;
                bool has = combo != null ? FctComboOffers(combo) : FctOffers(rh), yes = ask(rh);
                if (has) offer++;
                if (has && yes) taken++;
                if (!has && yes) wrong++;
            }
            if (offer == 0) throw new McpException("setup: no such building with something for visitors in this town");
            if (op == "control") return FctEnd("combovisitors", true, 120600, was, false, taken == offer && wrong == 0, "every other building with something for visitors is " + (taken == offer ? "taken" : "not taken") + ", one without is " + (wrong == 0 ? "not taken" : "taken"));
            Type fixes = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes");
            MethodInfo lots = fixes == null ? null : fixes.GetMethod("CombovisitorsLots", kFctAll);
            if (lots == null) throw new McpException("setup: Ts3Fixes.Fixes.CombovisitorsLots not found");
            string list = (string)lots.Invoke(null, null);  // our own check, not a hooked method
            return FctEnd("combovisitors", false, 120600, was, taken == 0, taken == offer && wrong == 0, taken + " of " + offer + " combined buildings with something for visitors are taken, lots on the list " + list);
        }

        static bool FctHasTopic(Lot lot, string type)
        {
            foreach (ActiveTopic t in lot.GetActiveTopics()) if (t.Type == type) return true;
            return false;
        }

        static object ForceCombotopics(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control" && op != "loaded") throw new McpException("op: run | control | loaded");
            int[] was = FctStart(120603);
            int want = 0, there = 0, twice = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                List<string> types = new List<string>();
                int combos = 0;
                foreach (RabbitHole rh in lot.GetObjects<RabbitHole>())
                {
                    ComboRabbitHole combo = rh as ComboRabbitHole;
                    ActiveTopic own = combo == null ? rh.GetActiveTopic() : null;
                    if (combo != null) combos++;
                    if (own != null && op == "control") types.Add(own.Type);
                    if (combo != null && op != "control")
                        foreach (RabbitHole part in combo.ContainedRabbitholes.Keys) { ActiveTopic t = part.GetActiveTopic(); if (t != null) types.Add(t.Type); }
                }
                if (types.Count == 0 || op == "control" && combos > 0) continue;
                if (op != "loaded") ((FctVoid)Delegate.CreateDelegate(typeof(FctVoid), lot, typeof(Lot).GetMethod("UpdateActiveTopics", kFctAll)))();  // bind-ok: typed delegate on the hooked method
                foreach (string type in types) { want++; if (FctHasTopic(lot, type)) there++; }
                int n = 0;
                foreach (ActiveTopic t in lot.GetActiveTopics()) if (types.Contains(t.Type)) n++;
                if (n > types.Count) twice++;
            }
            if (op == "loaded") return FctLine("combotopics loaded: " + (want == 0 ? "none in town" : there == want ? "every topic is there" : there + " of " + want + " topics are there"));
            if (op == "control") return FctEnd("combotopics", true, 120603, was, false, there == want && twice == 0, "ordinary buildings with a topic: " + (want == 0 ? "none in town" : there == want && twice == 0 ? "each gives it once" : "wrong"));
            if (want == 0) throw new McpException("setup: no combined building with a restaurant, bookstore or theatre in this town");
            return FctEnd("combotopics", false, 120603, was, there == 0, there == want && twice == 0, there + " of " + want + " topics of combined buildings are there");
        }

        static object ForceComborecital(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] was = FctStart(120606);
            Sim star = PlumbBob.SelectedActor, guest = null;
            if (star == null || star.Household == null) throw new McpException("setup: no Sim is selected");
            foreach (Sim s in star.Household.Sims) if (s != star) { guest = s; break; }
            RabbitHole school = null;
            foreach (SchoolRabbitHole s in Sims3.Gameplay.Queries.GetObjects<SchoolRabbitHole>()) if (s.RabbitHoleProxy is ComboRabbitHole) { school = s; break; }
            Type t = typeof(SchoolRabbitHole).GetNestedType("AttendRecital", kFctAll);
            if (guest == null || school == null || t == null) throw new McpException("setup: needs a second Sim in the household and a school in a combined building");
            // a played Sim gets its list when it becomes selectable; a Sim made by the test may not have one yet
            FieldInfo mine = typeof(Sim).GetField("mOpportunityManager", kFctAll);
            if (star.OpportunityManager == null && mine != null) mine.SetValue(star, new OpportunityManager(star));
            if (star.OpportunityManager == null) throw new McpException("setup: the Sim has no opportunity list");
            // EA's interaction reads the recital opportunity of the performer; a copy, taken away again at the end of this step
            Dictionary<ulong, Opportunity> cards = (Dictionary<ulong, Opportunity>)typeof(OpportunityManager).BaseType.GetField("mValues", kFctAll).GetValue(star.OpportunityManager);
            Opportunity stat = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP4_Activity_TeenRecital);
            if (stat == null || cards.ContainsKey((ulong)OpportunityCategory.Special)) throw new McpException("setup: the recital opportunity is missing (Generations needed), or the Sim has a special opportunity");
            Opportunity card = stat.Clone();
            card.Actor = star;
            card.TargetObject = school.RabbitHoleProxy;
            cards.Add((ulong)OpportunityCategory.Special, card);
            try { return FctRecital(op, was, star, guest, school, t); }
            finally { cards.Remove((ulong)OpportunityCategory.Special); }
        }

        static object FctRecital(string op, int[] was, Sim star, Sim guest, RabbitHole school, Type t)
        {
            InteractionInstance recital = ((InteractionDefinition)t.GetField("Singleton", kFctAll).GetValue(null)).CreateInstance(school, star, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FctEnter enter = (FctEnter)Delegate.CreateDelegate(typeof(FctEnter), recital, t.GetMethod("BeforeEnteringRabbitHole", kFctAll | BindingFlags.DeclaredOnly));  // bind-ok: typed delegate on the hooked method
            FctVoid done = (FctVoid)Delegate.CreateDelegate(typeof(FctVoid), recital, t.GetMethod("OnCompletion", kFctAll | BindingFlags.DeclaredOnly));  // bind-ok: typed delegate on the hooked method
            List<ulong> list = (List<ulong>)t.BaseType.GetField("mFollowerSimDescriptions", kFctAll).GetValue(recital);
            Type fixes = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes");
            MethodInfo pass = fixes == null ? null : fixes.GetMethod("ComborecitalPass", kFctAll);
            if (pass == null) throw new McpException("setup: Ts3Fixes.Fixes.ComborecitalPass not found");
            // EA's own follower interaction, as the performer hands it out
            Type follow = typeof(RabbitHole.VisitRabbitHoleSynchronizedWithFollower<>).MakeGenericType(t);
            Type def = null;
            foreach (Type n in follow.GetNestedTypes(kFctAll)) if (n.Name == "Definition") def = n.IsGenericTypeDefinition ? n.MakeGenericType(t) : n;
            if (def == null) throw new McpException("setup: the follower definition was not found");
            InteractionInstance come = ((InteractionDefinition)Activator.CreateInstance(def, new object[] { recital, "recital", 60f })).CreateInstance(school, guest, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Sims3.Gameplay.ActorSystems.Posture before = guest.Posture;
            bool started, credit;
            guest.InteractionQueue.CancelAllInteractions();
            guest.InteractionQueue.AddNext(come);
            try
            {
                if (op == "run") guest.Posture = new Sims3.Gameplay.ActorSystems.InRabbitHolePosture(guest, school.RabbitHoleProxy);
                enter();
                pass.Invoke(null, null);  // our own check, not a hooked method
                started = (bool)t.BaseType.GetField("HasStarted", kFctAll).GetValue(recital);
                list.Clear();  // what EA does at the end with everybody it does not see inside
                done();
                credit = list.Contains(guest.SimDescription.SimDescriptionId);
            }
            finally
            {
                guest.Posture = op == "run" ? guest.Standing : before;
                guest.InteractionQueue.CancelInteraction(come.Id, ExitReason.Canceled);
            }
            string tail = "the family member is " + (op == "run" ? "inside" : "outside") + ", the performer " + (started ? "starts" : "goes on waiting") + ", the family member is " + (credit ? "counted" : "not counted") + " at the end";
            return FctEnd("comborecital", op == "control", 120606, was, !started && !credit, op == "run" ? started && credit : !started && !credit, tail);
        }

        static object ForceComboplace(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] was = FctStart(120609);
            Sim worker = null;
            RabbitHole work = null, other = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                Career job = s.IsSelectable ? null : s.OccupationAsCareer;
                RabbitHole at = job == null || job.CareerLoc == null ? null : job.CareerLoc.Owner;
                if (at == null || !(at.RabbitHoleProxy is ComboRabbitHole) || !job.IsWorkDay || s.RabbitHoleCurrent != null || s.IsAtWork) continue;
                worker = s; work = at.RabbitHoleProxy; break;
            }
            if (worker == null) throw new McpException("setup: no townsperson out of the house works in a combined building today");
            foreach (ComboRabbitHole combo in Sims3.Gameplay.Queries.GetObjects<ComboRabbitHole>()) if (combo != work) { other = combo; break; }
            // an opportunity whose first requirement is a place that a combined building has
            Opportunity need = null;
            Lot has = null, without = null;
            foreach (OpportunityNames name in Enum.GetValues(typeof(OpportunityNames)))
            {
                Opportunity o = OpportunityManager.GetStaticOpportunity(name);
                Opportunity.OpportunitySharedData.RequirementInfo r = o == null || o.SharedData == null ? null : o.GetLotTargetRequirement();
                if (r == null || r.mType != RequirementType.WorldHasRabbitHoleType) continue;
                has = without = null;
                foreach (ComboRabbitHole combo in Sims3.Gameplay.Queries.GetObjects<ComboRabbitHole>())
                {
                    bool part = false;
                    foreach (RabbitHole p in combo.ContainedRabbitholes.Keys) if (p.Guid == (RabbitHoleType)r.mGuid) part = true;
                    if (part) has = combo.LotCurrent; else without = combo.LotCurrent;
                }
                if (has != null && without != null && has != without) { need = o; break; }
            }
            if (need == null || other == null) throw new McpException("setup: no opportunity asks for a place of a combined building here, or only one combined building");
            bool run = op == "run";
            bool sent = RabbitHole.GetCaught.ShouldPushOnSim(worker, run ? work : other), kept = OpportunityManager.CheckTargetLotRequirement(need, run ? has : without);  // bind-ok: direct calls
            string tail = (run ? "a Sim who works there today is " : "a Sim who works elsewhere is ") + (sent ? "sent there again" : "left alone") + ", an opportunity on a lot " + (run ? "with" : "without") + " the place is " + (kept ? "kept" : "cancelled");
            return FctEnd("comboplace", !run, 120609, was, sent && !kept, run ? !sent && kept : sent && !kept, tail);
        }
    }
}
