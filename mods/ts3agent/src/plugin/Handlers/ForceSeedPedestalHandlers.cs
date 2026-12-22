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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Gardening;

namespace Ts3Agent
{
    // Forced repros for docs/8980 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sim is an NPC, the item is made for the test. pedestalcancel has no step: it needs a trip through Create a Sim.
    public static partial class Handlers
    {
        static void RegisterForceSeedPedestal()
        {
            Dispatcher.Register("plantedseed_force", delegate (Args a) { return FsdRun(a, 0); });
            Dispatcher.Register("pedestalcancel_force", delegate (Args a) { return FsdRun(a, 1); });
        }

        static readonly string[] kFsdSwitch = { "plantedseed", "pedestalcancel" };
        static readonly int[] kFsdWould = { 76100, 76103 };
        const BindingFlags kFsdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsdBase;
        static bool sFsdSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsdPick(params Sim[] not)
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
        static T FsdObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsdMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsdMade = new List<GameObject>();
        delegate void FsdVoidFn();
        static object FsdGet(object o, Type t, string f) { return t.GetField(f, kFsdAll).GetValue(o); }
        static void FsdSet(object o, Type t, string f, object v) { t.GetField(f, kFsdAll).SetValue(o, v); }
        static Delegate FsdFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsdAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsdMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsdAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // A small thing that a Sim can carry in his inventory.
        static GameObject FsdItem()
        {
            foreach (string n in new string[] { "PanguAxe", "AncientCoinPile", "Newspaper" })
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                if (g != null && g.ItemComp != null) { sFsdMade.Add(g); return g; }
                if (g != null) g.Destroy();
            }
            throw new McpException("no item for an inventory");
        }

        static readonly Sim[] sFsdSims = new Sim[1];
        static GameObject sFsdThing;
        static bool sFsdBug;
        static string sFsdWhat;

        static object FsdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsdUndo(); sFsdSet = true; FsdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsdSet; FsdUndo(); return r; }
            if (!sFsdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 76105) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsdBase = (int[])c.Clone(); FsdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsdWould[part];
            int would = c[ws] - sFsdBase[ws], fixd = c[ws + 1] - sFsdBase[ws + 1], err = c[ws + 2] - sFsdBase[ws + 2];
            bool bug;
            string detail = FsdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsdSwitch[part];
            switch (sw)
            {
                case "plantedseed":
                {
                    sFsdSims[0] = FsdPick();
                    sFsdThing = FsdItem();
                    if (!sFsdSims[0].Inventory.TryToAddTemporary(sFsdThing)) throw new McpException("plantedseed_force: the item does not go into the NPC's inventory");
                    break;
                }
            }
        }

        static void FsdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsdSwitch[part];
            switch (sw)
            {
                case "plantedseed":
                {
                    Inventory a = sFsdSims[0].Inventory;
                    DoPlant plant = (DoPlant)FsdMake(typeof(DoPlant), sFsdThing, sFsdSims[0]);
                    plant.CurrentTarget = sFsdThing;
                    plant.PlantInteractionType = PlantInteractionType.FromInventory;
                    a.SetInUse(sFsdThing);
                    foreach (InventoryStack s in ((Dictionary<uint, InventoryStack>)FsdGet(a, typeof(Inventory), "mItems")).Values)
                        foreach (InventoryItem i in s.List) if (i.Object == sFsdThing) s.InUse = true;  // the player holds the stack with the mouse
                    ((FsdVoidFn)FsdFn(typeof(FsdVoidFn), plant, typeof(DoPlant), "UnreservePlantablePlantingSucceeded"))();
                    sFsdBug = a.Contains(sFsdThing);
                    if (sFsdBug) a.RemoveByForce(sFsdThing);
                    sFsdWhat = "the seed goes into the ground and is still in the inventory " + sFsdBug;
                    break;
                }
            }
        }

        static string FsdRead(int part, out bool bug)
        {
            bug = sFsdBug;
            return sFsdWhat;
        }

        static void FsdUndo()
        {
            foreach (GameObject o in sFsdMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsdMade.Clear();
            sFsdSims[0] = null;
            sFsdThing = null; sFsdWhat = null; sFsdBug = false;
            sFsdSet = false; sFsdBase = null;
        }
    }
}
