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
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Objects.Toys.Mimics;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace.CustomContent;

namespace Ts3Agent
{
    // Forced repros for docs/8704 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Objects are made for the test and removed in undo. memorypicturefree adds one hidden memory to the selected Sim and takes it out again.
    public static partial class Handlers
    {
        static void RegisterForceGenerationsSmall()
        {
            Dispatcher.Register("memorypicturefree_force", delegate (Args a) { return GsfRun(a, 0); });
            Dispatcher.Register("toyboxrefill_force", delegate (Args a) { return GsfRun(a, 1); });
            Dispatcher.Register("strollershare_force", delegate (Args a) { return GsfRun(a, 2); });
            Dispatcher.Register("seesawcallwait_force", delegate (Args a) { return GsfRun(a, 3); });
            Dispatcher.Register("slidepets_force", delegate (Args a) { return GsfRun(a, 4); });
        }

        static readonly string[] kGsfSwitch = { "memorypicturefree", "toyboxrefill", "strollershare", "seesawcallwait", "slidepets" };
        static readonly int[] kGsfWould = { 74120, 74123, 74132, 74135, 74138 };
        const BindingFlags kGsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sGsfBase;
        static bool sGsfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim GsfPick(params Sim[] not)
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
        static T GsfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sGsfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T GsfNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sGsfMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sGsfMade = new List<GameObject>();
        delegate void GsfVoidFn();
        static object GsfGet(object o, Type t, string f) { return t.GetField(f, kGsfAll).GetValue(o); }
        static void GsfSet(object o, Type t, string f, object v) { t.GetField(f, kGsfAll).SetValue(o, v); }
        static Delegate GsfFn(Type d, object o, Type t, string m, params Type[] a) { return a.Length > 0 ? Delegate.CreateDelegate(d, o, t.GetMethod(m, kGsfAll, null, a, null)) : Delegate.CreateDelegate(d, o, t.GetMethod(m, kGsfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance GsfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kGsfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sGsfSims = new Sim[2];
        static object sGsfMemory;
        static Stroller sGsfStroller;
        static bool sGsfBug;
        static string sGsfWhat;
        delegate void GsfForceFn(bool force);
        delegate void GsfLoopFn(StateMachineClient smc, InteractionInstance.LoopData data);
        delegate bool GsfMayFn(Sim s, Sim actor, SlippySlide slide);

        static object GsfRun(Args a, int part)
        {
            RequireLive();
            string sw = kGsfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { GsfUndo(); sGsfSet = true; GsfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sGsfSet; GsfUndo(); return r; }
            if (!sGsfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74140) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sGsfBase = (int[])c.Clone(); GsfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sGsfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kGsfWould[part];
            int would = c[ws] - sGsfBase[ws], fixd = c[ws + 1] - sGsfBase[ws + 1], err = c[ws + 2] - sGsfBase[ws + 2];
            bool bug;
            string detail = GsfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void GsfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kGsfSwitch[part];
            switch (sw)
            {
                case "memorypicturefree":
                {
                    sGsfSims[0] = PlumbBob.SelectedActor;
                    if (sGsfSims[0] == null || sGsfSims[0].LifeEventManager == null) throw new McpException("memorypicturefree_force: no selected Sim with memories");
                    Type t = typeof(LifeEventManager), e = t.GetNestedType("LifeEvent", kGsfAll);
                    ResourceKey picture = World.CapturePhoto(PaintingStyle.Normal, new ObjectGuid[] { sGsfSims[0].ObjectId });
                    sGsfMemory = Activator.CreateInstance(e);  // a memory that lost its group: hidden, with its picture
                    GsfSet(sGsfMemory, e, "mSnapshot", picture);
                    System.Collections.IDictionary all = (System.Collections.IDictionary)GsfGet(sGsfSims[0].LifeEventManager, t, "mLifeEvents");
                    if (!all.Contains(0u)) all[0u] = Activator.CreateInstance(typeof(List<>).MakeGenericType(e));
                    ((System.Collections.IList)all[0u]).Add(sGsfMemory);
                    break;
                }
                case "strollershare":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || s.Household == null || s.LotHome == null || s.LotCurrent != s.LotHome || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.CarryingChildPosture != null) continue;
                        foreach (Sim o in s.Household.Sims)
                            if (o != s && o != null && !o.HasBeenDestroyed && o.LotCurrent == s.LotHome && o.SimDescription.TeenOrAbove) { sGsfSims[0] = s; sGsfSims[1] = o; break; }
                        if (sGsfSims[1] != null) break;
                    }
                    if (sGsfSims[1] == null) throw new McpException("strollershare_force: no two teens or adults of one family at home");
                    sGsfStroller = GlobalFunctions.CreateObjectOutOfWorld("strollerSimple", ProductVersion.EP4) as Stroller;
                    if (sGsfStroller == null) throw new McpException("strollershare_force: no stroller (Generations is not installed)");
                    sGsfMade.Add(sGsfStroller);
                    sGsfStroller.SetOwnerLot(sGsfSims[0].LotHome);
                    if (Stroller.GetStroller(sGsfSims[1], sGsfSims[1].LotCurrent) != null) throw new McpException("strollershare_force: this family has a stroller already");
                    if (!sGsfSims[0].Inventory.TryToAdd(sGsfStroller)) throw new McpException("strollershare_force: the inventory refuses the stroller");
                    break;
                }
                case "seesawcallwait":
                {
                    sGsfSims[0] = GsfPick(); sGsfSims[1] = GsfPick(sGsfSims);
                    break;
                }
                case "slidepets":
                {
                    foreach (Sim p in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (p != null && !p.HasBeenDestroyed && p.IsPet && !p.SimDescription.ToddlerOrBelow) { sGsfSims[1] = p; break; }
                    if (sGsfSims[1] == null) throw new McpException("slidepets_force: no grown pet in town (Pets is not installed)");
                    sGsfSims[0] = GsfPick();
                    break;
                }
            }
        }

        static void GsfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kGsfSwitch[part];
            switch (sw)
            {
                case "memorypicturefree":
                {
                    ((GsfForceFn)GsfFn(typeof(GsfForceFn), sGsfSims[0].LifeEventManager, typeof(LifeEventManager), "ProcessPendingLifeEvents", typeof(bool)))(true);
                    sGsfBug = (ResourceKey)GsfGet(sGsfMemory, sGsfMemory.GetType(), "mSnapshot") != ResourceKey.kInvalidResourceKey;
                    sGsfWhat = "a memory nobody will see keeps its picture " + sGsfBug;
                    break;
                }
                case "toyboxrefill":
                {
                    ToyBox b = GsfNew<ToyboxContemporary>("ToyboxContemporary");
                    if (b.Inventory.IsEmpty) throw new McpException("toyboxrefill_force: the new box has no toys");
                    int was = b.Inventory.AmountIn<ToyBoxToy>();
                    ((GsfVoidFn)GsfFn(typeof(GsfVoidFn), b, typeof(ToyBox), "PopulateInventoryWithToys"))();  // the last line of ToyBox.ImportContent, after the saved toys are back
                    int now = b.Inventory.AmountIn<ToyBoxToy>();
                    sGsfBug = now > was;
                    sGsfWhat = "toys before a move " + was + ", after it " + now;
                    break;
                }
                case "strollershare":
                {
                    Stroller s = Stroller.GetStroller(sGsfSims[1], sGsfSims[1].LotCurrent);
                    sGsfBug = s == null;
                    sGsfWhat = "the other parent finds the stroller " + !sGsfBug;
                    break;
                }
                case "seesawcallwait":
                {
                    Seesaw s = GlobalFunctions.CreateObjectOutOfWorld("seesawClassic", ProductVersion.EP4) as Seesaw;
                    if (s == null) throw new McpException("seesawcallwait_force: no seesaw (Generations is not installed)");
                    sGsfMade.Add(s);
                    Type t = typeof(Seesaw).GetNestedType("Teeter", kGsfAll);
                    InteractionInstance i = GsfMake(t, s, sGsfSims[0]);
                    GsfSet(s, typeof(Seesaw), "mCallingOverSim", sGsfSims[1]);  // "Ask to join" came while the first Sim was changing over
                    try { ((GsfLoopFn)GsfFn(typeof(GsfLoopFn), i, t, "LoopCallback"))(null, new InteractionInstance.LoopData()); }
                    catch (NullReferenceException) { }  // EA's part of the loop wants a Sim who really sits there
                    sGsfBug = GsfGet(s, typeof(Seesaw), "mCallingOverSim") != null;
                    sGsfWhat = "the second Sim would wait for ever " + sGsfBug;
                    break;
                }
                case "slidepets":
                {
                    SlippySlide s = GsfNew<SlippySlideGeneric>("BookGeneral");
                    Type t = typeof(SlippySlide).GetNestedType("AskToJoinSlippySlide", kGsfAll).GetNestedType("Definition", kGsfAll);
                    object d = Activator.CreateInstance(t);
                    sGsfBug = ((GsfMayFn)GsfFn(typeof(GsfMayFn), d, t, "CanSlide"))(sGsfSims[1], sGsfSims[0], s);
                    sGsfWhat = "the pet is in the list of guests " + sGsfBug;
                    break;
                }
            }
        }

        static string GsfRead(int part, out bool bug)
        {
            bug = sGsfBug;
            return sGsfWhat;
        }

        static void GsfUndo()
        {
            if (sGsfMemory != null)
            {
                System.Collections.IDictionary all = (System.Collections.IDictionary)GsfGet(sGsfSims[0].LifeEventManager, typeof(LifeEventManager), "mLifeEvents");
                ((System.Collections.IList)all[0u]).Remove(sGsfMemory);
                ResourceKey left = (ResourceKey)GsfGet(sGsfMemory, sGsfMemory.GetType(), "mSnapshot");
                if (left != ResourceKey.kInvalidResourceKey) World.DeleteTravelDBResource(left);
            }
            if (sGsfStroller != null && sGsfStroller.InInventory && sGsfStroller.ItemComp != null && sGsfStroller.ItemComp.InventoryParent != null) sGsfStroller.ItemComp.InventoryParent.RemoveByForce(sGsfStroller);
            foreach (GameObject g in sGsfMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sGsfMade.Clear();
            sGsfMemory = null; sGsfStroller = null; sGsfSims[0] = null; sGsfSims[1] = null; sGsfWhat = null; sGsfBug = false;
            sGsfSet = false; sGsfBase = null;
        }
    }
}
