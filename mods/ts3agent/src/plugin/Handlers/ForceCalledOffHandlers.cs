using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12285 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each has a second Sim whose order still waits in the queue: he must stay on the list with the switch off and on.
    public static partial class Handlers
    {
        static void RegisterForceCalledOff()
        {
            Dispatcher.Register("babymachineleft_force", delegate (Args a) { return FcloRun(a, 0); });
            Dispatcher.Register("mealguestleft_force", delegate (Args a) { return FcloRun(a, 1); });
        }

        static readonly string[] kFcloSwitch = { "babymachineleft", "mealguestleft" };
        const int kFcloFirst = 116163;
        const BindingFlags kFcloAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcloBase;
        static bool sFcloSet, sFcloGone, sFcloStays, sFcloWaits;
        static Sim sFcloHost;
        static readonly List<Sim> sFcloGuests = new List<Sim>();
        static readonly List<float> sFcloHunger = new List<float>();
        static float sFcloFedGone, sFcloFedStays;

        delegate bool FcloInside();
        delegate void FcloVoid();
        delegate void FcloLoop(StateMachineClient smc, InteractionInstance.LoopData ld);

        // A delegate runs the body that is installed now, as EA's own call does.
        static Delegate FcloBind(Type kind, object o, Type t, string name)
        {
            MethodInfo m = t.GetMethod(name, kFcloAll | BindingFlags.DeclaredOnly);
            if (m == null) throw new McpException("setup: not found: " + t.Name + "." + name);
            return Delegate.CreateDelegate(kind, o, m);  // bind-ok
        }

        static Type FcloType(string name)
        {
            Type t = typeof(Restaurant).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles." + name, false);
            if (t == null) throw new McpException("setup: not found: " + name);
            return t;
        }

        static FieldInfo FcloField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kFcloAll);
            if (f == null) throw new McpException("setup: not found: " + t.Name + "." + name);
            return f;
        }

        // Three adults nobody plays: host, the one called off, the one who still comes.
        static void FcloSetup()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.IsSleeping || s.LotHome == null || s.Parent != null || !s.IsHuman || s.SimInRabbitHolePosture) continue;
                SimDescription d = s.SimDescription;
                if (!d.YoungAdultOrAbove || d.IsPregnant || d.IsGhost || d.IsVampire || d.IsRobot || d.IsMummy || d.IsPlantSim || s.Service != null || d.AssignedRole != null || s.CarryingChildPosture != null) continue;
                if (sFcloHost == null) { sFcloHost = s; continue; }
                sFcloGuests.Add(s);
                sFcloHunger.Add(s.Motives.GetValue(CommodityKind.Hunger));
                if (sFcloGuests.Count == 2) return;
            }
            throw new McpException("setup: not three free adults nobody plays");
        }

        // The machine is never entered: EA's order is asked with its owner already called off, so that nothing in it waits.
        static bool FcloMachine(Hospital h, Sim partner, bool comes, out bool waits)
        {
            Hospital.CreateBabyWith order = Hospital.CreateBabyWith.Singleton.CreateInstance(h, sFcloHost, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Hospital.CreateBabyWith;
            if (order == null) throw new McpException("setup: no order for the baby machine");
            FieldInfo who = FcloField(typeof(Hospital.CreateBabyWith), "mTargetDescription");
            order.SelectedObjects = new List<object>(new object[] { partner });
            who.SetValue(order, partner.SimDescription.SimDescriptionId);
            order.AddFollower(partner);
            partner.InteractionQueue.CancelAllInteractions();
            InteractionInstance his = null;
            if (comes)
            {
                his = Hospital.BeForcedToMakeBabyWith.Singleton.CreateInstance(h, partner, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!partner.InteractionQueue.Add(his)) throw new McpException("setup: the partner does not take the order");
            }
            sFcloHost.AddExitReason(ExitReason.CanceledByScript);
            try
            {
                ((FcloInside)FcloBind(typeof(FcloInside), order, typeof(Hospital.CreateBabyWith), "InRabbitHole"))();
                waits = (ulong)who.GetValue(order) == partner.SimDescription.SimDescriptionId;
                return order.SimFollowers != null && order.SimFollowers.Contains(partner);
            }
            finally
            {
                sFcloHost.RemoveExitReason(ExitReason.CanceledByScript);
                ((FcloVoid)FcloBind(typeof(FcloVoid), h, typeof(Hospital), "SetupDefaultAmbientSounds"))();
                if (his != null) partner.InteractionQueue.CancelInteraction(his.Id);
            }
        }

        static T FcloFirst<T>(string what) where T : class
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null) return t;
            throw new McpException("setup: no " + what + " in this town");
        }

        static void FcloTrigger(int part)
        {
            if (part == 0)
            {
                Hospital h = FcloFirst<Hospital>("hospital");
                bool unused;
                sFcloGone = FcloMachine(h, sFcloGuests[0], false, out sFcloWaits);
                sFcloStays = FcloMachine(h, sFcloGuests[1], true, out unused);
                return;
            }
            Restaurant r = FcloFirst<Restaurant>("restaurant");
            Type drinks = FcloType("GetDrinks"), guest = FcloType("EatInRestaurantWith").GetNestedType("Definition", kFcloAll);
            InteractionInstance meal = ((InteractionDefinition)FcloField(drinks, "Singleton").GetValue(null)).CreateInstance(r, sFcloHost, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            RabbitHole.IRabbitHoleFollowers list = meal as RabbitHole.IRabbitHoleFollowers;
            if (list == null || guest == null) throw new McpException("setup: no order for the restaurant");
            meal.ConfigureInteraction();
            List<InteractionInstance> orders = new List<InteractionInstance>();
            foreach (Sim g in sFcloGuests)
            {
                list.AddFollower(g);
                InteractionInstance o = ((InteractionDefinition)Activator.CreateInstance(guest, new object[] { "HaveDrinksWith", sFcloHost, meal })).CreateInstance(r, g, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
                if (!g.InteractionQueue.Add(o)) throw new McpException("setup: a guest does not take the order");
                orders.Add(o);
                g.Motives.SetValue(CommodityKind.Hunger, -50f);
            }
            sFcloGuests[0].InteractionQueue.CancelInteraction(orders[0].Id);
            if (sFcloGuests[0].InteractionQueue.HasInteraction(orders[0]) || !sFcloGuests[1].InteractionQueue.HasInteraction(orders[1])) throw new McpException("setup: the guests' orders are not as needed");
            float a = sFcloGuests[0].Motives.GetValue(CommodityKind.Hunger), b = sFcloGuests[1].Motives.GetValue(CommodityKind.Hunger);
            ((FcloLoop)FcloBind(typeof(FcloLoop), meal, drinks.BaseType, "LoopCallback"))(null, new InteractionInstance.LoopData());
            sFcloFedGone = sFcloGuests[0].Motives.GetValue(CommodityKind.Hunger) - a;
            sFcloFedStays = sFcloGuests[1].Motives.GetValue(CommodityKind.Hunger) - b;
            sFcloGone = list.SimFollowers.Contains(sFcloGuests[0]);
            sFcloStays = list.SimFollowers.Contains(sFcloGuests[1]);
            FcloField(drinks.BaseType, "mbDoneEating").SetValue(meal, true);  // the second guest's order ends as after a meal
            sFcloGuests[1].InteractionQueue.CancelInteraction(orders[1].Id);
        }

        static string FcloRead(int part, out bool bug)
        {
            bug = sFcloGone;
            if (!sFcloStays || part == 1 && !(sFcloFedStays > 0f)) throw new McpException("control: the one who still comes was dropped too (on the list " + sFcloStays + ", fed " + sFcloFedStays + ")");
            if (part == 0) return "partner called off before the baby machine on the way-home list " + sFcloGone + ", she waits for him outside " + sFcloWaits + ", one who still comes on the list " + sFcloStays;
            bug = sFcloGone && sFcloFedGone > 0f;
            return "guest called off on the list " + sFcloGone + ", fed from afar " + (sFcloFedGone > 0f) + ", one who still comes fed " + (sFcloFedStays > 0f);
        }

        static object FcloRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcloSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcloUndo(); sFcloSet = true; FcloSetup(); r["ready"] = true; return r; }
            if (op == "undo") { r["undone"] = sFcloSet; FcloUndo(); return r; }
            if (!sFcloSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFcloFirst + 5) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcloBase = (int[])c.Clone(); FcloTrigger(part); r["given"] = true; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcloBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcloFirst + part * 3;
            int would = c[ws] - sFcloBase[ws], fixd = c[ws + 1] - sFcloBase[ws + 1], err = c[ws + 2] - sFcloBase[ws + 2];
            bool bug;
            string detail = FcloRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcloUndo()
        {
            for (int i = 0; i < sFcloGuests.Count; i++)
                if (sFcloGuests[i] != null && !sFcloGuests[i].HasBeenDestroyed && i < sFcloHunger.Count) sFcloGuests[i].Motives.SetValue(CommodityKind.Hunger, sFcloHunger[i]);
            sFcloGuests.Clear(); sFcloHunger.Clear();
            sFcloHost = null; sFcloBase = null;
            sFcloSet = sFcloGone = sFcloStays = sFcloWaits = false;
            sFcloFedGone = sFcloFedStays = 0f;
        }
    }
}
